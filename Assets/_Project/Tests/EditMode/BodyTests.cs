using System;
using Leviathan.Core;
using Leviathan.Net;
using NUnit.Framework;
using UnityEngine;

namespace Leviathan.Tests
{
    public class BodyTests
    {
        const float Dt = 1 / 60f;
        static PersonBody Walker(float seconds, Vector3 wish, float top = PersonBody.Walk) { var b = new PersonBody(); for (float t = 0; t < seconds; t += Dt) b.Settle(Dt, Flat(b.Drive(Dt, wish, top, false, Vector3.up, 0, Vector3.zero, Vector3.zero)), true); return b; }
        static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);

        [Test] public void WalkingTakesAMomentToStartAndToStop()
        {
            Assert.Less(Walker(.08f, Vector3.forward).Speed, PersonBody.Walk * .6f); var b = Walker(.6f, Vector3.forward); Assert.That(b.Speed, Is.EqualTo(PersonBody.Walk).Within(.05f)); float way = 0; while (b.Speed > .01f) { Vector3 s = Flat(b.Drive(Dt, Vector3.zero, PersonBody.Walk, false, Vector3.up, 0, Vector3.zero, Vector3.zero)); b.Settle(Dt, s, true); way += s.magnitude; } Assert.That(way, Is.InRange(.1f, .5f));
        }
        [Test] public void AJumpGoesUpAndComesBackDown()
        {
            var b = new PersonBody(); float y = 0, top = 0, air = 0, knee = 0; for (int i = 0; i < 120; i++) { Vector3 s = b.Drive(Dt, Vector3.zero, 2, i == 2, Vector3.up, 0, Vector3.zero, Vector3.zero); float was = y; y += s.y; bool land = y <= 0 && b.Vel.y <= 0; if (land) y = 0; if (!land) air += Dt; b.Settle(Dt, Vector3.up * (y - was), land); b.Sway(Dt, Vector3.zero, Vector3.up, Vector3.zero); top = Mathf.Max(top, y); knee = Mathf.Max(knee, b.Balance.Knee); }
            Assert.That(top, Is.InRange(.3f, .45f)); Assert.That(air, Is.InRange(.45f, .65f)); Assert.Greater(knee, .03f, "the knees should take the landing"); Assert.AreEqual(0, y); Assert.Less(Mathf.Abs(b.Balance.Knee), .01f);
        }
        [Test] public void APersonFloatsWithTheHeadOut()
        {
            var b = new PersonBody { Grounded = false }; float y = .5f; for (int i = 0; i < 60 * 12; i++) { float was = y; y += b.Drive(Dt, Vector3.zero, 2, false, Vector3.up, Mathf.Max(0, -y), Vector3.zero, Vector3.zero).y; b.Settle(Dt, Vector3.up * (y - was), false); } Assert.That(-y, Is.EqualTo(PersonBody.SwimDepth).Within(.05f)); Assert.IsTrue(b.Swimming);
        }
        [Test] public void AFishOnTheLineMakesThePersonLeanBack()
        {
            var b = new Balance(); float first = 0; for (int i = 0; i < 180; i++) { b.Tick(Dt, Vector3.zero, Vector3.up, Vector3.forward * 60); if (i < 15) first = Mathf.Max(first, b.Lean.y); } Assert.Greater(first, .001f, "the pull should tip the body toward the fish first"); Assert.That(b.Lean.y * Mathf.Rad2Deg, Is.InRange(-9f, -3f)); Assert.AreEqual(0, b.Steps); for (int i = 0; i < 180; i++) b.Tick(Dt, Vector3.zero, Vector3.up, Vector3.zero); Assert.Less(b.Lean.magnitude, .01f);
        }
        [Test] public void AHardYankCostsAStep() { var b = new Balance(); for (int i = 0; i < 60; i++) b.Tick(Dt, Vector3.zero, Vector3.up, Vector3.zero); Vector2 step = Vector2.zero; for (int i = 0; i < 40; i++) { b.Tick(Dt, Vector3.zero, Vector3.up, Vector3.forward * 420); if (step == Vector2.zero) step = b.Step; } Assert.Greater(b.Steps, 0); Assert.Greater(step.y, .3f); }
        [Test] public void RoughWaterMovesThePersonMoreThanCalmWater()
        {
            (float lean, float perMin) Ride(float height, float period) { var boat = new BoatBody(WorldLayout.BoatMass, WorldLayout.BoatLength, WorldLayout.BoatBeam, 0); var b = new Balance(); float w = 2 * Mathf.PI / period, k = w * w / 9.81f, sum = 0; int n = 0; Vector3 spot = WorldLayout.BoatDeckSpots[0], was = boat.Pos + boat.Rot * spot; for (int i = 0; i < 60 * 60; i++) { float t = i * Dt; boat.Step(Dt, (x, z) => height * .5f * Mathf.Sin(k * (x * .8f + z * .6f) - w * t)); Vector3 at = boat.Pos + boat.Rot * spot; b.Tick(Dt, (at - was) / Dt, boat.Rot * Vector3.up, Vector3.zero); was = at; if (i > 300) { sum += b.Lean.magnitude; n++; } } return (sum / n * Mathf.Rad2Deg, b.Steps); }
            var calm = Ride(.25f, 4f); var swell = Ride(1f, 5.5f); var storm = Ride(3.5f, 6.5f); Debug.Log($"[LVN] balance: calm {calm}, swell {swell}, storm {storm} (mean lean in degrees, steps a minute)"); Assert.Greater(swell.lean, calm.lean); Assert.Greater(storm.lean, swell.lean); Assert.AreEqual(0, calm.perMin); Assert.Less(swell.perMin, 6); Assert.Less(storm.perMin, 45);
        }
        [Test] public void TheConsoleAndTheGunwalesAreSolid()
        {
            Vector3 p = DeckShape.Slide(new Vector3(0, .62f, -2.2f), new Vector3(0, 0, 5)); Assert.Less(p.z, -1.42f); p = DeckShape.Slide(new Vector3(.9f, .62f, -2f), new Vector3(9, 0, 0)); Assert.Less(p.x, 1.25f); p = DeckShape.Slide(new Vector3(.93f, .62f, -2f), new Vector3(0, 0, 3.2f)); Assert.Greater(p.z, .9f, "there is a way past the console");
            var r = new Rng(4); p = WorldLayout.BoatDeckSpots[0]; for (int i = 0; i < 20000; i++) { p = DeckShape.Slide(p, new Vector3(r.Range(-.3f, .3f), 0, r.Range(-.3f, .3f))); p.y = .62f; Vector3 q = DeckShape.Clear(p); Assert.Less((q - p).magnitude, .02f); foreach (var b in DeckShape.Boxes) Assert.IsFalse(p.x > b.min.x && p.x < b.max.x && p.z > b.min.y && p.z < b.max.y, $"inside something at {p}"); }
            foreach (var s in WorldLayout.BoatDeckSpots) Assert.Less((DeckShape.Clear(s) - s).magnitude, .02f, $"nobody should start inside something: {s}");
        }

        static WorldServer Reef(out ServerPlayer p) { var w = TestWorld.Server(); w.SetWeather(SectorId.JerseyReef, WeatherPreset.ClearDay); p = w.Join(new PlayerProfile { Name = "Skipper" }, SectorId.JerseyReef); for (int i = 0; i < 120; i++) w.Step(Dt); return w; }
        static Vector3 BoatAt(WorldServer w) { var v = w.Sectors[(int)SectorId.JerseyReef].Boats[0].Body.Pos; v.y = 0; return v; }
        [Test] public void AnAnchorHoldsADriftingBoat()
        {
            var w = Reef(out var p); Vector3 a = BoatAt(w); for (int i = 0; i < 60 * 90; i++) w.Step(Dt); float free = (BoatAt(w) - a).magnitude; Assert.IsTrue(w.ToggleAnchor(p)); var anchor = w.Sectors[(int)SectorId.JerseyReef].Boats[0].Anchor; int fall = 0; while (anchor.State == AnchorState.Falling && fall++ < 1200) w.Step(Dt); Assert.AreEqual(AnchorState.Holding, anchor.State);
            float far = 0; for (int i = 0; i < 60 * 240; i++) { w.Step(Dt); if (i > 3000) { Vector3 d = BoatAt(w) - anchor.Point; d.y = 0; far = Mathf.Max(far, d.magnitude); } } Vector3 b = BoatAt(w); for (int i = 0; i < 60 * 60; i++) w.Step(Dt); float held = (BoatAt(w) - b).magnitude; Debug.Log($"[LVN] drift {free / 90 * 1.944f:0.00} kt in a clear day's wind; anchor down in {fall * Dt:0.0} s; at anchor {far:0.0} m from it at most, {held:0.0} m of movement in the last minute");
            Assert.That(free / 90, Is.InRange(.12f, .8f)); Assert.Less(far, BoatAnchor.Scope(20) + 8); Assert.Less(held, 3); p.Throttle = 1; for (int i = 0; i < 300; i++) w.Step(Dt); Assert.Less((BoatAt(w) - b).magnitude, 4, "the engine should not drag the anchor"); p.Throttle = 0; Assert.IsTrue(w.ToggleAnchor(p)); for (int i = 0; i < 60 * 15; i++) w.Step(Dt); Assert.AreEqual(AnchorState.Up, anchor.State);
        }
        [Test] public void TheAnchorDoesNotReachTheFjordFloor() { var w = TestWorld.Server(); var p = w.Join(new PlayerProfile { Name = "Deep" }, SectorId.NordicFjord); w.Step(Dt); Assert.IsFalse(w.ToggleAnchor(p)); }

        static float ReelUp(bool slow, float depth, out float peak)
        {
            var e = TestWorld.Eco(SectorId.JerseyReef, depth, .01f); e.Fish.Clear(); var s = TestWorld.Session(e, Loadout.FlukeDrift); AnglerInput In(bool c) => new() { Cast = c, SlowReel = slow, Aim = Vector3.forward, Butt = Vector3.up * 2.4f, RodLift = .5f }; s.Step(Dt, In(false)); s.Step(Dt, In(true)); for (int i = 0; i < 3600 && !s.OnBottom; i++) s.Step(Dt, In(false)); Assert.IsTrue(s.OnBottom); e.Fish.Clear(); float t = 0; peak = 0; while (s.State == AnglerState.LureInWater && t < 200) { s.Step(Dt, In(true)); t += Dt; peak = Mathf.Max(peak, s.LureSpeed); } Assert.AreEqual(AnglerState.Idle, s.State); return t;
        }
        [Test] public void ReelingIsQuickAndSlowInTheLureCamera() { float quick = ReelUp(false, 24, out float a), slow = ReelUp(true, 24, out float b); Debug.Log($"[LVN] a drift rig from 79 ft: {quick:0.0} s at up to {a:0.0} m/s, with the lure camera {slow:0.0} s at up to {b:0.0} m/s"); Assert.Less(quick, 9); Assert.That(slow, Is.InRange(18f, 45f)); }
        [Test] public void AFlickHopsTheBaitAndDrawsFishUntilItIsOverdone()
        {
            var e = TestWorld.Eco(SectorId.JerseyReef, 15, .01f); e.Fish.Clear(); var s = TestWorld.Session(e, Loadout.FlukeDrift); AnglerInput In(bool c, bool k = false) => new() { Cast = c, Strike = k, Aim = Vector3.forward, Butt = Vector3.up * 2.4f, RodLift = .5f }; s.Step(Dt, In(false)); s.Step(Dt, In(true)); for (int i = 0; i < 3600 && !s.OnBottom; i++) s.Step(Dt, In(false)); for (int i = 0; i < 120; i++) s.Step(Dt, In(false));
            var f = e.Spawn(Species.Get(SpeciesId.SummerFlounder), new FishGenome { Growth = 1, Boldness = 1, Metabolism = 1, Vigour = 1 }, 2); f.Pos = s.LurePos + Vector3.right * 2; float still = e.LureAppeal(f, s), floor = s.LurePos.y, top = floor; int hops = 0; s.Raised += (_, x) => { if (x == SessionEvent.Jigged) hops++; }; s.Step(Dt, In(false, true)); float stirred = e.LureAppeal(f, s); for (int i = 0; i < 60 * 6; i++) { s.Step(Dt, In(false)); top = Mathf.Max(top, s.LurePos.y); }
            Assert.AreEqual(1, hops); Assert.That(top - floor, Is.InRange(.2f, 1.6f)); Assert.IsTrue(s.OnBottom, "it should flutter back down"); Assert.Greater(stirred, still * 1.2f); float once = 0, often = 0; s.Step(Dt, In(false, true)); once = s.Stir; for (int i = 0; i < 60 * 8; i++) s.Step(Dt, In(false, i % 26 == 0)); s.Step(Dt, In(false)); for (int i = 0; i < 26 && often == 0; i++) { s.Step(Dt, In(false, i == 25)); } often = s.Stir; Debug.Log($"[LVN] a flick lifts the bait {(top - floor) * 39.4f:0} inches, appeal {still:0.00} to {stirred:0.00}; draw {once:0.0} once, {often:0.0} without a pause"); Assert.Less(often, once * .7f);
        }
        [Test] public void ResettingTheLineEndsAnyCastAndFreesTheFish()
        {
            var e = TestWorld.Eco(pop: .02f); var s = TestWorld.Session(e); Assert.IsFalse(s.ResetLine()); for (int i = 0; i < 60; i++) s.Step(Dt, TestWorld.In(true)); Assert.IsTrue(s.ResetLine()); Assert.AreEqual(AnglerState.Idle, s.State); s.Step(Dt, TestWorld.In()); for (int i = 0; i < 60; i++) s.Step(Dt, TestWorld.In(true)); for (int i = 0; i < 900 && s.State != AnglerState.LureInWater; i++) s.Step(Dt, TestWorld.In());
            var f = e.Spawn(Species.Get(SpeciesId.RainbowTrout), new FishGenome { Growth = 1, Boldness = 1, Metabolism = 1, Vigour = 1 }, 1); f.Pos = s.LurePos; s.ForceHook(f, 20); s.Step(Dt, TestWorld.In()); SessionEvent last = 0; s.Raised += (_, x) => last = x; Assert.IsTrue(s.ResetLine()); Assert.AreEqual(SessionEvent.LineReset, last); Assert.AreEqual(AnglerState.Idle, s.State); Assert.AreEqual(0, f.HookedBy.Count); Assert.IsNull(s.Hooked); Assert.IsFalse(s.LureWet);
        }
        [Test] public void TheLureCameraStaysAboveTheSand()
        {
            var c = new LureCamera(); Func<float, float, float> bed = (x, z) => -24 + .4f * Mathf.Sin(x * 2) + .05f * z; var r = new Rng(9); c.Begin(0); for (int i = 0; i < 5000; i++) { c.Turn(new Vector2(r.Range(-9f, 9f), r.Range(-9f, 9f)), r.Range(-1, 2)); Vector3 lure = new(3, bed(3, 5) + .05f, 5); c.Tick(Dt, lure, bed, 0); Assert.GreaterOrEqual(c.Eye.y, bed(c.Eye.x, c.Eye.z) + LureCamera.OffSand - 1e-3f); Assert.LessOrEqual(c.Eye.y, -LureCamera.UnderSurface + 1e-3f); Assert.Greater((c.Look * Vector3.forward).y, -1.01f); }
        }
    }
}
