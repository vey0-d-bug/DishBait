using System;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    /// <summary>Black sea bass: a fish that swims back up, lives round a wreck and digs for it when hooked. Depth 16 m, as on the Jersey reef.</summary>
    public class SeaBassTests
    {
        static readonly FishSpecies B = FishSpecies.BlackSeaBass, F = FishSpecies.SummerFlounder; const float Bed = -16;
        static FishCore Core(FishLab w, uint id) { var bytes = new byte[FishModule.PacketBytes]; Assert.Greater(w.Fish.Pack(id, w.Player, bytes), 0); return FishModule.Peek(bytes); }
        static float Gap(FishLab w, float3 p) => ((ISolidField)w).Sample(p).Distance;
        /// <summary>A closed block the size of a subway car, its long side along z.</summary>
        static FishLab Reef(float tide = 0.25f) { var w = new FishLab { DepthM = -Bed, Tide = tide }; w.Wrecks.Add((new float3(0, Bed + 1.35f, 0), new float3(1.33f, 1.38f, 7.8f))); return w; }
        static uint Hungry(FishLab w, float kg, float3 at) { for (uint seed = 1; seed < 5000; seed++) { uint id = w.Fish.Add(B, kg, at, seed); var c = Core(w, id); if (c.Full < 0.3f && c.Boldness > 0.5f) return id; w.Fish.Remove(id); } throw new Exception("no such fish"); }
        static List<FishAgentState> All(FishLab w) { var s = new FishAgentState[512]; int n = w.Fish.CopyAgents(s); return s.Take(n).ToList(); }

        static SpineOutput Swim(float kg, float speed, float seconds, float3 line, out float3 half, float3 toward = default)
        {
            float L = B.LengthFor(kg); SpineShape.Build(B, L, kg, out var b); var a = SpineState.At(new float3(0, -10, 0), new float3(1, 0, 0), new float3(0, 1, 0), default, true); SpineOutput o = default; half = default; int n = (int)(seconds * 240);
            for (int i = 0; i < n; i++) { o = Spine.Step(ref a, b, new SpineInput { LineN = line, Toward = math.lengthsq(toward) > 0 ? toward : new float3(1, 0, 0), Speed = speed, Strength = 1, SurfaceY = 0, BottomY = -40 }, 1f / 240); if (i == n / 2) half = o.Centre; } return o;
        }
        [TestCase(0.4f)] [TestCase(0.9f)] [TestCase(3f)]
        public void ItSwimsBackUpByBendingSideways(float kg)
        {
            float L = B.LengthFor(kg); foreach (float want in new[] { 0.35f, 0.7f }) { var o = Swim(kg, want / L, 14, default, out var h); float v = math.length(o.Centre - h) / 7; TestContext.WriteLine($"{kg} kg {L * 100:F0} cm wants {want} m/s, swims {v:F2}, back up {o.Up.y:F2}, depth change {o.Centre.y + 10:F2}"); Assert.That(v, Is.InRange(want * 0.7f, want * 1.3f)); Assert.Greater(o.Up.y, 0.8f); }
            var f = Swim(kg, 9, 8, default, out var g); float top = math.length(f.Centre - g) / 4; TestContext.WriteLine($"   flat out {top:F2} m/s = {top / L:F1} lengths/s"); Assert.That(top, Is.InRange(1.0f, 3.5f)); Assert.Greater(f.Up.y, 0.7f);
            var turn = Swim(kg, 2, 6, default, out _, new float3(-1, 0, 0.01f)); Assert.Less(turn.Velocity.x, -0.2f); var dive = Swim(kg, 2, 6, default, out _, new float3(0.4f, -1, 0)); TestContext.WriteLine($"   told to dive it goes down {-10 - dive.Centre.y:F1} m in 6 s"); Assert.Less(dive.Centre.y, -11.5f);
            var still = Swim(kg, 0, 6, default, out _); Assert.That(still.Centre.y, Is.InRange(-10.3f, -9.7f), "its bladder carries it");
        }
        [Test] public void NoPullMakesItExplode()
        {
            foreach (bool deep in new[] { true, false }) foreach (float kg in new[] { 0.25f, 0.9f, 4.5f })
            {
                float worst = 0, high = 0; var rng = new System.Random(3); SpineShape.Build(B, B.LengthFor(kg), kg, out var b); var a = SpineState.At(new float3(0, -3, 0), new float3(0, 0, 1), new float3(0, 1, 0), default, true);
                for (int i = 0; i < 240 * 30; i++)
                {
                    float k = (i % 200 < 20 ? 3.3f : 0.7f) * B.JawN * math.pow(kg, 1f / 3f); if (!deep && high > 2) k = 0;
                    var o = Spine.Step(ref a, b, new SpineInput { LineN = new float3((float)rng.NextDouble() - .5f, (float)rng.NextDouble(), (float)rng.NextDouble() - .5f) * k, Toward = math.normalize(new float3(math.sin(i * .01f), -.3f, math.cos(i * .013f))), Speed = 5, Strength = 1, Shake = i % 500 < 200 ? 1 : 0, SurfaceY = deep ? 1000 : 0, BottomY = -4 }, 1f / 240);
                    high = o.Centre.y; worst = math.max(worst, math.length(o.Velocity)); Assert.IsTrue(math.isfinite(math.csum(o.Centre)) && worst < 25, $"{kg} kg, deep {deep}, step {i}: {worst} m/s");
                }
                TestContext.WriteLine($"{kg} kg, deep {deep}: fastest {worst:F1} m/s");
            }
        }

        [Test] public void SeaBassStayByTheWreckAndFlounderOnTheSand()
        {
            var w = Reef(); w.Fish.Populate(B, 30, default, 40, 0.9f, 0.25f, 4.5f, 5); w.Fish.Populate(F, 30, default, 40, 1.4f, 0.4f, 8, 6); w.People.Add(new AnglerPresence { HeadPosition = new float3(30, 2, 0), ShadowPoint = new float3(30, 0, 0) });
            float least = 9; var gaps = new List<float>(); var ups = new List<float>(); var sand = new List<float>(); int t = 0; w.Run(600, () => { if (++t % 60 != 0) return false; foreach (var a in All(w)) { float d = Gap(w, a.Position); if (a.Species == B.Id) { least = math.min(least, d); if (t > 60 * 60) { gaps.Add(d); ups.Add(a.Position.y - Bed); } } else if (t > 60 * 60) sand.Add(a.Position.y - Bed); } return false; });
            gaps.Sort(); ups.Sort(); sand.Sort(); float P(List<float> v, float q) => v[(int)(q * (v.Count - 1))];
            TestContext.WriteLine($"30 sea bass over 9 minutes: to steel {P(gaps, .1f):F1}, {P(gaps, .5f):F1}, {P(gaps, .9f):F1} m (10, 50, 90 %), above the sand {P(ups, .1f):F2}, {P(ups, .5f):F2}, {P(ups, .9f):F2} m, never nearer than {least:F2} m to steel. Flounder above the sand {P(sand, .5f):F2} m, highest {P(sand, 1):F2}");
            Assert.Less(P(gaps, .5f), 3f); Assert.Less(P(gaps, .9f), 8f); Assert.Greater(P(ups, .5f), 0.4f); Assert.Greater(least, 0f); Assert.Less(P(sand, .5f), 0.1f); Assert.Less(P(sand, .75f), 0.3f); Assert.Less(P(sand, 1), 1.95f); // it lies on the sand, and swims up to 1.8 m to glide on to the next place [M] Olla 1972
        }
        [Test] public void OneThatStartsOnOpenSandFindsTheWreck()
        {
            int home = 0; for (uint i = 0; i < 8; i++) { var w = Reef(); float a = i * 0.785f; uint id = w.Fish.Add(B, 0.9f, new float3(14 * math.cos(a), Bed + 0.5f, 14 * math.sin(a)), 70 + i); w.Run(900, () => Gap(w, w.Look(id).Position) < 2f); if (Gap(w, w.Look(id).Position) < 2f) home++; } TestContext.WriteLine($"{home} of 8 were at the wreck within 15 minutes"); Assert.GreaterOrEqual(home, 6);
        }
        [Test] public void InTheDarkItLiesLow() { var w = Reef(); w.Lux = 0; uint id = w.Fish.Add(B, 0.9f, new float3(3, Bed + 2, 1), 4); w.Run(60); var a = w.Look(id); TestContext.WriteLine($"{a.Position.y - Bed:F2} m up, {a.Activity}"); Assert.Less(a.Position.y - Bed, 0.6f); }

        [Test] public void AFrightSendsItToTheWreckNotAway()
        {
            var w = Reef(); w.People.Add(new AnglerPresence { HeadPosition = new float3(50, 2, 0), ShadowPoint = new float3(50, 0, 0) }); uint id = w.Fish.Add(B, 0.9f, new float3(2.2f, Bed + 0.8f, 0), 4); w.Run(60); w.Run(120, () => Gap(w, w.Look(id).Position) > 2.5f); var home = Core(w, id).Home; float before = math.distance(w.Look(id).Position, home);
            for (int i = 0; i < 3; i++) { w.SoundLog.Post(new AcousticImpulseEvent { Time = w.Now, Origin = new float3(-6, -0.5f, 0), FreqHzBand = new float2(30, 400), SplDb = 195, DurationSeconds = 0.1f }); w.Run(0.4); } float fast = 0; w.Run(4, () => { fast = math.max(fast, math.length(w.Look(id).Velocity)); return false; }); float after = math.distance(w.Look(id).Position, home); TestContext.WriteLine($"{before:F1} m from its place, then {after:F1} m, at up to {fast:F1} m/s{w.Story()}"); Assert.IsTrue(w.Heard(TraceReason.SpookedByNoise)); Assert.Less(after, 1f);
        }
        [Test] public void ItHearsPressureAndAFlounderDoesNot()
        {
            float Db(FishSpecies s, float hz, float metres, float spl = 120) => 20 * math.log10(Senses.Hearing(s, new AcousticImpulseEvent { SplDb = spl, FreqHzBand = new float2(hz, hz * 1.02f), DurationSeconds = 1 }, metres, 0));
            TestContext.WriteLine($"120 dB at 1 m, heard 15 m off: 150 Hz sea bass {Db(B, 150, 15):F0} dB, flounder {Db(F, 150, 15):F0}; 600 Hz {Db(B, 600, 15):F0} and {Db(F, 600, 15):F0}"); Assert.Greater(Db(B, 600, 15), Db(F, 600, 15) + 6); Assert.Greater(Db(B, 150, 15), Db(B, 1000, 15) + 10);
        }
        [Test] public void ItsEyeIsKeenerAtNight() { float day = Senses.NeededContrast(B, 100), dusk = Senses.NeededContrast(B, 0.001f), stuck = B.BestContrast * (1 + math.sqrt(B.HalfLight / 0.001f)); Assert.Less(dusk, stuck * 0.5f); Assert.Less(day, dusk); }

        static (int took, Dictionary<TraceReason, int> no) Crowd(FishSpecies kind, RigDescriptor rig, float x = 2.6f, float up = 0.3f, float speed = 0.2f, Action<FishLab, Bait> change = null)
        {   // One fish at a time by the wreck, and a rig that drifts past along it, x metres from its middle line.
            int took = 0; var no = new Dictionary<TraceReason, int>(); object key = new object();
            System.Threading.Tasks.Parallel.For(0, 40, i => { var w = Reef(0.1f); w.Fish.Add(kind, 0.4f + 0.04f * i, new float3(2.4f, Bed + 0.6f, 0), 1000 + (uint)i * 17); var b = new Bait { Rig = rig, Path = t => new float3(x, Bed + up, -6 + speed * (float)t), Wobble = 1.2f, LineSeen = 0.15f, Smells = rig.Scent != CompoundProfile.None }; w.Baits.Add(b); w.Lines[1] = new FishLab.Line { RodTip = new float3(x, 2, 0) }; change?.Invoke(w, b); w.Run(math.min(60, 14 / speed), () => w.Heard(TraceReason.Took)); lock (key) { if (w.Heard(TraceReason.Took)) took++; else foreach (var s in w.Said.All) if ((int)s.Reason >= 20 || s.Reason == TraceReason.BelowThreshold) { no.TryGetValue(s.Reason, out int n); no[s.Reason] = n + 1; } } });
            return (took, no);
        }
        [Test] public void PresentationDecides()
        {
            int Row(string name, (int took, Dictionary<TraceReason, int> no) r) { TestContext.WriteLine($"{name,-44} {r.took,2} of 40. Against: " + string.Join(", ", r.no.OrderByDescending(k => k.Value).Select(k => k.Key + " " + k.Value))); return r.took; }
            var squid = Bait.Squid(1, 0.08f); int close = Row("8 cm squid strip along the wreck", Crowd(B, squid)), up = Row("the same, 1.5 m up", Crowd(B, squid, 2.6f, 1.5f)), flat = Row("the same, 1.5 m up, for flounder", Crowd(F, squid, 2.6f, 1.5f)), mid = Row("the same, 6 m from the wreck", Crowd(B, squid, 7.3f)), far = Row("the same, 15 m from the wreck", Crowd(B, squid, 16f)), fast = Row("the same, reeled at 1.8 m/s", Crowd(B, squid, 2.6f, 0.3f, 1.8f)), big = Row("a bait as long as 30 cm", Crowd(B, Bait.Squid(1, 0.30f))), cold = Row("6 degree water", Crowd(B, squid, 2.6f, 0.3f, 0.2f, (w, b) => w.Temp = 6)), air = Row("water with little oxygen", Crowd(B, squid, 2.6f, 0.3f, 0.2f, (w, b) => w.Oxygen = 2.1f)), line = Row("thick, easily seen line", Crowd(B, squid, 2.6f, 0.3f, 0.2f, (w, b) => { b.LineSeen = 1; b.Rig.LeaderDiameterMm = 1.2f; })), hard = Row("hard lure, no smell", Crowd(B, Bait.Hard()));
            Assert.That(close, Is.InRange(16, 38)); Assert.Greater(up, flat); Assert.Greater(up, close / 2); Assert.Less(mid, close); foreach (int n in new[] { far, fast, big, cold, air }) Assert.Less(n, close * 0.7f); Assert.LessOrEqual(line, close); Assert.LessOrEqual(hard, close);
        }

        [Test] public void AHookedOneDigsForTheWreckAndTires()
        {
            foreach (var (kg, drag) in new[] { (0.4f, 8f), (0.9f, 8f), (0.9f, 14f), (2.3f, 14f), (2.3f, 26f), (4.5f, 26f) })
            {
                var w = Reef(0.1f); uint id = Hungry(w, kg, new float3(3f, Bed + 0.6f, 0)); w.Baits.Add(new Bait { Rig = Bait.Squid(1, 0.08f), Path = t => new float3(6f, Bed + 0.4f, -4 + 0.2f * (float)t), Wobble = 1.5f, Smells = true }); var line = w.Lines[1] = new FishLab.Line { RodTip = new float3(7, 2, 0) }; w.Run(50, () => w.Heard(TraceReason.Took)); Assert.IsTrue(w.Heard(TraceReason.Took), kg + w.Story());
                double t0 = w.Now; line.StrikeAt = t0 + 0.7; line.StrikeN = 18; line.DragN = drag; line.Reel = 0; w.Run(1.2); Assert.AreEqual(HookContact.Hooked, line.Seen.Last(), w.Story()); float3 at = w.Look(id).Position; float near = Gap(w, at), least = near, low = 99; w.Run(6, () => { var p = w.Look(id).Position; least = math.min(least, Gap(w, p)); low = math.min(low, p.y - Bed); return false; });
                float white = Core(w, id).White; line.Reel = 0.45f; bool landed = false; int runs = 0, was = 0; double sum = 0; float top = 0; int n = 0; w.Run(240, () => { var c = Core(w, id); if (c.Running == 1 && was != 1) runs++; was = c.Running; sum += line.Tension; top = math.max(top, line.Tension); n++; if (line.Seen.Last() != HookContact.Hooked) return true; return landed = math.distance(line.RodTip, line.Last.MouthPosition) < 2.6f; }); var end = Core(w, id);
                TestContext.WriteLine($"{kg} kg on {drag} N: struck {near:F1} m from steel, got to {least:F1} m and {low:F1} m off the sand, top {line.MaxSpeed:F1} m/s, thrust {line.MaxThrust:F0} N, fast muscle {white:F2} after 6 s and {end.White:F2} at the end; then {runs} runs, pull {sum / n:F1} N, up to {top:F1}; {(landed ? "landed" : line.Seen.Last().ToString())} {w.Now - t0:F0} s after the bite, hole {end.Tear:F2}, resets {w.Fish.Resets}"); Assert.AreEqual(0, w.Fish.Resets); Assert.Less(line.MaxSpeed, 8f); if (drag < 10 || kg > 2) Assert.Less(least, near); if (kg < 3) Assert.IsTrue(landed);
            }
        }
        [Test] public void ItMovesToAnotherPcWithoutAChange()
        {
            var w = Reef(); uint id = Hungry(w, 0.9f, new float3(3f, Bed + 0.6f, 0)); w.Run(5); var bytes = new byte[FishModule.PacketBytes]; w.Fish.Pack(id, 0, bytes); var other = Reef(); Assert.IsTrue(other.Fish.Unpack(bytes)); var a = w.Look(id); var b = other.Look(id); Assert.AreEqual(B.Id, b.Species); Assert.AreEqual(0, math.distance(a.Position, b.Position)); Assert.AreEqual(Core(w, id).Home.x, Core(other, id).Home.x);
        }
    }
}
