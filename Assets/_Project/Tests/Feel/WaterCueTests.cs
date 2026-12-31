using System;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.Feel;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests
{
    public class WaterCueTests
    {
        static readonly Ears Deck = new() { Position = new float3(0, 2, 0), Rotation = quaternion.identity }, Diver = new() { Position = new float3(0, -2, 0), Rotation = quaternion.identity, UnderWater = true };
        static AcousticImpulseEvent Sinker(float db = 165) => new() { Origin = new float3(3, 0, 0), Type = ImpulseType.Splashdown, FreqHzBand = new float2(15, 300), SplDb = db, DurationSeconds = .02f, Source = SourceTag.Tackle };
        static float Loudest(SoundSynth s) { var b = new float[HapticSynth.Block * 2]; float most = 0; for (int i = 0; i < 48; i++) { s.Render(default, default, GearFeel.Default, 0, 0, 0, false, b); foreach (float x in b) most = Math.Max(most, Math.Abs(x)); } return most; }
        static WaterLevels At(float boat = 0, float rain = 0, float storm = 0, float shore = float.PositiveInfinity, bool under = false, bool indoors = false) => WaterMix.Levels(boat, rain, storm, shore, under, indoors);
        static IEnumerable<float> All(WaterLevels l) => new[] { l.Open, l.Drift, l.Wake, l.RainLight, l.RainMid, l.RainHeavy, l.Beach, l.Breakers, l.Below };

        // ---- one sound for one splash
        [Test] public void WithoutFilesTheSynthMakesTheSplash() { var s = new SoundSynth(); s.Hear(Sinker(), Deck); Assert.That(Loudest(s), Is.GreaterThan(.001f)); Assert.That(s.Recorded.TryTake(out _), Is.False); }
        [Test] public void WithFilesTheSplashIsHandedOverAndNotMadeTwice()
        {
            var s = new SoundSynth(); s.Recorded.On = true; s.Hear(Sinker(), Deck); Assert.That(Loudest(s), Is.Zero); Assert.That(s.Recorded.TryTake(out var m), Is.True); Assert.That(m.Kind, Is.EqualTo(WaterCue.SinkerIn)); Assert.That(m.At.x, Is.EqualTo(3)); Assert.That(s.Recorded.TryTake(out _), Is.False);
        }
        [Test] public void ADiverStillHearsTheSplashThroughTheWater() { var s = new SoundSynth(); s.Recorded.On = true; s.Hear(Sinker(), Diver); Assert.That(Loudest(s), Is.GreaterThan(.001f)); Assert.That(s.Recorded.TryTake(out _), Is.False); }
        [Test] public void OnlyTheLiftedNetIsHandedOver()
        {
            var s = new SoundSynth(); s.Recorded.On = true; s.Hear(new NetSound { Kind = CueKind.NetWater, Speed = 1 }, Deck); s.Hear(new NetSound { Kind = CueKind.NetHull, Speed = 1 }, Deck); Assert.That(s.Recorded.TryTake(out _), Is.False); Assert.That(Loudest(s), Is.GreaterThan(.001f));
            s = new SoundSynth(); s.Recorded.On = true; s.Hear(new NetSound { Kind = CueKind.NetDrain, Speed = 1 }, Deck); Assert.That(s.Recorded.TryTake(out var m), Is.True); Assert.That(m.Kind, Is.EqualTo(WaterCue.NetOut)); Assert.That(Loudest(s), Is.Zero);
        }
        [Test] public void NothingPilesUpWhileNobodyTakesIt() { var s = new SoundSynth(); s.Recorded.On = true; for (int i = 0; i < 500; i++) s.Hear(Sinker(), Deck); int n = 0; while (s.Recorded.TryTake(out _)) n++; Assert.That(n, Is.LessThanOrEqualTo(32)); s.Hear(Sinker(), Deck); s.Recorded.On = false; Assert.That(s.Recorded.TryTake(out _), Is.False); }

        // ---- the lasting sounds
        [Test] public void EveryLevelStaysInRange() { foreach (float boat in new[] { -1f, 0, 1, 3, 20 }) foreach (float rain in new[] { 0, .05f, .3f, .6f, 1 }) foreach (float storm in new[] { 0f, .5f, 1 }) foreach (float shore in new[] { 0, 20, 100, 400, float.PositiveInfinity }) foreach (bool under in new[] { false, true }) Assert.That(All(At(boat, rain, storm, shore, under)), Is.All.InRange(0, 1)); }
        [Test] public void TheHullLapsAtRestAndHasAWakeUnderWay() { var a = At(0); var b = At(8); Assert.That(a.Drift, Is.GreaterThan(.5f)); Assert.That(a.Wake, Is.Zero); Assert.That(b.Drift, Is.Zero); Assert.That(b.Wake, Is.EqualTo(1).Within(.001)); var none = At(-1); Assert.That(none.Drift + none.Wake, Is.Zero, "nobody hears a hull without a boat"); }
        [Test] public void NothingJumpsWhenSpeedRainOrShoreChangeALittle()
        {
            void Even(string what, Func<float, WaterLevels> f, float from, float to) { float[] was = null; for (int i = 0; i <= 2000; i++) { var now = All(f(from + (to - from) * i / 2000)).ToArray(); if (was != null) for (int k = 0; k < now.Length; k++) Assert.That(Math.Abs(now[k] - was[k]), Is.LessThan(.06f), $"{what} at {i}, sound {k}"); was = now; } }
            Even("speed", x => At(x), 0, 10); Even("rain", x => At(0, x), 0, 1); Even("storm", x => At(0, 0, x), 0, 1); Even("shore", x => At(0, 0, 0, x), 0, 600);
        }
        [Test] public void RainGrowsFromDropsToAShower() { var a = At(0, .1f); var c = At(0, 1); Assert.That(a.RainLight, Is.GreaterThan(.2f)); Assert.That(a.RainHeavy, Is.Zero); Assert.That(c.RainHeavy, Is.GreaterThan(.8f)); Assert.That(c.RainLight, Is.Zero); var dry = At(); Assert.That(dry.RainLight + dry.RainMid + dry.RainHeavy, Is.Zero); }
        [Test] public void UnderWaterOnlyTheWaterBelowIsHeard() { var l = At(8, 1, 1, 10, true); Assert.That(l.Below, Is.EqualTo(1)); Assert.That(All(l).Sum(), Is.EqualTo(1)); }
        [Test] public void SurfComesWithTheShore()
        {
            float Sea(float x, float z) => -20; float Coast(float x, float z) => x < -200 ? 2 : -10; Assert.That(WaterMix.Shore(Sea, 0, 0, .3f), Is.EqualTo(float.PositiveInfinity)); float far = WaterMix.Shore(Coast, 0, 0, .3f), near = WaterMix.Shore(Coast, -190, 0, .3f); Assert.That(far, Is.InRange(200, 280)); Assert.That(near, Is.InRange(10, 15));
            var open = At(); Assert.That(open.Beach + open.Breakers, Is.Zero, "the old reef has no land"); Assert.That(At(shore: far).Breakers, Is.GreaterThan(At(shore: far).Beach)); Assert.That(At(shore: near).Beach, Is.GreaterThan(At(shore: near).Breakers));
        }

        // ---- takes
        [Test] public void NeverTheSameTakeTwiceAndStrongOnesForStrongMoments()
        {
            var p = new TakePicker(3); int was = -1; var seen = new HashSet<int>(); for (int i = 0; i < 400; i++) { int k = p.Pick(WaterCue.Thrash, 6, i % 11 / 10f); Assert.That(k, Is.InRange(0, 5)); Assert.That(k, Is.Not.EqualTo(was)); was = k; seen.Add(k); } Assert.That(seen.Count, Is.EqualTo(6));
            for (int i = 0; i < 50; i++) { Assert.That(p.Pick(WaterCue.SinkerIn, 6, 1), Is.GreaterThanOrEqualTo(4)); Assert.That(p.Pick(WaterCue.Flop, 6, 0), Is.LessThanOrEqualTo(1)); } Assert.That(p.Pick(WaterCue.Rope, 1, 1), Is.Zero);
        }

        // ---- fish at the surface
        static List<WaterMoment> Swim(float seconds, Func<float, float> y, float sideways = 0, Func<float, float> sea = null)
        {
            var w = new SurfaceWatch(new TakePicker(1)); var all = new List<WaterMoment>(); const float dt = 1 / 60f; for (float t = 0; t < seconds; t += dt) { w.Begin(); var m = w.Step(new FishAgentState { FishId = 7, LengthM = .6f, Position = new float3(1, y(t), 2), Velocity = new float3(sideways, (y(t + dt) - y(t)) / dt, 0) }, sea?.Invoke(t) ?? 0, dt); w.End(); if (m.Kind != WaterCue.None) all.Add(m); } return all;
        }
        [Test] public void ALeapIsOneBreachAndOneSplash() { var m = Swim(2, t => -1 + 4 * t - 2.5f * t * t); /* up through the surface and back */ Assert.That(m.Count(x => x.Kind == WaterCue.FishOut), Is.EqualTo(1)); Assert.That(m.Count(x => x.Kind == WaterCue.FishBack), Is.EqualTo(1)); Assert.That(m.FindIndex(x => x.Kind == WaterCue.FishOut), Is.LessThan(m.FindIndex(x => x.Kind == WaterCue.FishBack))); Assert.That(m.All(x => x.At.y == 0), Is.True); }
        [Test] public void AFishLyingInTheSurfaceDoesNotRattle() => Assert.That(Swim(10, t => .03f * (float)Math.Sin(t * 20)), Is.Empty);
        [Test] public void WavesOverAFishThatRidesThemMakeNoSound() { float Sea(float t) => .8f * (float)Math.Sin(t); Assert.That(Swim(10, t => Sea(t) - .2f, 0, Sea).Count(x => x.Kind != WaterCue.Thrash), Is.Zero); }
        [Test] public void AFightAtTheSurfaceSplashesNowAndThen() { int n = Swim(10, t => -.15f, 1.5f).Count(x => x.Kind == WaterCue.Thrash); Assert.That(n, Is.InRange(8, 23)); }
        [Test] public void DeepFishAreSilentAndForgotten() { Assert.That(Swim(5, t => -2, 3), Is.Empty); var w = new SurfaceWatch(new TakePicker(1)); w.Begin(); w.Step(new FishAgentState { FishId = 1, LengthM = .5f }, 0, .02f); w.End(); Assert.That(w.Watched, Is.EqualTo(1)); w.Begin(); w.End(); Assert.That(w.Watched, Is.Zero); }
    }
}
