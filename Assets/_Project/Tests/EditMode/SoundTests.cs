using System;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Core;
using NUnit.Framework;

namespace Leviathan.Tests
{
    public class SoundTests
    {
        const float Dt = 1 / 60f;

        [Test] public void TheSameRecordingNeverComesTwiceInARow()
        {
            var p = new TakePicker(3); var seen = new HashSet<int>(); int was = -1; for (int i = 0; i < 500; i++) { int k = p.Next(5); Assert.That(k, Is.InRange(0, 4)); Assert.That(k, Is.Not.EqualTo(was)); was = k; seen.Add(k); } Assert.That(seen.Count, Is.EqualTo(5)); Assert.That(p.Next(1), Is.Zero); Assert.That(p.Next(2), Is.InRange(0, 1));
        }

        static float Loud(EngineVoice e) => (float)Math.Sqrt(Enumerable.Range(0, 3).Sum(i => e.Layer(i).Volume * e.Layer(i).Volume));
        [Test] public void TheEngineFollowsTheThrottleIdlesAndIsSwitchedOff()
        {
            var e = new EngineVoice(); for (int i = 0; i < 60; i++) e.Step(Dt, 0, 0, false); Assert.That(Loud(e), Is.Zero, "a boat that drifts is silent");
            for (int i = 0; i < 60; i++) e.Step(Dt, 1, 0, false); Assert.That(e.On, Is.EqualTo(1)); float early = e.Revs; for (int i = 0; i < 300; i++) e.Step(Dt, 1, 9, false); Assert.That(e.Revs, Is.GreaterThan(early)); Assert.That(e.Revs, Is.GreaterThan(.9f)); Assert.That(e.Layer(2).Volume, Is.GreaterThan(.9f)); Assert.That(e.Layer(0).Volume, Is.LessThan(.05f));
            for (int i = 0; i < 6 * 60; i++) e.Step(Dt, 0, 1, false); Assert.That(e.On, Is.EqualTo(1), "it idles first"); Assert.That(e.Layer(0).Volume, Is.GreaterThan(.35f)); for (int i = 0; i < 4 * 60; i++) e.Step(Dt, 0, 0, false); Assert.That(Loud(e), Is.Zero, "and then it is off");
        }
        [Test] public void TheThreeEngineRecordingsHandOverWithoutAHole()
        {
            var e = new EngineVoice(); float was = 0; for (int i = 0; i < 600; i++) { e.Step(Dt, 1, 11, false); float l = Loud(e); if (i > 40) { Assert.That(l, Is.GreaterThan(was - .02f)); Assert.That(l, Is.GreaterThan(.4f)); } was = l; for (int k = 0; k < 3; k++) Assert.That(e.Layer(k).Pitch, Is.InRange(.6f, 1.3f)); }
        }
        [Test] public void AnotherBoatIsHeardByItsSpeed() { var e = new EngineVoice(); for (int i = 0; i < 200; i++) e.Step(Dt, 0, 6, true); Assert.That(e.Revs, Is.GreaterThan(.4f)); var d = new EngineVoice(); for (int i = 0; i < 200; i++) d.Step(Dt, 0, .6f, true); Assert.That(Loud(d), Is.Zero, "drifting with the tide"); }

        static List<float> Slaps(float height, float period, float seconds, float dt = Dt) { var s = new SlapEar(); var o = new List<float>(); for (float t = 0; t < seconds; t += dt) { float h = s.Step(dt, height * (float)Math.Sin(2 * Math.PI * t / period)); if (h > 0) o.Add(h); } return o; }
        [Test] public void TheHullIsStruckOnceAWaveAndHarderInARoughSea()
        {
            Assert.That(Slaps(.15f, 3, 60), Is.Empty, "a light chop only laps"); var chop = Slaps(.3f, 3, 60); var rough = Slaps(.6f, 3.5f, 60); Assert.That(chop.Count, Is.InRange(15, 22)); Assert.That(rough.Count, Is.InRange(14, 19)); Assert.That(rough.Average(), Is.GreaterThan(chop.Average() * 2));
            Assert.That(Slaps(.3f, 3, 60, 1 / 144f).Count, Is.EqualTo(chop.Count).Within(2), "the same at another frame rate");
        }
        static int Blows(float height, float period, float seconds) { var b = new HullBlows(3); int n = 0; for (float t = 0; t < seconds; t += Dt) { b.Wait(Dt); for (int k = 0; k < 3; k++) if (b.Step(k, Dt, height * (float)Math.Sin(2 * Math.PI * t / period + k * 1.7)) > 0) n++; } return n; }
        [Test] public void ADriftingHullIsNotKnockedAllTheTime() { Assert.That(Blows(.15f, 3, 60), Is.Zero); Assert.That(Blows(.3f, 3, 60), Is.InRange(4, 11)); Assert.That(Blows(.9f, 3.5f, 60), Is.InRange(8, 30), "a rough sea is heard more often"); }
        [Test] public void AMovedBoatMakesNoBlow() { var s = new SlapEar(); for (int i = 0; i < 20; i++) s.Step(Dt, 0); Assert.That(s.Step(Dt, -3), Is.Zero); for (int i = 0; i < 20; i++) Assert.That(s.Step(Dt, -3), Is.Zero); }

        [Test] public void BirdsCallByDayAndKeepQuietAtNightAndInAStorm()
        {
            Assert.That(BirdCalls.Active(12, 4, 0), Is.EqualTo(1)); Assert.That(BirdCalls.Active(1, 4, 0), Is.Zero); Assert.That(BirdCalls.Active(23, 4, 0), Is.Zero); Assert.That(BirdCalls.Active(12, 20, 0), Is.Zero);
            var b = new BirdCalls(1); int n = 0, terns = 0; for (int i = 0; i < 600 * 60; i++) if (b.Step(Dt, 1, out bool tern, out float e, out float u, out float no)) { n++; if (tern) terns++; Assert.That(Math.Sqrt(e * e + no * no), Is.InRange(17, 76)); Assert.That(u, Is.GreaterThan(5)); } Assert.That(n, Is.InRange(35, 80), "in ten minutes"); Assert.That(terns, Is.InRange(8, n - 8)); for (int i = 0; i < 6000; i++) Assert.That(b.Step(Dt, 0, out _, out _, out _, out _), Is.False);
        }

        [Test] public void EachEarHearsTheSideThatIsNearer()
        {
            var (l, r) = EarGain.Of(-2, 0, 0); Assert.That(l, Is.GreaterThan(r * 2)); (l, r) = EarGain.Of(0, 0, 2); Assert.That(l, Is.EqualTo(r).Within(1e-4f)); Assert.That(l, Is.EqualTo(1).Within(.01f)); var (fl, _) = EarGain.Of(0, 0, 35); Assert.That(fl, Is.EqualTo(.1f).Within(.01f), "ten times as far, a tenth as loud"); (l, r) = EarGain.Of(0, 0, 0); Assert.That(float.IsFinite(l + r));
        }

        static int Steps(float speed, float seconds) { var f = new Footfalls(); int n = 0; for (float t = 0; t < seconds; t += Dt) if (f.Step(Dt, t * speed, 0) > 0) n++; return n; }
        [Test] public void FeetFallAtThePaceOfTheWalk() { Assert.That(Steps(0, 10), Is.Zero); Assert.That(Steps(1.4f, 10), Is.InRange(16, 21)); Assert.That(Steps(3.2f, 10), Is.InRange(27, 33)); var f = new Footfalls(); f.Step(Dt, 0, 0); Assert.That(f.Step(Dt, 50, 0), Is.Zero, "a jump to another place is no step"); }
    }
}
