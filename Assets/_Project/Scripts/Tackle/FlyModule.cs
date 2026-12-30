using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Tackle
{
    /// <summary>Where an angler's hands are: the end of the rod's handle, the way the rod points, and what the other hand does with the line.</summary>
    public struct FlyHands { public double3 Butt, Axis; public LineHand Line; }

    /// <summary>
    /// Hands that don't come from the controls: the easy cast (FlyCaster), which has to watch the line 240 times a second. False leaves the rod to the angler's own AnglerControlInput, from a player or an AI angler alike.
    /// </summary>
    public interface IFlyHands { bool TryGetHands(uint anglerId, double time, float dt, FlySim line, out FlyHands hands); }

    /// <summary>One angler's fly rod with everything the other systems ask about it: where the fly is, what it looks like to a fish, and both halves of a fight.</summary>
    public sealed class FlyRod : IDisposable
    {
        /// <summary>Seconds in the air after which the fly's next touch on the water counts as a new cast.</summary>
        const double Aloft = 0.4;
        /// <summary>A stiff hackled fly shivers in its own wake. Beats per width travelled, as for the bait strip, and the most its hair can follow. [E]</summary>
        const double BeatsPerWidth = 0.05, FlyWidth = 0.015, MostBeats = 4;
        public readonly uint AnglerId, RigId; public readonly FlySim Line; public uint CastId { get; private set; } public bool CastOpen { get; private set; }
        FishToTackle fishNow; TackleToFish pull; LureTelemetryState lure; double slack, dry = 1, brake; bool parted;

        public FlyRod(uint anglerId, uint rigId, FlySetup setup) { AnglerId = anglerId; RigId = rigId; Line = new FlySim(setup); lure = new LureTelemetryState { AnglerId = anglerId, RigId = rigId, Rotation = quaternion.identity }; }
        public void Dispose() => Line.Dispose();
        public LureTelemetryState Lure => lure; public bool HasFish => fishNow.Contact == HookContact.Mouthed || fishNow.Contact == HookContact.Hooked; public HookedFishForceBridge Fight => new HookedFishForceBridge { Fish = fishNow, Tackle = pull };
        /// <summary>Colour, size, hook and feel of the fly.</summary>
        public RigDescriptor Rig { get { var f = Line.Setup.Fly; return new RigDescriptor { RigId = RigId, LengthM = (float)f.Length, SilhouetteAreaM2 = (float)(f.Length * f.Length * 0.35), MassKg = (float)f.Kg, LeaderDiameterMm = (float)(Line.Setup.Leader.TippetDiameter * 1000), Reflectance = f.Reflectance, Scent = CompoundProfile.None, Feel = MouthFeel.Fly, HookGapMm = f.HookGapMm }; } }

        /// <summary>The fish is out of the water, or the line is reset. Whoever runs the fish sees the cast closed and lets it go.</summary>
        public void Landed() { CastOpen = false; parted = true; fishNow = default; pull = default; slack = 0; lure.CastOpen = 0; }
        /// <summary>The world was swapped. Nothing of the old one may remain, not even the cast count.</summary>
        public void ForgetWorld() { Landed(); CastId = 0; dry = 1; posed = false; lure = new LureTelemetryState { AnglerId = AnglerId, RigId = RigId, Rotation = quaternion.identity }; }

        double3 butt, buttVel, axis, axisVel; bool posed;
        /// <summary>
        /// The hands from the controls. Like the drift rod's, they follow through a short, critically damped lag led by the speed the controls report, which also bridges the gap between two frames.
        /// Turning the reel winds line on at the speed of its rim.
        /// </summary>
        public FlyHands Hands(in AnglerControlInput input, double h)
        {
            double3 wantAxis = math.normalizesafe((double3)SpaceFormulas.Turn(input.RodRotation, new float3(0, 0, 1)), new double3(0, 0, 1)), want = input.RodButt;
            if (!posed || math.distance(want, butt) > 3) { butt = want; buttVel = input.RodVelocity; axis = wantAxis; axisVel = 0; posed = true; }
            const double w = 70; double3 lead = input.RodVelocity, turn = math.cross(input.RodAngularVelocity, wantAxis); double damp = 1 + 2 * w * h + w * w * h * h;
            buttVel = (buttVel + h * (w * w * (want - butt) + 2 * w * lead)) / damp; butt += buttVel * h; axisVel = (axisVel + h * (w * w * (wantAxis - axis) + 2 * w * turn)) / damp; axis = math.normalize(axis + axisVel * h);
            return new FlyHands { Butt = butt, Axis = axis, Line = new LineHand { Grip = math.saturate(input.LineGrip), Strip = input.LineStrip, Drag = math.saturate(input.DragSetting), Reel = (float)(math.max(0, input.CrankRpm) / 60 * 2 * math.PI_DBL * Line.Setup.ReelRadius) } };
        }

        public void Step(double time, float dt, in FlyHands hands, IHookedFishBody fish, IEventSink<TactileTelemetryFrame> touch)
        {
            // The fish moves first, on the pull it felt in the last step. Its mouth is then the end of the line. One that was on when the cast ended stays behind.
            if (fish == null) parted = false; else if (!CastOpen) parted = true; if (parted) fish = null; if (Line.Parted && CastOpen) { Landed(); fish = null; }
            if (fish != null) { pull.Time = time; pull.AnglerId = AnglerId; fishNow = fish.StepMicro(pull, dt); } else fishNow = default;
            double3? mouth = null; if (HasFish) mouth = fishNow.MouthPosition; Line.Step(dt, hands.Butt, hands.Axis, hands.Line, mouth);
            double T = Line.FlyPull; slack = T < 0.1 ? slack + dt : 0; brake = Line.OnReel ? math.max(0, Line.LineSpeed) : 0;
            pull = new TackleToFish { Time = time, AnglerId = AnglerId, LineTensionN = (float)T, LineDirection = (float3)math.normalizesafe(Line.Node(FlySim.FirstLeader) - Line.Node(FlySim.Eye), new double3(0, 1, 0)), DragSlipVelocity = (float)brake, HookPointForceN = (float)T, SlackSeconds = (float)slack };
            if (mouth == null) { if (!Line.FlyWet) dry += dt; else { if (dry > Aloft && !Line.Parted) { CastId++; CastOpen = true; } dry = 0; } }
            touch?.Post(new TactileTelemetryFrame { Time = time, RodTipAccel = (float3)Line.TipAcceleration, LineTensionN = (float)Line.TipPull, DragLoad = (float)(Line.HandPull / Line.Setup.MaxDragN), Substrate = SubstrateId.None });
        }

        /// <summary>Closes a 60 Hz tick for the fish and the network.</summary>
        public void Publish(double time)
        {
            Line.FlyPose(out var at, out var turn); double u = Line.WakeSpeed;
            lure = new LureTelemetryState { Time = time, AnglerId = AnglerId, RigId = RigId, Position = at, Velocity = (float3)Line.FlyVelocity, Rotation = turn, WobbleHz = (float)math.min(MostBeats, BeatsPerWidth * u / FlyWidth), FlashIntensity = 0.1f, LineVisibilityIndex = 0.1f, InWater = (byte)(Line.FlyWet || HasFish ? 1 : 0), CastId = CastId, CastOpen = (byte)(CastOpen ? 1 : 0) };
        }
    }

    /// <summary>
    /// All fly rods of this PC, beside TackleModule: it answers the same questions, so the fish can't tell which kind of rod a fly or a bait hangs on. The fish, landing and network code gets both through BothRods.
    /// </summary>
    public sealed class FlyModule : ISimModule, ITackleReadout, ILineCurveSource, IDisposable
    {
        readonly ITackleContext ctx; readonly IFlyHands hands; readonly List<FlyRod> rods = new List<FlyRod>(); uint world; bool started;
        /// <param name="hands">The easy cast, or null when every angler moves the rod by hand.</param>
        public FlyModule(ITackleContext context, IFlyHands hands = null) { ctx = context; this.hands = hands; }
        public SimLoops Loops => SimLoops.Micro | SimLoops.Meso;
        public FlyRod Equip(uint anglerId, uint rigId, FlySetup setup) { Remove(anglerId); var r = new FlyRod(anglerId, rigId, setup); rods.Add(r); return r; }
        public void Remove(uint anglerId) { int i = rods.FindIndex(r => r.AnglerId == anglerId); if (i < 0) return; rods[i].Dispose(); rods.RemoveAt(i); }
        public FlyRod Find(uint anglerId) { foreach (var r in rods) if (r.AnglerId == anglerId) return r; return null; }
        public void Dispose() { foreach (var r in rods) r.Dispose(); rods.Clear(); }

        /// <summary>Same order as TackleModule: after the water and before the fish in the 60 Hz tick, then the fine steps.</summary>
        public void Step(SimLoops loop, double time, float dt)
        {
            var s = ctx.Session; if (!started || s.WorldNumber != world) { if (started) foreach (var r in rods) r.ForgetWorld(); world = s.WorldNumber; started = true; }
            foreach (var r in rods)
            {
                if (loop == SimLoops.Meso) { r.Publish(time); r.Line.Sense(ctx.Water, ctx.Surface, ctx.Weather.Wind, time, ctx.Falls); continue; }
                if (loop != SimLoops.Micro) continue; if (hands == null || !hands.TryGetHands(r.AnglerId, time, dt, r.Line, out var h)) { if (!ctx.TryGetInput(r.AnglerId, out var input)) continue; h = r.Hands(input, dt); } r.Step(time, dt, h, ctx.TryGetHookedFish(r.AnglerId, out var body) ? body : null, ctx.Touch);
            }
        }
        public bool TryGetLure(uint anglerId, out LureTelemetryState state) { var r = Find(anglerId); state = r?.Lure ?? default; return r != null; }
        public bool TryGetRig(uint rigId, out RigDescriptor rig) { foreach (var r in rods) if (r.RigId == rigId) { rig = r.Rig; return true; } rig = default; return false; }
        public int CopyLures(Span<LureTelemetryState> into) { int n = 0; foreach (var r in rods) { if (n >= into.Length) break; into[n++] = r.Lure; } return n; }
        public bool TryGetFight(uint anglerId, out HookedFishForceBridge fight) { var r = Find(anglerId); fight = r != null && r.HasFish ? r.Fight : default; return r != null && r.HasFish; }
        public int WriteLine(uint anglerId, Span<LineCurvePoint> into) => Find(anglerId)?.Line.WriteLine(into, 1.0 / SimRates.MesoHz) ?? 0;
    }

    /// <summary>Drift rods and fly rods as one readout.</summary>
    public sealed class BothRods : ITackleReadout
    {
        readonly ITackleReadout a, b; public BothRods(ITackleReadout first, ITackleReadout second) { a = first; b = second; }
        public bool TryGetLure(uint id, out LureTelemetryState s) => a.TryGetLure(id, out s) || b.TryGetLure(id, out s);
        public bool TryGetRig(uint id, out RigDescriptor r) => a.TryGetRig(id, out r) || b.TryGetRig(id, out r);
        public int CopyLures(Span<LureTelemetryState> into) { int n = a.CopyLures(into); return n + b.CopyLures(into.Slice(n)); }
    }
}
