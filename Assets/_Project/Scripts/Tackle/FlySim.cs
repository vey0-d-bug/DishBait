using System;
using System.Runtime.InteropServices;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Tackle
{
    /// <summary>The hand that holds the line, below the first ring.</summary>
    public struct LineHand
    {
        /// <summary>0 lets the line run (a shoot), 1 holds as hard as a hand can.</summary>
        public float Grip;
        /// <summary>m/s of line pulled in. Below zero feeds line out.</summary>
        public float Strip;
        /// <summary>0..1, the brake of the reel. It only counts once no loose line is left.</summary>
        public float Drag;
        /// <summary>m/s of line that turning the reel's handle takes up: first the loose line at the feet, then the line that is out. The brake slips when the fish pulls harder than it holds.</summary>
        public float Reel;
    }

    /// <summary>
    /// One angler's fly rod, line, leader and fly, on the same solver as the drift rod (TackleCore). Nothing about the cast is scripted: the loop, the way it unrolls,
    /// the crack of a cast that starts too early and the belly that a current pulls into the line all come from weight, stretch and drag.
    /// Node 0 is the bend of the fly and node 1 its eye; then the leader; then the fly line up to the tip.
    /// </summary>
    public sealed unsafe class FlySim : IDisposable
    {
        const double Far = -1e6, PinStiff = 1e8, Film = 0.008; public const int Bend = 0, Eye = 1, FirstLeader = 2;
        public const double LeaderPiece = 0.25;
        /// <summary>Metres. Looser than the drift rod, whose tip has to feel a tap; a fly line moves centimetres in a step. At 1e-7 it takes 30% more rounds and lands the fly in the same place.</summary>
        public const double Accuracy = 5e-6;
        internal void Solve(double accuracy) => c->Tolerance = accuracy;
        IntPtr block; CoreData* c; public FlySetup Setup { get; private set; } int firstLine;
        readonly double[] lineAt = new double[CoreData.MaxNodes], level = new double[CoreData.MaxNodes], bedY = new double[CoreData.MaxNodes], filmN = new double[CoreData.MaxNodes], volume = new double[CoreData.MaxNodes]; readonly bool[] drowned = new bool[CoreData.MaxNodes]; readonly double3[] stream = new double3[CoreData.MaxNodes];
        readonly float3[] ask = new float3[CoreData.MaxNodes]; readonly WaterColumnSample[] told = new WaterColumnSample[CoreData.MaxNodes]; readonly FallingWaterSample[] curtain = new FallingWaterSample[CoreData.MaxNodes]; double3 wind, butt, axis; bool posed;

        /// <summary>Line drawn from the reel: what is out past the hand plus the loose coils.</summary>
        public double Drawn { get; private set; }
        /// <summary>Loose line at the angler's feet, ready to shoot.</summary>
        public double Loose => math.max(0, Drawn - Out);
        /// <summary>Fly line and leader past the rod tip.</summary>
        public double Out { get { double s = math.max(0, c->S - c->PathLength); for (int i = Eye; i < c->Top; i++) s += c->SegL[i]; return s; } }
        public double TipPull => c->TipTension; public double HandPull => c->ReelTension; public double FlyPull => c->SegT[Eye];
        /// <summary>m/s of line leaving through the rings.</summary>
        public double LineSpeed => c->SpoolV;
        public bool OnReel { get; private set; }
        public double3 Fly => c->X[Bend]; public double3 FlyVelocity => c->V0[Bend]; public double3 Tip => c->R[c->RodCount]; public double3 TipVelocity => c->RV0[c->RodCount]; public double3 TipAcceleration => c->RAcc[c->RodCount];
        /// <summary>How fast the fly moves through the water round it: too slow and it leaves no wake, too fast and it sprays. 0 out of the water.</summary>
        public double WakeSpeed { get { if (c->Wet[Bend] < 0.02) return 0; double3 v = c->V0[Bend] - stream[Bend]; v.y = 0; return math.length(v); } }
        public bool FlyOnTop => c->Wet[Bend] > 0.02 && !drowned[Bend]; public bool FlyWet => c->Wet[Bend] > 0.02;
        /// <summary>Largest pull anywhere in the leader over what it bears.</summary>
        public double Strain { get; private set; } public double RodStrain { get; private set; } public bool Parted { get; private set; }
        public int Nodes => c->Top + 1; public int Iterations => c->Iterations; public double Residual => c->Residual; public double3 Node(int i) => c->X[i]; public double3 NodeVelocity(int i) => c->V0[i]; public int FirstLineNode => firstLine; public double Pull(int i) => c->SegT[i]; public double3 RodNode(int i) => c->R[i]; public int RodCount => c->RodCount;
        internal CoreData* Raw => c;

        public FlySim(FlySetup setup) { block = TackleSim.NewCore(out c); Setup = setup; c->Tolerance = Accuracy; Fit(); }
        public void Dispose() { if (block != IntPtr.Zero) Marshal.FreeHGlobal(block); block = IntPtr.Zero; c = null; GC.SuppressFinalize(this); }
        ~FlySim() { if (block != IntPtr.Zero) Marshal.FreeHGlobal(block); }

        // ---- gear ----------------------------------------------------------------------------------------------------

        /// <summary>Pieces are short where loops are, and longer in the running line, which lies nearly straight.</summary>
        static double Piece(double s) => s < 16 ? 0.22 : s < 30 ? 0.40 : s < 60 ? 1.5 : 4;

        void Fit()
        {
            TackleSim.FitRod(c, Setup.Rod, 16); c->GuideMu = 0.05; const int n = CoreData.MaxNodes; for (int i = 0; i < n; i++) c->Parent[i] = i + 1;
            var f = Setup.Fly; var l = Setup.Leader; c->SegL[Bend] = f.Length; c->SegEA[Bend] = 2000 * f.Length; c->SegWidth[Bend] = f.DragArea / f.Length; c->SegCd[Bend] = 1; c->SegAxial[Bend] = f.DragArea / f.Length; c->SegTau[Bend] = 0.001;
            c->PointMass[Bend] = f.Kg * 0.6; c->PointMass[Eye] = f.Kg * 0.4; volume[Bend] = f.Kg * 0.6 / f.Density; volume[Eye] = f.Kg * 0.4 / f.Density; filmN[Bend] = f.FilmN * 0.6; filmN[Eye] = f.FilmN * 0.4; c->Radius[Bend] = c->Radius[Eye] = 0.003;
            int pieces = (int)math.round(l.Length / LeaderPiece); firstLine = Eye + pieces; for (int i = 0; i < pieces; i++) { double len = l.Length / pieces, d = l.Diameter((i + 0.5) * len); Segment(Eye + i, len, d, l.Density, l.Density > 0 ? d * d * math.PI_DBL / 4 * 2.6e9 : 0, 0.004); }
            double s = 0; for (int i = firstLine; i < n; i++) { double len = Piece(s), d = Setup.Line.Diameter(s + 0.5 * len); lineAt[i] = s; Segment(i, len, d, Setup.Line.Density, Setup.Line.EA, Setup.Line.InnerDamping); s += len; }
            for (int i = 0; i < n; i++) { bedY[i] = Far; c->SolidD[i] = c->MidD[i] = c->BedD[i] = Far; c->BedN[i] = c->SolidN[i] = c->MidN[i] = new double3(0, 1, 0); }
            c->TopEA = Setup.Line.EA; c->TopTau = Setup.Line.InnerDamping; var b = BottomFeel.Of(SubstrateId.Gravel); c->BedK = 2000; c->BedMu = b.Friction; c->BedChi = b.Damping; c->SolidK = 2000; c->SolidMu = b.Friction; c->SolidChi = b.Damping;
        }

        void Segment(int i, double length, double d, double density, double ea, double tau)
        {
            double area = math.PI_DBL / 4 * d * d; c->SegL[i] = length; c->SegEA[i] = ea; c->SegWidth[i] = d; c->SegCd[i] = 0; c->SegMass[i] = density * area; c->SegArea[i] = area; c->SegAdded[i] = area; c->SegTau[i] = tau; if (i > Eye) c->Radius[i] = d * 0.5; if (i > Eye) filmN[i] = density > 1000 ? 0.05 * length : 0; SetSkin(i, 0);
        }

        /// <summary>Skin friction along a long thin cylinder, White's fit for turbulent flow, at 20 m/s in air and 1 m/s in water.</summary>
        void SetSkin(int i, double wet)
        {
            double a = 0.5 * c->SegWidth[i]; double Cf(double u, double nu) => 0.0015 + (0.30 + 0.015 * math.pow(8 / a, 0.4)) * math.pow(u * 8 / nu, -1.0 / 3); c->SegAxial[i] = math.PI_DBL * c->SegWidth[i] * math.lerp(Cf(20, 1.5e-5), Cf(1, 1.2e-6), wet);
        }

        // ---- laying it out -------------------------------------------------------------------------------------------

        /// <summary>Puts so much line and leader out in a straight line from the tip, at rest, with some more loose at the feet. For the start of a trip and for tests.</summary>
        public void LayOut(double3 rodButt, double3 rodAxis, double3 along, double length, double loose)
        {
            butt = rodButt; axis = math.normalize(rodAxis); posed = true; int nr = c->RodCount; c->Axis = c->Axis0 = c->Axis1 = axis; double3 end = butt + axis * Setup.Rod.Handle; c->ReelPoint = butt + axis * Setup.Rod.ReelAt;
            for (int i = 0; i <= nr; i++) { c->R[i] = c->R0[i] = c->R1[i] = end + axis * (i * c->RodSeg); c->RV0[i] = c->RV1[i] = 0; }
            double3 tip = c->R[nr]; along = math.normalize(along); double at = 0; int top = Eye; double sum = 0; for (int i = Eye; i < CoreData.MaxNodes - 2 && sum + c->SegL[i] < length - 0.15; i++) { sum += c->SegL[i]; top = i + 1; } c->Top = top; double rest = length - sum;
            for (int i = top; i >= 0; i--) { at = i == top ? rest : at + c->SegL[i]; double3 p = tip + along * at; c->X[i] = c->X0[i] = c->X1[i] = p; c->V0[i] = c->V1[i] = 0; c->PinK[i] = 0; c->BedHeld[i] = c->SolidHeld[i] = 0; drowned[i] = false; }
            double path = 0; double3 a = c->ReelPoint; for (int g = 0; g < c->GuideCount; g++) { path += math.distance(a, c->R[c->Guide[g]]); a = c->R[c->Guide[g]]; } c->PathLength = path; c->S = c->S0 = path + rest; c->SpoolV = 0; c->HistoryH = 0; c->LineSpeed = 0; Drawn = Out + loose; Parted = false; OnReel = false; Strain = 0;
        }

        // ---- the shared world, 60 times a second ---------------------------------------------------------------------

        /// <param name="falls">The curtain of a waterfall, or null on a map without one. It pushes the line down as water of that share would.</param>
        public void Sense(IWaterField water, ISurfaceField surface, float3 air, double time, IFallingWater falls = null)
        {
            int n = c->Top + 1; wind = air; for (int i = 0; i < n; i++) ask[i] = (float3)c->X[i]; water.Sample(new ReadOnlySpan<float3>(ask, 0, n), new Span<WaterColumnSample>(told, 0, n));
            for (int i = 0; i < n; i++) { stream[i] = told[i].Flow; bedY[i] = -told[i].Depth; double top = surface.Sample(ask[i].x, ask[i].z, time).Height; level[i] = top > bedY[i] + 0.002 ? top : Far; } // y = 0 means nothing here: above a falls the bed lies higher than that
            if (falls == null) { Array.Clear(curtain, 0, n); return; } falls.Sample(new ReadOnlySpan<float3>(ask, 0, n), new Span<FallingWaterSample>(curtain, 0, n));
        }

        // ---- drawing -------------------------------------------------------------------------------------------------

        /// <summary>The fly's bend, leader, line, tip, rings and reel, each point with its own thickness. Before is how many seconds ago the last picture was.</summary>
        public int WriteLine(Span<LineCurvePoint> into, double before)
        {
            int n = 0, nr = c->RodCount; void Add(Span<LineCurvePoint> o, double3 p, double3 v, double d, double opacity) { if (n < o.Length) o[n++] = new LineCurvePoint { Position = (float3)p, PrevPosition = (float3)(p - v * before), Radius = (float)(d * 0.5), Opacity = (float)opacity }; }
            for (int i = 0; i <= c->Top; i++) { bool leader = i < firstLine; double d = i <= Eye ? Setup.Leader.TippetDiameter : leader ? c->SegWidth[i] : Setup.Line.Diameter(lineAt[i]); Add(into, c->X[i], c->V0[i], d, leader ? 0.35 : 1); if (i == Eye && Parted) { Add(into, c->X[i], c->V0[i], d, 0); Add(into, c->X[i + 1], c->V0[i + 1], d, 0); } }
            double run = Setup.Line.Diameter(lineAt[c->Top] + c->FreeLength); Add(into, c->R[nr], c->RV0[nr], run, 1); for (int g = c->GuideCount - 1; g >= 0; g--) if (c->Guide[g] < nr) Add(into, c->R[c->Guide[g]], c->RV0[c->Guide[g]], run, 1); Add(into, c->ReelPoint, 0, run, 1); return n;
        }
        /// <summary>The blank from the end of the grip to the tip.</summary>
        public int WriteRod(Span<float3> now, Span<float3> was, double before) { int n = math.min(math.min(now.Length, was.Length), c->RodCount + 1); for (int i = 0; i < n; i++) { now[i] = (float3)c->R[i]; was[i] = (float3)(c->R[i] - c->RV0[i] * before); } return n; }
        /// <summary>Where the fly is and which way it points, eye first.</summary>
        public void FlyPose(out float3 at, out quaternion rotation) { double3 to = math.normalizesafe(c->X[Eye] - c->X[Bend], new double3(0, 0, 1)); at = (float3)c->X[Bend]; rotation = quaternion.LookRotationSafe((float3)to, math.abs(to.y) > 0.98 ? new float3(0, 0, 1) : new float3(0, 1, 0)); }

        // ---- one step ------------------------------------------------------------------------------------------------

        /// <param name="rodButt">End of the handle.</param>
        /// <param name="mouth">Where the fish holds the fly, or null.</param>
        public void Step(double h, double3 rodButt, double3 rodAxis, in LineHand hand, double3? mouth = null)
        {
            butt = rodButt; axis = math.normalize(rodAxis); c->H = h; c->Axis = axis; c->R[0] = butt + axis * Setup.Rod.Handle; c->ReelPoint = butt + axis * Setup.Rod.ReelAt; int top = c->Top;
            for (int i = 0; i <= top; i++)
            {
                double y = c->X0[i].y + h * c->V0[i].y, under = level[i] - y, wet = math.saturate(under / Film + 0.5); if (math.abs(wet - c->Wet[i]) > 0.05 && i > Bend) SetSkin(i, wet); c->Wet[i] = wet;
                // Whatever rides on the film can be pulled through it. It gets the film back when it has left the water or floated up again.
                if (wet <= 0.5) drowned[i] = false; else if (under > 0.02) drowned[i] = true; double rho = math.lerp(CoreData.AirRho, CoreData.WaterRho, wet), hold = drowned[i] ? 0 : filmN[i] * math.saturate(under / 0.004 + 0.5) * math.step(1e-9, wet);
                c->PointVolume[i] = (i <= Eye ? volume[i] : 0) + hold / (rho * CoreData.Gravity);
                // Air and water push by their weight, so a line that lies in the film follows the water and hardly feels the wind.
                double share = wet * CoreData.WaterRho / math.max(1e-9, wet * CoreData.WaterRho + (1 - wet) * CoreData.AirRho); c->Flow[i] = math.lerp(wind, stream[i], share);
                if (curtain[i].Share > c->Wet[i]) { c->Wet[i] = curtain[i].Share; c->Flow[i] = curtain[i].Velocity; c->PointVolume[i] = 0; } // in the falls: heavier than air, faster than any river, and nothing to float on
                c->BedD[i] = y < bedY[i] + 1 ? bedY[i] : Far;
            }
            c->PinK[Eye] = 0; if (mouth.HasValue) { c->PinK[Eye] = PinStiff; c->PinAt[Eye] = mouth.Value; }
            Line(h, hand); TackleCore.Accept(c); c->LineSpeed = math.lerp(c->LineSpeed, c->SpoolV, 0.2); Watch(); Regrid(h);
        }

        /// <summary>What the line meets at the lower hand: fingers, then loose coils that weigh next to nothing, then the reel.</summary>
        void Line(double h, in LineHand hand)
        {
            double loose = Drawn - Out, grip = math.saturate(hand.Grip) * Setup.HandN, wind = math.max(0, hand.Reel); OnReel = loose <= 1e-4; double strip = OnReel && wind > 0 ? math.max(hand.Strip, wind) : hand.Strip; // with no loose line left the handle pulls on the fish itself
            if (strip > 0) strip = math.min(strip, math.sqrt(math.max(0, 5 * (Out - Setup.Leader.Length - 0.3)))); // eases off as the leader nears the tip
            double hold = grip + 0.05 + (OnReel ? math.saturate(hand.Drag) * Setup.MaxDragN : 0); c->SpoolMass = OnReel ? Setup.SpoolKg : 0.004; double target = c->S0 - strip * h; if (OnReel && strip < 0) target = c->S0;
            bool run = c->ReelTension > hold || c->Mode == SpoolMode.Turning && c->SpoolV > 0.02 && hold < 1; double start = c->SpoolV;
            for (int k = 0; k < 3; k++)
            {
                c->Mode = run ? SpoolMode.Turning : SpoolMode.Held; c->SpoolTarget = target; c->SpoolFriction = hold; c->SpoolV = run ? math.max(0, start) : start; TackleCore.Step(c);
                if (run && c->S < target) { run = false; k = 1; continue; } if (!run && k == 0 && c->ReelTension > hold) { run = true; continue; } break;
            }
            if (OnReel && c->S > c->S0) Drawn += c->S - c->S0; if (wind > 0) Drawn = math.max(Out, Drawn - wind * h);
        }

        void Watch()
        {
            Strain = 0; for (int i = Eye; i < firstLine; i++) { double d = c->SegWidth[i], t = Setup.Leader.TippetDiameter; Strain = math.max(Strain, c->SegT[i] / (Setup.Leader.TippetBreakN * d * d / (t * t))); }
            if (Strain > 1 && !Parted) { Parted = true; c->SegEA[Eye] = 0; }
            RodStrain = 0; for (int j = 0; j < c->RodCount; j++) RodStrain = math.max(RodStrain, c->RodStrain[j] / Setup.Rod.BreakStrain);
        }

        /// <summary>Adds a piece when enough line has left the tip, and takes one away when it comes back.</summary>
        void Regrid(double h)
        {
            int top = c->Top, nr = c->RodCount; double rest = c->S - c->PathLength, nominal = c->SegL[top], far = c->FreeLength;
            if (rest > 1.4 * nominal && far > 1.2 * nominal && top + 2 < CoreData.MaxNodes)
            {
                double3 x = c->X0[top], u = math.normalizesafe(c->R0[nr] - x); double strain = c->TipTension / c->TopEA; double3 at = x + u * (nominal * (1 + strain)), v = math.lerp(c->V0[top], c->RV0[nr], nominal / far); v += u * (math.dot(c->V0[top], u) - math.dot(v, u)); int k = top + 1;
                c->X[k] = c->X0[k] = at; c->V0[k] = c->V1[k] = v; c->X1[k] = at - v * h; c->Flow[k] = c->Flow[top]; c->S -= nominal; c->S0 = c->S; c->BedHeld[k] = c->SolidHeld[k] = 0; c->PinK[k] = 0; c->BedForce[k] = c->SolidForce[k] = c->MidGrip[k] = c->MidGrip[top] = 0; c->SolidD[k] = c->MidD[k] = c->MidD[top] = Far; drowned[k] = false; level[k] = level[top]; bedY[k] = bedY[top]; stream[k] = stream[top]; curtain[k] = curtain[top]; c->Top = k; c->SegT[k] = c->TipTension; return;
            }
            if (top > firstLine && rest < 0.25 * c->SegL[top - 1])
            {
                double T = c->TipTension; c->Top = top - 1; c->S += c->SegL[top - 1]; if (T > 0) c->S = (c->PathLength + math.distance(c->X0[top - 1], c->R0[nr])) / (1 + T / c->TopEA); c->S0 = c->S;
            }
        }
    }
}
