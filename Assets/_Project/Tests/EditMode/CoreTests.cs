using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Leviathan.Core;
using Leviathan.Net;
using NUnit.Framework;
using UnityEngine;

namespace Leviathan.Tests
{
    public static class TestWorld
    {
        public static Bathymetry Bowl(float depth = 20f, float size = 512f) => Bathymetry.FromFunction(129, size, (x, z) => { float r = Mathf.Sqrt(x * x + z * z); return Mathf.Max(-depth, (r - size * 0.4f) * 0.25f); });
        public static Ecosystem Eco(SectorId s = SectorId.AlpineLake, float depth = 20f, float pop = 1f, ulong seed = 5) => new(s, Bowl(depth), new Hydrology(s), seed, 1, pop);
        public static FishingSession Session(Ecosystem e, Loadout? g = null) => new(1, "Tester", e, g ?? Loadout.Starter, 42);
        public static AnglerInput In(bool cast = false, bool strike = false) => new() { Cast = cast, Strike = strike, Aim = Vector3.forward, Butt = new Vector3(0, 1.8f, 0), RodLift = 0.5f };
        public static WorldServer Server(float pop = 0.2f) => new(id => Bowl(id == SectorId.NordicFjord ? 120 : 20, id == SectorId.NordicFjord ? 2048 : 512), 77, 7.7f, pop);
    }

    public class CastTests
    {
        [Test] public void VacuumRangeMatchesTheClosedForm()
        {
            Vector3 p = Vector3.zero, v = new(0, 10, 10); float t = 0; while (p.y >= 0) { CastBallistics.Step(ref p, ref v, Vector3.zero, 0, 0.0005f); t += 0.0005f; }
            Assert.That(p.z, Is.EqualTo(2 * 10 * 10 / 9.81f).Within(0.05f));
        }
        [Test] public void DragShortensAndTailwindLengthensACast()
        {
            float Range(float k, float wind) { Vector3 p = Vector3.up, v = new(0, 14, 18); while (p.y > 0) CastBallistics.Step(ref p, ref v, new Vector3(0, 0, wind), k, 0.002f); return p.z; }
            Assert.Less(Range(0.02f, 0), Range(0, 0)); Assert.Greater(Range(0.02f, 8), Range(0.02f, 0)); Assert.Less(Range(0.02f, -8), Range(0.02f, 0));
        }
        [Test] public void MorePowerCastsFurtherAndTheLureLandsInTheWater()
        {
            float Cast(int hold) { var s = TestWorld.Session(TestWorld.Eco(pop: 0.02f)); for (int i = 0; i < hold; i++) s.Step(1 / 60f, TestWorld.In(true)); for (int i = 0; i < 900 && s.State != AnglerState.LureInWater; i++) s.Step(1 / 60f, TestWorld.In()); Assert.AreEqual(AnglerState.LureInWater, s.State); Assert.IsTrue(s.LureWet); return new Vector2(s.LurePos.x, s.LurePos.z).magnitude; }
            float weak = Cast(15), full = Cast(90); Assert.Greater(full, weak * 1.8f); Assert.That(full, Is.InRange(20f, 90f));
        }
    }

    public class LineAndRodTests
    {
        [Test] public void SlackLineSagsAndTautLineIsStraight()
        {
            var l = new VerletLine(32, TackleCatalog.Lines[0]); Vector3 a = new(0, 3, 0), b = new(0, 3, 10); l.Reset(a, b);
            for (int i = 0; i < 600; i++) l.Step(1 / 60f, a, b, 11f, Vector3.zero, Vector3.zero); float sag = 3 - l.P.Min(p => p.y); Assert.That(sag, Is.InRange(1.4f, 2.6f));
            for (int i = 0; i < 300; i++) l.Step(1 / 60f, a, b, 9.95f, Vector3.zero, Vector3.zero); Assert.Less(3 - l.P.Min(p => p.y), 0.12f);
        }
        [Test] public void WindBowsTheLineDownwind()
        {
            var l = new VerletLine(24, TackleCatalog.Lines[0]); Vector3 a = new(0, 6, 0), b = new(0, 6, 10); l.Reset(a, b); for (int i = 0; i < 400; i++) l.Step(1 / 60f, a, b, 10.8f, new Vector3(9, 0, 0), Vector3.zero); Assert.Greater(l.P[12].x, 0.5f);
        }
        [Test] public void CatenaryFormulaMatchesTheShallowLimit() { float w = 0.01f, L = 20, T = 5; Assert.That(VerletLine.CatenarySag(w, L, T), Is.EqualTo(w * L * L / (8 * T)).Within(1e-3f)); }
        [Test] public void AbrasionWeakensBraidFasterThanFluoro()
        {
            var braid = new VerletLine(8, TackleCatalog.Lines[1]); var fluoro = new VerletLine(8, TackleCatalog.Lines[2]); braid.AddAbrasion(0.3f); fluoro.AddAbrasion(0.3f);
            Assert.Greater(braid.Wear, fluoro.Wear * 2); Assert.Less(braid.EffectiveBreakN, TackleCatalog.Lines[1].BreakKg * 9.81f);
        }
        [Test] public void MonoStretchesMoreThanBraid() => Assert.Greater(TackleCatalog.Lines[0].StretchPercent, TackleCatalog.Lines[1].StretchPercent * 4);

        [Test] public void RodBendsMoreWithLoadAndLessWithStiffness()
        {
            var medium = TackleCatalog.Rods[1]; var boat = TackleCatalog.Rods[3]; float d5 = RodFlex.Deflection(medium, 5), d20 = RodFlex.Deflection(medium, 20); Assert.Greater(d5, 0.02f); Assert.Greater(d20, d5 * 1.5f); Assert.Less(RodFlex.Deflection(boat, 20), d20 * 0.6f);
        }
        [Test] public void RodKeepsItsLengthAndBendsMostNearTheTip()
        {
            var r = TackleCatalog.Rods[1]; var p = new Vector3[RodFlex.Segments + 1]; RodFlex.Solve(r, Vector3.zero, Vector3.up, Vector3.right * 15, p); float len = 0; for (int i = 0; i < RodFlex.Segments; i++) len += Vector3.Distance(p[i], p[i + 1]); Assert.That(len, Is.EqualTo(r.Length).Within(0.01f));
            float butt = Vector3.Angle(p[1] - p[0], p[RodFlex.Segments / 2] - p[RodFlex.Segments / 2 - 1]), tip = Vector3.Angle(p[RodFlex.Segments / 2] - p[RodFlex.Segments / 2 - 1], p[RodFlex.Segments] - p[RodFlex.Segments - 1]); Assert.Greater(tip, butt);
        }
    }

    public class FightTests
    {
        static (FishingSession s, Fish f, Ecosystem e) Hook(SpeciesId id, float kg, Loadout g, float dist = 25)
        {
            var e = TestWorld.Eco(id is SpeciesId.GiantFjordCod or SpeciesId.AtlanticHalibut or SpeciesId.Leviathan ? SectorId.NordicFjord : SectorId.AlpineLake, 40, 0.01f); var s = TestWorld.Session(e, g); s.Step(1 / 60f, TestWorld.In()); var f = e.Spawn(Species.Get(id), new FishGenome { Growth = 1, Metabolism = 1, Vigour = 1, Boldness = 0.5f }, kg); f.Pos = new Vector3(0, -3, dist); s.ForceHook(f, Vector3.Distance(s.RodTip, f.Pos)); return (s, f, e);
        }

        [Test] public void DragCapsTensionAndPaysOutLine()
        {
            var (s, f, e) = Hook(SpeciesId.ChinookSalmon, 18, new Loadout(2, 1, 1, 2)); for (int i = 0; i < 40; i++) s.Step(1 / 60f, new AnglerInput { Aim = Vector3.forward, Butt = Vector3.up * 1.8f, DragDelta = -1 }); float start = s.LineOut, slip = 0, max = 0;
            for (int i = 0; i < 900 && s.State == AnglerState.Fighting; i++) { s.Step(1 / 60f, TestWorld.In()); slip = Mathf.Max(slip, s.DragSlip); max = Mathf.Max(max, s.TensionN); }
            Assert.Greater(slip, 0.1f); Assert.LessOrEqual(max, s.DragN * 1.15f + 1); Assert.Greater(s.LineOut, start);
        }
        [Test] public void LockedDragOnABigFishSnapsTheLineAndTheFishRemembers()
        {
            var (s, f, e) = Hook(SpeciesId.ChinookSalmon, 30, new Loadout(1, 2, 0, 0)); SessionEvent last = 0; s.Raised += (_, x) => last = x; double fear0 = f.FearOf(0, 0, 0);
            for (int i = 0; i < 3600 && s.State == AnglerState.Fighting; i++) s.Step(1 / 60f, new AnglerInput { Cast = true, Aim = Vector3.forward, Butt = Vector3.up * 1.8f, DragDelta = 1 });
            Assert.AreEqual(SessionEvent.LineSnapped, last); CollectionAssert.Contains(f.LuresInJaw, (byte)0); Assert.Greater(f.FearOf(0, 0, 0), fear0 + 0.5); Assert.Greater(f.FearOf(0, 0, 0), f.FearOf(3, 2, 0) * 3); Assert.Greater(f.DepthShift, 1); Assert.AreEqual(1, e.Bounties.Count); Assert.AreEqual("Tester", e.Bounties[0].LostBy); Assert.AreEqual(FishMode.Flee, f.Mode);
        }
        [Test] public void SnapNeedsMoreThan95PercentTension() { Assert.AreEqual(0.95f, FishingSession.SnapTension); var (s, _, _) = Hook(SpeciesId.RainbowTrout, 1, Loadout.Starter); for (int i = 0; i < 600 && s.State == AnglerState.Fighting; i++) { s.Step(1 / 60f, TestWorld.In(i % 90 < 40)); Assert.Less(s.Tension, 0.95f); } Assert.AreEqual(0, s.BrokenRig); }
        [Test] public void PatientPlayLandsATroutAndTiresIt()
        {
            int landed = 0; for (int k = 0; k < 6; k++) { var (s, f, _) = Hook(SpeciesId.RainbowTrout, 2.5f, Loadout.Starter, 14 + k); for (int i = 0; i < 60 * 240 && s.State == AnglerState.Fighting; i++) s.Step(1 / 60f, new AnglerInput { Cast = s.Tension < 0.7f, Aim = Vector3.forward, Butt = Vector3.up * 1.8f, RodLift = 0.5f + 0.5f * Mathf.Sin(i * 0.03f) }); if (s.State == AnglerState.TrophyReveal) { landed++; Assert.Less(f.Stamina, 0.31f); Assert.Greater(f.Lactate, 0.2f); } }
            Assert.GreaterOrEqual(landed, 4);
        }
        [Test] public void SlackLineCanThrowTheHook()
        {
            int thrown = 0; for (int k = 0; k < 8; k++) { var e = TestWorld.Eco(pop: 0.01f, seed: (ulong)k + 9); var s = new FishingSession(1, "T", e, Loadout.Starter, (ulong)k * 31 + 1); s.Step(1 / 60f, TestWorld.In()); var f = e.Spawn(Species.Get(SpeciesId.RainbowTrout), default, 1); f.Pos = new Vector3(0, -2, 12); f.Stamina = 0.05f; s.ForceHook(f, 60); s.Raised += (_, x) => { if (x == SessionEvent.HookThrown) thrown++; }; for (int i = 0; i < 1500 && s.State == AnglerState.Fighting; i++) s.Step(1 / 60f, TestWorld.In()); } Assert.GreaterOrEqual(thrown, 5);
        }
        [Test] public void StrikeTimingMatters() { var s = TestWorld.Session(TestWorld.Eco(pop: 0.02f)); Assert.Greater(s.HookSetChance(0.3f), s.HookSetChance(0.0f)); Assert.Greater(s.HookSetChance(0.3f), s.HookSetChance(1.1f) * 2); }
        [Test] public void MissingTheStrikeWindowLosesTheFish()
        {
            var e = TestWorld.Eco(pop: 0.02f); var s = TestWorld.Session(e); for (int i = 0; i < 60; i++) s.Step(1 / 60f, TestWorld.In(true)); while (s.State != AnglerState.LureInWater) s.Step(1 / 60f, TestWorld.In()); var f = e.Spawn(Species.Get(SpeciesId.RainbowTrout), default, 1); f.Pos = s.LurePos; Assert.IsTrue(s.OnFishStrike(f)); Assert.AreEqual(AnglerState.BiteAlert, s.State); for (int i = 0; i < 90; i++) s.Step(1 / 60f, TestWorld.In()); Assert.AreEqual(AnglerState.LureInWater, s.State); Assert.IsNull(s.Hooked); Assert.Greater(f.Memory.Count, 0);
        }
        [Test] public void LeviathanNeedsThreeAnglers()
        {
            var e = TestWorld.Eco(SectorId.NordicFjord, 80, 0.01f); var boss = e.Fish.First(x => x.Def.IsBoss); boss.Pos = new Vector3(0, -6, 8);
            FishingSession Make(uint i) { var s = new FishingSession(i, "A" + i, e, Loadout.Offshore, i); s.Step(1 / 60f, TestWorld.In()); s.ForceHook(boss, 9); return s; }
            var a = Make(1); boss.Stamina = 0.1f; boss.Pos = new Vector3(0, -2, 5); for (int i = 0; i < 20; i++) a.Step(1 / 60f, TestWorld.In(true)); Assert.AreNotEqual(AnglerState.TrophyReveal, a.State);
            var b = Make(2); var c = Make(3); boss.Pos = new Vector3(0, -2, 5); boss.Vel = Vector3.zero; boss.Stamina = 0.1f; for (int i = 0; i < 30 && a.State == AnglerState.Fighting; i++) { a.Step(1 / 60f, TestWorld.In(true)); b.Step(1 / 60f, TestWorld.In(true)); c.Step(1 / 60f, TestWorld.In(true)); } Assert.IsTrue(new[] { a, b, c }.Any(x => x.State == AnglerState.TrophyReveal));
        }
    }

    public class EcologyTests
    {
        [Test] public void ThermoclineSplitsWarmFromCold() { var h = new Hydrology(SectorId.AlpineLake); Assert.Greater(h.TemperatureAt(1), h.TemperatureAt(20) + 5); float grad = (h.TemperatureAt(h.ThermoclineDepth - 1) - h.TemperatureAt(h.ThermoclineDepth + 1)) / 2, above = h.TemperatureAt(0) - h.TemperatureAt(1); Assert.Greater(grad, above * 5); }
        [Test] public void OxygenFallsBelowTheThermocline() { var h = new Hydrology(SectorId.AlpineLake); Assert.Less(h.OxygenAt(h.ThermoclineDepth * 3.5f), h.OxygenAt(h.ThermoclineDepth) * 0.8f); }
        [Test] public void LightFollowsBeerLambert() { var h = new Hydrology(SectorId.AlpineLake); Assert.That(h.LightAt(10), Is.EqualTo(h.LightAt(5) * h.LightAt(5)).Within(1e-4f)); }
        [Test] public void SolunarPeaksWithTheMoon() { var c = new WorldClock(0); float max = 0, min = 1; for (float h = 0; h < 24; h += 0.25f) { c.SetHour(h); max = Mathf.Max(max, c.Solunar); min = Mathf.Min(min, c.Solunar); } Assert.Greater(max, 0.6f); Assert.Less(min, 0.1f); }
        [Test] public void CharLieDeeperThanGrayling() { var e = TestWorld.Eco(depth: 50); var ch = e.Fish.First(f => f.Def.Id == SpeciesId.LakeChar); var g = e.Fish.First(f => f.Def.Id == SpeciesId.AlpineGrayling); Assert.Greater(e.PreferredDepth(ch), e.PreferredDepth(g) + 3); }
        [Test] public void FallingPressureAndHungerRaiseFeeding() { var e = TestWorld.Eco(); var f = e.Fish[0]; f.Hunger = 0.6f; Assert.Greater(e.FeedingDrive(f, -4), e.FeedingDrive(f, 4)); float a = e.FeedingDrive(f, 0); f.Hunger = 0.1f; Assert.Less(e.FeedingDrive(f, 0), a); }
        [Test] public void AFishFindsStalksAndStrikesALure()
        {
            var e = TestWorld.Eco(pop: 0.01f); e.Solunar = 1; e.Fish.Clear(); var s = TestWorld.Session(e); var seen = new HashSet<FishMode>(); int bites = 0; s.Raised += (_, x) => { if (x == SessionEvent.Bite) bites++; };
            for (int i = 0; i < 6; i++) { var f = e.Spawn(Species.Get(SpeciesId.RainbowTrout), new FishGenome { Boldness = 1, Growth = 1, Metabolism = 1, Vigour = 1 }, 1.5f); f.Hunger = 1; f.Pos = new Vector3(i - 3, -1.5f, 22 + i); f.Goal = f.Pos; }
            var list = new List<FishingSession> { s }; for (int i = 0; i < 60 * 180 && bites == 0; i++) { s.Step(1 / 60f, TestWorld.In(s.State == AnglerState.Idle ? true : s.State == AnglerState.ChargingCast ? s.Charge < 0.5f : i % 200 < 140)); e.Step(1 / 60f, 0, list); foreach (var f in e.Fish) seen.Add(f.Mode); }
            Assert.Greater(bites, 0); CollectionAssert.IsSupersetOf(seen, new[] { FishMode.Investigate, FishMode.Stalk, FishMode.Strike });
        }
        [Test] public void FearFadesWithTimeAndLowersLureAppeal() { var e = TestWorld.Eco(pop: 0.02f); var s = TestWorld.Session(e); s.Step(0.016f, TestWorld.In()); var f = e.Fish.First(x => x.Def.Id == SpeciesId.RainbowTrout); float before = e.LureAppeal(f, s); f.Remember(0, 1, 0.9f, 0); Assert.Less(e.LureAppeal(f, s), before * 0.4f + 1e-4f); Assert.Less(f.FearOf(0, 1, WorldClock.SecondsPerDay * 20), f.FearOf(0, 1, 0) * 0.1f); }
        [Test] public void FlounderLiveOnTheBottomOfTheJerseyReef() { var e = TestWorld.Eco(SectorId.JerseyReef, 25); for (int i = 0; i < 4000; i++) e.Step(1 / 20f, 0, null); var fl = e.Fish.Where(f => f.Def.Id == SpeciesId.SummerFlounder).ToList(); Assert.Greater(fl.Count, 20); Assert.Less(fl.Average(f => f.Pos.y - e.Bed.HeightAt(f.Pos.x, f.Pos.z)), 1.0f); }
        [Test] public void FishStayInTheWater() { var e = TestWorld.Eco(); for (int i = 0; i < 3000; i++) e.Step(1 / 20f, 0, null); foreach (var f in e.Fish) { Assert.Less(f.Pos.y, 0.01f, f.Def.Name); Assert.GreaterOrEqual(f.Pos.y, e.Bed.HeightAt(f.Pos.x, f.Pos.z) - 0.01f, f.Def.Name); } }
        [Test] public void ReleasedFishKeepGrowing() { var e = TestWorld.Eco(); var f = e.Fish.First(x => x.Def.Id == SpeciesId.RainbowTrout); float kg = f.Kg; e.GrowDays(30); Assert.Greater(f.Kg, kg); for (int i = 0; i < 200; i++) e.GrowDays(30); Assert.LessOrEqual(f.Kg, f.Def.MaxKg); }
    }

    public class SonarAndBoatTests
    {
        [Test] public void SonarReadsTheRealBed() { var b = TestWorld.Bowl(20); var d = new float[65]; Sonar.Profile(b, new Vector3(30, 0, 10), Vector3.right, 40, d); for (int i = 0; i < 65; i++) Assert.AreEqual(b.DepthAt(30 + Mathf.Lerp(-40, 40, i / 64f), 10), d[i], 1e-3f); }
        [Test] public void SonarFindsOnlyFishInsideTheSlice()
        {
            var e = TestWorld.Eco(pop: 0.01f); e.Fish.Clear(); Fish At(float x, float y, float z) { var f = e.Spawn(Species.Get(SpeciesId.RainbowTrout), default, 2); f.Pos = new Vector3(x, y, z); return f; } At(5, -4, 1); At(5, -4, 20); At(60, -4, 0); var l = new List<SonarEcho>(); e.QuerySonar(Vector3.zero, Vector3.right, 30, 6, l); Assert.AreEqual(1, l.Count); Assert.AreEqual(5, l[0].Along, 1e-3f); Assert.AreEqual(4, l[0].Depth, 1e-3f);
        }
        [Test] public void HeightfieldRoundTrips() { var b = TestWorld.Bowl(); using var m = new MemoryStream(); using (var w = new BinaryWriter(m, System.Text.Encoding.UTF8, true)) { w.Write(0x3148564Cu); w.Write(129); w.Write(512f); for (int j = 0; j < 129; j++) for (int i = 0; i < 129; i++) w.Write(b.HeightAt((i / 128f - 0.5f) * 512, (j / 128f - 0.5f) * 512)); } var c = Bathymetry.Load(new MemoryStream(m.ToArray())); Assert.AreEqual(b.DepthAt(12, 40), c.DepthAt(12, 40), 0.02f); Assert.Throws<InvalidDataException>(() => Bathymetry.Load(new MemoryStream(new byte[64]))); }
        [Test] public void BoatFloatsAtItsDraft() { var b = new BoatBody(3600, 9.6f, 3, 26000) { Pos = Vector3.up }; for (int i = 0; i < 1200; i++) b.Step(1 / 60f, (x, z) => 0); Assert.That(b.Pos.y, Is.EqualTo(0).Within(0.06f)); Assert.Less(Vector3.Angle(b.Rot * Vector3.up, Vector3.up), 3f); }
        [Test] public void BoatPitchesOnASlopeAndRidesAWave() { var b = new BoatBody(3600, 9.6f, 3, 26000); for (int i = 0; i < 600; i++) b.Step(1 / 60f, (x, z) => 0.12f * z); Assert.Greater((b.Rot * Vector3.forward).y, 0.05f); var sea = new OceanFft(3, 18, 0); b = new BoatBody(3600, 9.6f, 3, 26000); float lo = 9, hi = -9; for (int i = 0; i < 1800; i++) { sea.Evaluate(i / 60.0); b.Step(1 / 60f, sea.HeightAt); lo = Mathf.Min(lo, b.Pos.y); hi = Mathf.Max(hi, b.Pos.y); Assert.Greater((b.Rot * Vector3.up).y, 0.4f); } Assert.Greater(hi - lo, 0.8f); }
        /// <summary>The drawn boat has to move like something heavy: no jumps, no sudden kicks, and it stays with the water, at any frame rate.</summary>
        [TestCase(7f, 60)] [TestCase(18f, 60)] [TestCase(18f, 30)] public void DrawnBoatRidesWavesWithoutJerks(float wind, int fps)
        {
            var sea = new OceanFft(3, wind, 0); var boat = new BoatRide(); float dt = 1f / fps, v0 = 0, kick = 0, off = 0, lean = 0, turn = 0, oldKick = 0, yOld = 0, vOld = 0; Quaternion q0 = Quaternion.identity; Vector3 at = Vector3.zero;
            for (int i = 0; i < fps * 40; i++)
            {
                sea.Evaluate(i * (double)dt); at += new Vector3(0, 0, 1.5f * dt); boat.Step(dt, at, 0, new Vector3(0, 0, 1.5f), sea.HeightAt);
                // The earlier version for comparison: ease toward the mean height, then lift at once above any wave over the gunwale.
                float mean = 0, need = 0; for (int a = -4; a <= 4; a++) for (int b = -1; b <= 1; b++) { float w = sea.HeightAt(at.x + b * 1.3f, at.z + a * 1.17f); mean += w / 27; need = Mathf.Max(need, w); } float y = Mathf.Lerp(yOld, mean, 1 - Mathf.Exp(-dt * 6.5f)); y = Mathf.Max(y, need - .85f); float vNew = (y - yOld) / dt;
                if (i > fps * 4) { kick = Mathf.Max(kick, Mathf.Abs(boat.Climb - v0) / dt); oldKick = Mathf.Max(oldKick, Mathf.Abs(vNew - vOld) / dt); off = Mathf.Max(off, Mathf.Abs(boat.Pos.y - mean)); lean = Mathf.Max(lean, Vector3.Angle(boat.Rot * Vector3.up, Vector3.up)); turn = Mathf.Max(turn, Quaternion.Angle(q0, boat.Rot) / dt); }
                v0 = boat.Climb; vOld = vNew; yOld = y; q0 = boat.Rot;
            }
            Debug.Log($"[LVN] boat ride, wind {wind} m/s at {fps} fps: hardest kick {kick / 9.81f:0.00} g (was {oldKick / 9.81f:0.00} g), furthest from the water {off:0.00} m, most lean {lean:0} deg, fastest turn {turn:0} deg/s"); Assert.Less(kick, 12f); Assert.Less(off, 1.3f); Assert.Less(lean, 38); Assert.Less(turn, 70);
        }
        [Test] public void SeaIsDeterministicAndGrowsWithWind() { var a = new OceanFft(9, 20, 30); var b = new OceanFft(9, 20, 30); a.Evaluate(12.5); b.Evaluate(3); b.Evaluate(12.5); for (int i = 0; i < 50; i++) Assert.AreEqual(a.HeightAt(i * 3.3f, -i * 1.7f), b.HeightAt(i * 3.3f, -i * 1.7f)); Assert.Greater(a.SignificantHeight, new OceanFft(9, 6, 30).SignificantHeight * 2); Assert.That(a.SignificantHeight, Is.InRange(1.5f, 5f)); }
        [Test] public void FftHeightsMatchTheSpectrum() { var a = new OceanFft(4, 18, 0); double sum = 0; int n = 0; for (int t = 0; t < 40; t++) { a.Evaluate(t * 7.3); for (int i = 0; i < 100; i++) { float y = a.DisplacementAt(i * 13.7f, i * 7.9f).y; sum += y * y; n++; } } Assert.That(4 * Math.Sqrt(sum / n), Is.EqualTo(a.SignificantHeight).Within(a.SignificantHeight * 0.35f)); }
    }

    public class GearAndEconomyTests
    {
        [Test] public void GearChangesTheNumbers() { var light = new GearStats(new Loadout(0, 0, 0, 1)); var heavy = new GearStats(Loadout.Offshore); Assert.Greater(heavy.BreakN, light.BreakN * 5); Assert.Greater(heavy.Stiffness, light.Stiffness * 5); Assert.Greater(new GearStats(new Loadout(1, 0, 2, 0)).Stealth, new GearStats(new Loadout(1, 0, 1, 0)).Stealth); Assert.Greater(new GearStats(new Loadout(1, 0, 1, 0)).Sensitivity, new GearStats(new Loadout(1, 0, 0, 0)).Sensitivity); }
        [Test] public void OverweightLuresCastBadly() => Assert.Less(new GearStats(new Loadout(0, 0, 0, 6)).CastSpeed, new GearStats(new Loadout(0, 0, 0, 0)).CastSpeed * 0.6f);
        [Test] public void HeavierSinkersFallFasterAndHoldInMoreCurrent() { Assert.Greater(BottomRig.SinkSpeed(170), BottomRig.SinkSpeed(28) * 1.8f); var braid = TackleCatalog.Lines[1]; Assert.Less(BottomRig.Hold(28, 25, .6f, braid), .5f); Assert.AreEqual(1f, BottomRig.Hold(230, 25, .6f, braid)); Assert.Greater(BottomRig.HoldGrams(25, .6f, TackleCatalog.Lines[3]), BottomRig.HoldGrams(25, .6f, braid)); }
        [Test] public void ALightRigDriftsOffTheBottomAndAHeavyOneStays()
        {
            (float drift, float share) Run(int weight) { var e = TestWorld.Eco(SectorId.JerseyReef, 25, 0.01f); e.Fish.Clear(); var s = TestWorld.Session(e, new Loadout(2, 1, 1, 8, weight)); s.Current = Vector3.right * .6f; for (int i = 0; i < 40; i++) s.Step(1 / 60f, TestWorld.In(true)); for (int i = 0; i < 900 && s.State != AnglerState.LureInWater; i++) s.Step(1 / 60f, TestWorld.In()); float x0 = s.LurePos.x; int on = 0; for (int i = 0; i < 60 * 60; i++) { s.Step(1 / 60f, TestWorld.In()); if (s.OnBottom) on++; } return (Mathf.Abs(s.LurePos.x - x0), on / 3600f); }
            var light = Run(0); var heavy = Run(6); Assert.Greater(light.drift, heavy.drift * 1.5f); Assert.Greater(heavy.share, .6f); Assert.Less(light.share, heavy.share);
        }
        [Test] public void ALeaderHidesBraidAndTakesTheWear()
        {
            var bare = new Loadout(1, 0, 1, 0); var led = new Loadout(1, 0, 1, 0, 0, 1); Assert.Greater(new GearStats(led).Stealth, new GearStats(bare).Stealth + .3f); var s = TestWorld.Session(TestWorld.Eco(pop: 0.02f), led); s.AddWear(.5f); Assert.Greater(s.LeaderWear, 0); Assert.AreEqual(0, s.MainWear);
            var t = TestWorld.Session(TestWorld.Eco(pop: 0.02f), bare); t.AddWear(.5f); Assert.Greater(t.MainWear, s.LeaderWear); Assert.Less(s.BreakN, 9.01f * 9.81f);
        }
        [Test] public void CurrentPushesHarderOnThickLine() { var thin = TackleCatalog.Lines[1]; var thick = TackleCatalog.Lines[3]; Assert.AreEqual(2.1f, BottomRig.LineDragN(25, .6f, thick) / BottomRig.LineDragN(25, .6f, thin), .01f); Assert.AreEqual(4f, BottomRig.LineDragN(25, 1f, thin) / BottomRig.LineDragN(25, .5f, thin), .01f); Assert.Greater(BottomRig.DiveFactor(thin), BottomRig.DiveFactor(thick)); }
        [Test] public void WrecksStopTheRigAndCanHoldIt()
        {
            var e = TestWorld.Eco(SectorId.JerseyReef, 25, 0.01f); e.Fish.Clear(); var w = WorldLayout.Reef[1]; float bed = e.Bed.HeightAt(w.x, w.z); Assert.Less(Wrecks.Distance(SectorId.JerseyReef, e.Bed, new Vector3(w.x, bed + 1, w.z)), 0); Assert.Greater(Wrecks.Distance(SectorId.JerseyReef, e.Bed, new Vector3(w.x, bed + 12, w.z)), 5);
            var probe = new FishingSession(99, "P", e, new Loadout(2, 1, 1, 8, 6, 2), 3); AnglerInput Throw(bool c) => new() { Cast = c, Aim = Vector3.forward, Butt = new Vector3(w.x, 2.5f, w.z - 30), RodLift = .5f }; for (int i = 0; i < 14; i++) probe.Step(1 / 60f, Throw(true)); for (int i = 0; i < 600 && probe.State != AnglerState.LureInWater; i++) probe.Step(1 / 60f, Throw(false)); Assert.AreEqual(AnglerState.LureInWater, probe.State); float reach = probe.LurePos.z - (w.z - 30);
            int hung = 0, over = 0; for (uint k = 0; k < 8; k++)
            {
                var s = new FishingSession(k, "T", e, new Loadout(2, 1, 1, 8, 6, 2), k * 97 + 5) { Current = Vector3.right * .35f }; bool was = false, done = false; s.Raised += (_, x) => { was |= x == SessionEvent.Hung; done |= x is SessionEvent.Freed or SessionEvent.RigLost; }; AnglerInput In(bool c, bool k2) => new() { Cast = c, Strike = k2, Aim = Vector3.forward, Butt = new Vector3(w.x, 2.5f, w.z - reach), RodLift = .5f };
                for (int i = 0; i < 14; i++) s.Step(1 / 60f, In(true, false)); for (int i = 0; i < 60 * 240 && !done; i++) { s.Step(1 / 60f, In(!s.Stuck && s.StateTime > 25 && s.State == AnglerState.LureInWater, s.Stuck && i % 40 < 3)); if (s.State == AnglerState.LureInWater) Assert.Greater(Wrecks.Distance(SectorId.JerseyReef, e.Bed, s.LurePos), -.6f); }
                if (was) { hung++; if (done) over++; }
            }
            Assert.Greater(hung, 0); Assert.AreEqual(hung, over);
        }
        [Test] public void ALureCanBeReeledInFromADeckHighAboveTheWater()
        {
            foreach (var g in new[] { new Loadout(1, 0, 1, 0), new Loadout(2, 1, 1, 8, 5, 1), new Loadout(1, 0, 0, 3) }) { var s = TestWorld.Session(TestWorld.Eco(pop: 0.01f), g); s.Eco.Fish.Clear(); AnglerInput In(bool c) => new() { Cast = c, Aim = Vector3.forward, Butt = Vector3.up * 3.4f, RodLift = .5f }; for (int i = 0; i < 50; i++) s.Step(1 / 60f, In(true)); for (int i = 0; i < 500; i++) s.Step(1 / 60f, In(false)); Assert.AreEqual(AnglerState.LureInWater, s.State); int k = 0; while (s.State == AnglerState.LureInWater && k++ < 60 * 120) s.Step(1 / 60f, In(true)); Assert.AreEqual(AnglerState.Idle, s.State, $"lure {g.Lure} was still out after two minutes"); }
        }
        /// <summary>A hooked fluke bores down, shakes its head slowly and rests. It must not buzz: no fast flips of heading, speed or tail.</summary>
        [Test] public void HookedFlounderFightsWithoutBuzzing()
        {
            float flips = 0, tail = 0, jolt = 0, shakes = 0, pull = 0,  rest = 0, secs = 0, down = 0; int runs = 6;
            for (int k = 0; k < runs; k++)
            {
                var e = TestWorld.Eco(SectorId.JerseyReef, 32, 0.01f, seed: (ulong)k + 3); e.Fish.Clear(); var s = new FishingSession(1, "T", e, new Loadout(2, 1, 1, 8, 5, 1), (ulong)k * 17 + 2) { Current = Vector3.right * .4f }; AnglerInput In(bool c) => new() { Cast = c, Aim = Vector3.forward, Butt = Vector3.up * 2.2f, RodLift = .5f }; for (int i = 0; i < 18; i++) s.Step(1 / 60f, new AnglerInput { Aim = Vector3.forward, Butt = Vector3.up * 2.2f, DragDelta = -1 }); // a light drag, as for fluke
                var f = e.Spawn(Species.Get(SpeciesId.SummerFlounder), new FishGenome { Growth = 1, Boldness = 1, Metabolism = 1, Vigour = 1 }, 2.4f); f.Pos = new Vector3(3, -28, 4); s.ForceHook(f, 29.5f); float yaw = f.Yaw, rate = 0, ph = f.TailPhase; Vector3 vel = f.Vel;
                for (int i = 0; i < 30 * 25 && s.State == AnglerState.Fighting; i++)
                {
                    bool wind = f.Effort < .45f && s.DragSlip < .05f; s.Step(1 / 60f, In(wind)); s.Step(1 / 60f, In(wind)); float r = Mathf.DeltaAngle(yaw, f.Yaw) * 30; if (Mathf.Abs(r) > 25 && Mathf.Abs(rate) > 25 && r * rate < 0) flips++; rate = r; yaw = f.Yaw; float dp = f.TailPhase - ph; if (dp > 0) tail = Mathf.Max(tail, dp * 30 / 6.283f); ph = f.TailPhase; jolt = Mathf.Max(jolt, (f.Vel - vel).magnitude * 30); vel = f.Vel; if (f.Effort < .2f) rest += 1 / 30f; shakes = Mathf.Max(shakes, Mathf.Abs(f.HeadShake)); pull = Mathf.Max(pull, s.TensionN); if (f.Vel.y < -.1f) down += 1 / 30f; secs += 1 / 30f;
                }
            }
            Debug.Log($"[LVN] hooked fluke, {secs:0} s: heading flips {flips / secs:0.0} per s, fastest tail beat {tail:0.0} per s, hardest jolt {jolt / 9.81f:0.0} g, resting {100 * rest / secs:0}%, boring down {100 * down / secs:0}%, widest head shake {shakes:0} deg, hardest pull {pull / 9.81f:0.0} kg"); Assert.Less(flips / secs, 1.2f); Assert.Less(tail, 4.5f); Assert.Less(jolt, 20); Assert.Greater(rest / secs, .12f); Assert.Greater(down / secs, .08f);
        }
        /// <summary>Jersey style: one press lets the rig straight down, and then the drifting boat drags it along the sand.</summary>
        [Test] public void ADriftRigDropsStraightDownAndDragsTheBottom()
        {
            var e = TestWorld.Eco(SectorId.JerseyReef, 25, 0.01f); e.Fish.Clear(); var s = TestWorld.Session(e, Loadout.FlukeDrift); s.Current = Vector3.right * .4f; Vector3 butt = new(0, 2.4f, 0); float bed(Vector3 p) => e.Bed.HeightAt(p.x, p.z); AnglerInput In(bool c) => new() { Cast = c, Aim = Vector3.forward, Butt = butt, RodLift = .5f };
            s.Step(1 / 60f, In(false)); int fall = 0; while (s.State != AnglerState.LureInWater && fall++ < 90) s.Step(1 / 60f, In(true)); Assert.AreEqual(AnglerState.LureInWater, s.State, "the rig should reach the water within a second and a half"); Assert.Greater(s.RodTip.y, 1f); Debug.Log($"[LVN] drift rig: tip {s.RodTip.y:0.0} m above the water, splash after {fall / 60f:0.00} s"); float t = 0; while (!s.OnBottom && t < 60) { s.Step(1 / 60f, In(t < 1)); t += 1 / 60f; } Vector3 down = s.LurePos; Assert.IsTrue(s.OnBottom); Assert.Less(new Vector2(down.x, down.z).magnitude, 6, "it should land under the rod");
            int on = 0, n = 60 * 90; for (int i = 0; i < n; i++) { butt += Vector3.right * (.3f / 60); s.Step(1 / 60f, In(false)); if (s.OnBottom) on++; } float moved = s.LurePos.x - down.x; Debug.Log($"[LVN] drift rig: down {-down.y * 3.281f:0} ft in {t:0} s, dragged {moved:0} m while the boat drifted 27 m, on the bottom {100f * on / n:0}% of the time, line out {s.LineOut:0} m"); Assert.Greater(moved, 12); Assert.Greater(on / (float)n, .6f); Assert.Less(s.LineOut, 45);
        }
        [Test] public void TheDriftRodBendsLikeABoatRod() { float d = RodFlex.Deflection(TackleCatalog.Rods[4], 22); Assert.That(d, Is.InRange(.3f, .7f), "bend in metres under a 5 lb pull"); Assert.Greater(RodFlex.Deflection(TackleCatalog.Rods[4], 5), .08f, "the tip still shows a bite"); }
        [Test] public void JerseyLendsTheDriftOutfitAndGivesYourRodBack()
        {
            var w = TestWorld.Server(); var own = new Loadout(1, 0, 1, 2); var p = w.Join(new PlayerProfile { Name = "Mike", Gear = own }, SectorId.AlpineLake); Assert.AreEqual(own, p.Session.Gear); w.Place(p, SectorId.JerseyReef); Assert.AreEqual(Loadout.FlukeDrift, p.Session.Gear); Assert.IsTrue(p.Profile.Owns(p.Profile.Gear)); w.Place(p, SectorId.AlpineLake); Assert.AreEqual(own, p.Session.Gear);
        }
        [Test] public void JerseyIs65To130FeetDeep()
        {
            string f = Path.Combine(Application.streamingAssetsPath, "World", SectorInfo.HeightFiles[(int)SectorId.JerseyReef]); if (!File.Exists(f)) Assert.Ignore("the landscapes have not been built"); using var st = File.OpenRead(f); var bed = Bathymetry.Load(st); float deepest = 0, least = 999, most = 0; for (float x = -1190; x < 1190; x += 14) for (float z = -1190; z < 1190; z += 14) deepest = Mathf.Max(deepest, bed.DepthAt(x, z)); foreach (var r in WorldLayout.Reef) { float d = bed.DepthAt(r.x, r.z); least = Mathf.Min(least, d); most = Mathf.Max(most, d); }
            Debug.Log($"[LVN] Jersey: wrecks in {least * 3.281f:0} to {most * 3.281f:0} ft, deepest {deepest * 3.281f:0} ft"); Assert.Greater(least * 3.281f, 65); Assert.Less(most * 3.281f, 130); Assert.Less(deepest * 3.281f, 130.5f);
        }
        /// <summary>Something moving at a steady speed has to look steady: updates 30 times a second, pictures 100 times a second, drawn 85 ms behind.</summary>
        [Test] public void DrawnMotionIsSmoothBetweenUpdates()
        {
            var t = new Leviathan.Net.Track<Vector3>(); double sent = 0; float last = 0, slow = 99, fast = 0; for (int i = 0; i < 400; i++) { double now = i * .01; while (sent <= now) { t.Push(sent, Vector3.down * (float)sent * 2.5f); sent += 1 / 30.0; } double draw = now - Leviathan.Net.NetClient.InterpolationDelay; t.Seek(draw); float y = Vector3.LerpUnclamped(t.A, t.B, t.Blend(draw)).y; if (i > 40) { float v = (last - y) / .01f; slow = Mathf.Min(slow, v); fast = Mathf.Max(fast, v); } last = y; }
            Assert.That(slow, Is.EqualTo(2.5f).Within(.05f)); Assert.That(fast, Is.EqualTo(2.5f).Within(.05f));
        }
        [Test] public void GearIsLockedWhileFishing() { var s = TestWorld.Session(TestWorld.Eco(pop: 0.02f)); s.Step(0.1f, TestWorld.In(true)); Assert.IsFalse(s.Equip(Loadout.Offshore)); Assert.AreEqual(Loadout.Starter, s.Gear); }
        [Test] public void SellingLowersThePriceAndItRecovers() { var m = new FishMarket(1); float p = m.PricePerKg(SpeciesId.GiantFjordCod); for (int i = 0; i < 6; i++) m.Sell(SpeciesId.GiantFjordCod, 15); float low = m.PricePerKg(SpeciesId.GiantFjordCod); Assert.Less(low, p * 0.85f); for (int i = 0; i < 900; i++) m.Step(1); Assert.Greater(m.PricePerKg(SpeciesId.GiantFjordCod), low * 1.1f); }
        [Test] public void KeepPaysAndReleaseEarnsReputation()
        {
            var e = TestWorld.Eco(); var m = new FishMarket(1); var p = new PlayerProfile(); int c = p.Credits; var f = e.Spawn(Species.Get(SpeciesId.RainbowTrout), default, 6); var r = p.Book(f, SectorId.AlpineLake, true, 100, m, 0); Assert.AreEqual(c + r.Value + 100, p.Credits); Assert.AreEqual(1, p.TrophyWall.Count);
            c = p.Credits; p.Book(f, SectorId.AlpineLake, false, 0, m, 0); Assert.AreEqual(c, p.Credits); Assert.Greater(p.ConservationRep, 4);
        }
        [Test] public void BuyingNeedsCredits() { var p = new PlayerProfile { Credits = 100 }; Assert.IsFalse(p.Buy(0, 3)); p.Credits = 5000; Assert.IsTrue(p.Buy(0, 3)); Assert.IsFalse(p.Buy(0, 3)); Assert.AreEqual(5000 - TackleCatalog.Rods[3].Price, p.Credits); }
        [Test] public void ProfileSurvivesSaveAndLoad() { string path = Path.Combine(Path.GetTempPath(), "lvn_test_" + Guid.NewGuid().ToString("N"), "p.json"); try { var p = new PlayerProfile { Name = "Kari", Credits = 777, ConservationRep = 12.5f, Gear = new Loadout(1, 0, 1, 2) }; p.TrophyWall.Add(new CatchRecord { Species = SpeciesId.LakeChar, Kg = 12.5f }); p.Save(path); p.Credits = 778; p.Save(path); var q = PlayerProfile.Load(path); Assert.AreEqual(778, q.Credits); Assert.AreEqual(p.Gear, q.Gear); Assert.AreEqual(12.5f, q.TrophyWall[0].Kg); File.WriteAllText(path, "{broken"); UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true; Assert.IsNull(PlayerProfile.Load(path)); } finally { Directory.Delete(Path.GetDirectoryName(path), true); } }
        [Test] public void LeaderboardOrdersByTrophyShare() { var b = new Leaderboard(); b.Submit(new CatchRecord { Angler = "a", Species = SpeciesId.GiantFjordCod, Kg = 13 }); int rank = b.Submit(new CatchRecord { Angler = "b", Species = SpeciesId.AlpineGrayling, Kg = 2 }); Assert.AreEqual(1, rank); Assert.AreEqual("b", b.Top[0].Angler); }
    }

    public class ServerTests
    {
        [Test] public void BotsFishOnTheirOwnAndFillTheFeed()
        {
            var w = TestWorld.Server(1f); AnglerBot.Populate(w, 16); Assert.AreEqual(16, w.Players.Count); var states = new HashSet<AnglerState>(); int ev = 0; w.PlayerEvent += (_, _) => ev++;
            for (int i = 0; i < 30 * 60 * 12; i++) { w.Step(1 / 30f); foreach (var p in w.Players.Values) states.Add(p.Session.State); }
            Assert.Greater(ev, 50); CollectionAssert.IsSupersetOf(states, new[] { AnglerState.Flight, AnglerState.LureInWater, AnglerState.BiteAlert, AnglerState.Fighting, AnglerState.TrophyReveal }); Assert.Greater(w.Feed.Count, 2); Assert.Greater(w.Board.Top.Count, 1); Debug.Log($"[LVN] bots: {ev} events, {w.Feed.Count} catches in the feed");
        }
        /// <summary>On the real river the AI anglers read the bottom: most casts have to reach water, and they still have to catch fish.</summary>
        [Test] public void RiverAnglersCastIntoTheWater()
        {
            string world = Path.Combine(Application.streamingAssetsPath, "World"); if (!Directory.Exists(world)) Assert.Ignore("the landscapes have not been built");
            var w = WorldServer.FromStreamingAssets(Application.streamingAssetsPath, .4f); AnglerBot.Populate(w, 16); int casts = 0, bank = 0, bites = 0, strikes = 0, missed = 0, landed = 0; w.PlayerEvent += (p, e) => { if (p.Sector != SectorId.ChinookRun) return; if (e == SessionEvent.CastReleased) casts++; if (e == SessionEvent.Snagged && p.Session.State == AnglerState.Idle) bank++; if (e == SessionEvent.Bite) bites++; if (e == SessionEvent.HookedUp) strikes++; if (e == SessionEvent.MissedStrike) missed++; if (e == SessionEvent.Landed) landed++; };
            int there = w.Players.Values.Count(p => p.Sector == SectorId.ChinookRun); for (int i = 0; i < 30 * 300; i++) w.Step(1 / 30f);
            Debug.Log($"[LVN] river: {there} anglers, 5 min, {casts} casts, {bank} on the bank ({100f * bank / Mathf.Max(1, casts):0}%), {bites} bites, {strikes} hooked, {missed} missed, {landed} landed"); Assert.Greater(casts, 10); Assert.Less(bank / (float)casts, .3f);
        }
        /// <summary>Boats on the reef should sit and drift while people fish, and only now and then run to a new spot in a steady line.</summary>
        [Test] public void ReefBoatsDriftAndDoNotCircle()
        {
            var w = TestWorld.Server(); AnglerBot.Populate(w, 16); var s = w.Sectors[(int)SectorId.JerseyReef]; var yaw = new float[s.Boats.Count]; var turned = new float[s.Boats.Count]; var from = s.Boats.Select(b => b.Body.Pos).ToArray(); float moved = 0; int asked = 0; int fast = 0, spin = 0, n = 0; for (int b = 0; b < yaw.Length; b++) yaw[b] = s.Boats[b].Body.Rot.eulerAngles.y;
            for (int i = 0; i < 60 * 300; i++) { w.Step(1 / 60f); if (i % 60 != 0 || i < 600) continue; for (int b = 1; b < yaw.Length; b++) { var body = s.Boats[b].Body; float y = body.Rot.eulerAngles.y, d = Mathf.Abs(Mathf.DeltaAngle(yaw[b], y)); yaw[b] = y; turned[b] += d; n++; if (s.Boats[b].Relocating) asked++; moved = Mathf.Max(moved, new Vector2(body.Pos.x - from[b].x, body.Pos.z - from[b].z).magnitude); if (d > 8) spin++; if (new Vector2(body.Vel.x, body.Vel.z).magnitude > 1.2f) fast++; } }
            Debug.Log($"[LVN] reef boats over 5 min: under way {100f * fast / n:0}% of the time, turning faster than 8 deg/s {100f * spin / n:0}%, most turned {Mathf.Max(turned):0} deg, changing spots {100f * asked / n:0}%, farthest moved {moved:0} m"); Assert.Greater(moved, 18); Assert.Less(spin / (float)n, .06f); Assert.Less(fast / (float)n, .35f);
        }
        [Test] public void ServerRefusesTeleportsAndGearNotOwned() { var w = TestWorld.Server(); var p = w.Join(new PlayerProfile { Name = "X" }, SectorId.AlpineLake); p.Pos = new Vector3(0, 1, 0); w.MoveRequest(p, new Vector3(100, 1, 0), 0, 0.03f); Assert.Less(p.Pos.x, 0.5f); Assert.IsFalse(w.SetGear(p, Loadout.Offshore)); Assert.IsNull(w.ResolveCatch(p, true)); }
        [Test] public void NamesAreCleanedAndUnique() { var w = TestWorld.Server(); var a = w.Join(new PlayerProfile { Name = "Bob<b>" }, 0); var b = w.Join(new PlayerProfile { Name = "bobb" }, 0); Assert.AreEqual("Bobb", a.Name); Assert.AreNotEqual(a.Name.ToLower(), b.Name.ToLower()); }
    }
}
