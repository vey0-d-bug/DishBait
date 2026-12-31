using System;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Contracts;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tackle.Tests
{
    /// <summary>The solver against answers worked out another way: beam theory, a cable integrated on its own, and plain force balances.</summary>
    public unsafe class TacklePhysicsTests
    {
        static TackleSim Hung(TestSea sea, out TackleModule m, TackleSetup setup = null) { m = new TackleModule(sea); m.Equip(1, setup ?? TackleSetup.JerseyDrift()); sea.Run(m, 0.5); return m.Find(1); }
        static void Still(CoreData* c, int steps) { c->H = 2; for (int k = 0; k < steps; k++) { TackleCore.Step(c); TackleCore.Accept(c); for (int i = 0; i <= c->Top; i++) { c->V0[i] = c->V1[i] = 0; c->X1[i] = c->X0[i]; } for (int i = 0; i <= c->RodCount; i++) { c->RV0[i] = c->RV1[i] = 0; c->R1[i] = c->R0[i]; } } }

        /// <summary>Droop of a level, even cantilever with a weight on its end, by shooting on the exact bending equation. a = P L^2 / EI.</summary>
        static double Elastica(double a)
        {
            double lo = 0, hi = math.PI_DBL / 2, x = 0, y = 0; const int n = 4000; // angle at the free end
            for (int it = 0; it < 60; it++)
            {
                double end = 0.5 * (lo + hi), th = end, w = 0; x = y = 0; double ds = 1.0 / n; // from the free end, where the bend is zero, back to the wall
                for (int i = 0; i < n; i++) { double w1 = -a * math.cos(th), tm = th + 0.5 * ds * w, wm = w + 0.5 * ds * w1; x += ds * math.cos(tm); y += ds * math.sin(tm); w += ds * -a * math.cos(tm); th += ds * wm; }
                if (th > 0) hi = end; else lo = end;
            }
            return y;
        }

        [TestCase(0.5)] [TestCase(1)] [TestCase(2)] [TestCase(5)] [TestCase(10)]
        public void RodBendsLikeBeamTheory(double a)
        {
            var s = TackleSetup.JerseyDrift(); s.Rod.TipRadius = s.Rod.ButtRadius = 0.004; var sea = new TestSea(); sea.Input.RodRotation = quaternion.identity; Hung(sea, out var m, s); var c = m.Find(1).Raw;
            double L = c->RodSeg * c->RodCount, P = a * s.Rod.EI(1) / (L * L); for (int i = 1; i <= c->RodCount; i++) c->RodMass[i] = 1e-6; c->RodMass[c->RodCount] = P / 9.81; c->S = c->S0 = c->SpoolTarget = 1e5; Still(c, 400); // slack line, so that only the weight pulls
            double droop = (c->R[0].y - c->R[c->RodCount].y) / L, exact = Elastica(a); TestContext.Out.WriteLine($"PL2/EI {a}: droop {droop:F4} of the length, theory {exact:F4}"); m.Dispose(); Assert.AreEqual(exact, droop, 0.006 * exact + 0.001);
        }

        [Test]
        public void LoadedRodSwingsAtTheRightPace()
        {
            var s = TackleSetup.JerseyDrift(); s.Rod.TipRadius = s.Rod.ButtRadius = 0.0035; s.Rod.Damping = 0.0; var sea = new TestSea(); sea.Input.RodRotation = quaternion.identity; Hung(sea, out var m, s); var c = m.Find(1).Raw; double L = c->RodSeg * c->RodCount, M = 0.1;
            for (int i = 1; i <= c->RodCount; i++) c->RodMass[i] = 1e-6; c->RodMass[c->RodCount] = M; c->RodTau = 0; c->S = c->S0 = c->SpoolTarget = 1e5; Still(c, 400); double rest = c->R[c->RodCount].y; c->RV0[c->RodCount] = new double3(0, 0.2, 0); c->HistoryH = 0; c->H = 1.0 / 240;
            double first = -1, last = 0, was = 0; int turns = 0; for (int k = 0; k < 2400; k++) { TackleCore.Step(c); TackleCore.Accept(c); double y = c->R[c->RodCount].y - rest; if (was < 0 && y >= 0) { double t = k + 1 - y / (y - was); if (first < 0) first = t; else { last = t; turns++; } } was = y; }
            double pace = turns * 240.0 / (last - first), exact = math.sqrt(3 * s.Rod.EI(1) / (M * L * L * L)) / (2 * math.PI_DBL); TestContext.Out.WriteLine($"{pace:F3} swings a second, theory for small swings {exact:F3}"); m.Dispose(); Assert.AreEqual(exact, pace, 0.03 * exact);
        }

        /// <summary>A line held at the bottom in a current must be the curve that a cable makes under the same push, integrated separately from the bottom up.</summary>
        [TestCase(0.4f)] [TestCase(0.8f)] [TestCase(1.2f)]
        public void LineBowsLikeACableInACurrent(float speed)
        {
            var sea = new TestSea { DepthM = 25, Flow = new float3(speed, 0, 0) }; sea.Input.BrakeDial = 0.3f; sea.Input.DragSetting = 1; var m = new TackleModule(sea); var rod = sea.Drop(m); rod.Assist = 0; sea.Fish = new PullingFish { Position = rod.Bait, Kg = 1e6f, Contact = HookContact.Hooked }; sea.Run(m, 20);
            var c = rod.Raw; int sw = CoreData.Swivel; double3 up = c->X[sw + 1] - c->X[sw]; double T = c->SegT[sw]; double2 dir = math.normalize(new double2(up.x, up.y)); double x = c->X[sw].x, y = c->X[sw].y, length = 0; var line = rod.Setup.Main; double worst = 0;
            // The pull at the middle of the first piece, then small steps of a plain cable.
            const double ds = 0.002; int node = sw + 1; double mark = c->SegL[sw]; x += dir.x * c->SegL[sw] * 0.5; y += dir.y * c->SegL[sw] * 0.5; length = c->SegL[sw] * 0.5; double2 F = dir * T;
            while (node < c->Top)
            {
                double2 t = math.normalize(F), flow = y < 0 ? new double2(speed, 0) : 0; double along = math.dot(flow, t); double2 side = flow - t * along; double u = math.length(side), Re = math.max(1e-6, u * line.Diameter / 1.2e-6), Cd = 1 + 10 * math.pow(Re, -2.0 / 3); double rho = y < 0 ? 1025 : 1.225;
                double2 push = 0.5 * rho * Cd * line.Diameter * u * side + 0.5 * rho * 0.015 * math.PI_DBL * line.Diameter * math.abs(along) * along * t * 0.5; push.y += (rho - line.Density) * line.Area * 9.81; if (y > 0) push = new double2(0, -line.Density * line.Area * 9.81);
                F -= push * ds; double stretch = 1 + math.length(F) / line.EA; x += math.normalize(F).x * ds * stretch; y += math.normalize(F).y * ds * stretch; length += ds;
                if (length >= mark) { worst = math.max(worst, math.length(new double2(c->X[node].x - x, c->X[node].y - y))); mark += c->SegL[node]; node++; }
            }
            TestContext.Out.WriteLine($"{speed} m/s: pull at the tip {rod.TensionN:F2} N, cable {math.length(F):F2} N, worst gap {worst * 100:F1} cm over {rod.LineOut:F1} m"); double felt = rod.TensionN; m.Dispose(); Assert.Less(worst, 0.25); Assert.AreEqual(math.length(F), felt, 0.03 * felt + 0.05);
        }

        [Test]
        public void DragHoldsItsSettingAndPullsHarderAsTheSpoolEmpties()
        {
            double[] pulls = new double[2]; for (int k = 0; k < 2; k++)
            {
                var s = TackleSetup.JerseyDrift(); if (k == 1) s.Reel.Capacity = 60; if (k == 1) s.Main.Diameter = 0.0004; if (k == 0) { s.Reel.Capacity = 60; s.Main.Diameter = 0.0002; }
                var sea = new TestSea(); sea.Input.BrakeDial = 0.3f; sea.Input.DragSetting = 0.1f; var m = new TackleModule(sea); var rod = sea.Drop(m, s); var fish = new PullingFish { Position = rod.Bait, Kg = 3, Bed = -24.8f, Thrust = new float3(45, 0, 0) }; sea.Fish = fish; sea.Run(m, 6); pulls[k] = rod.ReelTensionN;
                double r = s.Reel.Radius(rod.Raw->S + rod.LineOut, s.Main.Diameter), expected = 0.1 * s.Reel.MaxDragN * s.Reel.FullRadius / r; TestContext.Out.WriteLine($"slipping at {rod.DragSlip:F2} m/s, {rod.LineOut:F0} m out, spool {r * 1000:F1} mm: {rod.ReelTensionN:F1} N at the reel, washers {expected:F1} N, {rod.TensionN:F1} N beyond the tip"); Assert.Greater(rod.DragSlip, 0.05); Assert.AreEqual(expected, rod.ReelTensionN, 0.05 * expected); Assert.Greater(rod.TensionN, rod.ReelTensionN); m.Dispose();
            }
            Assert.Greater(pulls[1], pulls[0]);
        }

        [Test]
        public void HeavierSinkersFallFasterAndLineSlowsThem()
        {
            double last = 0; foreach (double oz in new[] { 3.0, 6, 12 })
            {
                var sea = new TestSea { DepthM = 40 }; sea.Input.BrakeDial = 0.05f; var m = new TackleModule(sea); m.Equip(1, TackleSetup.JerseyDrift(oz)); m.Find(1).Assist = TackleAssist.NoTangles; sea.Run(m, 0.5); sea.Input.FreeSpool = 1; double early = 0, late = 0, t0 = sea.Now; sea.Run(m, 32, _ => { var r = m.Find(1); double y = r.Sinker.y, v = -r.NodeVelocity(0).y; if (y < -8 && early == 0) early = v; if (y < -36 && late == 0) late = v; });
                TestContext.Out.WriteLine($"{oz} oz: {early:F2} m/s at 8 m, {late:F2} m/s at 36 m"); Assert.Greater(early, last); Assert.Greater(early, late); Assert.That(early, Is.InRange(0.8, 4.0)); last = early; m.Dispose();
            }
        }

        [Test]
        public void SmallerTimeStepsGiveTheSameDrop()
        {
            var ends = new float3[2]; var pulls = new double[2]; for (int k = 0; k < 2; k++)
            {
                int cut = k == 0 ? 1 : 4; var sea = new TestSea { DepthM = 25, Flow = new float3(0.4f, 0, 0) }; sea.Input.BrakeDial = 0.3f; sea.Input.FreeSpool = 1; using var rod = new TackleSim(1, TackleSetup.JerseyDrift()); double t = 0;
                for (int n = 0; n < 60 * 25; n++) { rod.Sense(sea, sea, t); for (int s = 0; s < 4 * cut; s++) { rod.Step(t, 1f / (240 * cut), sea.Input, null, null, null); t += 1.0 / (240 * cut); } if (n == 60 * 22) sea.Input.FreeSpool = 0; }
                ends[k] = rod.Sinker; pulls[k] = rod.TensionN;
            }
            TestContext.Out.WriteLine($"sinker lands at {ends[0]} and {ends[1]}, pull {pulls[0]:F2} and {pulls[1]:F2} N"); Assert.Less(math.distance(ends[0], ends[1]), 0.3);
        }
    }

    /// <summary>What an angler would notice.</summary>
    public unsafe class TackleFishingTests
    {
        static TestSea Sea(float current = 0.4f) { var s = new TestSea { Flow = new float3(current, 0, 0) }; s.Input.BrakeDial = 0.3f; return s; }

        [Test]
        public void ARestingRigIsStill()
        {
            var sea = Sea(); var m = new TackleModule(sea); var rod = sea.Drop(m); sea.Run(m, 60); float3 at = rod.Sinker, bait = rod.Bait; double most = 0, shake = 0; sea.Run(m, 5, _ => { most = math.max(most, math.length(rod.NodeVelocity(0))); shake = math.max(shake, math.length(rod.NodeVelocity(CoreData.Hook))); });
            TestContext.Out.WriteLine($"fastest sinker {most * 1000:F3} mm/s, bait {shake * 1000:F3} mm/s, moved {math.distance(at, rod.Sinker) * 1000:F2} and {math.distance(bait, rod.Bait) * 1000:F2} mm"); m.Dispose(); Assert.Less(most, 0.002); Assert.Less(shake, 0.02);
        }

        [Test]
        public void ASteadyFishDoesNotShake()
        {
            foreach (float kg in new[] { 0.3f, 1f, 4f })
            {
                var sea = Sea(); var m = new TackleModule(sea); var rod = sea.Drop(m); var fish = new PullingFish { Position = rod.Bait, Kg = kg, Bed = -24.9f, Thrust = new float3(6 * kg, 0, 0) }; sea.Fish = fish; sea.Run(m, 15); double a = 0, b = 0, hi = 0, shake = 0; int n = 0; sea.Run(m, 5, _ => { double now = rod.TensionN; if (n++ > 1) shake = math.max(shake, math.abs(a - 0.5 * (now + b))); b = a; a = now; hi = math.max(hi, now); });
                TestContext.Out.WriteLine($"{kg} kg: {hi:F2} N on the line, jumps from one 60th to the next by at most {shake * 1000:F1} mN"); m.Dispose(); Assert.Less(shake, 0.01 * hi);
            }
        }

        [Test]
        public void FastReelingIsFastAndTheWorkingPaceIsSlow()
        {
            var sea = Sea(); var m = new TackleModule(sea); var rod = sea.Drop(m); sea.Input.CrankRpm = 70; sea.Run(m, 2); double slow = -rod.Raw->SpoolV; sea.Input.CrankRpm = 380; sea.Run(m, 2); double fast = -rod.Raw->SpoolV; sea.Run(m, 15); TestContext.Out.WriteLine($"{slow:F2} m/s at 70 turns a minute, {fast:F2} m/s at 380"); Assert.That(slow, Is.InRange(0.6, 0.85)); Assert.Greater(fast, 3.5); Assert.AreEqual(RigState.AtRod, rod.State); m.Dispose();
        }

        [Test]
        public void AFreeSpoolTanglesUnlessItIsBrakedThumbedOrAssisted()
        {
            bool Tangles(float dial, bool thumb, TackleAssist assist)
            {
                var sea = Sea(0); sea.Input.BrakeDial = dial; var m = new TackleModule(sea); m.Equip(1, TackleSetup.JerseyDrift()); var rod = m.Find(1); rod.Assist = assist; bool tangled = false; rod.Raised += (_, e) => tangled |= e == TackleEvent.Tangled; sea.Run(m, 0.5); sea.Input.FreeSpool = 1;
                sea.Run(m, 25, _ => { double y = rod.Sinker.y; sea.Input.ThumbPressure = thumb && (y < 0.4 && y > -4 || y < -24.2) ? 0.06f : 0; }); m.Dispose(); return tangled;
            }
            Assert.IsTrue(Tangles(0, false, 0), "no brake, no thumb"); Assert.IsFalse(Tangles(0.3f, false, 0), "side-plate knob"); Assert.IsFalse(Tangles(0, true, 0), "thumb at the splash and at the bottom"); Assert.IsFalse(Tangles(0, false, TackleAssist.NoTangles), "assist");
        }

        [Test]
        public void EachBottomFeelsDifferent()
        {
            double Feel(SubstrateId s)
            {
                // Plenty of line out, then dragged along at half a metre a second.
                var sea = Sea(0.1f); sea.Bottom = s; var m = new TackleModule(sea); var rod = sea.Drop(m, TackleSetup.JerseyDrift(8)); rod.Assist = TackleAssist.NoTangles; sea.Input.RodVelocity = new float3(-0.5f, 0, 0); sea.Input.FreeSpool = 1; sea.Input.BrakeDial = 0.2f;
                for (int i = 0, moving = 0; i < 5000 && moving < 240; i++) { sea.Input.RodButt.x -= 0.5f / 60; if (i == 1200) { sea.Input.FreeSpool = 0; rod.Raw->S0 = rod.Raw->S += 3; } if (i > 1200 && (moving > 0 || rod.Sinker.x < -1)) moving++; if (moving == 1) sea.TouchLog.All.Clear(); sea.Run(m, 1.0 / 60); }
                var t = sea.TouchLog.All.Select(x => (double)x.LineTensionN).ToArray(); double sum = 0; for (int i = 12; i < t.Length; i++) sum += math.abs(t[i] - 2 * t[i - 6] + t[i - 12]); m.Dispose(); return sum / t.Length * 1000;
            }
            double silt = Feel(SubstrateId.Silt), sand = Feel(SubstrateId.Sand), gravel = Feel(SubstrateId.Gravel); TestContext.Out.WriteLine($"tremble of the pull at the tip, mN: silt {silt:F2}, sand {sand:F2}, gravel {gravel:F2}"); Assert.Less(silt, sand); Assert.Less(sand, gravel);
        }

        [Test]
        public void ARigCatchesInAWreckAndAChangeOfAngleFreesIt()
        {
            int caught = 0, freed = 0, lost = 0; for (int lane = 0; lane < 8; lane++)
            {
                var sea = Sea(0); sea.BoxCentre = new float3(8, -24, 1.7f); sea.BoxHalf = new float3(10, 1.4f, 8); sea.Input.RodButt.z = lane * 0.57f - 2; var m = new TackleModule(sea); var rod = sea.Drop(m); bool c = false, f = false, l = false; rod.Raised += (_, e) => { c |= e == TackleEvent.Snagged; f |= c && e == TackleEvent.Freed; l |= e == TackleEvent.RigLost || e == TackleEvent.SinkerLost; };
                Assert.That(rod.Sinker.y, Is.InRange(-22.65f, -22.5f), "lands on the roof");
                sea.Input.RodVelocity = new float3(0.4f, 0, 0); for (int i = 0; i < 2100 && !c; i++) { sea.Input.RodButt.x += 0.4f / 60; sea.Run(m, 1.0 / 60); } if (c) { caught++; sea.Input.RodVelocity = new float3(-1f, 0, 0); for (int i = 0; i < 900 && !f && !l; i++) { sea.Input.RodButt.x -= 1f / 60; sea.Run(m, 1.0 / 60); } if (f) freed++; if (l) lost++; } m.Dispose();
            }
            TestContext.Out.WriteLine($"8 drifts over steel: {caught} caught, {freed} freed by pulling back, {lost} lost"); Assert.Greater(caught, 1); Assert.Greater(freed, 0);
        }

        [Test]
        public void AWedgedSinkerCostsTheSinkerAndNotTheRig()
        {
            var sea = Sea(0); var m = new TackleModule(sea); var rod = sea.Drop(m); rod.Raw->PinK[0] = 4000; rod.Raw->PinAt[0] = rod.Raw->X[0]; sea.Input.DragSetting = 1; bool sinker = false, rig = false; rod.Raised += (_, e) => { sinker |= e == TackleEvent.SinkerLost; rig |= e == TackleEvent.RigLost; };
            sea.Input.RodVelocity = new float3(0, 0, -2); for (int i = 0; i < 900 && !sinker && !rig; i++) { sea.Input.RodButt.z -= 2f / 60; sea.Run(m, 1.0 / 60); } Assert.IsTrue(sinker); Assert.IsFalse(rig); Assert.AreEqual(0, rod.Rig.SinkerMassKg); m.Dispose();
        }

        [Test]
        public void LineSawingOnSteelWearsThrough()
        {
            // The boat crosses to the far side of a steel box, so the line lies over its edge, and the fish works from side to side.
            double Worn(SubstrateId _, bool steel)
            {
                var sea = Sea(0); sea.Input.DragSetting = 0.4f; var m = new TackleModule(sea); var rod = sea.Drop(m); if (steel) { sea.BoxCentre = new float3(4, -16.5f, 1.7f); sea.BoxHalf = new float3(2, 8.5f, 12); }
                var fish = new PullingFish { Position = rod.Bait, Kg = 3, Bed = -24.8f }; fish.Pulls = t => new float3(-8, -10, 14 * (float)math.sin(t * 1.5)); sea.Fish = fish; double worst = 0; rod.Raised += (__, e) => { if (e == TackleEvent.RigLost) worst = 1; };
                sea.Input.RodVelocity = new float3(1.5f, 0, 0); for (int i = 0; i < 900; i++) { if (i == 600) sea.Input.RodVelocity = 0; if (i < 600) sea.Input.RodButt.x += 1.5f / 60; sea.Run(m, 1.0 / 60); worst = math.max(worst, rod.Wear); } m.Dispose(); return worst;
            }
            double open = Worn(SubstrateId.Sand, false), wreck = Worn(SubstrateId.Sand, true); TestContext.Out.WriteLine($"wear after the fight: open water {open:P1}, round a steel edge {wreck:P1}"); Assert.Less(open, 0.02); Assert.Greater(wreck, 0.1);
        }

        [Test]
        public void HighStickingBreaksARodThatAFairAngleSaves()
        {
            double Breaks(float degrees)
            {
                var s = TackleSetup.JerseyDrift(); s.Main.BreakN = 2000; s.Rig.Leader.BreakN = 2000; s.Reel.MaxDragN = 2000; var sea = Sea(0); sea.Input.DragSetting = 1; sea.Input.BrakeDial = 0.3f; var m = new TackleModule(sea); var rod = sea.Drop(m, s); rod.Assist = 0; sea.Input.RodRotation = TestSea.Raised(degrees); sea.Run(m, 1); sea.DepthM = 300;
                var fish = new PullingFish { Position = rod.Bait, Kg = 4 }; fish.Pulls = t => new float3(0, -(float)t * 12, 0); sea.Fish = fish; double at = 0; rod.Raised += (_, e) => { if (e == TackleEvent.RodBroke) at = rod.TensionN; }; sea.Run(m, 45, _ => { }); m.Dispose(); return at;
            }
            double high = Breaks(80), fair = Breaks(20), low = Breaks(-20); TestContext.Out.WriteLine($"blank breaks at {high:F0} N held at 80 degrees, {fair:F0} N at 20 degrees, {low:F0} N at 20 below level (0 = never within 540 N)"); Assert.Greater(high, 0); Assert.IsTrue(fair == 0 || fair > high * 1.15, "high sticking must be worse");
        }

        [Test]
        public void KeepingBottomNeedsTheLeadThatCaptainsUse()
        {
            // 75 ft of water. The Fisherman's New Jersey captains call 0.9 to 1.7 knots ideal, use 10 to 14 oz on running tides, and say that over 2 knots takes too much lead.
            bool Holds(double oz, double knots)
            {
                var sea = Sea(0); sea.DepthM = 23; var m = new TackleModule(sea); var rod = sea.Drop(m, TackleSetup.JerseyDrift(oz)); float v = (float)(knots * 0.5144); sea.Input.RodVelocity = new float3(v, 0, 0); int down = 0, n = 0; for (int i = 0; i < 45 * 60; i++) { sea.Input.RodButt.x += v / 60; sea.Run(m, 1.0 / 60); if (i > 30 * 60) { n++; if (rod.Sinker.y < -22.5f) down++; } } m.Dispose(); return down > n * 0.7;
            }
            var need = new double[3]; double[] drift = { 0.9, 1.7, 2.5 }; double[] leads = { 2, 4, 6, 8, 10, 14, 20 }; System.Threading.Tasks.Parallel.For(0, 3, k => { foreach (double oz in leads) if (Holds(oz, drift[k])) { need[k] = oz; break; } if (need[k] == 0) need[k] = 99; });
            TestContext.Out.WriteLine(string.Join(", ", drift.Select((d, i) => $"{d} knots: {need[i]} oz"))); Assert.Less(need[0], need[1]); Assert.That(need[1], Is.InRange(6, 14)); Assert.GreaterOrEqual(need[2], 14);
        }
    }

    /// <summary>Rough handling. Every step must reach its answer, or a line could snap from a number and not from a pull.</summary>
    public unsafe class TackleSolverTests
    {
        [Test]
        public void WhippingJiggingAndHeavingAlwaysSolve()
        {
            var sea = new TestSea { Flow = new float3(0.4f, 0, 0) }; sea.Input.BrakeDial = 0.3f; var m = new TackleModule(sea); var rod = sea.Drop(m); int bad = 0, n = 0, most = 0; double peak = 0;
            void Look(double _) { n++; if (rod.Raw->Residual > 1e-6) bad++; most = math.max(most, rod.Iterations); for (int i = CoreData.Hook; i < rod.LineNodes; i++) peak = math.max(peak, rod.SegmentPull(i)); }
            for (int k = 0; k < 6; k++) { sea.Input.RodRotation = TestSea.Raised(k % 2 == 0 ? 80 : 10); sea.Run(m, 1, Look); }
            for (int k = 0; k < 300; k++) { double t = k / 60.0; sea.Input.RodRotation = TestSea.Raised(40 + 30 * (float)math.sin(t * 9)); sea.Input.RodAngularVelocity = new float3(-math.radians(270) * (float)math.cos(t * 9), 0, 0); sea.Run(m, 1 / 60.0, Look); }
            sea.Input.RodAngularVelocity = 0; for (int k = 0; k < 300; k++) { sea.Input.RodButt.y = 2 + 0.8f * (float)math.sin(k / 60.0 * 2); sea.Run(m, 1 / 60.0, Look); } sea.Input.CrankRpm = 380; sea.Run(m, 16, Look);
            TestContext.Out.WriteLine($"{n} ticks, {bad} unsolved, at most {most} rounds, hardest pull {peak:F0} N"); var state = rod.State; m.Dispose(); Assert.AreEqual(0, bad); Assert.AreEqual(RigState.AtRod, state); Assert.Less(peak, 90);
        }

        /// <summary>A subway car's wall is 5.5 cm thick. Line that is dragged over its top has to lie on it, not cut through it.</summary>
        [Test]
        public void LineLiesOnAThinWallInsteadOfPassingThroughIt([Values] bool light)
        {
            var sea = new TestSea { DepthM = 25, Flow = new float3(0.13f, 0, 0), BoxCentre = new float3(5, -22, 1.3f), BoxHalf = new float3(0.0275f, 3, 30) }; sea.Input.BrakeDial = 0.3f; sea.Input.RodRotation = TestSea.Raised(20); var m = new TackleModule(sea); var rod = sea.Drop(m, TackleSetup.JerseyDrift(20), light: light); ISolidField wall = sea;
            int touching = 0, through = 0, bad = 0; double deepest = 0, t = 0;
            for (int i = 0; i < 80 * 60; i++)
            {
                t += 1 / 60.0; sea.Input.RodButt = new float3(0.4f * (float)t, 2 + 0.35f * (float)math.sin(t * 2.1), 0); sea.Input.RodVelocity = new float3(0.4f, 0.735f * (float)math.cos(t * 2.1), 0); sea.Run(m, 1 / 60.0, _ => { if (rod.Raw->Residual > 1e-6) bad++; }); if (rod.State != RigState.Out) break; double worst = 1; bool touch = false;
                for (int j = CoreData.Hook; j < rod.LineNodes - 1; j++) { double3 a = rod.Node(j), b = rod.Node(j + 1); touch |= rod.Raw->MidForce[j] > 0; int n = (int)(math.distance(a, b) / 0.01) + 1; for (int q = 0; q <= n; q++) worst = math.min(worst, wall.Sample((float3)math.lerp(a, b, q / (double)n)).Distance); }
                if (touch) touching++; if (worst < -0.004) through++; deepest = math.min(deepest, worst);
            }
            TestContext.Out.WriteLine($"line on the wall in {touching} ticks, in the steel in {through}, deepest {-deepest * 1000:F1} mm, {bad} unsolved"); m.Dispose(); Assert.Greater(touching, 200); Assert.Less(through, touching / 50.0); Assert.AreEqual(0, bad);
        }

        /// <summary>
        /// A hooked fish tears round a steel edge at 2.4 m/s with a slack leader behind it. The leader stops it with a jerk, and that jerk has to come from the fish, not from line that sank into the steel and is thrown out again.
        /// Over 96 such fights the hardest pull was 66 N on average, with 4 pieces of leader as with 16. Before the fix it was 111 N, and 19 leaders parted.
        /// </summary>
        [Test]
        public void ALeaderDraggedFastPastSteelGetsNoFalseJolts([Values(0.0275f, 0.3f)] float half)
        {
            double sum = 0, most = 0, wear = 0; int bad = 0, touched = 0; const int fights = 6;
            for (int k = 0; k < fights; k++)
            {
                var sea = new TestSea { DepthM = 25, Flow = new float3(0.13f, 0, 0) }; sea.Input.BrakeDial = 0.3f; sea.Input.DragSetting = 0.28f; var m = new TackleModule(sea); var rod = sea.Drop(m); sea.BoxCentre = (float3)rod.Bait; sea.BoxCentre.x += 1.2f; sea.BoxCentre.y = -24.2f; sea.BoxHalf = new float3(half, 0.8f, 3);
                var fish = new PullingFish { Wall = sea, Position = (float3)rod.Bait, Kg = 1, Bed = -24.8f }; var rng = new System.Random(k); float3 goal = default, top = sea.BoxCentre + new float3(0, 0.8f, 0); double next = 0, peak = 0; bool lost = false; rod.Raised += (_, e) => lost |= e == TackleEvent.RigLost;
                fish.Pulls = t => { if (t > next) { next = t + 0.5; double a = rng.NextDouble() * 2 * math.PI_DBL; goal = top + new float3((float)math.cos(a) * 0.7f, (float)math.sin(a) * 0.5f, (float)(rng.NextDouble() - 0.5) * 1.5f); } return math.normalizesafe(goal - fish.Position) * 25; };
                sea.Fish = fish; sea.Run(m, 20, _ => { double pull = 0; bool on = false; for (int j = CoreData.Hook; j < CoreData.Swivel; j++) { pull = math.max(pull, rod.SegmentPull(j)); on |= rod.Raw->MidForce[j] > 0.2; } peak = math.max(peak, pull); if (on) touched++; if (rod.Raw->Residual > 1e-6) bad++; });
                wear = math.max(wear, rod.Wear); m.Dispose(); Assert.IsFalse(lost, $"fight {k} parted a leader worn {wear:P0}"); sum += peak; most = math.max(most, peak);
            }
            TestContext.Out.WriteLine($"leader on steel in {touched} ticks, peak {sum / fights:F0} N on average, {most:F0} N at most, worn {wear:P0}, {bad} unsolved"); Assert.Greater(touched, 300); Assert.Less(sum / fights, 80); Assert.Less(most, 140); Assert.AreEqual(0, bad);
        }

        sealed class ManyRods : ITackleContext, IAnglerSource
        {
            public TestSea Sea; public readonly Dictionary<uint, AnglerControlInput> Hands = new Dictionary<uint, AnglerControlInput>(); public readonly Dictionary<uint, PullingFish> Fish = new Dictionary<uint, PullingFish>();
            public WeatherSample Weather => Sea.Weather; public IWaterField Water => Sea; public ISurfaceField Surface => Sea; public ISolidField Solids => Sea; public WorldSession Session => Sea.Session; public IAnglerSource Anglers => this; public int CopyBoats(Span<BoatState> into) => 0;
            public bool TryGetInput(uint a, out AnglerControlInput i) => Hands.TryGetValue(a, out i); public bool TryGetHookedFish(uint a, out IHookedFishBody f) { bool y = Fish.TryGetValue(a, out var p); f = p; return y; }
            public IEventSink<AcousticImpulseEvent> Sounds => Sea.Sounds; public IEventSink<OdorPuffEmit> Odors => Sea.Odors; public IEventSink<TactileTelemetryFrame> Touch => Sea.Touch; public int CopySeats(Span<AnglerSeat> into) => 0; public bool TryGetPose(uint a, out AnglerPose p) { p = default; return false; }
        }

        /// <summary>One full rod and eight light ones on a rocking boat, some with fish: with helper threads every position, sound and event comes out the same to the last bit, and in the same order.</summary>
        [Test]
        public void HelperThreadsChangeNothing()
        {
            int steel = 0;
            string Play(int helpers)
            {
                var log = new System.Text.StringBuilder(); var c = new ManyRods { Sea = new TestSea { DepthM = 20, Flow = new float3(0.3f, 0, 0.1f), Bottom = SubstrateId.Gravel, BoxCentre = new float3(4, -18, 60), BoxHalf = new float3(0.0275f, 2, 80) } }; var m = new TackleModule(c, helpers);
                for (uint a = 0; a < 9; a++) { m.Equip(a, TackleSetup.JerseyDrift(6), a != 4); uint id = a; m.Find(a).Raised += (r, e) => log.Append(id).Append(e).Append(' '); c.Hands[a] = new AnglerControlInput { RodButt = new float3(0, 2, a * 15), RodRotation = TestSea.Raised(30), DragSetting = 0.3f, BrakeDial = 0.3f, FreeSpool = 1 }; }
                for (int i = 0; i < 40 * 60; i++)
                {
                    for (uint a = 0; a < 9; a++)
                    {
                        double t = i / 60.0 + a; var h = c.Hands[a]; h.RodButt.y = 2 + 0.35f * (float)math.sin(t * 2.1); h.RodButt.x = 0.2f * i / 60f; h.RodVelocity = new float3(0.2f, 0.735f * (float)math.cos(t * 2.1), 0); if (m.Find(a).OnBottom) h.FreeSpool = 0; if (i > 1900) h.CrankRpm = 300; c.Hands[a] = h;
                        if (i == 1300 && a % 3 == 1) c.Fish[a] = new PullingFish { Position = m.Find(a).Bait, Kg = 2, Bed = -20, Pulls = s => new float3(12 * (float)math.sin(s), 8, 5) }; if (i == 1700 && a == 7) m.Find(a).ResetLine();
                    }
                    c.Sea.Run(m, 1 / 60.0); for (uint a = 0; a < 9; a++) { var r = m.Find(a); for (int j = CoreData.Hook; j < r.LineNodes - 1; j++) if (r.Raw->MidForce[j] > 0) { steel++; log.Append(r.Raw->MidForce[j].ToString("R")).Append(' '); break; } }
                }
                foreach (var s in c.Sea.SoundLog.All) log.Append(s.Time.ToString("R")).Append(',').Append(s.SplDb.ToString("R")).Append(' '); foreach (var s in c.Sea.TouchLog.All) log.Append(s.LineTensionN.ToString("R")).Append(' ');
                for (uint a = 0; a < 9; a++) { var r = m.Find(a); for (int i = 0; i < r.LineNodes; i++) { double3 p = r.Node(i); log.Append(p.x.ToString("R")).Append(p.y.ToString("R")).Append(p.z.ToString("R")); } } m.Dispose(); return log.ToString();
            }
            string alone = Play(0), shared = Play(3); Assert.Greater(alone.Length, 100000); StringAssert.Contains("Bottom", alone); Assert.Greater(steel, 1000, "the rods have to work on steel too"); Assert.IsTrue(alone == shared, "helper threads changed the outcome"); TestContext.Out.WriteLine($"{alone.Length} characters of positions, sounds and events, all the same, with line on steel {steel / 2} times");
        }

        /// <summary>The crew hands out every piece of work exactly once, also when the helpers have gone to sleep in between, and brings errors back to the caller.</summary>
        [Test]
        public void ACrewDoesEveryPieceOnce()
        {
            using (var crew = new RodCrew(3))
            {
                var hits = new int[40]; Action<int> hit = i => System.Threading.Interlocked.Increment(ref hits[i]);
                for (int round = 0; round < 60000; round++) { int n = 1 + round * 7 % 40; Array.Clear(hits, 0, 40); crew.Run(n, hit); for (int i = 0; i < 40; i++) if (hits[i] != (i < n ? 1 : 0)) Assert.Fail($"round {round}: piece {i} of {n} done {hits[i]} times"); if (round % 3000 == 0) System.Threading.Thread.Sleep(3); }
                Assert.Throws<InvalidOperationException>(() => crew.Run(8, i => { if (i == 5) throw new InvalidOperationException(); })); Array.Clear(hits, 0, 40); crew.Run(8, hit); Assert.AreEqual(8, hits.Sum());
            }
        }

        /// <summary>Teeth at a steady 5 N m a second: fluorocarbon of 0.5 mm parts after about three seconds, one of 1 mm lasts four times as long, and wire outlasts the fight. No fish on, no bites.</summary>
        [Test]
        public void TeethCutTheLeaderByItsMaterialAndThickness()
        {
            double Cut(LineSpec leader, bool pulls = true)
            {
                var sea = new TestSea { DepthM = 20, Flow = new float3(0.2f, 0, 0) }; sea.Input.BrakeDial = 0.3f; var setup = TackleSetup.JerseyDrift(); if (leader != null) setup.Rig.Leader = leader; var m = new TackleModule(sea); var rod = sea.Drop(m, setup); m.Teeth(1, 1000); m.Teeth(99, 5); Assert.AreEqual(0, rod.Bitten, "nothing bites without a fish"); int lost = 0, bad = 0; rod.Raised += (_, e) => { if (e == TackleEvent.RigLost) lost++; };
                sea.Fish = new PullingFish { Position = rod.Bait, Kg = 3, Bed = -20, Thrust = pulls ? new float3(20, 0, 0) : 0 }; sea.Run(m, 0.5); Assert.IsTrue(rod.HasFish); m.Teeth(1, -5); m.Teeth(1, float.NaN); Assert.AreEqual(0, rod.Bitten); double start = sea.Now, cut = 0; sea.Run(m, 30, _ => { if (rod.State == RigState.Out) { m.Teeth(1, 5f / 60); cut = sea.Now - start; } if (rod.Raw->Residual > 1e-6) bad++; });
                Assert.AreEqual(0, bad); bool gone = rod.State != RigState.Out; Assert.AreEqual(gone ? 1 : 0, lost); if (gone) { rod.ResetLine(); Assert.AreEqual(0, rod.Bitten, "a new rig is whole"); } m.Dispose(); return gone ? cut : double.PositiveInfinity;
            }
            LineSpec Fluoro(double mm) => new LineSpec { Kind = LineKind.Fluorocarbon, Diameter = mm / 1000, BreakN = 176 * mm * mm * 4, StretchAtBreak = 0.14, AbrasionResistance = 0.95, KnotStrength = 0.9 };
            double thin = Cut(null), slack = Cut(null, false), thick = Cut(Fluoro(1)), wire = Cut(LineSpec.WireLeader); TestContext.Out.WriteLine($"cut after {thin:F1} s, {slack:F1} s without a pull, {thick:F1} s at twice the thickness, wire {wire:F1} s");
            Assert.That(thin, Is.InRange(1.8, 3.1)); Assert.That(slack, Is.InRange(thin, 3.2)); Assert.That(thick / thin, Is.InRange(3.5, 4.6)); Assert.IsTrue(double.IsPositiveInfinity(wire));
        }

        /// <summary>The wire leader of the shop is 45 cm of stiff, heavy line. Lying still, drifting and with a pulling fish on, every step has to find its answer, and the wire must not jerk.</summary>
        [Test]
        public void TheShortWireLeaderOfTheShopStaysCalm()
        {
            var sea = new TestSea { DepthM = 20, Flow = new float3(0.3f, 0, 0) }; sea.Input.BrakeDial = 0.3f; var setup = TackleSetup.JerseyDrift(); setup.Rig.Leader = LineSpec.WireLeader; setup.Rig.LeaderLength = .45; var m = new TackleModule(sea); var rod = sea.Drop(m, setup); int bad = 0, lost = 0; double idle = 0, fight = 0; rod.Raised += (_, e) => { if (e == TackleEvent.RigLost) lost++; };
            sea.Run(m, 20, _ => { if (rod.Raw->Residual > 1e-6) bad++; idle = math.max(idle, rod.SegmentPull(CoreData.Hook)); }); sea.Fish = new PullingFish { Position = rod.Bait, Kg = 3, Bed = -20, Thrust = new float3(20, 0, 0) }; sea.Run(m, 20, _ => { if (rod.Raw->Residual > 1e-6) bad++; fight = math.max(fight, rod.SegmentPull(CoreData.Hook)); });
            TestContext.Out.WriteLine($"hardest pull on the wire {idle:F1} N without a fish, {fight:F1} N with one"); Assert.IsTrue(rod.HasFish); Assert.AreEqual(0, bad); Assert.AreEqual(0, lost); Assert.Less(idle, 30); Assert.Less(fight, 90); m.Dispose();
        }

        /// <summary>A line that is reset or lost with a fish on leaves the fish behind, even while the fish's side still offers it. The next cast starts clean, and a new fish can bite.</summary>
        [Test]
        public void AResetLineLeavesItsFishBehind([Values] bool lost)
        {
            var sea = new TestSea { DepthM = 20, Flow = new float3(0.2f, 0, 0) }; sea.Input.BrakeDial = 0.3f; var m = new TackleModule(sea); var rod = sea.Drop(m); var fish = new PullingFish { Position = rod.Bait, Kg = 3, Bed = -20, Thrust = new float3(20, 0, 0) }; sea.Fish = fish; sea.Run(m, 3); Assert.IsTrue(rod.HasFish); uint cast = rod.CastId; int steps = fish.Steps;
            if (lost) { sea.Input.DragSetting = 1; fish.Thrust = new float3(400, -200, 0); sea.Run(m, 6); Assert.AreEqual(RigState.Lost, rod.State); sea.Input.DragSetting = 0.3f; steps = fish.Steps; sea.Run(m, 0.5); Assert.AreEqual(steps, fish.Steps); }
            sea.Input.FreeSpool = 1; rod.ResetLine(); Assert.IsTrue(m.TryGetLure(1, out var closed)); Assert.AreEqual(0, closed.CastOpen); double peak = 0; int bad = 0;
            sea.Run(m, 15, _ => { if (rod.Raw->Residual > 1e-6) bad++; for (int i = CoreData.Hook; i < rod.LineNodes; i++) peak = math.max(peak, rod.SegmentPull(i)); });
            Assert.AreEqual(cast + 1, rod.CastId); Assert.IsFalse(rod.HasFish); Assert.AreEqual(steps, fish.Steps, "the old fish is left alone"); if (!lost) Assert.IsFalse(rod.RodBroken); Assert.AreEqual(0, bad); Assert.Less(peak, 60);
            sea.Fish = null; sea.Run(m, 0.1); sea.Fish = new PullingFish { Position = rod.Bait, Kg = 1, Bed = -20 }; sea.Run(m, 0.5); Assert.IsTrue(rod.HasFish, "a new fish can bite"); TestContext.Out.WriteLine($"hardest pull on the next cast {peak:F0} N"); m.Dispose();
        }

        /// <summary>Drift fishing on a rocking boat drags the sinker, lifts it and drops it again. Every step needs an answer, on every kind of bottom, and in few rounds.</summary>
        [Test]
        public void ARockingBoatNeverLeavesAStepUnsolved([Values(SubstrateId.Sand, SubstrateId.Gravel, SubstrateId.ArtificialReef)] SubstrateId bottom, [Values] bool light)
        {
            int bad = 0, n = 0, most = 0; double sum = 0;
            foreach (var swell in new[] { new float2(0.35f, 2.1f), new float2(0.8f, 1.05f) })
            {
                var sea = new TestSea { DepthM = 40, Flow = new float3(0.35f, 0, 0.1f), Bottom = bottom }; sea.Input.BrakeDial = 0.3f; sea.Input.RodRotation = TestSea.Raised(30); var m = new TackleModule(sea); var rod = sea.Drop(m, light: light); sea.Run(m, 5); double start = sea.Now;
                for (int i = 0; i < 20 * 60; i++)
                {
                    double t = sea.Now - start; sea.Input.RodButt.y = 2 + swell.x * (float)math.sin(t * swell.y); sea.Input.RodVelocity = new float3(0, swell.x * swell.y * (float)math.cos(t * swell.y), 0); m.Step(SimLoops.Meso, sea.Now, 1f / 60);
                    for (int k = 0; k < 4; k++) { m.Step(SimLoops.Micro, sea.Now, 1f / 240); sea.Now += 1.0 / 240; n++; sum += rod.Iterations; most = math.max(most, rod.Iterations); if (rod.Raw->Residual > 1e-6) bad++; }
                }
                m.Dispose();
            }
            TestContext.Out.WriteLine($"{n} steps, {bad} unsolved, {sum / n:F1} rounds on average, at most {most}"); Assert.AreEqual(0, bad); Assert.Less(sum / n, 7);
        }
    }

    /// <summary>The rules that hold the parts of ADR-001 together.</summary>
    public unsafe class TackleContractTests
    {
        [Test]
        public void TheCastNumberCountsLettingGoAndNothingElse()
        {
            var sea = new TestSea { DepthM = 10 }; sea.Input.BrakeDial = 0.3f; var m = new TackleModule(sea); m.Equip(1, TackleSetup.JerseyDrift()); sea.Run(m, 0.5); LureTelemetryState Lure() { m.TryGetLure(1, out var l); return l; }
            Assert.AreEqual(0, Lure().CastId); Assert.AreEqual(0, Lure().CastOpen); sea.Input.FreeSpool = 1; sea.Run(m, 0.2); Assert.AreEqual(1, Lure().CastId); Assert.AreEqual(1, Lure().CastOpen); sea.Run(m, 10); sea.Input.FreeSpool = 0; sea.Input.CrankRpm = 200;
            sea.Run(m, 2); sea.Input.CrankRpm = 0; sea.Input.FreeSpool = 1; sea.Run(m, 3); Assert.AreEqual(1, Lure().CastId, "dropping back is the same cast"); sea.Input.FreeSpool = 0; sea.Input.CrankRpm = 380; sea.Run(m, 12); Assert.AreEqual(0, Lure().CastOpen); sea.Input.CrankRpm = 0; sea.Input.FreeSpool = 1; sea.Run(m, 2); Assert.AreEqual(2, Lure().CastId); m.Find(1).ResetLine(); sea.Input.FreeSpool = 0; sea.Run(m, 0.1); Assert.AreEqual(0, Lure().CastOpen); Assert.AreEqual(2, Lure().CastId); m.Dispose();
        }

        [Test]
        public void ANewWorldStartsClean()
        {
            var sea = new TestSea(); sea.Input.BrakeDial = 0.3f; var m = new TackleModule(sea); var rod = sea.Drop(m); Assert.AreEqual(1, rod.CastId); sea.World = 2; sea.Now -= 5000; sea.Input.RodButt = new float3(400, 3, -90); sea.Run(m, 0.1); m.TryGetLure(1, out var l);
            Assert.AreEqual(0, rod.CastId); Assert.AreEqual(RigState.AtRod, rod.State); Assert.Less(math.distance(l.Position, new float3(400, 3, -88)), 3); Assert.AreEqual(sea.Now, l.Time, 0.05); m.Dispose();
        }

        [Test]
        public void OnlyTheAnglersOwnPcRunsTheFight()
        {
            // Player 1 fishes; player 0 hosts. The same seats on both PCs, and the hooked fish has been handed to player 1.
            var seats = new[] { new AnglerSeat { AnglerId = 1, Player = 1, BoatId = 2 }, new AnglerSeat { AnglerId = 9, Player = 0, BoatId = uint.MaxValue } }; var host = new TestSea { Me = 0 }; var guest = new TestSea { Me = 1 }; host.Seats.AddRange(seats); guest.Seats.AddRange(seats); foreach (var s in new[] { host, guest }) s.Input.BrakeDial = 0.3f;
            var mh = new TackleModule(host); var mg = new TackleModule(guest); mh.Equip(1, TackleSetup.JerseyDrift()); mg.Equip(9, TackleSetup.JerseyDrift()); var rod = guest.Drop(mg); var fish = new PullingFish { Position = rod.Bait, Contact = HookContact.Mouthed, Thrust = new float3(3, 0, 0) }; guest.Fish = fish; host.Fish = new PullingFish(); guest.Run(mg, 1); host.Run(mh, 1);
            Assert.AreEqual(240, fish.Steps, "240 steps a second on the angler's PC"); Assert.AreEqual(0, ((PullingFish)host.Fish).Steps, "none on the host"); Assert.AreEqual(0, mg.Find(9).CastId, "and the host's angler isn't run here"); Assert.IsTrue(mg.TryGetFight(1, out var f) && f.Fish.FishId == 7); mh.Dispose(); mg.Dispose();
        }

        [Test]
        public void TheSameHandsAlwaysGiveTheSameFight()
        {
            string Once() { var sea = new TestSea { Bottom = SubstrateId.Cobble, Flow = new float3(0.5f, 0, 0.1f) }; sea.Input.BrakeDial = 0.3f; var m = new TackleModule(sea); var rod = sea.Drop(m); sea.Input.RodVelocity = new float3(0.5f, 0, 0); for (int i = 0; i < 1200; i++) { sea.Input.RodButt.x += 0.5f / 60; sea.Run(m, 1.0 / 60); } string s = $"{rod.Sinker} {rod.Bait} {rod.TensionN:R} {rod.Wear:R}"; m.Dispose(); return s; }
            Assert.AreEqual(Once(), Once());
        }

        [Test]
        public void ReadoutsMakeSense()
        {
            var sea = new TestSea { Flow = new float3(0.4f, 0, 0) }; sea.Input.BrakeDial = 0.3f; var m = new TackleModule(sea); var rod = sea.Drop(m); sea.Run(m, 5); var pts = new LineCurvePoint[256]; int n = m.WriteLine(1, pts); Assert.Greater(n, 20); for (int i = 0; i < n; i++) { Assert.IsTrue(math.all(math.isfinite(pts[i].Position))); Assert.Less(math.distance(pts[i].Position, pts[i].PrevPosition), 0.2f); if (i > 0 && pts[i].Opacity > 0 && pts[i - 1].Opacity > 0) Assert.Less(math.distance(pts[i].Position, pts[i - 1].Position), 3f); }
            var proxies = new AcousticSceneProxy[8]; Assert.AreEqual(3, m.WriteProxies(proxies)); Assert.AreEqual(ProxyShape.Ellipsoid, proxies[0].MeshId); Assert.That(proxies[0].ImpedanceMRayl, Is.InRange(24, 26)); Assert.AreEqual(3, m.WriteInstances(new RenderInstance[8]));
            Assert.IsTrue(sea.SoundLog.All.Any(s => s.Type == ImpulseType.Splashdown)); Assert.IsTrue(sea.SoundLog.All.Any(s => s.Type == ImpulseType.BottomKnock)); foreach (var s in sea.SoundLog.All) Assert.That(s.SplDb, Is.InRange(60, 180)); Assert.Greater(sea.OdorLog.All.Count, 40); Assert.That(sea.OdorLog.All.Last().Concentration, Is.InRange(0.9f, 1f)); m.TryGetLure(1, out var l); Assert.AreEqual(1, l.InWater); Assert.Greater(l.WobbleHz, 0); Assert.Less(l.LineVisibilityIndex, rod.Setup.Main.Visibility); m.Dispose();
        }

        [Test]
        public void LightRodsAgreeWithFullOnes()
        {
            var at = new float3[2]; var pull = new double[2]; for (int k = 0; k < 2; k++) { var sea = new TestSea { Flow = new float3(0.4f, 0, 0) }; sea.Input.BrakeDial = 0.3f; var m = new TackleModule(sea); var rod = sea.Drop(m, light: k == 1); sea.Run(m, 20); at[k] = rod.Sinker; pull[k] = rod.TensionN; m.Dispose(); }
            TestContext.Out.WriteLine($"full lands at {at[0]} with {pull[0]:F2} N, light at {at[1]} with {pull[1]:F2} N"); Assert.Less(math.distance(at[0], at[1]), 1.5f); Assert.AreEqual(pull[0], pull[1], 0.4);
        }
    }
}
