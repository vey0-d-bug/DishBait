using System;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.Feel;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests
{
    public class FeelTests
    {
        static readonly float3 Right = new(1, 0, 0); static quaternion Yaw(double deg) => new() { value = new float4(0, (float)Math.Sin(deg * Math.PI / 360), 0, (float)Math.Cos(deg * Math.PI / 360)) }; static readonly quaternion Ahead = Yaw(0);
        static List<Cue> Read(TouchReader r, int steps, Func<int, TactileTelemetryFrame> f, float speed = 0) { var all = new List<Cue>(); for (int i = 0; i < steps; i++) { r.Begin(); r.Step(f(i), speed, 0, Right); all.AddRange(r.Cues.ToArray()); } return all; }
        /// <summary>The strongest frequency between 15 and 600 Hz.</summary>
        static double Loudest(float[] mono, double low = 15, double high = 600) { double best = 0, at = 0; for (double hz = low; hz <= high; hz *= 1.03) { double s = 0, c = 0; for (int i = 0; i < mono.Length; i++) { double a = 2 * Math.PI * hz * i / 48000; s += mono[i] * Math.Sin(a); c += mono[i] * Math.Cos(a); } double p = s * s + c * c; if (p > best) { best = p; at = hz; } } return at; }
        static float[] Grip(HapticSynth h, Cue[] first, TouchLevels t, int steps, GearFeel gear) { var o = new List<float>(); var b = new float[HapticSynth.Block * 2]; for (int i = 0; i < steps; i++) { h.Render(i == 0 ? first : Array.Empty<Cue>(), t, gear, b); for (int k = 0; k < b.Length; k += 2) o.Add(b[k]); } return o.ToArray(); }
        static double Rms(IEnumerable<float> x) => Math.Sqrt(x.Average(v => (double)v * v));

        // ---- the hand
        [TestCase(SubstrateId.Silt, 20, 45)] [TestCase(SubstrateId.Sand, 80, 160)] [TestCase(SubstrateId.Gravel, 80, 160)] [TestCase(SubstrateId.Cobble, 180, 350)] [TestCase(SubstrateId.Bedrock, 180, 350)] [TestCase(SubstrateId.ArtificialReef, 240, 350)]
        public void EachBottomKnocksInItsOwnRange(SubstrateId s, int low, int high)
        {
            foreach (float hit in new[] { .03f, .4f })
            {
                var cue = Read(new TouchReader(), 20, i => new TactileTelemetryFrame { LineTensionN = 5, Substrate = i == 10 ? s : 0, ContactImpulse = i == 10 ? hit : 0 }).Single(); Assert.That(cue.Kind, Is.EqualTo(CueKind.Knock)); Assert.That(cue.Hz, Is.InRange(low, high));
                double hz = Loudest(Grip(new HapticSynth(), new[] { cue }, default, 40, GearFeel.Default)); Assert.That(hz, Is.InRange(low * .7, high * 1.15), "what the grip really plays");
            }
        }
        [Test] public void AHarderKnockIsStrongerAndNothingTouchedIsNothingFelt()
        {
            Cue Hit(float ns) => Read(new TouchReader(), 5, i => new TactileTelemetryFrame { Substrate = i == 3 ? SubstrateId.Sand : 0, ContactImpulse = i == 3 ? ns : 0 }).Single(); Assert.That(Hit(.3f).Strength, Is.GreaterThan(Hit(.05f).Strength * 1.5f)); Assert.That(Read(new TouchReader(), 500, i => new TactileTelemetryFrame { LineTensionN = 8, RodTipAccel = new float3(0, -9.81f, 0) }), Is.Empty);
        }
        [Test] public void GravelTicksComeAsFastAsTheStonesPass()
        {
            int Ticks(float speed, SubstrateId s) => Read(new TouchReader(), 2400, i => new TactileTelemetryFrame { LineTensionN = 5, Substrate = s, ContactImpulse = .0125f }, speed).Count(c => c.Kind == CueKind.Grain); Assert.That(Ticks(.3f, SubstrateId.Gravel), Is.InRange(160, 240)); Assert.That(Ticks(.6f, SubstrateId.Gravel), Is.InRange(320, 480)); Assert.That(Ticks(.3f, SubstrateId.Cobble), Is.InRange(15, 35)); Assert.That(Ticks(0, SubstrateId.Gravel), Is.Zero);
        }
        [Test] public void ATakeOnTheDropIsWeightlessThenATick()
        {
            var r = new TouchReader(); var cues = Read(r, 480, i => new TactileTelemetryFrame { LineTensionN = i < 240 ? 8 : .2f, BiteImpulse = i == 300 ? .03f : 0, Time = i / 240.0 }); Assert.That(cues.Select(c => c.Kind), Is.EqualTo(new[] { CueKind.SlackDrop, CueKind.Bite })); Assert.That(cues[0].Time, Is.EqualTo(1).Within(.005));
            var h = new HapticSynth(); var pull = new TouchLevels { TensionN = 30 }; double held = Rms(Grip(h, Array.Empty<Cue>(), pull, 240, GearFeel.Default).Skip(24000)); var loose = Grip(h, new[] { cues[0] }, default, 24, GearFeel.Default); Assert.That(held, Is.GreaterThan(.01)); Assert.That(Rms(loose.Skip(2400)), Is.LessThan(held * .1), "the hum of the pull is gone within 50 ms");
        }
        [Test] public void NothingIsCalledABiteWithoutAPushFromAMouth()
        {
            var trip = new TestTrip(); var bites = new List<double>(); trip.EachMicro = () => { foreach (var c in trip.Module.Touch.Cues) if (c.Kind == CueKind.Bite) bites.Add(c.Time); }; trip.Drift(); Assert.That(bites.Count, Is.EqualTo(3));
        }
        [Test] public void BraidTellsMoreThanFluoroAndFluoroMoreThanMono()
        {
            GearFeel G(LineKind k, float stretch) { var g = GearFeel.Default; g.Line = k; g.StretchPercent = stretch; return g; } float Felt(GearFeel g) => Read(new TouchReader { Gear = g }, 5, i => new TactileTelemetryFrame { BiteImpulse = i == 2 ? .02f : 0 }).Single().Strength;
            float b = Felt(G(LineKind.Braid, 3.5f)), f = Felt(G(LineKind.Fluoro, 14)), m = Felt(G(LineKind.Mono, 24)); Assert.That(b, Is.GreaterThan(f * 1.2f)); Assert.That(f, Is.GreaterThan(m * 1.2f)); Assert.That(m, Is.GreaterThan(.04f), "a mono player still feels it");
        }
        [Test] public void WeedLetsGoWithAPop() { var c = Read(new TouchReader(), 300, i => new TactileTelemetryFrame { LineTensionN = i < 200 ? 4 + i * .05f : 3, Substrate = i < 200 ? SubstrateId.DenseWeed : 0, ContactImpulse = i < 200 ? .01f : 0 }, .1f); Assert.That(c.Count(x => x.Kind == CueKind.WeedPop), Is.EqualTo(1)); }
        [Test] public void AFouledLureStopsHummingAtOnce()
        {
            var h = new HapticSynth(); var gear = GearFeel.Default; double runs = Rms(Grip(h, Array.Empty<Cue>(), new TouchLevels { TensionN = 6, WobbleHz = 11 }, 240, gear).Skip(24000)), fouled = Rms(Grip(h, Array.Empty<Cue>(), new TouchLevels { TensionN = 6 }, 12, gear)); Assert.That(runs, Is.GreaterThan(fouled * 5));
        }
        [Test] public void TheDragClicksWithTheSpool()
        {
            foreach (float rpm in new[] { 60f, 420f, 900f }) Assert.That(Read(new TouchReader(), 480, i => new TactileTelemetryFrame { DragRpm = rpm, DragLoad = 1 }).Count, Is.EqualTo(rpm / 60 * 30 * 2).Within(1));
            var gaps = new List<double>(); double last = -1; foreach (var c in Read(new TouchReader(), 480, i => new TactileTelemetryFrame { DragRpm = 420, Time = i / 240.0 })) { double t = c.Time + c.Offset / 240; if (last > 0) gaps.Add(t - last); last = t; } Assert.That(gaps.Max() - gaps.Min(), Is.LessThan(2e-4), "even spacing, although the simulation only steps 240 times a second");
        }
        [Test] public void APlainPadShowsWhatItsMotorsCan()
        {
            var m = new MotorFeel(); Cue Low() => new() { Kind = CueKind.Knock, Hz = 30, Strength = .6f }; m.Step(new[] { Low() }, default, GearFeel.Default, 1 / 240f); Assert.That(m.Low, Is.GreaterThan(.5f)); Assert.That(m.High, Is.Zero); for (int i = 0; i < 7; i++) m.Step(default, default, GearFeel.Default, 1 / 240f); Assert.That(m.Low, Is.GreaterThan(.5f), "held long enough for a motor to spin up"); for (int i = 0; i < 120; i++) m.Step(default, default, GearFeel.Default, 1 / 240f); Assert.That(m.Low, Is.Zero, "and it ends");
            m.Step(new[] { new Cue { Kind = CueKind.Bite, Hz = 260, Strength = .3f } }, default, GearFeel.Default, 1 / 240f); Assert.That(m.High, Is.GreaterThan(.3f));
        }
        [Test] public void EverybodyGetsTheSameNews()
        {
            // The same take must show in fine haptics, motors, rod tip, line meter and sound.
            var t = new TestTrip(); var m = t.Module; bool bite = false; int left = -1; double hands = 0, ears = 0, motor = 0, tip = 0; var ear = new float[400]; m.ToHands = b => { if (left > 0) hands = Math.Max(hands, b.Max(Math.Abs)); };
            t.EachMicro = () => { foreach (var c in m.Touch.Cues) if (c.Kind == CueKind.Bite && !bite) { bite = true; left = 24; } if (left-- > 0) { motor = Math.Max(motor, m.Motors.High); tip = Math.Max(tip, Math.Abs(m.Tip.Up)); } }; t.Drift(); Assert.That(hands, Is.GreaterThan(.15)); Assert.That(motor, Is.GreaterThan(.2)); Assert.That(tip, Is.GreaterThan(.002)); Assert.That(tip, Is.LessThan(.0301));
            var s = new SoundSynth(); s.Render(new[] { new Cue { Kind = CueKind.Bite, Strength = .4f } }, default, GearFeel.Default, 3, 0, 0, false, ear); ears = ear.Max(Math.Abs); Assert.That(ears, Is.GreaterThan(.02)); Assert.That(m.Casts.Last(true).Felt.Count(f => f.Kind == CueKind.Bite), Is.EqualTo(3));
        }
        [Test] public void NothingIsEverTooLoudOrBroken() { var t = new TestTrip(); float most = 0; bool sane = true; t.Module.ToHands = b => { foreach (float x in b) { most = Math.Max(most, Math.Abs(x)); sane &= !float.IsNaN(x); } }; t.Drift(); Assert.That(sane); Assert.That(most, Is.InRange(.3f, 1f)); }

        // ---- triggers and pads
        [Test] public void TheReelTriggerStiffensWithThePullAndRatchetsWhenTheDragSlips()
        {
            TriggerEffect At(float load, float rpm) { var f = new TriggerFeel(); for (int i = 0; i < 240; i++) f.Step(new TouchLevels { DragLoad = load, DragRpm = rpm }, GearFeel.Default, false, 1 / 240f); return f.Right; } Assert.That(At(0, 0).Mode, Is.EqualTo(TriggerEffect.Off)); Assert.That(At(.3f, 0).Strength, Is.LessThan(At(.9f, 0).Strength)); Assert.That(At(.9f, 0).Mode, Is.EqualTo(TriggerEffect.Feedback)); Assert.That(At(1, 300).Mode, Is.EqualTo(TriggerEffect.Vibration)); Assert.That(At(1, 60).Hz, Is.EqualTo(30));
            var n = new TriggerFeel(); int changes = 0; var last = n.Right; for (int i = 0; i < 2400; i++) { n.Step(new TouchLevels { DragLoad = .5f + .05f * (float)Math.Sin(i * .3) }, GearFeel.Default, false, 1 / 240f); if (!n.Right.Equals(last)) { changes++; last = n.Right; } } Assert.That(changes, Is.LessThan(8), "a trembling line must not make the trigger chatter");
        }
        [Test] public void TriggerMessagesMatchThePublishedLayout()
        {
            var b = new byte[11]; TriggerEffect.Resist(0, 8).Write(b); Assert.That(b, Is.EqualTo(new byte[] { 0x21, 0xFF, 3, 0xFF, 0xFF, 0xFF, 0x3F, 0, 0, 0, 0 })); TriggerEffect.Resist(9, 1).Write(b); Assert.That(b, Is.EqualTo(new byte[] { 0x21, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0 })); TriggerEffect.Shake(8, 3, 40).Write(b); Assert.That(b, Is.EqualTo(new byte[] { 0x26, 0, 3, 0, 0, 0, 0x12, 0, 0, 40, 0 })); TriggerEffect.None.Write(b); Assert.That(b[0], Is.EqualTo(5)); Assert.That(TriggerEffect.Shake(1, 0, 9).Mode, Is.EqualTo(TriggerEffect.Off)); default(TriggerEffect).Write(b); Assert.That(b[0], Is.EqualTo(5));
        }

        // ---- sound
        [Test] public void TheLineHumsHigherUnderPull() { var g = GearFeel.Default; float quiet = SoundSynth.Hum(g, 10, 5, 1, out _); Assert.That(quiet, Is.Zero); SoundSynth.Hum(g, 10, 5, 6, out var a); SoundSynth.Hum(g, 40, 5, 6, out var b); Assert.That(a.y - a.x, Is.EqualTo((b.y - b.x) / 2).Within(.5), "the string's own notes double when the pull is four times as strong"); Assert.That(a.y, Is.InRange(5500, 6500), "eddies behind .2 mm of braid in 6 m/s of wind"); }
        [Test] public void DistantSoundsAreLaterAndSofterAndMostStayUnderWater()
        {
            var up = new Ears { Position = new float3(0, 2, 0), Rotation = Ahead }; var under = new Ears { Position = new float3(0, -5, 0), Rotation = Ahead, UnderWater = true }; AcousticImpulseEvent E(ImpulseType t, float x, float y) => new() { Type = t, Origin = new float3(x, y, 0), SplDb = 165, FreqHzBand = new float2(200, 2000), DurationSeconds = .2f };
            Assert.That(SoundSynth.Arrives(E(ImpulseType.BottomKnock, 5, -20), up, out _), Is.Zero); float near = SoundSynth.Arrives(E(ImpulseType.BottomKnock, 5, -10), under, out _), far = SoundSynth.Arrives(E(ImpulseType.BottomKnock, 80, -10), under, out float late); Assert.That(near, Is.GreaterThan(far)); Assert.That(far, Is.GreaterThan(0)); Assert.That(late, Is.EqualTo(80.2 / 1500).Within(.001));
            Assert.That(SoundSynth.Arrives(E(ImpulseType.Splashdown, 30, 0), up, out float air), Is.GreaterThan(0)); Assert.That(air, Is.EqualTo(30.07 / 343).Within(.001)); double L(float x, bool right) { var s = new SoundSynth(); s.Hear(E(ImpulseType.Splashdown, x, 0), up); var b = new float[400]; double sum = 0; for (int i = 0; i < 60; i++) { s.Render(default, default, GearFeel.Default, 0, 0, 0, false, b); for (int k = right ? 1 : 0; k < 400; k += 2) sum += b[k] * b[k]; } return sum; } Assert.That(L(10, true), Is.GreaterThan(L(10, false) * 3)); Assert.That(L(-10, false), Is.GreaterThan(L(-10, true) * 3));
        }
        [Test] public void AMotorPostedInPiecesSoundsLikeOne()
        {
            var s = new SoundSynth(); var ears = new Ears { Position = new float3(0, 1, 0), Rotation = Ahead }; var b = new float[400]; var level = new List<double>(); var few = new List<float>(); for (int i = 0; i < 960; i++) { if (i % 24 == 0) s.Hear(new AcousticImpulseEvent { Time = i / 240.0, Type = ImpulseType.MotorWhine, Origin = new float3(1, -.4f, 0), SplDb = 150, FreqHzBand = new float2(700, 760), DurationSeconds = .1f }, ears); s.Render(default, default, GearFeel.Default, 0, 0, 0, false, b); if (i >= 48) few.AddRange(b); if (few.Count == 9600) { level.Add(Rms(few)); few.Clear(); } } Assert.That(level.Min(), Is.GreaterThan(level.Average() * .5), "no gaps between the pieces"); Assert.That(level.Max(), Is.LessThan(level.Average() * 1.5));
        }
        [Test] public void SamplesWaitButNeverPileUp()
        {
            var r = new SampleRing(100, 300); var x = new float[80]; Array.Fill(x, .5f); var o = new float[40]; r.Write(x); r.Read(o); Assert.That(o.Max(), Is.Zero); r.Write(x); r.Write(x); r.Read(o); Assert.That(o[0], Is.EqualTo(.5f)); for (int i = 0; i < 20; i++) r.Write(x); r.Read(o); Assert.That(r.Waiting, Is.LessThanOrEqualTo(100)); var rest = new float[2000]; r.Read(rest); Assert.That(rest[^1], Is.LessThan(1e-3f)); Assert.That(r.Starved, Is.EqualTo(1));
        }

        // ---- fairness
        [Test] public void NothingAboutFishBeforeTheCastIsOver()
        {
            var t = new TestTrip { Cast = 1 }; t.Run(2, 5, _ => new float3(0, -20, 0)); t.Fish(3, SenseChannel.Smell, TraceReason.Detected, 2, 1, new float3(2, -20, 0)); t.Run(1, 5, _ => new float3(0, -20, 0)); Assert.That(t.Module.Replay, Is.Null); Assert.That(t.Module.Live, Is.Null); Assert.That(t.Module.Casts.Fishing); t.World.Live = true; Assert.That(t.Module.Live.Traces.Count, Is.EqualTo(1)); t.World.Live = false; t.Home(); Assert.That(t.Module.Replay.Traces.Count, Is.EqualTo(1)); t.World.Replay = false; Assert.That(t.Module.Replay, Is.Null, "tournament"); Assert.That(t.Module.Casts.Earlier(0, false), Is.Null);
        }
        [Test] public void AJumpingFishDoesNotEndTheCast() { var t = new TestTrip { Cast = 1 }; t.Run(1, 5, _ => new float3(0, -2, 0)); t.Run(2, 5, _ => new float3(0, 1.5f, 0)); Assert.That(t.Module.Replay, Is.Null); t.Home(); Assert.That(t.Module.Replay.Seconds, Is.EqualTo(3).Within(.05)); }
        [Test] public void RecordsFindTheirCastEvenLateAndOthersStayOut()
        {
            var t = new TestTrip { Cast = 1 }; t.Run(1, 5, _ => new float3(0, -20, 0)); t.Fish(9, SenseChannel.Smell, TraceReason.Detected, 2, 1, new float3(2, -20, 0), 5); t.Home(); t.Cast = 2; t.Run(1, 5, _ => new float3(0, -20, 0)); t.Cast = 1; t.Fish(3, SenseChannel.Hearing, TraceReason.Detected, 2, 1, new float3(2, -20, 0)); t.Cast = 2; t.Run(.5f, 5, _ => new float3(0, -20, 0)); Assert.That(t.Module.Replay.Id, Is.EqualTo(1)); Assert.That(t.Module.Replay.Traces.Select(x => x.Trace.FishId), Is.EqualTo(new uint[] { 3 })); t.Home(); Assert.That(t.Module.Replay.Id, Is.EqualTo(2)); Assert.That(t.Module.Replay.Traces, Is.Empty);
        }
        [Test] public void AnotherWorldWipesEverything()
        {
            var t = new TestTrip(); t.Drift(); Assert.That(t.Module.Replay, Is.Not.Null); t.Cast = 5; t.Run(.5f, 20, _ => new float3(0, -20, 0)); t.Fish(3, SenseChannel.Smell, TraceReason.Detected, 2, 1, default); t.World.TouchFrames.Post(new TactileTelemetryFrame { BiteImpulse = .1f, LineTensionN = 50 }); t.World.World = 2; t.World.HasLure = false; float most = 0; t.Module.ToHands = b => most = Math.Max(most, b.Max(Math.Abs)); t.Module.Step(SimLoops.Meso, 3, 1 / 60f); t.Module.Step(SimLoops.Micro, 3, 1 / 240f);
            Assert.That(t.Module.Replay, Is.Null); Assert.That(t.Module.Casts.Fishing, Is.False); Assert.That(t.Module.Touch.Cues.Length, Is.Zero); Assert.That(most, Is.LessThan(.001f)); t.World.HasLure = true; t.Time = 3; t.Cast = 1; t.Run(1, 5, _ => new float3(0, -20, 0)); t.Home(); Assert.That(t.Module.Replay.Id, Is.EqualTo(1)); Assert.That(t.Module.Replay.Traces, Is.Empty);
        }

        // ---- the explanation
        [Test] public void EveryWordComesFromARecord()
        {
            var t = new TestTrip(); t.Drift(); var c = t.Module.Replay; var s = CastStory.Tell(c, true); Assert.That(s.Fish.Select(f => f.FishId), Is.EqualTo(new uint[] { 8, 42, 17, 31 })); Assert.That(s.Fish[0].Headline, Is.EqualTo("Hooked")); Assert.That(s.Fish[1].Headline, Is.EqualTo("Held the bait for 1.4 s, then spat it out. You could feel it at once")); Assert.That(s.Fish[2].Headline, Is.EqualTo("Turned away: it saw the line")); Assert.That(s.Fish[2].Try, Does.Contain("leader")); Assert.That(s.Fish[3].Headline, Is.EqualTo("Didn't notice the bait. Hearing came closest, 93% of what this fish needs"));
            Assert.That(s.Summary, Does.Contain("3 fish noticed your bait, 2 took it, 1 came close")); Assert.That(s.Fish.Sum(f => f.Steps.Count), Is.EqualTo(c.Traces.Count)); Assert.That(s.Fish[2].Steps[0].Text, Does.Contain("Contrast left"));
        }
        [Test] public void WithoutRecordsItSaysSoAndInventsNothing()
        {
            var t = new TestTrip { Cast = 1 }; t.Run(4, 5, _ => new float3(0, -20, 0)); t.Home(); var s = CastStory.Tell(t.Module.Replay, true); Assert.That(s.Fish, Is.Empty); Assert.That(s.Summary, Does.EndWith("No fish noticed your bait."));
            var c = new CastRecord { Id = 1, End = 5, Over = true, Lost = 3 }; c.Traces.Add(new TraceRecord { Trace = new FishDiagnosticTrace { FishId = 1, Reason = TraceReason.Approached, DistanceM = 2 } }); s = CastStory.Tell(c, false); Assert.That(s.Summary, Does.Contain("3 records were lost")); Assert.That(s.Fish[0].Headline, Is.EqualTo("Came to 2.0 m. No reason for leaving was recorded")); Assert.That(s.Fish[0].Steps[0].Text, Does.Not.Contain("%"));
        }
        [Test] public void EveryReasonHasWords()
        {
            foreach (TraceReason r in Enum.GetValues(typeof(TraceReason))) foreach (SenseChannel q in Enum.GetValues(typeof(SenseChannel))) { var c = new CastRecord { Id = 1, End = 5, Over = true }; c.Traces.Add(new TraceRecord { Trace = new FishDiagnosticTrace { FishId = 1, Reason = r, Sense = q, Signal = 1, Threshold = 2, DistanceM = 1 } }); var f = CastStory.Tell(c, true).Fish[0]; Assert.That(f.Headline, Is.Not.Empty); Assert.That(f.Headline, Does.Not.Contain("no words")); Assert.That(f.Steps[0].Text, Does.Not.Contain("no words")); }
        }
        [Test] public void WaterIsOnlyQuotedWhenItWasMeasured()
        {
            var t = new TestTrip { Cast = 1 }; t.Run(1, 5, _ => new float3(0, -20, 0)); t.Fish(3, SenseChannel.Sight, TraceReason.Detected, 2, 1, new float3(3, -20, 0)); t.Run(.1f, 5, _ => new float3(0, -20, 0)); t.Home(); Assert.That(t.Module.Replay.Traces[0].Water.Known); Assert.That(t.Module.Replay.Traces[0].Water.Contrast, Is.EqualTo(Math.Exp(-.21 * 3)).Within(.02));
            t.Time -= .2; t.Fish(4, SenseChannel.Sight, TraceReason.Detected, 2, 1, new float3(3, -20, 0)); t.Time += 5; t.Module.Step(SimLoops.Meso, t.Time, 1 / 60f); Assert.That(t.Module.Replay.Traces[1].Water.Known, Is.False);
        }
        [Test] public void TheSheetKeepsToItsPlace()
        {
            var t = new TestTrip(); t.Drift(); var c = t.Module.Replay; var story = CastStory.Tell(c, true); for (int k = 0; k < story.Fish.Count; k++) foreach (double at in new[] { c.Start, (c.Start + c.End) / 2, c.End }) { var s = new RecordedSheet(); ReplaySheet.Draw(s, c, story, k, at, true); Assert.That(s.Points.All(p => p.x >= -2 && p.x <= ReplaySheet.W + 2 && p.y >= -2 && p.y <= ReplaySheet.H + 2)); Assert.That(s.Points.Count(p => p.y > 96 && p.y < 496 && p.x > 30 && p.x < 666), Is.GreaterThan(4), "the map shows something"); Assert.That(s.Texts.All(x => x.At.x >= 0 && x.At.y >= 0 && x.At.y + x.Size <= ReplaySheet.H)); Assert.That(s.Spots.Count, Is.EqualTo(4)); }
            var empty = new CastRecord { Id = 1, End = 1, Over = true }; ReplaySheet.Draw(new RecordedSheet(), empty, CastStory.Tell(empty, true), 0, 0, true); Assert.That(ReplaySheet.TimeAt(c, new float2(28, 600), out double first)); Assert.That(first, Is.EqualTo(c.Start)); Assert.That(ReplaySheet.TimeAt(c, new float2(300, 200), out _), Is.False);
        }

        // ---- controls, seats and poses
        [Test] public void TheRodsOwnMotionReachesTheTackle()
        {
            var s = new ControlShaper(); AnglerControlInput o = default; for (int i = 0; i < 120; i++) o = s.Step(new ReelHands { Crank = 1 }, new float3(i * .01f, 1, 0), Yaw(i * .75), 1 / 60f); Assert.That(o.RodVelocity.x, Is.EqualTo(.6f).Within(.001)); Assert.That(o.RodAngularVelocity.y, Is.EqualTo(45 * Math.PI / 180).Within(.002)); Assert.That(o.CrankRpm, Is.EqualTo(190)); float drag = o.DragSetting; o = s.Step(new ReelHands { DragClicks = 2, FreeSpool = true, Thumb = 3 }, default, Ahead, 1 / 60f); Assert.That(o.DragSetting, Is.EqualTo(drag + .1f).Within(1e-5)); Assert.That(o.FreeSpool, Is.EqualTo(1)); Assert.That(o.ThumbPressure, Is.EqualTo(1)); s.Clear(); o = s.Step(default, new float3(500, 0, 0), Ahead, 1 / 60f); Assert.That(o.RodVelocity.x, Is.Zero, "a new world is not a fast rod");
        }
        [Test] public void SeatsAndPosesComeBackToWhereTheAnglerStands()
        {
            var boat = new BoatState { BoatId = 2, Position = new float3(10, .3f, 5), Rotation = Yaw(70) }; var body = new AnglerBody { AnglerId = 4, Player = 1, BoatId = 2, Feet = new float3(11, .8f, 6), Facing = Yaw(100), Head = new float3(11.1f, 2.4f, 6), HeadRotation = Yaw(130), HasPose = true, RodButt = new float3(11.4f, 1.9f, 6.2f), RodRotation = Yaw(95) }; var r = new AnglerRoster(); var sun = new float3(.6f, -.8f, 0); r.Set(new[] { body, new AnglerBody { AnglerId = 9, BoatId = uint.MaxValue, Feet = new float3(80, 1, 0), Facing = Ahead, Head = new float3(80, 2.6f, 0) } }, new[] { boat }, sun, 1, 1); body.Head.x += .1f; r.Set(new[] { body }, new[] { boat }, sun, 1.1, 1);
            var seats = new AnglerSeat[4]; Assert.That(r.CopySeats(seats), Is.EqualTo(1)); SpaceFormulas.Body(seats[0], boat, out var at, out var facing); Assert.That(at.x, Is.EqualTo(11).Within(1e-4)); Assert.That(at.z, Is.EqualTo(6).Within(1e-4)); Assert.That(r.TryGetPose(4, out var pose)); var butt = SpaceFormulas.Out(at, facing, pose.RodButt); Assert.That(butt.x, Is.EqualTo(11.4f).Within(1e-4)); Assert.That(butt.z, Is.EqualTo(6.2f).Within(1e-4)); Assert.That(r.TryGetPose(9, out _), Is.False);
            var seen = new AnglerPresence[4]; r.CopyPresence(seen); Assert.That(seen[0].Velocity.x, Is.EqualTo(1).Within(.01)); Assert.That(seen[0].ShadowPoint.x, Is.EqualTo(11.2 + 2.4 * .75).Within(.01)); Assert.That(seen[0].OnBoat, Is.EqualTo(1)); body.Head.x += 500; r.Set(new[] { body }, new[] { boat }, sun, 1.2, 2); r.CopyPresence(seen); Assert.That(seen[0].Velocity.x, Is.Zero);
        }
        [Test] public void ANewWorldOrAJumpCutsThePictureHistory()
        {
            var v = new ViewList(); RenderView At(float x) => new() { ViewId = 1, Position = new float3(x, 2, 0), Width = 100, Height = 100 }; byte Cut(float x, uint world) { v.Set(new[] { At(x) }, world); var o = new RenderView[2]; Assert.That(v.CopyViews(o), Is.EqualTo(1)); return o[0].Cut; } Assert.That(Cut(0, 1), Is.EqualTo(1)); Assert.That(Cut(.1f, 1), Is.Zero); Assert.That(Cut(50, 1), Is.EqualTo(1)); Assert.That(Cut(50, 1), Is.Zero); Assert.That(Cut(50, 2), Is.EqualTo(1));
        }
        [Test] public void SonarKnobsStartOnAutomaticAndStepThroughRanges() { var k = SonarKnobs.Start; Assert.That(k.RangeM, Is.Zero); k = SonarKnobs.Range(k, 1); Assert.That(k.RangeM, Is.EqualTo(10)); for (int i = 0; i < 20; i++) k = SonarKnobs.Range(k, 1); Assert.That(k.RangeM, Is.EqualTo(100)); for (int i = 0; i < 20; i++) k = SonarKnobs.Range(k, -1); Assert.That(k.RangeM, Is.Zero); }

        // ---- the spool
        static Func<int, TactileTelemetryFrame> Reel(Func<double, TactileTelemetryFrame> at) => i => { var f = at(i / 240.0); f.Time = i / 240.0; return f; };
        static float[] Ear(SoundSynth s, float rpm, int steps, GearFeel gear) { var o = new List<float>(); var b = new float[400]; for (int i = 0; i < steps; i++) { s.Render(default, new TouchLevels { SpoolRpm = rpm }, gear, 0, 0, 0, false, b); for (int k = 0; k < 400; k += 2) o.Add(b[k]); } return o.ToArray(); }
        // ---- recordings
        static float[] Tone(float hz, int n) => Enumerable.Range(0, n).Select(i => (float)Math.Sin(2 * Math.PI * hz * i / 48000) * .5f).ToArray();
        static Takes Recorded() { var t = new Takes(); t.Set(Take.DragClick, Enumerable.Range(0, 200).Select(i => i == 0 ? 1f : 0f).ToArray()); t.Set(Take.Splash, Tone(700, 9600)); t.Set(Take.Plop, Tone(1900, 9600)); t.SetReel(Tone(500, 48000)); return t; }
        [Test] public void EveryClickOfTheDragPlaysOneRecording()
        {
            var s = new SoundSynth { Takes = Recorded() }; var b = new float[400]; int heard = 0; for (int i = 0; i < 240; i++) { s.Render(i % 4 == 0 ? new[] { new Cue { Kind = CueKind.DragClick, Strength = 1, Offset = .5f } } : default, default, GearFeel.Default, 0, 0, 0, false, b); if (i < 40) continue; for (int k = 0; k < 400; k += 2) if (Math.Abs(b[k]) > .1f) { heard++; if (i % 4 == 0) Assert.That(k / 2, Is.EqualTo(100), "at its own sample"); } } Assert.That(heard, Is.EqualTo(50));
        }
        [Test] public void TheRecordedReelTurnsWithTheSpool()
        {
            float[] Turn(float rpm) => Ear(new SoundSynth { Takes = Recorded() }, rpm, 96, GearFeel.Default).Skip(9600).ToArray(); double Hz(float rpm) => Loudest(Turn(rpm), 100, 1600);
            Assert.That(Hz(Takes.ReelRpm), Is.EqualTo(500).Within(15)); Assert.That(Hz(-1400), Is.GreaterThan(Hz(-Takes.ReelRpm) * 1.4)); Assert.That(Rms(Turn(-420)), Is.GreaterThan(.02), "winding in is heard"); Assert.That(Rms(Turn(0)), Is.Zero);
            var s = new SoundSynth { Takes = Recorded() }; Ear(s, 900, 96, GearFeel.Default); var stop = Ear(s, 0, 96, GearFeel.Default); double jump = 0; for (int i = 1; i < stop.Length; i++) jump = Math.Max(jump, Math.Abs(stop[i] - stop[i - 1])); Assert.That(jump, Is.LessThan(.1), "it ends without a click"); Assert.That(Rms(stop.Skip(9600)), Is.LessThan(1e-3));
        }
        [Test] public void ASinkerPlopsAndANetSplashes()
        {
            double Heard(SourceTag from) { var s = new SoundSynth { Takes = Recorded() }; s.Hear(new AcousticImpulseEvent { Origin = new float3(3, 0, 0), Type = ImpulseType.Splashdown, SplDb = 165, FreqHzBand = new float2(200, 2000), DurationSeconds = .1f, Source = from }, new Ears { Position = new float3(0, 2, 0), Rotation = Ahead }); return Loudest(Ear(s, 0, 40, GearFeel.Default), 300, 2600); }
            Assert.That(Heard(SourceTag.Tackle), Is.EqualTo(1900).Within(130)); Assert.That(Heard(default), Is.EqualTo(770).Within(60));
        }
        [Test] public void ManyRecordingsAtOnceStayWithinBounds() { var s = new SoundSynth { Takes = Recorded() }; var ears = new Ears { Position = new float3(0, 2, 0), Rotation = Ahead }; for (int i = 0; i < 200; i++) s.Hear(new AcousticImpulseEvent { Origin = new float3(1, 0, 0), Type = ImpulseType.Splashdown, SplDb = 190, FreqHzBand = new float2(200, 2000), DurationSeconds = .1f }, ears); Assert.That(Ear(s, 9000, 60, GearFeel.Default).Max(Math.Abs), Is.LessThanOrEqualTo(1)); }

        [Test] public void TheWhineFollowsTheSpool()
        {
            foreach (float rpm in new[] { 1100f, 6000f, 15000f }) { double want = rpm / 60 * GearFeel.Default.WhinePerTurn; var x = Ear(new SoundSynth(), rpm, 72, GearFeel.Default).Skip(4800).ToArray(); Assert.That(Loudest(x, want * .5, want * 1.5), Is.EqualTo(want).Within(want * .03)); }
            double R(float rpm, GearFeel g) => Rms(Ear(new SoundSynth(), rpm, 72, g).Skip(4800)); var gear = GearFeel.Default; Assert.That(R(1100, gear), Is.GreaterThan(.005)); Assert.That(R(15000, gear), Is.GreaterThan(R(1100, gear) * 2)); Assert.That(R(-1100, gear), Is.InRange(1e-4, R(1100, gear) * .6), "quieter coming in"); Assert.That(R(0, gear), Is.Zero); gear.WhinePerTurn = 0; Assert.That(R(9000, gear), Is.Zero, "a spinning reel's spool stands still");
            var s = new SoundSynth(); Ear(s, 9000, 48, GearFeel.Default); Assert.That(Rms(Ear(s, 0, 48, GearFeel.Default).Skip(4800)), Is.LessThan(1e-4), "it ends with the spool");
        }
        [Test] public void TheWhineGlidesWithoutClicks()
        {
            var s = new SoundSynth(); var b = new float[400]; var x = new List<float>(); for (int i = 0; i < 240; i++) { s.Render(default, new TouchLevels { SpoolRpm = i * 40 }, GearFeel.Default, 0, 0, 0, false, b); for (int k = 0; k < 400; k += 2) x.Add(b[k]); }
            double top = 2 * Math.PI * 9600 / 60.0 * 12 * 2 / 48000, jump = 0; for (int i = 1; i < x.Count; i++) jump = Math.Max(jump, Math.Abs(x[i] - x[i - 1])); Assert.That(jump, Is.LessThan(x.Max(Math.Abs) * top * 1.1), "no step is steeper than the tone itself");
        }
        [Test] public void LooseLineIsFeltBuildingUpAndHasNoLimitOfItsOwn()
        {
            var c = Read(new TouchReader(), 481, Reel(t => new TactileTelemetryFrame { LooseTurns = (float)t * 5 })); Assert.That(c.All(q => q.Kind == CueKind.LooseCoil)); Assert.That(c.Count, Is.EqualTo(20).Within(1)); for (int i = 1; i < c.Count; i++) Assert.That(c[i].Strength, Is.GreaterThanOrEqualTo(c[i - 1].Strength));
            Assert.That(Read(new TouchReader(), 960, Reel(t => new TactileTelemetryFrame { LooseTurns = 2.5f + .2f * (float)Math.Sin(t * 90) })).Count, Is.LessThan(2), "trembling coils don't tick for ever"); Assert.That(Read(new TouchReader(), 480, Reel(_ => default)), Is.Empty);
        }
        [Test] public void AKnotJoltsOnceThenEveryTurnPickedOutTicks()
        {
            var c = Read(new TouchReader(), 960, Reel(t => new TactileTelemetryFrame { TangleTurns = t < .5 ? 0 : Math.Max(0, 6.2f - ((float)t - .5f) * 2.5f) })); Assert.That(c.Select(q => q.Kind), Is.EqualTo(new[] { CueKind.Tangle }.Concat(Enumerable.Repeat(CueKind.TangleTurn, 6)).Append(CueKind.TangleFree)));
            Assert.That(Read(new TouchReader(), 240, Reel(_ => new TactileTelemetryFrame { TangleTurns = 4 })), Is.Empty, "a knot that was there already is no news");
        }
        [Test] public void TheThumbFeelsBacklashComing()
        {
            TriggerEffect Left(float loose, float tangle, bool free = true) { var f = new TriggerFeel(); for (int i = 0; i < 60; i++) f.Step(new TouchLevels { LooseTurns = loose, TangleTurns = tangle }, GearFeel.Default, free, 1 / 240f); return f.Left; }
            Assert.That(Left(0, 0), Is.EqualTo(TriggerEffect.Resist(3, 2))); Assert.That(Left(0, 0, false).Mode, Is.EqualTo(TriggerEffect.Off)); var a = Left(1, 0); var b = Left(4, 0); Assert.That(a.Mode, Is.EqualTo(TriggerEffect.Vibration)); Assert.That(b.Strength, Is.GreaterThan(a.Strength)); Assert.That(b.Hz, Is.GreaterThan(a.Hz)); Assert.That(Left(50, 0).Strength, Is.EqualTo(8)); Assert.That(Left(3, 5), Is.EqualTo(TriggerEffect.Resist(0, 8)));
            var n = new TriggerFeel(); int changes = 0; var last = n.Left; for (int i = 0; i < 2400; i++) { n.Step(new TouchLevels { LooseTurns = 3 + .2f * (float)Math.Sin(i * .3) }, GearFeel.Default, true, 1 / 240f); if (!n.Left.Equals(last)) { changes++; last = n.Left; } } Assert.That(changes, Is.LessThan(5));
        }
        [Test] public void BacklashReachesHandsMotorsMeterAndReplayAndANewWorldEndsIt()
        {
            var t = new TestTrip { Cast = 1 }; var m = t.Module; float hands = 0, high = 0, low = 0, loose = 0; m.ToHands = b => { hands = Math.Max(hands, b.Max(Math.Abs)); }; t.EachMicro = () => { high = Math.Max(high, m.Motors.High); low = Math.Max(low, m.Motors.Low); loose = Math.Max(loose, m.Line.Loose); }; t.Run(3, .5f, q => new float3(q, 2 - q * 2, 0), Backlash);
            Assert.That(hands, Is.GreaterThan(.3)); Assert.That(high, Is.GreaterThan(.3)); Assert.That(low, Is.GreaterThan(.5)); Assert.That(loose, Is.GreaterThan(4)); Assert.That(m.Line.Tangle, Is.GreaterThan(0)); Assert.That(m.Triggers.Left, Is.EqualTo(TriggerEffect.Resist(0, 8)));
            var sheet = new RecordedSheet(); LineMeterSheet.Draw(sheet, m.Line); Assert.That(sheet.Texts.Any(x => x.Text.StartsWith("Knotted"))); t.World.World = 2; t.Run(.05f, .5f, _ => new float3(0, 1, 0)); Assert.That(m.Triggers.Left.Mode, Is.EqualTo(TriggerEffect.Off)); Assert.That(m.Line.Tangle, Is.Zero);
            var u = new TestTrip { Cast = 1 }; u.Run(5.5f, .5f, q => new float3(q, 2 - q * 2, 0), Backlash); u.Home(); var felt = u.Module.Replay.Felt.Select(f => ReplaySheet.Felt(f)).ToArray(); Assert.That(felt, Does.Contain("line knotted on the spool")); Assert.That(felt, Does.Contain("the spool came free"));
        }
        /// <summary>A cast that goes wrong, for tests and the sound sample: the spool runs up, line comes loose from 0.8 s, knots at 2 s, and is picked out.</summary>
        public static TactileTelemetryFrame Backlash(float t, TactileTelemetryFrame f)
        {
            if (t < 2) { f.SpoolRpm = 11000 * Math.Min(1, t / .25f) * (1 - .25f * Math.Max(0, t - .25f)); f.LooseTurns = Math.Max(0, t - .8f) * 5; } else f.TangleTurns = Math.Max(0, 6 - (t - 2) * 2.5f); return f;
        }

        // ---- the landing net. The real rod, fish and net were run against this too, on the branch that joins them; see docs/FEEL.md.
        const uint Nobody = uint.MaxValue; static readonly quaternion Level = new() { value = new float4(0, 0, 0, 1) };
        /// <summary>One angler on foot at the origin, a net at a height, and what it did.</summary>
        sealed class Netting
        {
            public readonly TestTrip T = new() { Cast = 1 }; public readonly List<Cue> Cues = new(); public float Hands, Ears; public TestWorld W => T.World; public FeelModule M => T.Module; readonly float[] ear = new float[400];
            public Netting() { W.Seats.Add(new AnglerSeat { AnglerId = 1, BoatId = Nobody, BodyRotation = Level }); M.Anglers = W; M.Ears = new Ears { Position = new float3(0, 1.6f, 0), Rotation = Level }; W.Wind = default; M.ToHands = b => Hands = Math.Max(Hands, b.Max(Math.Abs)); T.EachMicro = () => { Cues.AddRange(M.Touch.Cues.ToArray()); M.ToEars.Read(ear); Ears = Math.Max(Ears, ear.Max(Math.Abs)); }; }
            public void Go(float seconds, Func<float, float3> hoop, float load = 0, uint fish = Nobody, Func<int, float> kick = null, uint who = 1)
            {
                float start = 0; Cues.Clear(); Hands = Ears = 0; int n = (int)Math.Round(seconds * 60); for (int i = 0; i < n; i++) { float t = start + i / 60f; W.NetsOut.Clear(); W.NetsOut.Add(new LandingNetState { Time = T.Time, AnglerId = who, HoopPosition = hoop(t), HoopRotation = Level, FishInside = fish, LoadN = load, InHand = 1 }); if (kick != null) W.Fight.Fish = new FishToTackle { Time = T.Time, FishId = 7, AnglerId = 1, Contact = HookContact.Hooked, MassKg = 1.4f, HeadshakeImpulse = kick(i) }; T.Run(1 / 60f, 0, _ => new float3(3, 1, 3)); }
            }
            public int Count(CueKind k) => Cues.Count(c => c.Kind == k);
        }
        [Test] public void TheHoopSplashesOnceWhereTheWaterIsAndHarderWhenFaster()
        {
            var slow = new Netting(); slow.Go(1, t => new float3(0, .5f - t, 1)); Assert.That(slow.Count(CueKind.NetWater), Is.EqualTo(1)); var fast = new Netting(); fast.Go(.3f, t => new float3(0, .5f - 3 * t, 1)); Cue Hit(Netting n) => n.Cues.Single(c => c.Kind == CueKind.NetWater); Assert.That(Hit(fast).Strength, Is.GreaterThan(Hit(slow).Strength * 2)); Assert.That(fast.Hands, Is.GreaterThan(slow.Hands)); Assert.That(fast.Ears, Is.GreaterThan(.02));
            var high = new Netting(); high.W.Swell = -2; high.Go(1, t => new float3(0, .5f - t, 1)); Assert.That(high.Count(CueKind.NetWater), Is.Zero, "the wave trough is below the net"); var began = new Netting(); began.Go(.5f, _ => new float3(0, -1, 1)); Assert.That(began.Count(CueKind.NetWater), Is.Zero, "it was in the water when we first saw it");
        }
        [Test] public void WaterPushesOnANetThatIsSweptAndNotOnOneThatRests()
        {
            var n = new Netting(); n.Go(1, _ => new float3(0, -.5f, 1)); Assert.That(n.M.Touch.Levels.NetPush, Is.LessThan(.01)); n.Go(.5f, t => new float3(t * 2, -.5f, 1)); Assert.That(n.M.Touch.Levels.NetPush, Is.GreaterThan(.3)); n.Go(.5f, t => new float3(t * 2, 1, 1)); Assert.That(n.M.Touch.Levels.NetPush, Is.Zero, "not in the air");
        }
        [Test] public void AFishInTheMeshHasItsWeight()
        {
            TriggerEffect Lift(float load) { var n = new Netting(); n.Go(.5f, _ => new float3(0, 1, 1), load, 7); return n.M.Triggers.Right; } Assert.That(Lift(0).Mode, Is.EqualTo(TriggerEffect.Off)); Assert.That(Lift(14).Mode, Is.EqualTo(TriggerEffect.Feedback)); Assert.That(Lift(40).Strength, Is.GreaterThan(Lift(14).Strength));
            var m = new Netting(); m.Go(.5f, _ => new float3(0, 1, 1)); Assert.That(m.M.Motors.Low, Is.Zero); m.Go(.5f, _ => new float3(0, 1, 1), 14, 7); Assert.That(m.M.Motors.Low, Is.GreaterThan(.15)); Assert.That(m.Count(CueKind.NetCreak), Is.EqualTo(1), "the handle takes the load once"); Assert.That(m.M.Line.NetN, Is.EqualTo(14)); m.W.NetsOut.Clear(); m.T.Run(.5f, 0, _ => new float3(3, 1, 3)); Assert.That(m.M.Motors.Low, Is.Zero, "put away"); Assert.That(m.M.Touch.Levels.NetHeld, Is.False);
        }
        [Test] public void OnlyTheFishsOwnKicksAreFelt()
        {
            float Beat(int i) => i % 12 < 3 ? .1f : 0; var n = new Netting(); n.Go(2, _ => new float3(0, 1, 1), 14, 7, Beat); Assert.That(n.Count(CueKind.NetKick), Is.EqualTo(10).Within(1)); Assert.That(n.Hands, Is.GreaterThan(.2)); Assert.That(n.Ears, Is.GreaterThan(.02));
            var still = new Netting(); still.Go(2, _ => new float3(0, 1, 1), 14, 7, _ => 0); Assert.That(still.Count(CueKind.NetKick), Is.Zero, "a quiet fish is quiet"); var empty = new Netting(); empty.Go(2, _ => new float3(0, 1, 1), 0, Nobody, Beat); Assert.That(empty.Count(CueKind.NetKick), Is.Zero, "it shakes its head on the line, not in the net"); var other = new Netting(); other.Go(2, _ => new float3(0, 1, 1), 0, 99, Beat); Assert.That(other.Count(CueKind.NetKick), Is.Zero, "another fish");
        }
        [Test] public void TheHoopKnocksOnAHullOnlyWhereTheGameSaysThereIsOne()
        {
            var n = new Netting(); n.W.Boats.Add(new BoatState { BoatId = 5, Position = new float3(2, 0, 1), Rotation = Yaw(90) }); float3 Swing(float t) => new(2 * t, 1, 1); n.Go(.6f, Swing); Assert.That(n.Count(CueKind.NetHull), Is.Zero); n = new Netting(); n.W.Boats.Add(new BoatState { BoatId = 5, Position = new float3(2, 0, 1), Rotation = Yaw(90) }); n.M.Net.Hull = (id, p) => id == 5 ? Math.Abs(p.z) - 1.2f : 99; n.Go(.6f, Swing); Assert.That(n.Count(CueKind.NetHull), Is.EqualTo(1)); Assert.That(n.M.Touch.Levels.NetScrape, Is.GreaterThan(.5)); Assert.That(n.Ears, Is.GreaterThan(.01));
            // A net that rides along with the boat doesn't rub on it.
            var ride = new Netting(); ride.M.Net.Hull = (_, p) => Math.Abs(p.x) - 1; for (int i = 0; i < 30; i++) { ride.W.Boats.Clear(); ride.W.Boats.Add(new BoatState { BoatId = 5, Position = new float3(i / 60f * 2, 0, 1), Rotation = Level, Velocity = new float3(2, 0, 0) }); float x = i / 60f * 2; ride.Go(1 / 60f, _ => new float3(x + 1.2f, 1, 1)); } Assert.That(ride.M.Touch.Levels.NetScrape, Is.LessThan(.05));
        }
        [Test] public void ASwingIsOneBlowHoweverManyStepsItLasts()
        {
            // Four swings a second with a rough push between them, as the real fish code sends it.
            var b = new Beat(); int blows = 0; for (int i = 0; i < 480; i++) { float x = (float)Math.Abs(Math.Sin(i / 240.0 * Math.PI * 4)); if (b.Step(.02f + .08f * x * x + .002f * (i % 3), .01f, 1 / 240f, out float hit)) { blows++; Assert.That(hit, Is.InRange(.04f, .11f)); } } Assert.That(blows, Is.InRange(7, 9)); b = default; blows = 0; for (int i = 0; i < 480; i++) if (b.Step(.05f, .01f, 1 / 240f, out _)) blows++; Assert.That(blows, Is.EqualTo(1), "a steady push is news only once");
        }
        [Test] public void TugsOfAHookedFishAreAFightAndNoBite()
        {
            var r = new TouchReader { Hooked = true }; var c = Read(r, 240, i => new TactileTelemetryFrame { LineTensionN = 10, BiteImpulse = i % 60 < 12 ? .02f : 0 }); Assert.That(c.Count(x => x.Kind == CueKind.HeadShake), Is.EqualTo(4)); Assert.That(c.Any(x => x.Kind == CueKind.Bite), Is.False);
        }
        [Test] public void AMatesNetAndANeighboursAreHeardButNotFelt()
        {
            var mate = new Netting(); mate.M.Net.InOwnHand = false; mate.Go(.4f, t => new float3(0, .5f - 3 * t, 1), 14, 7, i => i % 12 == 0 ? .1f : 0); Assert.That(mate.Cues.Any(c => c.OfNet), Is.False); Assert.That(mate.Ears, Is.GreaterThan(.02)); Assert.That(mate.M.Motors.Low, Is.Zero); Assert.That(mate.M.Triggers.Right.Mode, Is.EqualTo(TriggerEffect.Off));
            var next = new Netting(); next.W.Seats.Add(new AnglerSeat { AnglerId = 2, BoatId = Nobody, BodyPosition = new float3(4, 0, 0), BodyRotation = Level }); next.Go(.4f, t => new float3(0, .5f - 3 * t, 1), who: 2); Assert.That(next.Cues.Any(c => c.OfNet), Is.False); Assert.That(next.Ears, Is.GreaterThan(.005)); Assert.That(next.M.Net.Known, Is.False);
        }
        [Test] public void TheReplayShowsTheNetAsItWasAndClaimsNoCatch()
        {
            var n = new Netting(); n.Go(1, _ => new float3(0, 1, 1)); n.T.Fish(7, SenseChannel.Touch, TraceReason.Hooked, 9, 5, new float3(0, -1, 1)); n.Go(1, _ => new float3(0, 1, 1), 14, 7); Assert.That(n.M.Replay, Is.Null); n.W.NetsOut.Clear(); n.T.Home(); var c = n.M.Replay; Assert.That(c.Net.Count, Is.InRange(18, 24)); Assert.That(c.NetAt(c.Start + 1.5, out var p) && p.Fish == 7 && p.LoadN == 14); Assert.That(c.NetAt(c.End + 1, out _), Is.False);
            var s = CastStory.Tell(c, true); Assert.That(s.Fish.Single().Headline, Is.EqualTo("Hooked, and in the net when the cast ended")); var sheet = new RecordedSheet(); ReplaySheet.Draw(sheet, c, s, 0, c.Start + 1.5, true); Assert.That(sheet.Texts.Any(t => t.Text.Contains("Net: fish inside, 14 N")));
            var o = new Netting(); o.Go(.5f, _ => new float3(0, 1, 1)); o.T.Fish(7, SenseChannel.Touch, TraceReason.Hooked, 9, 5, new float3(0, -1, 1)); o.Go(.5f, _ => new float3(0, 1, 1), 14, 7); o.Go(.5f, _ => new float3(0, 1, 1)); o.W.NetsOut.Clear(); o.T.Home(); Assert.That(CastStory.Tell(o.M.Replay, true).Fish.Single().Headline, Is.EqualTo("Hooked, in the net, and out of it again"));
        }
        [Test] public void AHookedFishThatFleesGetsNoAdviceAboutBiting()
        {
            var t = new TestTrip { Cast = 1 }; t.Run(.2f, 5, _ => new float3(0, -2, 0)); t.Fish(7, SenseChannel.Touch, TraceReason.Hooked, 9, 5, new float3(0, -2, 0)); t.Run(.2f, 5, _ => new float3(0, -2, 0)); t.Fish(7, SenseChannel.Sight, TraceReason.SpookedByBoat, 9, 5, new float3(0, -2, 0)); t.Run(.2f, 5, _ => new float3(0, -2, 0)); t.Home();
            var f = CastStory.Tell(t.Module.Replay, true).Fish.Single(); Assert.That(f.Headline, Is.EqualTo("Hooked")); Assert.That(f.Steps[1].Text, Is.EqualTo("Fled from the boat, with the hook in")); Assert.That(f.Try, Is.Empty);
        }
        [Test] public void ANewWorldForgetsTheNet()
        {
            var n = new Netting(); n.Go(.3f, _ => new float3(0, 1, 1), 14, 7); n.W.NetsOut.Clear(); n.W.World = 2; n.T.Run(1 / 60f, 0, _ => new float3(3, 1, 3)); Assert.That(n.M.Net.Known, Is.False); Assert.That(n.M.Triggers.Right.Mode, Is.EqualTo(TriggerEffect.Off)); n.Go(.3f, _ => new float3(0, -1, 1)); Assert.That(n.Count(CueKind.NetWater), Is.Zero);
        }
    }
}
