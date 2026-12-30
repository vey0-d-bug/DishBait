using System;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Contracts;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tackle.Tests
{
    /// <summary>Soft baits, lead heads and the small fish on them, on the real solver.</summary>
    public unsafe class BaitTests
    {
        public static TackleSetup Jig(double oz, int soft, int natural = -1, bool hair = true) => TackleSetup.JerseyJig(hair ? Baits.Bucktail(oz) : Baits.Jighead(oz), soft < 0 ? null : Baits.Soft[soft].Dyed(Baits.Colours[0]), natural < 0 ? null : Baits.Natural[natural]);
        static double Fall(TackleSetup s)
        {
            var sea = new TestSea { DepthM = 25 }; sea.Input.BrakeDial = 0.05f; var m = new TackleModule(sea); m.Equip(1, s); m.Find(1).Assist = TackleAssist.NoTangles; sea.Run(m, 0.5); sea.Input.FreeSpool = 1; double v = 0; sea.Run(m, 25, _ => { var r = m.Find(1); if (v == 0 && r.Sinker.y < -18) v = -r.NodeVelocity(CoreData.Hook).y; }); m.Dispose(); return v;
        }

        /// <summary>Weights that the formulas give against the sources: a common mummichog of 8.9 cm weighs 9.5 g and a 10 cm silverside 6.5 g (FishBase), a 3 oz lead ball is 24 mm thick.</summary>
        [Test]
        public void BaitsWeighWhatTheRealOnesWeigh()
        {
            foreach (var b in Baits.Soft.Concat(Baits.Natural)) TestContext.Out.WriteLine($"{b.Name}: {b.Length * 100:F1} cm, {b.Kg * 1000:F1} g, {b.Area * 1e4:F1} cm2");
            Assert.AreEqual(9.5, Baits.Natural[2].Kg * 1000, 0.4); Assert.AreEqual(6.5, Baits.Natural[1].Kg * 1000, 0.3); Assert.AreEqual(0.0243, Baits.Jighead(3).Thickness, 0.0003); Assert.AreEqual(0.1524, Baits.Soft[4].Length, 1e-6); Assert.AreEqual(0.127, Baits.Soft[1].Length, 1e-6);
        }

        [Test]
        public void HeavierHeadsFallFasterAndMoreBaitSlowsThem()
        {
            var falls = new double[5]; var kinds = new[] { Jig(1, 1), Jig(3, 1), Jig(6, 1), Jig(3, -1, -1, false), Jig(3, 4, 1) }; System.Threading.Tasks.Parallel.For(0, 5, i => falls[i] = Fall(kinds[i])); TestContext.Out.WriteLine($"1, 3 and 6 oz bucktail with a mullet {falls[0]:F2}, {falls[1]:F2}, {falls[2]:F2} m/s; bare 3 oz jighead {falls[3]:F2}, 3 oz bucktail with grub and spearing {falls[4]:F2}");
            Assert.Greater(falls[1], falls[0]); Assert.Greater(falls[2], falls[1]); Assert.Greater(falls[3], falls[1]); Assert.Less(falls[4], falls[1]); Assert.That(falls[1], Is.InRange(0.8, 2.5));
        }

        /// <summary>A mouth that goes its own way, whatever the line does.</summary>
        sealed class Jaw : IHookedFishBody { public double3 At, V; public uint Id = 7; public FishToTackle StepMicro(in TackleToFish pull, float dt) { At += V * dt; return new FishToTackle { Time = pull.Time, FishId = Id, AnglerId = pull.AnglerId, MouthPosition = (float3)At, MouthVelocity = (float3)V, MassKg = 1, Contact = HookContact.Mouthed }; } }

        /// <summary>
        /// A mouth closes 6 cm below the hook on a tight line. Drawing the hook in must not jerk, and a strike in that same moment must arrive as hard as with the hook already in the mouth.
        /// The same when a second fish takes the bait over from the first without a step in between.
        /// </summary>
        [Test]
        public void AHookBesideTheMouthIsDrawnInWithoutAJerk([Values] bool light, [Values] bool second)
        {
            (double Peak, double Gap) Take(double gap, double strike)
            {
                var s = Jig(3, 1, 2); var sea = new TestSea { DepthM = 14, Flow = new float3(0.13f, 0, 0) }; sea.Input.BrakeDial = s.Rig.BrakeDial; sea.Input.DragSetting = 0.28f; var m = new TackleModule(sea); var rod = sea.Drop(m, s, 40, light); rod.Assist = TackleAssist.NoTangles;
                sea.Input.CrankRpm = 60; for (int i = 0; i < 1200 && !(rod.Bait.y > -13.6f && !rod.OnBottom); i++) sea.Run(m, 1 / 60.0); sea.Input.CrankRpm = 0; sea.Run(m, 1.5); Assert.IsFalse(rod.OnBottom); if (second) { sea.Fish = new Jaw { At = rod.Node(CoreData.Hook), Id = 6 }; sea.Run(m, 0.3); }
                var jaw = new Jaw { At = rod.Node(CoreData.Hook) - new double3(0, gap, 0) }; sea.Fish = jaw; double peak = 0; int bad = 0;
                for (int i = 0; i < 48; i++) { if (i % 4 == 0) m.Step(SimLoops.Meso, sea.Now, 1f / 60); sea.Input.RodButt.y += (float)strike / 240; sea.Input.RodVelocity = new float3(0, (float)strike, 0); m.Step(SimLoops.Micro, sea.Now, 1f / 240); sea.Now += 1 / 240.0; peak = math.max(peak, rod.SegmentPull(CoreData.Hook)); if (rod.Raw->Residual > 1e-6) bad++; }
                double left = math.distance(rod.Node(CoreData.Hook), jaw.At); m.Dispose(); Assert.AreEqual(0, bad); return (peak, left);
            }
            var calm = Take(0.06, 0); var strike = Take(0.06, 4); var there = Take(0, 4); TestContext.Out.WriteLine($"hook 6 cm away: {calm.Peak:F1} N while it is drawn in; a strike {strike.Peak:F1} N, with the hook in the mouth {there.Peak:F1} N");
            Assert.Less(calm.Peak, 8); Assert.Less(calm.Gap, 0.001); Assert.AreEqual(there.Peak, strike.Peak, 0.15 * there.Peak); Assert.Less(strike.Gap, 0.001);
        }

        /// <summary>Every head with every bait, on the full rod and on an AI angler's: down, jigged hard, dragged over stones and wound back, and the solver has to finish every step.</summary>
        [Test]
        public void EveryCombinationSolves()
        {
            var all = new List<(TackleSetup S, string Name, bool Light)>(); for (int soft = -1; soft < 5; soft++) for (int nat = -1; nat < 3; nat++) foreach (int kind in new[] { 0, 1, 2 })
            { var s = kind < 2 ? Jig(soft % 2 == 0 ? 6 : 2, soft, nat, kind == 0) : TackleSetup.JerseyDrift(); if (kind == 2) s.Rig.Put(null, soft < 0 ? null : Baits.Soft[soft], nat < 0 ? null : Baits.Natural[nat]); all.Add((s, $"{s.Rig.Name}, {(soft < 0 ? "-" : Baits.Soft[soft].Name)}, {(nat < 0 ? "-" : Baits.Natural[nat].Name)}", (soft + nat) % 2 == 0)); }
            var bad = new System.Collections.Concurrent.ConcurrentBag<string>(); int steps = 0;
            System.Threading.Tasks.Parallel.ForEach(all, k =>
            {
                var sea = new TestSea { DepthM = 14, Flow = new float3(0.4f, 0, 0), Bottom = SubstrateId.Gravel }; sea.Input.BrakeDial = k.S.Rig.BrakeDial; var m = new TackleModule(sea); m.Equip(1, k.S, k.Light); int tangles = 0; m.Find(1).Raised += (_, e) => { if (e == TackleEvent.Tangled) tangles++; }; double from = sea.Now; var rod = sea.Drop(m, k.S, 40, k.Light); int unsolved = 0; bool down = sea.Now - from < 40; /* it stops waiting at the first touch */ double y0 = sea.Input.RodButt.y, t = 0;
                sea.Run(m, 8, _ => { t += 1 / 60.0; sea.Input.RodButt.y = (float)(y0 + 0.5 * math.sin(t * 5)); sea.Input.RodVelocity = new float3(0, (float)(2.5 * math.cos(t * 5)), 0); if (rod.Iterations >= 40) unsolved++; if (!math.all(math.isfinite(rod.Bait)) || !math.all(math.isfinite(rod.Look().Tail)) || !math.all(math.isfinite(rod.Look().Back))) unsolved += 1000; System.Threading.Interlocked.Increment(ref steps); });
                sea.Input.CrankRpm = 250; sea.Run(m, 14, _ => { if (rod.Iterations >= 40) unsolved++; }); if (!down) bad.Add(k.Name + ": never reached the bottom"); if (tangles > 0) bad.Add(k.Name + ": tangled"); if (unsolved > 0) bad.Add($"{k.Name}: {unsolved} ticks unsolved"); if (rod.State == RigState.Out && !rod.Snagged) bad.Add($"{k.Name}: not wound back"); m.Dispose();
            });
            TestContext.Out.WriteLine($"{all.Count} combinations"); Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        /// <summary>A jig on the bottom is still. Lifted, its head looks up; let down, it dives. The curled tail beats and the straight one doesn't.</summary>
        [Test]
        public void AJigTiltsWithTheRodAndOnlyCurledTailsBeat()
        {
            var sea = new TestSea { DepthM = 14, Flow = new float3(0.15f, 0, 0) }; sea.Input.BrakeDial = 0.3f; var m = new TackleModule(sea); var rod = sea.Drop(m, Jig(3, 1)); double y0 = sea.Input.RodButt.y, up = 0, dive = 0, fast = 0, t = 0; sea.Input.CrankRpm = 60; sea.Run(m, 1); sea.Input.CrankRpm = 0;
            sea.Run(m, 12, _ => { t += 1 / 60.0; float v = (float)(0.6 * math.cos(t * 2)); sea.Input.RodButt.y = (float)(y0 + 0.3 * math.sin(t * 2)); sea.Input.RodVelocity = new float3(0, v, 0); double tilt = -rod.Look().Back.y; if (rod.NodeVelocity(CoreData.Hook).y > 0.3) up = math.max(up, tilt); if (rod.NodeVelocity(CoreData.Hook).y < -0.3) dive = math.min(dive, tilt); fast = math.max(fast, rod.Lure.WobbleHz); }); m.Dispose();
            var m2 = new TackleModule(sea = new TestSea { DepthM = 14, Flow = new float3(0.15f, 0, 0) }); sea.Input.BrakeDial = 0.3f; var shad = sea.Drop(m2, Jig(3, 3)); sea.Run(m2, 3); double quiet = shad.Lure.WobbleHz; m2.Dispose();
            TestContext.Out.WriteLine($"head up {math.degrees(math.asin(up)):F0}, down {math.degrees(math.asin(-dive)):F0} degrees; mullet tail up to {fast:F1} Hz, resting jerk shad {quiet:F2} Hz"); Assert.Greater(up, 0.1); Assert.Less(dive, -0.02); Assert.Greater(fast, 2); Assert.Less(quiet, 0.3);
        }

        /// <summary>A living killie swims by itself in still water, in bursts, wears out in the end, and then smells like cut fish. A dead spearing doesn't stir.</summary>
        [Test]
        public void AKillieSwimsInBurstsAndASpearingLiesStill()
        {
            (double Moved, double Beats, int Bursts) Watch(int nat) { var sea = new TestSea { DepthM = 14 }; sea.Input.BrakeDial = 0.3f; var m = new TackleModule(sea); var rod = sea.Drop(m, Jig(3, -1, nat, false)); sea.Run(m, 10); double way = 0, beat = 0; int bursts = 0; bool was = false; float3 last = rod.Look().Tail; sea.Run(m, 40, _ => { float3 now = rod.Look().Tail; way += math.distance(now, last); last = now; beat = math.max(beat, rod.Lure.WobbleHz); if (rod.Live.Bursting && !was) bursts++; was = rod.Live.Bursting; }); m.Dispose(); return (way, beat, bursts); }
            var k = Watch(2); var s = Watch(1); TestContext.Out.WriteLine($"killie tail moved {k.Moved:F2} m in {k.Bursts} bursts, up to {k.Beats:F1} beats a second; spearing {s.Moved:F3} m, {s.Beats:F1}"); Assert.Greater(k.Moved, 1); Assert.That(k.Bursts, Is.InRange(2, 8)); Assert.That(k.Beats, Is.InRange(3, 9)); Assert.Less(s.Moved, 0.1); Assert.Less(s.Beats, 0.1);
            var live = new LiveBait(); double minutes = 0; while (!live.Dead && minutes < 300) { live.Step(Baits.Natural[2], new double3(0, 0, 0.09), 0, 0, 0, 0.1, true, 0.1); minutes += 0.1 / 60; } double dry = 0; live.Fresh(); while (!live.Dead) { live.Step(Baits.Natural[2], new double3(0, 0, 0.09), 0, 0, 0, 0, false, 0.1); dry += 0.1; } TestContext.Out.WriteLine($"lives {minutes:F0} minutes under water, {dry / 60:F1} in the air"); Assert.That(minutes, Is.InRange(25, 90)); Assert.Less(dry, 300);
        }

        [Test]
        public void EachBaitGivesOffItsOwnScentAndLosesIt()
        {
            var sea = new TestSea { DepthM = 10, Flow = new float3(0.3f, 0, 0) }; sea.Input.BrakeDial = 0.3f; var m = new TackleModule(sea); var rod = sea.Drop(m, Jig(3, 1, 0)); sea.Run(m, 60); var all = sea.OdorLog.All; m.Dispose(); var plastic = all.Where(o => o.Compound == CompoundProfile.ScentedPlastic).ToArray(); var squid = all.Where(o => o.Compound == CompoundProfile.Squid).ToArray();
            Assert.AreEqual(plastic.Length, squid.Length); Assert.Greater(plastic.Length, 500); Assert.Less(squid[^1].Concentration / squid[0].Concentration, plastic[^1].Concentration / plastic[0].Concentration); Assert.Less(plastic[^1].Concentration, plastic[0].Concentration);
        }

        /// <summary>What a fish is told: length, colour, weight and feel of everything on the hook together, and never a name.</summary>
        [Test]
        public void TheRigDescribesWhatIsOnIt()
        {
            RigDescriptor Of(TackleSetup s) { using var r = new TackleSim(1, s); return r.Rig; } var mullet = Of(Jig(3, 1)); var tipped = Of(Jig(3, 1, 0)); var killie = Of(Jig(3, -1, 2)); var bare = Of(Jig(3, -1, -1, false)); var sold = Of(TackleSetup.JerseyDrift());
            Assert.Greater(mullet.LengthM, 0.127f); Assert.AreEqual(0.085f, mullet.SinkerMassKg, 0.001f); Assert.Greater(tipped.SilhouetteAreaM2, mullet.SilhouetteAreaM2); Assert.Greater(tipped.MassKg, mullet.MassKg); Assert.AreEqual(MouthFeel.ScentedPlastic, tipped.Feel); Assert.AreEqual(MouthFeel.NaturalBait, killie.Feel); Assert.AreEqual(MouthFeel.HardLure, bare.Feel); Assert.AreEqual(CompoundProfile.None, bare.Scent); Assert.AreEqual(0.12f, sold.LengthM, 1e-6f); Assert.AreEqual(CompoundProfile.Squid, sold.Scent);
            var dark = Jig(3, 1); dark.Rig.Put(dark.Rig.Head, Baits.Soft[1].Dyed(Baits.Colours[3]), null); Assert.Less(math.csum(dark.Rig.Reflectance), math.csum(Jig(3, 1).Rig.Reflectance));
        }
    }
}
