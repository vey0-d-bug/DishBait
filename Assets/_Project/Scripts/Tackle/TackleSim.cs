using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Tackle
{
    public enum RigState : byte { /** Hanging under the rod tip. */ AtRod, /** Let go and not back yet. */ Out, /** The line parted and the rig is gone. */ Lost }
    public enum TackleEvent : byte { LetGo, Splash, Bottom, Snagged, Freed, SinkerLost, RigLost, RodBroke, Tangled, TangleCleared, Back, Reset }
    [Flags] public enum TackleAssist : byte { None = 0, /** An expert thumb: the spool never outruns the line. */ NoTangles = 1, /** The angler feels the sinker leave the bottom and gives a little line, as the game does today. */ KeepBottom = 2, /** With a fish on, the hand stops winding while there is still enough line out to lead the fish to the net. */ StopForNet = 4 }

    /// <summary>
    /// One angler's rod, reel, line and rig. Runs on the PC of the player who holds the rod; AI anglers run on the host with Light detail, which is the same physics on fewer nodes.
    /// Feed it the shared water 60 times a second and step it 240 times a second.
    /// </summary>
    public sealed unsafe class TackleSim : IDisposable
    {
        const double Far = -1e6, PinStiff = 1e8, SnagStiff = 4000, TopSpeed = 0.35;
        public readonly uint AnglerId; public readonly bool Light; public TackleSetup Setup { get; private set; } public TackleAssist Assist = TackleAssist.KeepBottom | TackleAssist.StopForNet;
        IntPtr block; CoreData* c; readonly double[] wear = new double[CoreData.MaxNodes], strength = new double[CoreData.MaxNodes]; readonly double[] held = new double[4]; readonly double3[] opens = new double3[4]; readonly double[] freeFor = new double[4];
        readonly float3[] ask = new float3[CoreData.MaxNodes * 2 + 2]; readonly SolidSample[] solidTold = new SolidSample[CoreData.MaxNodes * 2 + 2]; SubstrateId solidKind = SubstrateId.ArtificialReef; readonly WaterColumnSample[] told = new WaterColumnSample[CoreData.MaxNodes + 16];
        readonly double[] nodeLag = new double[CoreData.MaxNodes], midLag = new double[CoreData.MaxNodes], nodeGap = new double[CoreData.MaxNodes], midGap = new double[CoreData.MaxNodes]; readonly double3[] seen = new double3[CoreData.MaxNodes]; readonly bool[] fresh = new bool[CoreData.MaxNodes]; ISolidField steel;
        readonly double[] bedY = new double[CoreData.MaxNodes]; readonly double2[] bedSlope = new double2[CoreData.MaxNodes], bedAt = new double2[CoreData.MaxNodes];
        readonly double3[] shown = new double3[CoreData.MaxNodes], shownBefore = new double3[CoreData.MaxNodes]; readonly double3[] rodShown = new double3[CoreData.MaxRod + 2], rodBefore = new double3[CoreData.MaxRod + 2];
        double3 butt, buttVel, axis, axisVel; bool posed, slipping, blocked, found; double gearSpeed, lifted, loose, spoolSpeed, spare, airTime, slack, baseline, humTimer, surfaceAtSinker; BottomFeel bottom, solid; SubstrateId substrate; double current, spin;
        FishToTackle fishNow; TackleToFish pull; LureTelemetryState lure; double3 sumPos, sumVel; double sumImpulse; int sums; bool sinkerWet; float3 spinAxis = new float3(1, 0, 0);

        public RigState State { get; private set; }
        public uint CastId { get; private set; }
        public double TensionN => c->TipTension; public double ReelTensionN => c->ReelTension;
        /// <summary>Line past the rod tip.</summary>
        public double LineOut { get { double s = math.max(0, c->S - c->PathLength); for (int i = CoreData.Swivel; i < c->Top; i++) s += c->SegL[i]; return s; } }
        public double DragSlip { get; private set; }
        /// <summary>Pull at which the drag starts to slip, at the reel, with the spool as full as it is now.</summary>
        public double DragN { get; private set; }
        /// <summary>1 = the weakest part of the line is about to go.</summary>
        public double Strain { get; private set; }
        public double RodStrain { get; private set; } public bool RodBroken { get; private set; } public bool SinkerGone { get; private set; }
        /// <summary>Turns a minute, positive = line going out. Keeps turning while loose coils form.</summary>
        public double SpoolRpm => (loose > 0 ? spoolSpeed : c->SpoolV) / (2 * math.PI_DBL * Setup.Reel.Radius(c->S + LineOut, Setup.Main.Diameter)) * 60;
        /// <summary>Loose turns lying on a free spool right now. Six of them make a tangle.</summary>
        public double LooseTurns => loose / (2 * math.PI_DBL * Setup.Reel.FullRadius);
        /// <summary>Turns of loose line knotted on the spool. The spool gives no line until they are picked out.</summary>
        public double TangleTurns { get; private set; }
        public double Freshness { get; private set; } = 1;
        /** The rig is a lead head with its own hook. Nodes 0 and 1 then hold the natural bait, which hangs from the hook. */ bool Jig => Setup.Rig.IsJig; /** The node with the weight, which finds the bottom first. */ int Foot => Setup.Rig.IsJig ? CoreData.Hook : CoreData.SinkerBase;
        public bool Snagged => held[CoreData.Hook] > 0 || held[CoreData.SinkerBase] > 0;
        public bool OnBottom => FootBed + FootSolid > 0; double FootBed => Jig ? c->BedForce[CoreData.Hook] : c->BedForce[0] + c->BedForce[1]; double FootSolid => Jig ? c->SolidForce[CoreData.Hook] : c->SolidForce[0] + c->SolidForce[1];
        /// <summary>0..1, how far teeth have cut through the leader at the hook. Stays until a new rig is tied on.</summary>
        public double Bitten { get; private set; }
        /// <summary>See TackleModule.Teeth. What it does to the leader depends on what the leader is made of and how thick it is; the line parts in the next step, by the same rule as any other.</summary>
        public void Teeth(double work) { if (work > 0 && work < 1e6 && HasFish && State == RigState.Out) Bitten = math.min(1, Bitten + work / Setup.Rig.Leader.ToothWork); }
        public double Wear { get { double w = Bitten; for (int i = CoreData.Hook; i <= c->Top; i++) w = math.max(w, wear[i]); return w; } }
        public float3 RodTip => (float3)c->R[c->RodCount]; /** The sinker, or the lead head of a jig. */ public float3 Sinker => (float3)c->X[Foot]; public float3 Bait => (float3)c->X[CoreData.Hook];
        public int LineNodes => c->Top + 1; public int Iterations => c->Iterations;
        public event Action<TackleSim, TackleEvent> Raised;
        // While a step is being solved, perhaps on another thread, nothing may leave this object. What happened waits here until Finish hands it out.
        readonly List<TackleEvent> happened = new List<TackleEvent>(8); readonly List<AcousticImpulseEvent> heard = new List<AcousticImpulseEvent>(8); TactileTelemetryFrame felt; bool solving, hasFelt;
        void Raise(TackleEvent e) { if (solving) happened.Add(e); else Raised?.Invoke(this, e); }

        public TackleSim(uint anglerId, TackleSetup setup, bool light = false)
        {
            AnglerId = anglerId; Light = light; Allocate(); Equip(setup); lure = new LureTelemetryState { AnglerId = anglerId, RigId = setup.RigId };
        }

        void Allocate()
        {
            const int n = CoreData.MaxNodes, r = CoreData.MaxRod + 1; int size = 0; byte* at = null; void* Take(int bytes) { void* p = at == null ? null : at + size; size += (bytes + 63) & ~63; return p; }
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1) { block = Marshal.AllocHGlobal(size + 64); at = (byte*)(((long)block + 63) & ~63L); for (int i = 0; i < size; i++) at[i] = 0; size = 0; }
                var d = (CoreData*)Take(sizeof(CoreData)); const int D = 8, D3 = 24, M = 72; CoreData z = default;
                z.X = (double3*)Take(n * D3); z.X0 = (double3*)Take(n * D3); z.X1 = (double3*)Take(n * D3); z.V0 = (double3*)Take(n * D3); z.V1 = (double3*)Take(n * D3); z.Flow = (double3*)Take(n * D3);
                z.PointMass = (double*)Take(n * D); z.PointVolume = (double*)Take(n * D); z.Wet = (double*)Take(n * D); z.Radius = (double*)Take(n * D); z.Parent = (int*)Take(n * 4);
                z.SegL = (double*)Take(n * D); z.SegEA = (double*)Take(n * D); z.SegWidth = (double*)Take(n * D); z.SegCd = (double*)Take(n * D); z.SegAxial = (double*)Take(n * D); z.SegMass = (double*)Take(n * D); z.SegArea = (double*)Take(n * D); z.SegAdded = (double*)Take(n * D); z.SegTau = (double*)Take(n * D); z.SegT = (double*)Take(n * D);
                z.BedN = (double3*)Take(n * D3); z.SolidN = (double3*)Take(n * D3); z.MidN = (double3*)Take(n * D3); z.BedAnchor = (double3*)Take(n * D3); z.SolidAnchor = (double3*)Take(n * D3); z.BedD = (double*)Take(n * D); z.SolidD = (double*)Take(n * D); z.MidD = (double*)Take(n * D); z.MidAt = (double*)Take(n * D); z.MidGrip = (double*)Take(n * D); z.BedForce = (double*)Take(n * D); z.SolidForce = (double*)Take(n * D); z.MidForce = (double*)Take(n * D); z.BedHeld = (int*)Take(n * 4); z.SolidHeld = (int*)Take(n * 4);
                z.PinAt = (double3*)Take(n * D3); z.PinK = (double*)Take(n * D);
                z.R = (double3*)Take(r * D3); z.R0 = (double3*)Take(r * D3); z.R1 = (double3*)Take(r * D3); z.RV0 = (double3*)Take(r * D3); z.RV1 = (double3*)Take(r * D3); z.RAcc = (double3*)Take(r * D3); z.RodK = (double*)Take(r * D); z.RodMass = (double*)Take(r * D); z.RodStrain = (double*)Take(r * D); z.RodOuter = (double*)Take(r * D); z.Guide = (int*)Take(CoreData.MaxGuides * 4);
                z.Dg = (double3x3*)Take(n * M); z.Eg = (double3x3*)Take(n * M); z.Fg = (double3*)Take(n * D3); z.Gg = (double3*)Take(n * D3); z.Z1 = (double3*)Take(n * D3); z.Z2 = (double3*)Take(n * D3); z.MoveX = (double3*)Take(n * D3); z.KeptF = (double3*)Take(n * D3); z.MoveR = (double*)Take(r * 3 * D); z.KeptR = (double*)Take(r * 3 * D); z.BandA = (double*)Take(r * 3 * CoreData.Band * D); z.RodF = (double*)Take(r * 3 * D); z.RodG = (double*)Take(r * 3 * D);
                if (pass == 1) { *d = z; c = d; }
            }
        }
        public void Dispose() { if (block != IntPtr.Zero) Marshal.FreeHGlobal(block); block = IntPtr.Zero; c = null; GC.SuppressFinalize(this); }
        ~TackleSim() { if (block != IntPtr.Zero) Marshal.FreeHGlobal(block); }

        // ---- gear ----------------------------------------------------------------------------------------------------

        /// <summary>Ties on new tackle. Only with the rig at the rod; returns false otherwise.</summary>
        public bool Equip(TackleSetup s)
        {
            if (State == RigState.Out) return false; Setup = s; RodBroken = false; Array.Clear(wear, 0, wear.Length); var rod = s.Rod; int nr = c->RodCount = Light ? 5 : 16; double l = c->RodSeg = (rod.Length - rod.Handle) / nr;
            for (int j = 0; j < nr; j++) { double at = rod.Handle + j * l; c->RodK[j] = rod.EI(j == 0 ? at + 0.25 * l : at) / l * (j == 0 ? 2 : 1); c->RodOuter[j] = rod.Radius(at); }
            c->GuideCount = 0; for (int i = 1; i <= nr; i++) { double at = rod.Handle + i * l; c->RodMass[i] = rod.MassPerMetre(at) * l * (i == nr ? 0.5 : 1) + (i == nr ? 0.0012 : 0); }
            // Every ring sits on the nearest node, and no two are more than three nodes apart, which the solver's band needs.
            int last = 0; void Ring(int node, double share) { if (node <= last) return; while (node - last > 3 && last > 0) { last += 3; c->Guide[c->GuideCount++] = last; c->RodMass[last] += 0.002; } c->Guide[c->GuideCount++] = node; c->RodMass[node] += math.lerp(0.006, 0.001, share); last = node; }
            foreach (double g in rod.Guides) Ring((int)math.round(g * nr), g); Ring(nr, 1);
            c->RodAxialK = 3e6; double first = FirstSwing(); c->RodTau = 2 * rod.Damping / first; c->GuideMu = 0.10;
            for (int i = 0; i < CoreData.MaxNodes; i++) c->Parent[i] = i + 1; c->Parent[CoreData.SinkerEye] = s.Rig.IsJig ? CoreData.Hook : CoreData.Swivel; ReTie(); return true;
        }

        /// <summary>First natural swing of the bare blank, rad/s, by Rayleigh's method with the shape of a cantilever.</summary>
        double FirstSwing()
        {
            int nr = c->RodCount; double l = c->RodSeg, load = 0, work = 0; double* w = stackalloc double[nr + 1]; w[0] = 0; double slope = 0;
            for (int j = 0; j < nr; j++) { double m = 0; for (int i = j + 1; i <= nr; i++) m += c->RodMass[i] * 9.81 * (i - j) * l; slope += m / c->RodK[j]; w[j + 1] = w[j] + slope * l; }
            for (int i = 1; i <= nr; i++) { load += c->RodMass[i] * 9.81 * w[i]; work += c->RodMass[i] * w[i] * w[i]; }
            return math.sqrt(load / work);
        }

        void Segment(int i, LineSpec line, double length)
        {
            c->SegL[i] = length; c->SegEA[i] = line.EA; c->SegWidth[i] = line.Diameter; c->SegCd[i] = 0; c->SegAxial[i] = 0.015 * math.PI_DBL * line.Diameter; c->SegMass[i] = line.MassPerMetre; c->SegArea[i] = line.Area; c->SegAdded[i] = line.Area; c->SegTau[i] = line.InnerDamping; strength[i] = line.BreakN * line.KnotStrength; c->Radius[i] = line.Diameter * 0.5; c->PointMass[i] = c->PointVolume[i] = 0;
        }
        double Nominal(int node) { if (Light) return 8; int k = node - CoreData.Swivel; return k == 0 ? 0.4 : k == 1 ? 0.6 : k == 2 ? 0.9 : 1.25; }

        /// <summary>A whole rig on the end of the line again, fresh bait on the hook.</summary>
        void ReTie()
        {
            var g = Setup.Rig; double thick = g.SinkerThickness, len = g.SinkerLength, volume = g.SinkerKg / RigSpec.LeadDensity;
            for (int i = CoreData.Swivel; i < CoreData.MaxNodes; i++) Segment(i, Setup.Main, Nominal(i)); for (int i = CoreData.Hook; i <= CoreData.LeaderTop; i++) { Segment(i, g.Leader, g.LeaderLength / 4); wear[i] = 0; } Segment(CoreData.SinkerEye, g.Dropper, g.DropperLength); wear[1] = 0;
            c->PointMass[CoreData.Swivel] = g.SwivelKg; c->PointVolume[CoreData.Swivel] = g.SwivelKg / 8000; c->Radius[CoreData.Swivel] = 0.003;
            // The sinker is two points a body length apart, sharing the weight so that it balances and turns like the pear it is.
            int s = CoreData.SinkerBase, e = CoreData.SinkerEye; if (g.IsJig) { TieJig(g); return; } c->SegL[s] = len * 0.65; c->SegEA[s] = 4e5 * len; c->SegWidth[s] = thick * 0.8 * len / c->SegL[s]; c->SegCd[s] = 1.0; c->SegAxial[s] = 0.45 * math.PI_DBL / 4 * thick * thick * 1.0 / c->SegL[s]; c->SegMass[s] = c->SegArea[s] = 0; c->SegAdded[s] = 0.8 * volume / c->SegL[s]; c->SegTau[s] = 0.001; strength[s] = 1e12;
            c->PointMass[s] = g.SinkerKg * 0.68; c->PointVolume[s] = volume * 0.68; c->PointMass[e] = g.SinkerKg * 0.32; c->PointVolume[e] = volume * 0.32; c->Radius[s] = thick * 0.5; c->Radius[e] = thick * 0.3;
            // The bait trails from the hook: a soft strip that slides along the flow easily and across it badly.
            int b = CoreData.BaitTail, h = CoreData.Hook; double area = g.BaitWidth * g.BaitThickness; c->SegL[b] = g.BaitLength; c->SegEA[b] = 40; c->SegWidth[b] = g.BaitWidth; c->SegCd[b] = 1.2; c->SegAxial[b] = 0.06 * 2 * g.BaitWidth; c->SegMass[b] = area * g.BaitDensity; c->SegArea[b] = area; c->SegAdded[b] = math.PI_DBL / 4 * g.BaitWidth * g.BaitWidth; c->SegTau[b] = 0.01; strength[b] = 1e12;
            c->PointMass[b] = c->PointVolume[b] = 0; c->Radius[b] = g.BaitThickness * 0.5; c->PointMass[h] = g.HookKg; c->PointVolume[h] = g.HookKg / 7850; c->Radius[h] = 0.004;
            c->TopEA = Setup.Main.EA; c->TopTau = Setup.Main.InnerDamping; Dress(); ToRod();
        }
        void Dress() { Freshness = 1; SinkerGone = false; Bitten = 0; live.Fresh(); softFresh = naturalFresh = 1; }

        /// <summary>A jig: head and hook in one point, the soft bait trailing from it, and the natural bait as a body of its own that hangs from the bend.</summary>
        void TieJig(RigSpec g)
        {
            int h = CoreData.Hook, b = CoreData.BaitTail, nose = CoreData.SinkerEye, tail = CoreData.SinkerBase; var head = g.Head; c->PointMass[h] = head.Kg + g.HookKg; c->PointVolume[h] = head.Kg / RigSpec.LeadDensity + g.HookKg / 7850; c->Radius[h] = head.Thickness * 0.5;
            // Without a soft bait the hair or the bare hook trails.
            var soft = g.Soft ?? new BaitPart { Length = math.max(head.Shank, head.Hair), Width = head.Hair > 0 ? 0.004 : 0.002, Thickness = 0.002, Density = 1300, EA = 400 }; Body(b, soft, soft.Length); c->PointMass[b] = c->PointVolume[b] = 0; c->SegMass[b] = soft.Kg / soft.Length; c->SegArea[b] = soft.Volume / soft.Length; c->SegCd[b] += head.FlatDrag / (soft.Length * soft.Width); c->SegAxial[b] += head.AheadDrag / soft.Length;
            var n = g.Natural ?? new BaitPart { Length = 0.02, Width = 0.002, Thickness = 0.002, Density = 7850 }; Body(tail, n, n.Length); c->SegMass[tail] = c->SegArea[tail] = 0; c->PointMass[tail] = c->PointMass[nose] = n.Kg * 0.5; c->PointVolume[tail] = c->PointVolume[nose] = n.Volume * 0.5;
            c->SegL[nose] = g.Natural != null ? 0.012 : 0.004; c->SegEA[nose] = 60; c->SegWidth[nose] = 0.001; c->SegCd[nose] = 1; c->SegAxial[nose] = 1e-5; c->SegMass[nose] = c->SegArea[nose] = c->SegAdded[nose] = 0; c->SegTau[nose] = 0.01; strength[nose] = 1e12; c->Radius[nose] = c->Radius[tail];
            c->TopEA = Setup.Main.EA; c->TopTau = Setup.Main.InnerDamping; Dress(); ToRod();
        }
        void Body(int i, BaitPart b, double length)
        {
            c->SegL[i] = length; c->SegEA[i] = b.EA; c->SegWidth[i] = b.Width * b.Outline; c->SegCd[i] = 1.2; c->SegAxial[i] = 0.06 * 2 * b.Width; c->SegAdded[i] = math.PI_DBL / 4 * b.Width * b.Width * b.Outline; c->SegTau[i] = 0.01; strength[i] = 1e12; c->Radius[i] = b.Thickness * 0.5;
        }

        /// <summary>Everything still, rig under the tip.</summary>
        void ToRod()
        {
            c->Top = CoreData.Swivel; State = RigState.AtRod; for (int i = 0; i < 4; i++) held[i] = freeFor[i] = 0; loose = spoolSpeed = spare = TangleTurns = slack = baseline = DragSlip = gearSpeed = 0; slipping = blocked = found = false; lifted = 0; c->SpoolV = 0; c->HistoryH = 0; c->LineSpeed = 0; sums = 0; sumPos = sumVel = 0; sumImpulse = 0; sinkerWet = false;
            for (int i = 0; i < CoreData.MaxNodes; i++) { c->PinK[i] = 0; c->BedHeld[i] = c->SolidHeld[i] = 0; } if (posed) Hang();
        }

        void Hang()
        {
            ClearContacts(); c->Axis = c->Axis0 = c->Axis1 = axis; double3 end = butt + axis * Setup.Rod.Handle; c->ReelPoint = butt + axis * Setup.Rod.ReelAt; int nr = c->RodCount;
            for (int i = 0; i <= nr; i++) { c->R[i] = c->R0[i] = c->R1[i] = end + axis * (i * c->RodSeg); c->RV0[i] = c->RV1[i] = 0; }
            double3 at = c->R[nr] + new double3(0, -0.15, 0); void Put(int i, double3 p) { c->X[i] = c->X0[i] = c->X1[i] = p; c->V0[i] = c->V1[i] = 0; c->Flow[i] = 0; c->Wet[i] = 0; bedAt[i] = new double2(p.x, p.z); }
            Put(CoreData.Swivel, at); for (int i = CoreData.LeaderTop; i >= CoreData.BaitTail; i--) Put(i, c->X[i + 1] - new double3(0.01, c->SegL[i], 0)); Put(CoreData.SinkerEye, (Jig ? c->X[CoreData.Hook] : at) - new double3(0, c->SegL[1], 0)); Put(0, c->X[1] - new double3(0, c->SegL[0], 0));
            c->S = c->S0 = PathNow() + 0.15; c->H = 0.05; c->Mode = SpoolMode.Held; c->SpoolTarget = c->S;
            for (int k = 0; k < 80; k++) { TackleCore.Step(c); TackleCore.Accept(c); c->SpoolTarget = c->S0 = c->PathLength + 0.15; for (int i = 0; i <= c->Top; i++) { c->V0[i] = c->V1[i] = 0; c->X1[i] = c->X0[i]; } for (int i = 0; i <= nr; i++) { c->RV0[i] = c->RV1[i] = 0; c->R1[i] = c->R0[i]; } }
            for (int i = 0; i < CoreData.MaxNodes; i++) shown[i] = shownBefore[i] = c->X[i]; Array.Clear(rodShown, 0, rodShown.Length); Show(); Show(); c->HistoryH = 0;
        }
        double PathNow() { double p = 0; double3 a = c->ReelPoint; for (int g = 0; g < c->GuideCount; g++) { p += math.distance(a, c->R[c->Guide[g]]); a = c->R[c->Guide[g]]; } return p; }
        void ClearContacts() { var up = new double3(0, 1, 0); for (int i = 0; i < CoreData.MaxNodes; i++) { c->BedN[i] = c->SolidN[i] = c->MidN[i] = up; c->BedD[i] = c->SolidD[i] = c->MidD[i] = Far; c->MidGrip[i] = 0; bedY[i] = Far; bedSlope[i] = 0; nodeLag[i] = midLag[i] = 0; nodeGap[i] = midGap[i] = -Far; } bottom = BottomFeel.Of(SubstrateId.Sand); solid = BottomFeel.Of(SubstrateId.ArtificialReef); substrate = SubstrateId.None; }

        bool parted; // the line was reset or lost, and whoever runs the fish hasn't taken it off yet
        /// <summary>The line reset button: the rig is back under the tip at once, with whatever was lost tied on again.</summary>
        public void ResetLine() { parted = true; lure.CastOpen = 0; bool was = State != RigState.AtRod; State = RigState.AtRod; ReTie(); if (was) Raise(TackleEvent.Reset); }
        /// <summary>The world was swapped. Nothing of the old one may remain, not even the cast count.</summary>
        public void ForgetWorld() { posed = false; parted = true; State = RigState.AtRod; CastId = 0; fishNow = default; pull = default; ReTie(); lure = new LureTelemetryState { AnglerId = AnglerId, RigId = Setup.RigId }; }
        /// <summary>The fish is in the boat. Ends the cast.</summary>
        public void Landed() => ResetLine();
        public bool CastOpen => State == RigState.Out;

        // ---- the shared world, 60 times a second ---------------------------------------------------------------------

        public void Sense(IWorldContext world, ISolidField solids, double time) { SenseWater(world, time); SenseSolids(solids); }

        /// <summary>The first half asks the water. Its field says nothing about threads, so ask from the main one.</summary>
        public void SenseWater(IWorldContext world, double time)
        {
            if (!posed) return; int top = c->Top, n = 0; for (int i = 0; i <= top; i++) ask[n++] = (float3)c->X[i]; const float step = 0.15f; int near = CoreData.Swivel + 1; for (int i = 0; i < near; i++) { ask[n++] = ask[i] + new float3(step, 0, 0); ask[n++] = ask[i] + new float3(0, 0, step); }
            world.Water.Sample(new ReadOnlySpan<float3>(ask, 0, n), new Span<WaterColumnSample>(told, 0, n)); double3 wind = world.Weather.Wind;
            for (int i = 0; i <= top; i++)
            {
                double y = c->X[i].y, level = 0; if (math.abs(y) < 6) { level = world.Surface.Sample(ask[i].x, ask[i].z, time).Height; if (i == 0) surfaceAtSinker = level; } else if (i == 0) surfaceAtSinker = 0;
                double wet = c->Wet[i] = math.saturate((level - y) / 0.06 + 0.5); c->Flow[i] = math.lerp(wind, told[i].Flow, wet); bedY[i] = -told[i].Depth; bedAt[i] = new double2(ask[i].x, ask[i].z);
                bedSlope[i] = i < near ? new double2(told[i].Depth - told[top + 1 + 2 * i].Depth, told[i].Depth - told[top + 2 + 2 * i].Depth) / step : 0;
            }
            Swim(time);
        }

        /// <summary>A live bait swims: for its body the water seems to stream the other way, so that it reaches its own speed when nothing holds it and pulls on the hook when something does.</summary>
        void Swim(double time)
        {
            double dt = math.clamp(time - swamAt, 0, 0.05); swamAt = time; var b = Setup.Rig.Natural; if (b == null || !b.Alive || State != RigState.Out) return; int nose = Jig ? CoreData.SinkerEye : CoreData.Hook, tail = Jig ? CoreData.SinkerBase : CoreData.BaitTail;
            double3 way = live.Step(b, c->X[nose], c->X[tail], c->X[CoreData.Hook], c->SegT[Jig ? nose : tail], math.length(c->Flow[tail] - c->V0[tail]), c->Wet[tail] > 0.5, dt); if (HasFish) return; c->Flow[tail] += way; if (Jig) c->Flow[nose] += way;
        }

        /// <summary>The second half looks for steel. ISolidField may be asked from several threads at once, and this writes only to this rod.</summary>
        public void SenseSolids(ISolidField solids)
        {
            if (!posed) return; int top = c->Top;
            steel = solids; if (solids == null) for (int i = 0; i <= top; i++) { c->SolidD[i] = c->MidD[i] = Far; nodeGap[i] = midGap[i] = -Far; nodeLag[i] = midLag[i] = 0; }
            else
            {
                // Every node, and every piece of line, against whatever stands on the bottom.
                for (int i = 0; i <= top; i++) { ask[i] = (float3)c->X[i]; ask[top + 1 + i] = i < top ? (float3)(0.5 * (c->X[i] + c->X[c->Parent[i]])) : ask[i]; }
                solids.Sample(new ReadOnlySpan<float3>(ask, 0, 2 * top + 2), new Span<SolidSample>(solidTold, 0, 2 * top + 2)); float nearest = 0.6f;
                for (int i = 0; i <= top; i++)
                {
                    var s = solidTold[i]; seen[i] = c->X[i]; Beside(solids, i, s); if (s.Distance < 0.6f) { if (i <= CoreData.Swivel && s.Distance < nearest) { nearest = s.Distance; if (s.Substrate != solidKind) { solidKind = s.Substrate; solid = BottomFeel.Of(solidKind); } } }
                    if (i < top && i != CoreData.SinkerBase && i != CoreData.BaitTail && c->SegEA[i] > 0) Closest(solids, i, solidTold[top + 1 + i]); else { c->MidD[i] = Far; midGap[i] = -Far; midLag[i] = 0; }
                }
            }
            substrate = told[0].Substrate; bottom = BottomFeel.Of(substrate); c->BedK = bottom.Stiffness; c->BedMu = bottom.Friction; c->BedChi = bottom.Damping; c->SolidK = solid.Stiffness; c->SolidMu = solid.Friction; c->SolidChi = solid.Damping;
            current = math.length(c->Flow[CoreData.Hook] - c->V0[CoreData.Hook]);
        }

        const double Slim = 0.0005, Inside = 0.0002, Lift = 0.01;
        /// <summary>How fast steel eases a line out that was found inside it, m/s. [E]</summary>
        const double Ease = 0.7;

        void Beside(ISolidField solids, int i, in SolidSample s)
        {
            nodeGap[i] = s.Distance; if (s.Distance >= 0.6f) { c->SolidD[i] = Far; nodeLag[i] = 0; return; }
            double3 x = c->X[i], n = s.Normal, from = x; double load = c->SolidD[i] > Far * 0.5 ? c->Radius[i] - (math.dot(c->SolidN[i], x) - c->SolidD[i]) : -1, off = s.Distance;
            if (off < Inside) { double3 way = load > -0.05 ? c->SolidN[i] : n; for (double up = Lift - off; up < 0.7; up *= 2) { var d = solids.Sample((float3)(x + way * up)); if (d.Distance < Lift * 0.3) continue; n = d.Normal; off = d.Distance; from = x + way * up; break; } }
            double plane = math.dot(n, from) - off; double3 t = 0; if (Bend(i, 0, ref t)) { double much = math.length(t); t /= math.max(much, 1e-9); double3 across = n - t * math.dot(n, t); double share = math.length(across); if (share > 0.3) { double3 skin = from - n * off; n = across / share; plane = math.dot(n, skin); } }
            Meet(x, c->Radius[i], load, n, plane, ref c->SolidN[i], ref c->SolidD[i], ref nodeLag[i]);
        }

        /// <summary>
        /// Takes over a fresh answer about the steel beside a spot on the line, without a jolt. <paramref name="depth"/> is how far the last answer had the line inside.
        /// Whatever the new one adds to that is not the work of any force, so it is not pushed out like a compressed spring. The surface starts where the line is and comes back at a walking pace.
        /// </summary>
        static void Meet(double3 spot, double radius, double depth, double3 n, double surface, ref double3 normal, ref double plane, ref double lag)
        {
            double real = radius - (math.dot(n, spot) - surface); lag = math.max(0, real - math.max(0, depth)); normal = n; plane = surface - lag;
        }

        /// <summary>Between two 60 Hz looks a leader behind a running fish moves centimetres. What moves fast close to steel is looked up again at every step.</summary>
        void Follow(double h)
        {
            if (steel == null) return; int top = c->Top; double back = Ease * h; bool Moved(int i, double gap) { double way = math.distance(c->X[i], seen[i]); return way > 0.002 && gap < 0.02 + 4 * way; }
            for (int i = 0; i <= top; i++)
            {
                double d = math.min(nodeLag[i], back); nodeLag[i] -= d; if (d > 0) c->SolidD[i] += d; d = math.min(midLag[i], back); midLag[i] -= d; if (d > 0) c->MidD[i] += d;
                if (nodeGap[i] > -1 && Moved(i, nodeGap[i])) { Beside(steel, i, steel.Sample((float3)c->X[i])); fresh[i] = true; }
                if (i < top && midGap[i] > -1 && (Moved(i, midGap[i]) || Moved(c->Parent[i], midGap[i]))) { Closest(steel, i, steel.Sample((float3)(0.5 * (c->X[i] + c->X[c->Parent[i]])))); fresh[i] = true; }
            }
            for (int i = 0; i <= top; i++) if (fresh[i]) { seen[i] = c->X[i]; fresh[i] = false; }
        }

        /// <summary>
        /// Where a piece of line comes closest to something solid. Wreck plates are 5 cm thick, so testing only the ends and the middle would let the line pass through them.
        /// Nothing can be nearer than the last answer minus the way moved since, so the steps are long in open water and only short right beside steel.
        /// </summary>
        void Closest(ISolidField solids, int i, in SolidSample middle)
        {
            const double reach = 0.3; double3 a = c->X[i], e = c->X[c->Parent[i]] - a; double len = math.length(e); midGap[i] = middle.Distance - 0.5 * len; if (midGap[i] > reach || len < 1e-4) { c->MidD[i] = Far; midLag[i] = 0; return; }
            double at = 0.5 * len; var best = Nearest(solids, a, e, len, middle, ref at); midGap[i] = best.Distance; if (best.Distance > reach) { c->MidD[i] = Far; midLag[i] = 0; return; }
            double3 n = best.Normal, t = e / len, from = a + t * at; double off = best.Distance, load = c->MidD[i] > Far * 0.5 ? Slim - (math.dot(c->MidN[i], c->X[i] + e * c->MidAt[i]) - c->MidD[i]) : -1;
            if (off < Inside)
            {
                // Inside steel the nearest way out flips between the faces of a corner, and to the far side past the middle of a plate. So the piece is lifted out to the side it came from, and asked again from there.
                double3 way = load > -0.05 ? c->MidN[i] : n; way = math.normalizesafe(way - t * math.dot(way, t), n);
                for (double up = Lift - off; up < 0.7; up *= 2) { double spot = at; double3 raised = a + way * up; var d = Nearest(solids, raised, e, len, solids.Sample((float3)(raised + t * spot)), ref spot); if (d.Distance < Lift * 0.3) continue; n = d.Normal; off = d.Distance; at = spot; from = raised + t * at; break; }
            }
            // An edge pushes a line straight across the line, and a line that turns over an edge halfway between its two directions.
            double plane = math.dot(n, from) - off; bool bent = at < 0.5 * len ? Bend(i, at / len, ref t) : Bend(c->Parent[i], 1 - at / len, ref t); if (bent || at > 0.01 && at < len - 0.01) { double3 across = n - t * math.dot(n, t); double share = math.length(across); if (share > 0.05) { double3 skin = from - n * off; n = across / share; plane = math.dot(n, skin); } }
            Meet(a + e * (at / len), Slim, load, n, plane, ref c->MidN[i], ref c->MidD[i], ref midLag[i]); c->MidAt[i] = at / len;
        }

        /// <summary>
        /// The way the line runs close to a knot of the model, a share <paramref name="away"/> of the piece from it. A real line runs round a corner smoothly.
        /// Straight pieces would jam there: one lies flat against each face, and each face holds the whole pull. Slack line keeps its pieces.
        /// </summary>
        bool Bend(int i, double away, ref double3 along)
        {
            if (i <= CoreData.Hook || i >= c->Top) return false; double3 to = math.normalizesafe(c->X[i] - c->X[i - 1]) + math.normalizesafe(c->X[c->Parent[i]] - c->X[i]); double pull = math.max(c->SegT[i], c->SegT[i - 1]), much = math.saturate(1 - 3 * away) * pull / (pull + 1), whole = math.length(to);
            if (much <= 0.01 || whole < 0.1) return false; along = math.normalizesafe(math.lerp(along, to / whole, much), along); return true;
        }

        /// <summary>The spot at which a straight piece from <paramref name="a"/> along <paramref name="e"/> comes nearest to steel. Starts from a known answer at <paramref name="at"/>.</summary>
        static SolidSample Nearest(ISolidField solids, double3 a, double3 e, double len, SolidSample best, ref double at)
        {
            const double reach = 0.3, finest = 0.025; double last = 0, spot = at; void Try(double s) { var d = solids.Sample((float3)(a + e * (s / len))); last = d.Distance; if (last < best.Distance) { best = d; spot = s; } }
            for (double s = 0; s < len; s += math.max(last - math.min(best.Distance, reach), finest)) Try(s);
            if (best.Distance <= reach) for (double w = 0.5 * finest; w > 0.002; w *= 0.5) { double from = spot; if (from - w > 0) Try(from - w); if (from + w < len) Try(from + w); }
            at = spot; return best;
        }

        // ---- one step ------------------------------------------------------------------------------------------------

        /// <summary>Hands are not machines: the pose is followed through a short, critically damped lag, led by the speed the controls report. It also bridges the gap between two frames.</summary>
        void Pose(in AnglerControlInput input, double h)
        {
            double3 wantAxis = math.normalizesafe((double3)SpaceFormulas.Turn(input.RodRotation, new float3(0, 0, 1)), new double3(0, 0, 1)), want = input.RodButt;
            if (!posed || math.distance(want, butt) > 3) { butt = want; buttVel = input.RodVelocity; axis = wantAxis; axisVel = 0; posed = true; bool was = State != RigState.AtRod; State = RigState.AtRod; ToRod(); if (was) Raise(TackleEvent.Reset); return; }
            const double w = 70; double3 lead = input.RodVelocity; double damp = 1 + 2 * w * h + w * w * h * h; buttVel = (buttVel + h * (w * w * (want - butt) + 2 * w * lead)) / damp; butt += buttVel * h;
            double3 turn = math.cross(input.RodAngularVelocity, wantAxis); axisVel = (axisVel + h * (w * w * (wantAxis - axis) + 2 * w * turn)) / damp; axis = math.normalize(axis + axisVel * h);
        }

        /// <summary>One step from start to end on this thread.</summary>
        public void Step(double time, float dt, in AnglerControlInput input, IHookedFishBody fish, IEventSink<AcousticImpulseEvent> sounds, IEventSink<TactileTelemetryFrame> touch) { Begin(time, dt, input, fish); Solve(); Finish(sounds, touch); }

        double stepTime, stepH; AnglerControlInput hands; bool mouthNow;
        /// <summary>First part of a step: the hands and the fish. The fish belongs to another module and may post events of its own, so this runs on the main thread.</summary>
        public void Begin(double time, float dt, in AnglerControlInput input, IHookedFishBody fish)
        {
            hands = input; stepTime = time; stepH = dt; Pose(input, dt);
            // The fish moves first, on the pull it felt in the last step. Its mouth is then the end of the line.
            // A fish that was on when the line was reset or lost stays behind. The next cast would otherwise pin its hook to a mouth many metres away.
            if (fish == null) parted = false; else if (State != RigState.Out) parted = true; if (parted) fish = null;
            mouthNow = false; if (fish != null && State == RigState.Out) { pull.Time = time; pull.AnglerId = AnglerId; fishNow = fish.StepMicro(pull, dt); mouthNow = fishNow.Contact == HookContact.Mouthed || fishNow.Contact == HookContact.Hooked; } else fishNow = default;
        }

        /// <summary>Second part: everything heavy. Touches only this rod, so different rods can do it on different threads at once.</summary>
        public void Solve()
        {
            solving = true; try { SolveStep(stepTime, stepH, hands, mouthNow); } finally { solving = false; }
        }

        /// <summary>Last part, on the main thread again: hands out what happened, in the order it happened.</summary>
        public void Finish(IEventSink<AcousticImpulseEvent> sounds, IEventSink<TactileTelemetryFrame> touch)
        {
            if (hasFelt) { hasFelt = false; touch?.Post(felt); } if (sounds != null) for (int i = 0; i < heard.Count; i++) sounds.Post(heard[i]); heard.Clear();
            for (int i = 0; i < happened.Count; i++) Raised?.Invoke(this, happened[i]); happened.Clear();
        }

        const double DrawnIn = 0.5; double3 toHook; uint inMouthOf = NoFish; const uint NoFish = uint.MaxValue; // m/s, how fast a hook goes from beside the mouth into it [E]
        void SolveStep(double time, double h, in AnglerControlInput input, bool mouth)
        {
            c->H = h; c->Axis = axis; c->R[0] = butt + axis * Setup.Rod.Handle; c->ReelPoint = butt + axis * Setup.Rod.ReelAt; int hook = CoreData.Hook, nr = c->RodCount;
            if (mouth)
            {   // The mouth closes on the middle of the bait, and the hook of a long one is still a few centimetres away. It is drawn in from there: put into the mouth at once, it would jerk a tight line hard enough to lose the fish.
                if (inMouthOf != fishNow.FishId) toHook = c->X[hook] - (double3)fishNow.MouthPosition; // also when a second fish takes the bait straight from the first
                double gap = math.length(toHook); toHook = gap < 1e-6 ? default : toHook * (math.max(0, gap - DrawnIn * h) / gap); held[hook] = 0; c->PinK[hook] = PinStiff; c->PinAt[hook] = (double3)fishNow.MouthPosition + toHook;
            } else if (held[hook] <= 0) c->PinK[hook] = 0;

            for (int i = 0; i <= c->Top; i++) // the bottom under each node, bumps included for the rig
            {
                double3 x = c->X[i]; double2 off = new double2(x.x, x.z) - bedAt[i], slope = bedSlope[i]; double y = bedY[i] + math.dot(off, slope); if (y < Far * 0.5 || x.y > y + 1) { c->BedD[i] = Far; continue; }
                if (i <= CoreData.Swivel) { y += BottomDetail.Height(bottom, x.x, x.z, out double2 bump); slope += bump; } double3 n = math.normalize(new double3(-slope.x, 1, -slope.y)); c->BedN[i] = n; c->BedD[i] = math.dot(n, new double3(x.x, y, x.z));
            }

            Follow(h); double3 sinkerWas = c->V0[Foot]; bool touchedBefore = c->BedForce[Foot] + c->SolidForce[Foot] > 0; Reel(input, h); TackleCore.Accept(c); airTime = touchedBefore ? 0 : airTime + h;
            c->LineSpeed = math.lerp(c->LineSpeed, c->SpoolV, 0.2); spin += math.max(c->SpoolV, spoolSpeed) * h / Setup.Reel.Radius(c->S + LineOut, Setup.Main.Diameter);

            Snags(h, mouth); Breaks(h); if (State != RigState.Lost || c->Top > CoreData.Swivel) Regrid(h);
            Readings(time, h, input, mouth, sinkerWas); inMouthOf = mouth ? fishNow.FishId : NoFish;
        }

        /// <summary>Line left beyond the tip for the net, in rod lengths. With less, a raised rod lifts the fish out of the water and a lowered one holds it out of the net's reach. [E]</summary>
        public const double NetLine = 1.3;
        /// <summary>Spool, clutch and handle. Decides whether the spool turns, then solves the step.</summary>
        void Reel(in AnglerControlInput input, double h)
        {
            var reel = Setup.Reel; double outNow = c->S + LineOut, r = reel.Radius(outNow, Setup.Main.Diameter); bool free = input.FreeSpool != 0; c->SpoolMass = reel.Inertia(outNow, Setup.Main) / (r * r);
            if (free && State == RigState.AtRod) { State = RigState.Out; CastId++; Freshness = softFresh = naturalFresh = 1; live.Fresh(); Raise(TackleEvent.LetGo); }
            double thumb = math.saturate(input.ThumbPressure) * reel.ThumbTorque, washers = math.saturate(input.DragSetting) * reel.MaxDragN * reel.FullRadius; DragN = washers / r;
            double kinetic = (free ? reel.BearingTorque + math.saturate(input.BrakeDial) * reel.BrakeTorque : washers) / r + thumb / r, still = kinetic * (free ? 1.05 : reel.StaticOverKinetic);

            // The handle. A hand slows as the load grows, and eases off before the swivel reaches the tip.
            double shortest = c->PathLength + 0.15, room = c->Top == CoreData.Swivel ? c->S - shortest : LineOut - 0.15; if (HasFish && (Assist & TackleAssist.StopForNet) != 0) room = math.min(room, LineOut - NetLine * Setup.Rod.Length); double wish = free ? 0 : math.max(0, input.CrankRpm) / 60 * reel.GearRatio * 2 * math.PI_DBL * r;
            wish *= math.saturate(1.15 * (1 - c->ReelTension * r * reel.GearRatio / reel.GearEfficiency / reel.HandTorque)); wish = math.min(wish, math.sqrt(math.max(0, 2 * 2.5 * room))); gearSpeed += math.clamp(wish - gearSpeed, -60 * h, 25 * h); double gear = -math.min(gearSpeed, math.max(0, room) / h);
            if (TangleTurns > 0) { TangleTurns -= h * 2.5; if (TangleTurns <= 0) { TangleTurns = 0; loose = 0; Raise(TackleEvent.TangleCleared); } }
            blocked = TangleTurns > 0 || outNow >= reel.Capacity; double floor = free ? 0 : gear;
            // Line under the thumb: let out while the sinker hangs clear, held again a metre after the first touch, never more than 1.6 times the depth. A jig is meant to leave the bottom at every stroke, so there the thumb waits longer than a stroke [E] and stops at the touch.
            if (OnBottom) { found = true; lifted = 0; } else { lifted += h; if (lifted > (Jig ? 2.5 : 0.4)) spare = Jig ? 0.15 : 1; } bool give = !free && !blocked && found && gearSpeed < 0.01 && !HasFish && (Assist & TackleAssist.KeepBottom) != 0 && spare > 0 && bedY[0] > Far * 0.5 && LineOut < 1.6 * (c->R[c->RodCount].y - bedY[0]); if (give) { floor = 0.9; if (OnBottom) spare -= floor * h; } if (gearSpeed > 0.01) { found = false; spare = 0; }

            // A free spool that spins faster than its line leaves lays loose coils on itself. The line then feeds off those coils with next to no pull, until they are used up.
            const double feed = 0.03; bool overrun = free && !blocked && (loose > 0 || spoolSpeed > 1e-3 && c->ReelTension < feed); double heavy = c->SpoolMass, stop = kinetic; if (!free) { if (loose > 0) { c->S += loose; c->S0 = c->S; loose = 0; } spoolSpeed = 0; }
            if (overrun) { c->SpoolMass = 0.002; kinetic = still = feed; }

            bool turning = !blocked && (free ? c->SpoolV > 0 || c->ReelTension > still : slipping); double start = c->SpoolV;
            for (int tries = 0; ; tries++)
            {
                c->Mode = turning ? SpoolMode.Turning : SpoolMode.Held; c->SpoolTarget = c->S0 + floor * h; c->SpoolFriction = kinetic; c->SpoolV = turning ? math.max(start, floor) : start; TackleCore.Step(c); if (tries >= 2) break;
                if (turning && c->S - c->S0 < floor * h - 1e-12) { turning = false; tries = 1; continue; }
                if (!turning && !blocked && tries == 0 && c->ReelTension > still) { turning = true; continue; }
                break;
            }
            slipping = !free && turning; double line = (c->S - c->S0) / h; DragSlip = slipping ? math.max(0, line - gear) : 0;
            if (!free || blocked) { spoolSpeed = 0; return; }
            if (!overrun || (Assist & TackleAssist.NoTangles) != 0) { spoolSpeed = line; loose = 0; return; }
            spoolSpeed = math.max(0, spoolSpeed - stop / heavy * h); loose += (spoolSpeed - line) * h; if (loose <= 0) { loose = 0; spoolSpeed = math.max(spoolSpeed, line); }
            double turns = loose / (2 * math.PI_DBL * r); if (turns > 6) { TangleTurns = turns; spoolSpeed = 0; Raise(TackleEvent.Tangled); } // a few turns lie flat again, more than that knot themselves
        }

        void Snags(double h, bool mouth)
        {
            for (int k = 0; k < 2; k++)
            {
                int i = k == 0 ? CoreData.SinkerBase : CoreData.Hook; if (i == CoreData.Hook && mouth || i == CoreData.SinkerBase && Jig) continue;
                if (held[i] > 0)
                {
                    double3 p = (c->X[i] - c->PinAt[i]) * c->PinK[i]; double f = math.length(p); if (f < held[i] && !(f > 0.8 && math.dot(p, opens[i]) > 0.35 * f)) continue;
                    held[i] = 0; c->PinK[i] = 0; freeFor[i] = 0.3; Raise(TackleEvent.Freed); continue;
                }
                freeFor[i] -= h; bool onSolid = c->SolidForce[i] > 0; if (freeFor[i] > 0 || !onSolid && c->BedForce[i] <= 0) continue; double3 n = onSolid ? c->SolidN[i] : c->BedN[i], v = c->V0[i] - n * math.dot(n, c->V0[i]); if (math.lengthsq(v) < 1e-4) continue;
                if (!BottomDetail.Catches(onSolid ? solid : bottom, c->X[i], n, v, i == CoreData.Hook && !Jig ? 0.03 : 0.05, out double hold, out double3 open)) continue;
                held[i] = i == CoreData.Hook ? math.min(hold, Setup.Rig.HookBendN) : hold; opens[i] = open; c->PinK[i] = SnagStiff; c->PinAt[i] = c->X[i]; Raise(TackleEvent.Snagged);
            }
        }

        void Breaks(double h)
        {
            // Rubbing wears whatever lies against something rough: force times distance.
            bool dangling = State == RigState.AtRod && !HasFish; // a rig that only hangs at the rod tip is kept from swinging itself to pieces, as an angler would do with a hand
            double main = 1.15 - Setup.Main.AbrasionResistance, lead = 1.15 - Setup.Rig.Leader.AbrasionResistance; Strain = 0;
            for (int i = CoreData.Hook; i <= c->Top; i++)
            {
                double soft = i <= CoreData.LeaderTop ? lead : main, speed = math.length(c->V0[i]) * h, rub = i > CoreData.Hook ? (c->BedForce[i] * bottom.Wear + c->SolidForce[i] * solid.Wear) * speed * soft : 0; if (c->MidForce[i] > 0 && i < c->Top) rub += c->MidForce[i] * solid.Wear * 0.5 * math.length(c->V0[i] + c->V0[i + 1]) * h * soft;
                wear[i] = math.min(1, wear[i] + rub); double limit = strength[i] * (1 - 0.9 * wear[i]); if (i == CoreData.Hook) limit *= 1 - Bitten; /* a scraped line keeps a tenth of its strength, one that is cut through keeps none */ double share = limit > 1e-6 ? c->SegT[i] / limit : 1; Strain = math.max(Strain, share); if (share < 1 || State == RigState.Lost || dangling) continue;
                if (i < c->Top) c->SegEA[i] = 0; else { c->SegEA[i - 1] = 0; } // the piece at the rod parts just below the tip
                State = RigState.Lost; Raise(TackleEvent.RigLost);
            }
            if (!Jig && !SinkerGone && !dangling && c->SegT[1] > strength[1]) { SinkerGone = true; c->SegEA[1] = 0; Raise(TackleEvent.SinkerLost); }
            RodStrain = 0; for (int j = 0; j < c->RodCount; j++) { double s = c->RodStrain[j] / Setup.Rod.BreakStrain; if (RodBroken) continue; RodStrain = math.max(RodStrain, s); if (s > 1) { RodBroken = true; c->RodK[j] *= 0.004; Raise(TackleEvent.RodBroke); } }
        }

        /// <summary>Adds a node when enough line has left the tip, and takes one away when it comes back. Pull and position don't jump.</summary>
        void Regrid(double h)
        {
            int top = c->Top; double rest = c->S - c->PathLength, nominal = Nominal(top), far = c->FreeLength;
            if (rest > 1.4 * nominal && far > 1.2 * nominal && top + 2 < CoreData.MaxNodes)
            {
                double3 x = c->X0[top], u = math.normalizesafe(c->R0[c->RodCount] - x); double strain = c->TipTension / c->TopEA; double3 at = x + u * (nominal * (1 + strain)), v = math.lerp(c->V0[top], c->RV0[c->RodCount], nominal / far); v += u * (math.dot(c->V0[top], u) - math.dot(v, u)); int k = top + 1;
                c->X[k] = c->X0[k] = at; c->V0[k] = c->V1[k] = v; c->X1[k] = at - v * h; c->Flow[k] = c->Flow[top]; c->Wet[k] = at.y < surfaceAtSinker ? 1 : 0; c->SegL[top] = nominal; c->S -= nominal; c->S0 = c->S; c->BedHeld[k] = c->SolidHeld[k] = 0; c->PinK[k] = 0; c->BedForce[k] = c->SolidForce[k] = c->MidGrip[k] = c->MidGrip[top] = 0; c->SolidD[k] = c->MidD[k] = c->MidD[top] = Far; nodeGap[k] = midGap[k] = midGap[top] = -Far; nodeLag[k] = midLag[k] = midLag[top] = 0; bedY[k] = Far; bedAt[k] = new double2(at.x, at.z); c->Top = k; c->SegT[k] = c->TipTension; shown[k] = at - v / 60; return;
            }
            if (top > CoreData.Swivel && rest < 0.25 * Nominal(top - 1))
            {
                if (c->SegEA[top - 1] <= 0) { if (State == RigState.Lost) { c->S = c->S0 = math.max(c->S, c->PathLength + 0.05); } return; } // the bare end of a parted line
                double T = c->TipTension; c->Top = top - 1; c->S += c->SegL[top - 1]; if (T > 0) c->S = (c->PathLength + math.distance(c->X0[top - 1], c->R0[c->RodCount])) / (1 + T / c->TopEA); c->S0 = c->S;
            }
        }

        void Readings(double time, double h, in AnglerControlInput input, bool mouth, double3 sinkerWas)
        {
            int hook = CoreData.Hook; int foot = Foot; double contact = (FootBed + FootSolid) * h, T = math.length(c->HookPull); bool wet = c->Wet[foot] > 0.5;
            slack = T < 0.25 ? slack + h : 0; double bite = mouth ? math.abs(T - baseline) * h : 0; baseline += (T - baseline) * (mouth ? h * 2 : 1);
            pull = new TackleToFish { Time = time, AnglerId = AnglerId, LineTensionN = (float)T, LineDirection = (float3)math.normalizesafe(c->HookPull), DragSlipVelocity = (float)DragSlip, HookPointForceN = (float)T, SlackSeconds = (float)slack };
            double r = Setup.Reel.Radius(c->S + LineOut, Setup.Main.Diameter); bool onSolid = FootSolid > 0, onBed = FootBed > 0;
            hasFelt = true; felt = new TactileTelemetryFrame { Time = time, RodTipAccel = (float3)c->RAcc[c->RodCount], LineTensionN = (float)c->TipTension, DragRpm = (float)(DragSlip / (2 * math.PI_DBL * r) * 60), BiteImpulse = (float)bite, ContactImpulse = (float)contact, DragLoad = (float)(c->ReelTension / math.max(1, DragN)), SpoolRpm = (float)SpoolRpm, LooseTurns = (float)LooseTurns, TangleTurns = (float)TangleTurns, Substrate = onSolid ? solidKind : onBed ? substrate : SubstrateId.None };

            {
                double speed = math.length(sinkerWas); double3 n = onSolid ? c->SolidN[foot] : c->BedN[foot]; double into = -math.dot(n, sinkerWas); if ((c->BedForce[foot] > 0 || c->SolidForce[foot] > 0) && airTime > 0.04 && into > 0.08) Knock(time, c->X[foot], 0.5 * Setup.Rig.SinkerKg * into * into, onSolid ? solid : bottom, onSolid ? 0.004 : 0.012);
                if (wet && !sinkerWet && speed > 0.5) { Knock(time, c->X[foot], 0.5 * Setup.Rig.SinkerKg * speed * speed, BottomFeel.Of(SubstrateId.Sand), 0.02, ImpulseType.Splashdown); if (State == RigState.Out) Raise(TackleEvent.Splash); }
                humTimer += h; if (humTimer >= 0.1) { humTimer = 0; Hum(time); }
            }
            if (airTime > 0.25 && onBed | onSolid && State == RigState.Out) Raise(TackleEvent.Bottom); sinkerWet = wet;
            if (State == RigState.Out && input.FreeSpool == 0 && c->Top == CoreData.Swivel && c->S < c->PathLength + 0.17 && !mouth) { State = RigState.AtRod; Raise(TackleEvent.Back); }

            sumPos += 0.5 * (c->X[hook] + c->X[CoreData.BaitTail]); sumVel += c->V0[hook]; sumImpulse += contact; sums++;
        }

        /// <summary>Sound of an impact: a share of its energy, spread over a sphere and over the time the impact lasts.</summary>
        void Knock(double time, double3 at, double joules, in BottomFeel b, double seconds, ImpulseType type = ImpulseType.BottomKnock)
        {
            double pressure = math.sqrt(b.Loudness * joules * 1.54e6 / (4 * math.PI_DBL * seconds)); float db = (float)(20 * math.log10(math.max(1e-6, pressure) / 1e-6)); if (db < 60) return;
            heard.Add(new AcousticImpulseEvent { Time = time, Origin = (float3)at, FreqHzBand = new float2((float)(0.3 / seconds), (float)(6 / seconds)), SplDb = db, DurationSeconds = (float)seconds, Type = type, Source = SourceTag.Tackle });
        }

        /// <summary>Eddies peel off a taut line 0.2 times per diameter travelled, and each short stretch of it sings on its own. Thin line is quiet; it is posted only when it rises above a whisper.</summary>
        void Hum(double time)
        {
            double power = 0, loudest = 0, tone = 0; double3 at = 0;
            for (int i = CoreData.Swivel; i < c->Top; i++)
            {
                if (c->SegT[i] < 1 || c->Wet[i] < 0.5) continue; double3 t = math.normalizesafe(c->X[i + 1] - c->X[i]), v = c->V0[i] - c->Flow[i]; double u = math.length(v - t * math.dot(v, t)), d = c->SegWidth[i], patch = 8 * d, f = 0.2 * u / d;
                double push = 0.5 * CoreData.WaterRho * u * u * d * 0.5 * patch, p = 2 * math.PI_DBL * f * push / (4 * math.PI_DBL * 1500), sum = p * p * c->SegL[i] / patch; power += sum; if (sum > loudest) { loudest = sum; tone = f; at = c->X[i]; }
            }
            double db = 10 * math.log10(math.max(1e-30, power) / 1e-12); if (db > 60) heard.Add(new AcousticImpulseEvent { Time = time, Origin = (float3)at, FreqHzBand = new float2((float)(tone * 0.6), (float)(tone * 1.4)), SplDb = (float)db, DurationSeconds = 0.1f, Type = ImpulseType.LineHum, Source = SourceTag.Tackle });
        }

        // ---- what others read ----------------------------------------------------------------------------------------

        /// <summary>Closes a 60 Hz tick: the average of its micro steps.</summary>
        public void Publish(double time)
        {
            if (sums == 0) return; var g = Setup.Rig; double3 along = math.normalizesafe(c->X[CoreData.Hook] - c->X[CoreData.BaitTail], new double3(0, 0, 1)); double u = current; bool wet = c->Wet[CoreData.Hook] > 0.5;
            double hide = 1 - math.exp(-g.LeaderLength / 0.7), flutter = wet ? 0.25 * u / (0.25 * g.BaitLength) : 0, glint = math.csum(g.Reflectance) / 3 * (0.15 + 0.6 * math.saturate(u / 1.0)); if (g.IsJig || g.Soft != null || g.Natural != null) Move(time, wet, u, out flutter, out glint); // a strip in a stream beats about 0.25 times per swing width travelled
            lure = new LureTelemetryState { Time = time, AnglerId = AnglerId, RigId = Setup.RigId, Position = (float3)(sumPos / sums), Velocity = (float3)(sumVel / sums), Rotation = quaternion.LookRotationSafe((float3)along, new float3(0, 1, 0)), WobbleHz = (float)flutter, FlashIntensity = (float)math.saturate(glint),
                LineVisibilityIndex = (float)math.lerp(Setup.Main.Visibility, g.Leader.Visibility, hide), SubstrateContactImpulse = (float)sumImpulse, InWater = (byte)(wet ? 1 : 0), CastId = CastId, CastOpen = (byte)(CastOpen ? 1 : 0) };
            sumPos = sumVel = 0; sumImpulse = 0; sums = 0;
        }
        readonly LiveBait live = new LiveBait(); double swamAt, movedAt, softFresh = 1, naturalFresh = 1; double2 beat, beatHz; float3 shank = new float3(0, 0, 1), crown = new float3(0, 1, 0);
        /// <summary>The living bait on the hook, if there is one.</summary>
        public LiveBait Live => live;
        /// <summary>What the tails do, which way the head of a jig points, and what a fish notices of it: the beat of the tail that moves most water, and the glint of every part by its size.</summary>
        void Move(double time, bool wet, double u, out double hz, out double glint)
        {
            double dt = math.clamp(time - movedAt, 0, 0.1); movedAt = time; var g = Setup.Rig; int hook = CoreData.Hook; double past = Jig ? math.length(c->Flow[1] - c->V0[1]) : u; beatHz = 0; glint = 0;
            if (wet && g.Soft != null) beatHz.x = g.Soft.Beat(u); if (wet && g.Natural != null) beatHz.y = g.Natural.Alive && !live.Dead ? live.Beat(g.Natural) : g.Natural.Beat(past); beat = math.fmod(beat + beatHz * dt * 2 * math.PI_DBL, 2 * math.PI_DBL);
            double soft = g.Soft != null ? beatHz.x * g.Soft.Sweep : 0, natural = g.Natural != null ? beatHz.y * g.Natural.Sweep : 0; hz = natural > soft ? beatHz.y : beatHz.x; double area = g.BaitLength * g.BaitWidth;
            foreach (var b in new BaitPair(g.Soft, g.Natural)) glint += b.Area / area * math.csum(b.Reflectance) / 3 * (b.Shine * 1.7) * (0.15 + 0.6 * math.saturate(math.max(u, 0.15 * (b == g.Natural ? beatHz.y : beatHz.x))));
            if (!Jig) return;
            // The head hangs from its eye, and what trails behind the hook pulls its tail end round. Lifted, the bait drags behind and the head looks up; falling, the bait lags above and the head dives.
            double3 l = math.normalizesafe(c->X[CoreData.Hook + 1] - c->X[hook], new double3(0, 1, 0)), t = math.normalizesafe(c->X[CoreData.BaitTail] - c->X[hook], new double3(0, 0, 1)), p = math.normalizesafe(t - l * math.dot(t, l), math.normalizesafe(shank - (float3)l * math.dot(shank, (float3)l), new float3(1, 0, 0)));
            double A = (g.Head.Kg * 9.81 * 0.91 + c->SegT[hook]) * 0.45 * g.Head.Thickness, B = c->SegT[CoreData.BaitTail] * (g.Head.Length * 0.5 + g.Head.Shank), sin = math.dot(t, l), cos = math.dot(t, p), turn = math.atan2(B * sin, A + B * cos); double3 back = p * math.cos(turn) + l * math.sin(turn), up = l * math.cos(turn) - p * math.sin(turn);
            float k = (float)(1 - math.exp(-dt / 0.06)); shank = math.normalizesafe(math.lerp(shank, (float3)back, k), (float3)back); crown = math.normalizesafe((float3)up - shank * math.dot((float3)up, shank), (float3)up);
        }
        /// <summary>How the baited hook looks now, for drawing.</summary>
        public BaitLook Look()
        {
            var g = Setup.Rig; float3 eye = (float3)shown[CoreData.Hook], trail = math.normalizesafe((float3)(shown[CoreData.BaitTail] - shown[CoreData.Hook]), new float3(0, -1, 0)); float Swing(BaitPart b, double hz) => b == null || hz <= 0 ? 0 : (float)math.min(0.9, b.Sweep / (0.5 * b.Length) * math.saturate(hz / 1.5));
            return new BaitLook { Eye = eye, Back = Jig ? shank : trail, Up = Jig ? crown : math.normalizesafe(math.cross(math.cross(trail, new float3(0, 1, 0)), trail), new float3(0, 0, 1)), Trail = trail, Nose = (float3)shown[Jig ? CoreData.SinkerEye : CoreData.Hook], Tail = (float3)shown[Jig ? CoreData.SinkerBase : CoreData.BaitTail], Phase = (float2)beat, Swing = new float2(Swing(g.Soft, beatHz.x), Swing(g.Natural, beatHz.y)), Alive = g.Natural != null && g.Natural.Alive && !live.Dead };
        }
        public LureTelemetryState Lure => lure; public HookedFishForceBridge Fight => new HookedFishForceBridge { Fish = fishNow, Tackle = pull }; public bool HasFish => fishNow.Contact == HookContact.Mouthed || fishNow.Contact == HookContact.Hooked;
        public RigDescriptor Rig { get { var g = Setup.Rig; return new RigDescriptor { RigId = Setup.RigId, LengthM = (float)g.BaitLength, SilhouetteAreaM2 = (float)(g.BaitLength * g.BaitWidth), MassKg = (float)(g.BaitKg + g.HookKg), SinkerMassKg = SinkerGone ? 0 : (float)g.SinkerKg, LeaderDiameterMm = (float)(g.Leader.Diameter * 1000), Reflectance = g.Reflectance, Scent = g.Scent, Feel = g.Feel, HookGapMm = (float)g.GapMm }; } }

        /// <summary>Ten times a second. Bait washes out, faster in a stream.</summary>
        public void Smell(double time, double h, IEventSink<OdorPuffEmit> odors)
        {
            if (State != RigState.Out || c->Wet[CoreData.Hook] < 0.5 || Setup.Rig.Scent == CompoundProfile.None) return; if (Setup.Rig.Soft != null || Setup.Rig.Natural != null) { SmellParts(time, h, odors); return; } Freshness *= math.exp(-h * (1 + 2 * current) / Setup.Rig.ScentSeconds);
            odors.Post(new OdorPuffEmit { Time = time, Origin = Bait, Concentration = (float)Freshness, DecayRate = 0.01f, Compound = Setup.Rig.Scent });
        }

        /// <summary>Each bait gives off its own scent and loses it at its own pace. A live one keeps making it; once dead it smells like cut fish and fades like it.</summary>
        void SmellParts(double time, double h, IEventSink<OdorPuffEmit> odors)
        {
            var g = Setup.Rig; double wash = 1 + 2 * current; if (g.Soft != null) { softFresh *= math.exp(-h * wash / g.Soft.ScentSeconds); odors.Post(new OdorPuffEmit { Time = time, Origin = Bait, Concentration = (float)(g.Soft.ScentStrength * softFresh), DecayRate = 0.01f, Compound = g.Soft.Scent }); }
            if (g.Natural != null) { bool alive = g.Natural.Alive && !live.Dead; if (!alive) naturalFresh *= math.exp(-h * wash / g.Natural.ScentSeconds); odors.Post(new OdorPuffEmit { Time = time, Origin = (float3)c->X[Jig ? CoreData.SinkerBase : CoreData.BaitTail], Concentration = (float)(g.Natural.ScentStrength * naturalFresh), DecayRate = 0.01f, Compound = g.Natural.Alive && !alive ? CompoundProfile.CutFish : g.Natural.Scent }); }
            Freshness = g.Soft == null ? naturalFresh : g.Natural == null ? softFresh : (softFresh * g.Soft.ScentStrength + naturalFresh * g.Natural.ScentStrength) / (g.Soft.ScentStrength + g.Natural.ScentStrength);
        }

        /// <summary>Call once per drawn frame, before anything is drawn: keeps where everything was in the last picture.</summary>
        public void Show()
        {
            for (int i = 0; i <= c->Top; i++) { shownBefore[i] = shown[i]; shown[i] = c->X[i]; } for (int i = 0; i <= c->RodCount; i++) { rodBefore[i] = rodShown[i]; rodShown[i] = c->R[i]; } rodBefore[c->RodCount + 1] = rodShown[c->RodCount + 1]; rodShown[c->RodCount + 1] = c->ReelPoint;
        }
        /// <summary>The blank from the end of the grip to the tip, now and in the last picture.</summary>
        public int WriteRod(Span<float3> now, Span<float3> before) { int n = math.min(math.min(now.Length, before.Length), c->RodCount + 1); for (int i = 0; i < n; i++) { now[i] = (float3)rodShown[i]; before[i] = (float3)rodBefore[i]; } return n; }

        /// <summary>
        /// Hook, leader, swivel, line, tip, rings, reel, and then the sinker's dropper. The dropper is a branch, so two points with opacity 0 stand between: nothing is drawn from the reel to the sinker.
        /// </summary>
        public int WriteLine(Span<LineCurvePoint> into)
        {
            int n = 0; bool Add(Span<LineCurvePoint> o, double3 p, double3 q, LineSpec l, bool visible) { if (n >= o.Length) return false; o[n++] = new LineCurvePoint { Position = (float3)p, PrevPosition = (float3)q, Radius = (float)(l.Diameter * 0.5), Opacity = visible ? (float)math.max(0.05, l.Visibility) : 0 }; return true; }
            for (int i = CoreData.Hook; i <= c->Top; i++) { var l = i < CoreData.Swivel ? Setup.Rig.Leader : Setup.Main; Add(into, shown[i], shownBefore[i], l, true); if (i < c->Top && c->SegEA[i] <= 0) { Add(into, shown[i], shownBefore[i], l, false); Add(into, shown[i + 1], shownBefore[i + 1], l, false); } }
            for (int g = c->GuideCount - 1; g >= 0; g--) Add(into, rodShown[c->Guide[g]], rodBefore[c->Guide[g]], Setup.Main, true); double3 reel = rodShown[c->RodCount + 1], reelWas = rodBefore[c->RodCount + 1]; Add(into, reel, reelWas, Setup.Main, true);
            if (SinkerGone || Jig) return n; int e = CoreData.SinkerEye, s = CoreData.Swivel; Add(into, reel, reelWas, Setup.Main, false); Add(into, shown[e], shownBefore[e], Setup.Rig.Dropper, false); Add(into, shown[e], shownBefore[e], Setup.Rig.Dropper, true); Add(into, shown[s], shownBefore[s], Setup.Rig.Dropper, true); return n;
        }

        static quaternion Pointing(double3 from, double3 to) => quaternion.LookRotationSafe((float3)math.normalizesafe(to - from, new double3(0, 0, 1)), math.abs(math.normalizesafe(to - from).y) > 0.98 ? new float3(0, 0, 1) : new float3(0, 1, 0));
        /** The sinker, or the lead head of a jig, whose length runs along its forward. */ public void SinkerPose(bool before, out float3 centre, out quaternion rotation) { if (Jig) { float half = (float)Setup.Rig.Head.Thickness * 0.5f; centre = (float3)(before ? shownBefore : shown)[CoreData.Hook] - crown * half; rotation = quaternion.LookRotationSafe(shank, crown); return; } var p = before ? shownBefore : shown; centre = (float3)(p[0] * 0.68 + p[1] * 0.32); rotation = Pointing(p[1], p[0]); }
        public void HookPose(bool before, out float3 at, out quaternion rotation) { var p = before ? shownBefore : shown; at = (float3)p[CoreData.Hook]; rotation = Pointing(p[CoreData.BaitTail], p[CoreData.Hook]); }
        public void SwivelPose(bool before, out float3 at, out quaternion rotation) { var p = before ? shownBefore : shown; at = (float3)p[CoreData.Swivel]; rotation = Pointing(p[CoreData.LeaderTop], p[CoreData.Swivel]); }
        /// <summary>Radians the spool has turned, for drawing it.</summary>
        public double SpoolAngle => spin;

        /// <summary>For tests: energy in motion, height and bent or stretched parts, and direct access to one node.</summary>
        internal double3 Node(int i) => c->X[i]; internal double3 NodeVelocity(int i) => c->V0[i]; internal double SegmentPull(int i) => c->SegT[i]; internal double3 RodNode(int i) => c->R[i]; internal int RodCount => c->RodCount; internal CoreData* Raw => c;
    }
}
