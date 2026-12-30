using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tackle.Tests
{
    /// <summary>The fly line, the cast and the line on the water, against published numbers and against what anglers see. Sources are in docs/FLY.md.</summary>
    public unsafe class FlyTests
    {
        static readonly double3 Ahead = new double3(0, 0, 1), Shoulder = new double3(0, 1.35, 0);

        /// <summary>An angler, a rod and a river, 240 steps a second with the river read 60 times a second, as in the game.</summary>
        sealed class Day : IDisposable
        {
            public readonly FlySim Sim = new FlySim(FlySetup.Salmon8()); public readonly FlyCaster Caster = new FlyCaster(); public readonly TestSea River = new TestSea { DepthM = 1.5f, Bottom = SubstrateId.Gravel };
            public double Now, LandedAt = -1, LandedDistance, LandedSpeed, FastestFly, FastestLine; public double3 Landed; public int Hz = 240; int n; public LineHand? Hand; public double3? Mouth;
            public Day(double line = 11) { Caster.Step(0, Sim, Shoulder, out var b, out var x, out _); Sim.LayOut(b, x, new double3(0, -0.1, 1), line, 12); }
            public void Run(double seconds, Action each = null)
            {
                double h = 1.0 / Hz; for (int k = (int)math.round(seconds * Hz); k > 0; k--, n++, Now += h)
                {
                    if (n % (Hz / 60) == 0) Sim.Sense(River, River, River.Wind, Now); Caster.Step(h, Sim, Shoulder, out var b, out var x, out var hand); if (Hand.HasValue && !Caster.Busy) hand = Hand.Value; Sim.Step(h, b, x, hand, Mouth);
                    double v = math.length(Sim.FlyVelocity); if (Caster.Phase >= CastPhase.BackWait && Caster.Phase <= CastPhase.Lay) { FastestFly = math.max(FastestFly, v); for (int i = Sim.FirstLineNode; i < Sim.Nodes; i++) FastestLine = math.max(FastestLine, math.length(Sim.NodeVelocity(i))); }
                    if (Caster.Phase == CastPhase.Lay && LandedAt < 0 && Sim.FlyWet) { LandedAt = Now; Landed = Sim.Fly; LandedDistance = math.distance(Sim.Fly, Sim.Tip); LandedSpeed = v; }
                    each?.Invoke();
                }
            }
            public Day Cast(double metres, double seconds = 5) { Run(0.6); Caster.Cast(metres, Ahead, River.Wind); Run(seconds); return this; }
            public void Dispose() => Sim.Dispose();
        }

        [Test]
        public void TheLineWeighsWhatAnEightWeightMust()
        {
            // The trade's own standard: the first 30 ft weigh 210 grains, give or take 8. The level tip in front does not count.
            var l = FlySetup.Salmon8().Line; double g = l.Mass(0.15, 0.15 + 9.144) * 1000; TestContext.WriteLine($"{g:F2} g"); Assert.That(g, Is.EqualTo(13.61).Within(0.52));
        }

        [Test]
        public void TheRodBendsAThirdOfItsLengthUnderAnEightWeightsLoad()
        {
            using var s = new FlySim(FlySetup.Salmon8()); double3 butt = new double3(0, 50, 0), axis = Ahead; s.LayOut(butt, axis, new double3(0, -1, 0), 3, 0); double third = s.Setup.Rod.Length / 3, best = 0, rest = 0;
            // The line hangs straight down from the tip to a held point, which sinks slowly.
            // The scale counts from where the empty rod rests, a little below level from its own weight.
            for (int i = 0; i < 240 * 20; i++) { s.Step(1.0 / 240, butt, axis, new LineHand { Grip = 1 }, i < 1920 ? (double3?)null : new double3(0, 47 - 0.15 * (i - 1920) / 240.0, s.Tip.z)); if (i == 1900) rest = s.Tip.y; if (i > 1920 && rest - s.Tip.y >= third) { best = s.TipPull / 9.81 * 1000; break; } }
            TestContext.WriteLine($"{best:F0} g for a third of its length"); Assert.That(best, Is.EqualTo(157).Within(157 * 0.12));
        }

        [Test]
        public void AFoldedLineFallsFasterThanAStoneAsEnergySaysItMust()
        {
            // Calkin and March, American Journal of Physics 57, 154 (1989): v^2 = 2 g x (1 - x/2L) / (1 - x/L). The same law makes a fly loop speed up as it unrolls.
            var gear = FlySetup.Salmon8(); gear.Leader.TippetBreakN = 1e40; using var s = new FlySim(gear); double3 butt = new double3(0, 60, 0), up = new double3(0, 1, 0); const double L = 12, R = 0.5, leg = (L - math.PI_DBL * R) / 2; // folded in a loop as wide as a cast's
             s.LayOut(butt, up, -up, L, 0); var c = s.Raw;
            for (int i = 0; i < CoreData.MaxNodes; i++) { c->SegMass[i] = 0.0016; c->SegArea[i] = c->SegAdded[i] = 0; c->SegWidth[i] = 1e-9; c->SegAxial[i] = 0; c->SegCd[i] = 0; c->PointMass[i] = 0; } c->SegMass[0] = 1e-5;
            double3 tip = s.Tip;
            for (int i = 0; i <= c->Top; i++)
            {
                double q = tip.y - c->X0[i].y, turn = math.PI_DBL * R, a = math.clamp((q - leg) / R, 0, math.PI_DBL); c->X[i] = c->X0[i] = c->X1[i] = tip - up * (math.min(q, leg) + R * math.sin(a) - math.max(0, q - leg - turn)) + Ahead * (R - R * math.cos(a));
            }
            double y0 = s.Fly.y, worst = 0; int seen = 0;
            for (int i = 0; i < 240 * 3; i++)
            {
                s.Step(1.0 / 240, butt, up, new LineHand { Grip = 1 }); double x = y0 - s.Fly.y, share = x / L; if (share > 0.70) break; if (share < 0.2) continue;
                double law = math.sqrt(2 * 9.81 * x * (1 - share / 2) / (1 - share)), v = -s.FlyVelocity.y; worst = math.max(worst, math.abs(v / law - 1)); if (seen++ % 20 == 0) TestContext.WriteLine($"fallen {share:F2} of its length: {v:F2} m/s, law {law:F2}, a stone {math.sqrt(2 * 9.81 * x):F2}");
            }
            Assert.That(seen, Is.GreaterThan(20)); Assert.That(worst, Is.LessThan(0.05));
        }

        [TestCase(9)] [TestCase(12)] [TestCase(16)] [TestCase(20)]
        public void AGoodCastUnrollsAndLandsSoftly(double metres)
        {
            using var d = new Day().Cast(metres); TestContext.WriteLine($"asked {metres}: fly {d.Landed.z:F1} m from the angler, {d.LandedDistance:F1} m from the tip, down at {d.LandedSpeed:F1} m/s, line out {d.Sim.Out:F1}, fastest fly {d.FastestFly:F0} m/s");
            Assert.That(d.LandedAt, Is.GreaterThan(0)); Assert.That(d.Landed.z, Is.EqualTo(metres).Within(math.max(1.5, 0.15 * metres))); Assert.That(d.LandedSpeed, Is.LessThan(6.5)); Assert.That(d.Sim.Parted, Is.False); Assert.That(d.Sim.FlyOnTop);
        }

        [Test]
        public void HalfTheTimeStepGivesTheSameCast()
        {
            using var a = new Day().Cast(16); using var b = new Day { Hz = 480 }.Cast(16); TestContext.WriteLine($"{a.Landed.z:F1} m at {a.LandedAt:F2} s against {b.Landed.z:F1} m at {b.LandedAt:F2} s"); Assert.That(b.Landed.z, Is.EqualTo(a.Landed.z).Within(1.5)); Assert.That(b.LandedAt, Is.EqualTo(a.LandedAt).Within(0.25));
        }

        [Test]
        public void StartingForwardTooEarlyCracksTheLine()
        {
            using var good = new Day().Cast(18); using var early = new Day(); early.Caster.PauseError = -0.5; early.Cast(18); TestContext.WriteLine($"fly {good.FastestFly:F0} against {early.FastestFly:F0} m/s, reaches {good.Landed.z:F1} against {early.Landed.z:F1} m");
            Assert.That(early.FastestFly, Is.GreaterThan(1.3 * good.FastestFly)); Assert.That(early.Landed.z, Is.LessThan(0.75 * good.Landed.z));
        }

        [Test]
        public void StartingForwardTooLateDropsTheFlyBehind()
        {
            using var d = new Day(); d.Caster.PauseError = 0.9; d.Run(0.6); d.Caster.Cast(18, Ahead); double low = 9; d.Run(3.5, () => { if (d.Sim.Fly.z < -5) low = math.min(low, d.Sim.Fly.y); }); TestContext.WriteLine($"lowest behind: {low:F2} m"); Assert.That(low, Is.LessThan(0.1));
        }

        [Test]
        public void AHeadwindShortensTheCast()
        {
            using var calm = new Day().Cast(18); using var wind = new Day(); wind.River.Wind = new float3(0, 0, -8); wind.Cast(18); TestContext.WriteLine($"{calm.Landed.z:F1} m, into 8 m/s {wind.Landed.z:F1} m"); Assert.That(wind.Landed.z, Is.LessThan(calm.Landed.z - 1.5));
        }

        [Test]
        public void ABreezeDoesNotSpoilTheEasyCast([Values(10, 14, 20)] int metres, [Values(-4, 4)] int wind)
        {
            using var d = new Day(); d.River.Wind = new float3(0, 0, wind); d.Cast(metres); TestContext.WriteLine($"asked {metres} in {wind} m/s: {d.Sim.Fly.z:F1} m"); Assert.That(d.Sim.Fly.z, Is.InRange(0.6 * metres, 1.25 * metres));
        }

        [Test]
        public void TheLineFloatsAndRestsOnStillWater()
        {
            using var d = new Day(14); d.Run(12); double deep = 0, v = 0; for (int i = d.Sim.FirstLineNode; i < d.Sim.Nodes - 14; i++) { deep = math.min(deep, d.Sim.Node(i).y); v = math.max(v, math.length(d.Sim.NodeVelocity(i))); } TestContext.WriteLine($"deepest line {deep * 1000:F1} mm, fly at {d.Sim.Fly.y * 1000:F1} mm, fastest {v * 1000:F1} mm/s"); Assert.That(deep, Is.GreaterThan(-0.006)); Assert.That(d.Sim.FlyOnTop); Assert.That(v, Is.LessThan(0.05));
        }

        /// <summary>Water above the falls: bed and surface both higher than y = 0, as on the upper Humber.</summary>
        sealed class Upstream : IWaterField, ISurfaceField
        {
            public WaterGpuConstants Constants => default; public WaterColumnSample Sample(float3 p) => new WaterColumnSample { Depth = -2.5f, Flow = new float3(0.5f, 0, 0) }; public void Sample(ReadOnlySpan<float3> p, Span<WaterColumnSample> into) { for (int i = 0; i < p.Length; i++) into[i] = Sample(p[i]); }
            public SurfaceSample Sample(float x, float z, double t) => new SurfaceSample { Height = 3.2f, Normal = new float3(0, 1, 0) };
        }

        [Test]
        public void TheLineFloatsAboveTheFallsToo()
        {
            using var s = new FlySim(FlySetup.Salmon8()); var river = new Upstream(); double3 butt = new double3(0, 4.6, 0), axis = math.normalize(new double3(0, 0.3, 1)); s.LayOut(butt, axis, new double3(0, -0.1, 1), 11, 0);
            for (int i = 0; i < 240 * 6; i++) { if (i % 4 == 0) s.Sense(river, river, 0, i / 240.0); s.Step(1.0 / 240, butt, axis, new LineHand { Grip = 1 }); } TestContext.WriteLine($"fly at {s.Fly}, water at 3.2"); Assert.That(s.Fly.y, Is.EqualTo(3.2).Within(0.02)); Assert.That(s.FlyOnTop); Assert.That(s.Fly.x, Is.GreaterThan(1));
        }

        /// <summary>A seam: fast water from 5 to 11 m out, slow water beyond, where the fly lies. The river runs to the right.</summary>
        static float3 Seam(float3 p) => new float3(p.z > 5 && p.z < 11 ? 1.1f : 0.25f, 0, 0);

        [Test]
        public void FastWaterBelliesTheLineAndDragsTheFlyAndAMendDelaysIt()
        {
            (double drag, double belly, double jerk) Drift(double mend)
            {
                using var d = new Day(); d.River.FlowAt = Seam; d.Cast(17, 4.4); double sum = 0, jerk = 0; int n = 0; if (mend != 0) d.Caster.Mend(mend); d.Run(4, () => { if (d.Caster.Phase == CastPhase.Mend) jerk = math.max(jerk, d.Sim.WakeSpeed); }); d.Run(1.5, () => { sum += d.Sim.WakeSpeed; n++; });
                double belly = -9; for (int i = d.Sim.FirstLineNode; i < d.Sim.Nodes; i++) belly = math.max(belly, d.Sim.Node(i).x); return (sum / n, belly - d.Sim.Fly.x, jerk);
            }
            // The mend itself pulls at the fly for a moment, as it does for real when it is made with a short line.
            var plain = Drift(0); var mended = Drift(-0.9); TestContext.WriteLine($"four seconds later: fly dragged at {plain.drag:F2} m/s, {mended.drag:F2} after a mend; belly {plain.belly:F1} against {mended.belly:F1} m; the mend itself moved the fly at up to {mended.jerk:F1} m/s");
            Assert.That(plain.belly, Is.GreaterThan(3)); Assert.That(plain.drag, Is.GreaterThan(0.7)); Assert.That(mended.drag, Is.LessThan(0.75 * plain.drag)); Assert.That(mended.belly, Is.LessThan(plain.belly - 0.7));
        }

        [Test]
        public void ATightLineSwingsTheFlyAcrossTheRiver()
        {
            using var d = new Day(); d.River.FlowAt = p => new float3(0.8f, 0, 0); d.Caster.Aim = 0.9; d.Cast(18, 4.4); double wake = 0; double z0 = d.Sim.Fly.z; int n = 0; d.Run(13); d.Run(5, () => { wake += d.Sim.WakeSpeed; n++; }); TestContext.WriteLine($"fly from {z0:F1} to {d.Sim.Fly.z:F1} m out, {d.Sim.Fly.x:F1} m down the river, wake {wake / n:F2} m/s, on top {d.Sim.FlyOnTop}");
            Assert.That(d.Sim.Fly.z, Is.LessThan(z0 - 4)); Assert.That(d.Sim.Fly.x, Is.GreaterThan(6)); Assert.That(wake / n, Is.InRange(0.3, 1.6));
        }

        [Test]
        public void AFishTakesLineFromTheReelAgainstItsBrake()
        {
            using var d = new Day(16); d.Run(1); double pull = 0; int n = 0; double3 at = d.Sim.Node(FlySim.Eye); d.Hand = new LineHand { Grip = 0, Drag = 0.25f }; d.Run(6, () => { d.Mouth = at += new double3(0, 0, 3.0 / 240); if (d.Sim.OnReel && d.Now > 6) { pull += d.Sim.HandPull; n++; } });
            TestContext.WriteLine($"line drawn {d.Sim.Drawn:F1} m, pull at the reel {pull / math.max(1, n):F1} N, leader at {d.Sim.Strain:P0}"); Assert.That(n, Is.GreaterThan(100)); Assert.That(pull / n, Is.EqualTo(0.25 * d.Sim.Setup.MaxDragN).Within(2)); Assert.That(d.Sim.Drawn, Is.GreaterThan(30)); Assert.That(d.Sim.Parted, Is.False);
        }

        [Test]
        public void TheReelTakesUpLooseLineFirstAndThenPullsTheFishIn()
        {
            using var d = new Day(16); d.Run(1); double3 at = d.Sim.Node(FlySim.Eye); d.Mouth = at; double loose = d.Sim.Loose, was = d.Sim.Out; d.Hand = new LineHand { Grip = 0.4f, Drag = 0.25f, Reel = 1.5f }; double spent = 0; d.Run(12, () => { if (!d.Sim.OnReel) spent += 1.0 / 240; });
            double held = d.Sim.Out; d.Hand = new LineHand { Grip = 0, Drag = 0.25f, Reel = 0.9f }; d.Run(4, () => { double3 to = d.Sim.Tip - at; if (d.Sim.FlyPull > 4) at += math.normalizesafe(new double3(to.x, 0, to.z)) * (0.8 / 240); d.Mouth = at; });
            TestContext.WriteLine($"{loose:F1} m of loose line on the reel after {spent:F1} s, line out {was:F1}, then {held:F1}, then {d.Sim.Out:F1} m with the fish coming; loose {d.Sim.Loose:F2}, pull {d.Sim.FlyPull:F1} N");
            Assert.That(loose, Is.GreaterThan(5)); Assert.That(spent, Is.EqualTo(loose / 1.5).Within(1.0)); Assert.That(d.Sim.Loose, Is.LessThan(0.05)); Assert.That(d.Sim.Out, Is.LessThan(held - 2)); Assert.That(d.Sim.Drawn, Is.EqualTo(d.Sim.Out).Within(0.05)); Assert.That(d.Sim.FlyPull, Is.LessThan(0.25 * d.Sim.Setup.MaxDragN + 3));
        }

        [Test]
        public void TheReelStopsWhileTheFishIsStillInReachOfTheNet()
        {
            // The line's end stays at the tip ring, so a leader and a bit are left: about a rod and a third, the same as the drift rod keeps for the net.
            using var d = new Day(9); d.Run(1); d.Hand = new LineHand { Grip = 0.5f, Drag = 0.4f, Reel = 1.5f }; d.Run(25); double left = d.Sim.Out / d.Sim.Setup.Rod.Length; TestContext.WriteLine($"{d.Sim.Out:F2} m left, {left:F2} rod lengths"); Assert.That(left, Is.InRange(1.15, 1.45)); Assert.That(d.Sim.Parted, Is.False);
        }

        sealed class Curtain : IFallingWater
        {
            public FallingWaterSample Sample(float3 p) => math.abs(p.z - 8) < 1.2f ? new FallingWaterSample { Velocity = new float3(0, -6, 0), Share = 0.3f } : default;
            public void Sample(ReadOnlySpan<float3> pos, Span<FallingWaterSample> into) { for (int i = 0; i < pos.Length; i++) into[i] = Sample(pos[i]); }
        }
        [Test]
        public void AFallKnocksTheLineDown()
        {
            double Height(IFallingWater falls)
            {
                using var s = new FlySim(FlySetup.Salmon8()); var sea = new TestSea { DepthM = 3 }; double3 butt = new double3(0, 6, 0), axis = math.normalize(new double3(0, 0.3, 1)), eye = new double3(0, 6, 18); s.LayOut(butt, axis, eye - (butt + axis * 2.9), 15.5, 0); double low = 99;
                for (int i = 0; i < 240 * 2; i++) { if (i % 4 == 0) s.Sense(sea, sea, 0, i / 240.0, falls); s.Step(1.0 / 240, butt, axis, new LineHand { Grip = 1 }, eye); } for (int i = s.FirstLineNode; i < s.Nodes; i++) if (math.abs(s.Node(i).z - 8) < 1) low = math.min(low, s.Node(i).y); return low;
            }
            double dry = Height(null), wet = Height(new Curtain()); TestContext.WriteLine($"lowest point {dry:F2} m without the fall, {wet:F2} m under it"); Assert.That(wet, Is.LessThan(dry - 0.3));
        }

        /// <summary>A pool and an angler for the module: the controls or the easy cast move the rod.</summary>
        sealed class Pool : ITackleContext, IFlyHands
        {
            public readonly TestSea Sea = new TestSea { DepthM = 1.5f, Bottom = SubstrateId.Gravel }; public readonly FlyCaster Arms = new FlyCaster(); public AnglerControlInput Input; public bool Easy = true; public uint World = 1; public FlyModule Rods; public double Now; int tick;
            public void Run(double seconds) { for (int n = (int)(seconds * 60); n > 0; n--, tick++) { Now = tick / 60.0; Rods.Step(SimLoops.Meso, Now, 1f / 60); for (int k = 0; k < 4; k++) Rods.Step(SimLoops.Micro, Now + k / 240.0, 1f / 240); } }
            public bool TryGetHands(uint a, double t, float dt, FlySim line, out FlyHands h) { h = default; if (!Easy) return false; Arms.Step(dt, line, Shoulder, out h.Butt, out h.Axis, out h.Line); return true; }
            public bool TryGetInput(uint a, out AnglerControlInput i) { i = Input; return true; } public bool TryGetHookedFish(uint a, out IHookedFishBody f) { f = null; return false; } public IEventSink<AcousticImpulseEvent> Sounds => null; public IEventSink<OdorPuffEmit> Odors => null; public IEventSink<TactileTelemetryFrame> Touch => null; public IAnglerSource Anglers => null; public ISolidField Solids => null; public int CopyBoats(Span<BoatState> into) => 0;
            public WeatherSample Weather => default; public IWaterField Water => Sea; public ISurfaceField Surface => Sea; public WorldSession Session => new WorldSession { WorldNumber = World };
        }
        [Test]
        public void EveryLandingOfTheFlyIsANewCastAndControlsMoveTheRod()
        {
            var p = new Pool(); using var rods = p.Rods = new FlyModule(p, p); var rod = rods.Equip(1, 7, FlySetup.Salmon8()); p.Arms.Step(0, rod.Line, Shoulder, out var b, out var x, out _); rod.Line.LayOut(b, x, new double3(0, -0.1, 1), 11, 12); p.Run(1); uint first = rod.CastId; p.Arms.Cast(16, Ahead); p.Run(7);
            Assert.That(rods.TryGetLure(1, out var lure)); Assert.That(first, Is.EqualTo(1)); Assert.That(lure.CastId, Is.EqualTo(2)); Assert.That(lure.CastOpen, Is.EqualTo(1)); Assert.That(lure.InWater, Is.EqualTo(1)); Assert.That(math.distance(lure.Position, (float3)rod.Line.Fly), Is.LessThan(0.05)); Assert.That(rods.TryGetRig(7, out var rig)); Assert.That(rig.Feel, Is.EqualTo(MouthFeel.Fly)); Assert.That(rig.HookGapMm, Is.GreaterThan(5));
            // Now by hand: the rod points up, and the line hand strips.
            double out0 = rod.Line.Out; p.Easy = false; p.Input = new AnglerControlInput { RodButt = (float3)(Shoulder + Ahead * 0.35), RodRotation = quaternion.RotateX(-0.6f), LineGrip = 0.8f, LineStrip = 0.8f }; p.Run(3); TestContext.WriteLine($"cast {lure.CastId}, line out {out0:F1} then {rod.Line.Out:F1} m, tip at {rod.Line.Tip.y:F1} m"); Assert.That(rod.Line.Out, Is.EqualTo(out0 - 2.4).Within(0.4)); Assert.That(rod.Line.Tip.y, Is.GreaterThan(2.2));
            rod.Landed(); p.Run(0.1); rods.TryGetLure(1, out lure); Assert.That(lure.CastOpen, Is.EqualTo(0)); p.World = 2; p.Run(0.1); Assert.That(rod.CastId, Is.LessThan(2));
        }

        [Test]
        public void BowingToALeapSparesTheLeader()
        {
            // The fish leaps with the line tight. An angler who drops the rod towards it gives slack; one who keeps the rod bent takes the whole jerk.
            double Leap(bool bow)
            {
                using var s = new FlySim(FlySetup.Salmon8()); var sea = new TestSea { DepthM = 3 }; double up = 1.0; double3 Axis() => math.normalize(new double3(0, math.sin(up), math.cos(up))); double3 butt = new double3(0, 1.3, 0), eye = new double3(0, -0.3, 16); s.LayOut(butt, Axis(), eye - (butt + Axis() * 2.9), 15.4, 0); double worst = 0;
                for (int i = 0; i < 240 * 4; i++) { double t = i / 240.0, a = t - 2.5; if (i % 4 == 0) s.Sense(sea, sea, 0, t); if (bow && a > -0.15) up = math.max(0.15, up - 6.0 / 240); double3 fish = a < 0 ? eye : eye + new double3(3.0 * a, 4.4 * a - 4.905 * a * a, 1.2 * a); if (a > 0.95) break; s.Step(1.0 / 240, butt, Axis(), new LineHand { Grip = 1, Drag = 0.6f }, fish); if (a > 0) worst = math.max(worst, s.Strain); }
                return worst;
            }
            double kept = Leap(false), bowed = Leap(true); TestContext.WriteLine($"leader at {kept:P0} with the rod kept up, {bowed:P0} when bowing"); Assert.That(bowed, Is.LessThan(0.6 * kept));
        }
    }
}
