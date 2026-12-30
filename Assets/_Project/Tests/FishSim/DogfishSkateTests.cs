using System;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    /// <summary>Smooth dogfish and clearnose skate: a shark that never lies still and hunts by nose, and a skate that lies down on its food.</summary>
    public class DogfishSkateTests
    {
        static readonly FishSpecies D = FishSpecies.SmoothDogfish, S = FishSpecies.ClearnoseSkate, F = FishSpecies.SummerFlounder; const float Bed = -16;
        static FishSpecies Kind(string name) => name == "dogfish" ? D : S;
        static FishCore Core(FishLab w, uint id) { var bytes = new byte[FishModule.PacketBytes]; Assert.Greater(w.Fish.Pack(id, w.Player, bytes), 0); return FishModule.Peek(bytes); }

        static SpineOutput Swim(FishSpecies s, float kg, float speed, float seconds, float3 line, out float3 half, float3 toward = default, float roll = 0)
        {
            float L = s.LengthFor(kg); SpineShape.Build(s, L, kg, out var b); var a = SpineState.At(new float3(0, -10, 0), new float3(1, 0, 0), new float3(0, 1, 0), default, !s.Flat); SpineOutput o = default; half = default; int n = (int)(seconds * 240);
            for (int i = 0; i < n; i++) { o = Spine.Step(ref a, b, new SpineInput { LineN = line, Toward = math.lengthsq(toward) > 0 ? toward : new float3(1, 0, 0), Speed = speed, Strength = 1, Roll = roll, SurfaceY = 0, BottomY = -40 }, 1f / 240); if (i == n / 2) half = o.Centre; } return o;
        }

        [TestCase("dogfish", 0.7f)] [TestCase("dogfish", 1.7f)] [TestCase("dogfish", 4f)] [TestCase("skate", 0.6f)] [TestCase("skate", 1.7f)] [TestCase("skate", 3f)]
        public void ItsBodySwims(string name, float kg)
        {
            var s = Kind(name); float L = s.LengthFor(kg); SpineShape.Build(s, L, kg, out var b); Assert.AreEqual(kg, b.Mass, 1e-3 * kg);
            foreach (float want in new[] { s.Shamble * 0.7f, s.Shamble * 1.2f }) { var o = Swim(s, kg, want / L, 14, default, out var h); float v = math.length((o.Centre - h).xz) / 7; TestContext.WriteLine($"{kg} kg {L * 100:F0} cm wants {want:F2} m/s, swims {v:F2}, up {o.Up.y:F2}, depth change {o.Centre.y + 10:F2}"); Assert.That(v, Is.InRange(want * 0.7f, want * 1.3f)); Assert.Greater(o.Up.y, 0.8f); }
            var f = Swim(s, kg, 9, 8, default, out var g); float top = math.length(f.Centre - g) / 4; TestContext.WriteLine($"   flat out {top:F2} m/s = {top / L:F1} lengths/s, up {f.Up.y:F2}"); Assert.That(top, Is.InRange(0.6f * s.Burst, 1.5f * s.Burst));
            var turn = Swim(s, kg, 2, 8, default, out _, new float3(-1, 0, 0.01f)); TestContext.WriteLine($"   told to turn round it goes {turn.Velocity.x:F2} m/s"); Assert.Less(turn.Velocity.x, -0.15f);
            var still = Swim(s, kg, 0, 6, default, out _); TestContext.WriteLine($"   at rest it sinks {-10 - still.Centre.y:F2} m in 6 s, up {still.Up.y:F2}"); Assert.Less(still.Centre.y, -10.2f, "no bladder");
        }
        [Test] public void NoPullMakesItExplode()
        {
            foreach (var s in new[] { D, S }) foreach (bool deep in new[] { true, false }) foreach (float kg in new[] { 0.5f, 1.7f, 4f })
            {
                float worst = 0, high = 0; var rng = new System.Random(3); SpineShape.Build(s, s.LengthFor(kg), kg, out var b); var a = SpineState.At(new float3(0, -3, 0), new float3(0, 0, 1), new float3(0, 1, 0), default, !s.Flat);
                for (int i = 0; i < 240 * 30; i++)
                {
                    float k = (i % 200 < 20 ? 3.3f : 0.7f) * s.JawN * math.pow(kg, 1f / 3f); if (!deep && high > 2) k = 0; bool shakes = i % 500 < 200;
                    var o = Spine.Step(ref a, b, new SpineInput { LineN = new float3((float)rng.NextDouble() - .5f, (float)rng.NextDouble(), (float)rng.NextDouble() - .5f) * k, Toward = math.normalize(new float3(math.sin(i * .01f), -.3f, math.cos(i * .013f))), Speed = 5, Strength = 1, Shake = shakes ? 1 : 0, Roll = shakes ? s.Spin : 0, SurfaceY = deep ? 1000 : 0, BottomY = -4 }, 1f / 240);
                    high = o.Centre.y; worst = math.max(worst, math.length(o.Velocity)); Assert.IsTrue(math.isfinite(math.csum(o.Centre)) && worst < 25, $"{s.Name} {kg} kg, deep {deep}, step {i}: {worst} m/s");
                }
                TestContext.WriteLine($"{s.Name} {kg} kg, deep {deep}: fastest {worst:F1} m/s");
            }
        }
        [Test] public void ADogfishRollsAndASkateDoesNot()
        {
            float Turns(float roll) { float L = D.LengthFor(1.7f); SpineShape.Build(D, L, 1.7f, out var b); var a = SpineState.At(new float3(0, -10, 0), new float3(1, 0, 0), new float3(0, 1, 0), default, true); float sum = 0; float3 was = new float3(0, 1, 0); for (int i = 0; i < 480; i++) { var o = Spine.Step(ref a, b, new SpineInput { LineN = new float3(-15, 8, 0), Toward = new float3(1, 0, 0), Speed = 1, Strength = 1, Shake = 1, Roll = roll, SurfaceY = 0, BottomY = -40 }, 1f / 240); sum += math.acos(math.clamp(math.dot(o.Up, was), -1, 1)); was = o.Up; } return sum / (2 * math.PI); }
            float with = Turns(D.Spin), without = Turns(0); TestContext.WriteLine($"in 2 s on the line it turns {with:F1} times round, without rolling {without:F1}"); Assert.Greater(with, 1.5f); Assert.Less(without, 0.7f * with); Assert.AreEqual(0, S.Spin);
        }

        static FishSpecies Changed(FishSpecies s, Action<FishSpecies> how) { var c = (FishSpecies)typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(s, null); how(c); return c; }

        /// <summary>The flume of Gardiner and Atema 2007: squid rinse at 3.5 cm/s. All of their dogfish found the source in about a minute, in the light and in the dark. Without side line, in the dark, 31 % did.</summary>
        static int Tracks(bool light, bool sideLine, out float seconds)
        {
            var kind = sideLine ? D : Changed(D, s => { s.SkinFlow = 1e9f; s.CanalAccel = 1e9f; }); int found = 0; var times = new List<float>(); object key = new object();
            System.Threading.Tasks.Parallel.For(0, 24, i =>
            {
                var w = new FishLab { DepthM = 3, Tide = 0.042f, Eddies = 0.03f, Lux = light ? 300 : 0 }; var b = new Bait { Rig = Bait.Squid(1, 0.10f), Path = t => new float3(0, -2.9f, 0), Smells = true, CastOpen = false }; w.Baits.Add(b); w.Run(200); w.Wrecks.Add((new float3(2, -1.5f, 1.6f), new float3(5, 2, 0.2f))); w.Wrecks.Add((new float3(2, -1.5f, -1.6f), new float3(5, 2, 0.2f))); w.Wrecks.Add((new float3(-2.2f, -1.5f, 0), new float3(0.2f, 2, 2))); w.Wrecks.Add((new float3(6.2f, -1.5f, 0), new float3(0.2f, 2, 2))); // the walls of the flume
                uint id = 0; for (uint seed = 1 + (uint)i * 97; ; seed++) { id = w.Fish.Add(kind, 1.2f, new float3(4.5f, -2.7f, (i % 5 - 2) * 0.15f), seed); if (Core(w, id).Full < 0.4f) break; w.Fish.Remove(id); }
                double t0 = w.Now; bool there = false; w.Run(120, () => { var a = Core(w, id); return there = math.distance(a.Pos + a.Forward * (0.42f * a.Length), b.At(0)) < 0.3f; }); if (there) lock (key) { found++; times.Add((float)(w.Now - t0)); }
            });
            times.Sort(); seconds = times.Count > 0 ? times[times.Count / 2] : 0; return found;
        }
        [Test] public void DogfishFollowAScentWithTheirSideLine()
        {
            int light = Tracks(true, true, out float t1), dark = Tracks(false, true, out float t2), blindAndNumb = Tracks(false, false, out float t3), numb = Tracks(true, false, out float t4);
            TestContext.WriteLine($"found the squid of 24: in light {light} (middle {t1:F0} s), in the dark {dark} ({t2:F0} s), in the dark without side line {blindAndNumb} ({t3:F0} s), in light without side line {numb} ({t4:F0} s)");
            Assert.GreaterOrEqual(light, 22); Assert.GreaterOrEqual(dark, 22); Assert.Less(t2, 75); Assert.LessOrEqual(blindAndNumb, 14); Assert.GreaterOrEqual(numb, 18);
        }

        static FishLab Reef(float tide = 0.25f) { var w = new FishLab { DepthM = -Bed, Tide = tide }; w.Wrecks.Add((new float3(0, Bed + 1.35f, 0), new float3(1.33f, 1.38f, 7.8f))); w.People.Add(new AnglerPresence { HeadPosition = new float3(30, 2, 0), ShadowPoint = new float3(30, 0, 0) }); return w; }
        [Test] public void DogfishKeepMovingAndSkatesLieOnTheSand()
        {
            var w = Reef(); w.Fish.Populate(D, 10, default, 40, 1.4f, 0.7f, 2.6f, 5); w.Fish.Populate(S, 14, default, 40, 1.4f, 0.6f, 2.6f, 6); var up = new List<float>[] { new List<float>(), new List<float>() }; var fast = new List<float>[] { new List<float>(), new List<float>() }; int t = 0; float gap = 9; var all = new FishAgentState[64]; var first = new Dictionary<uint, float3>(); var range = new Dictionary<uint, float>();
            w.Run(400, () => { if (++t % 60 != 0 || t < 3600) return false; int n = w.Fish.CopyAgents(all); for (int i = 0; i < n; i++) { var a = all[i]; int k = a.Species == D.Id ? 0 : 1; up[k].Add(a.Position.y - Bed); fast[k].Add(math.length(a.Velocity)); gap = math.min(gap, ((ISolidField)w).Sample(a.Position).Distance); if (!first.ContainsKey(a.FishId)) first[a.FishId] = a.Position; range[a.FishId] = math.max(range.TryGetValue(a.FishId, out float r) ? r : 0, math.distance(first[a.FishId], a.Position)); } return false; });
            foreach (var l in up.Concat(fast)) l.Sort(); float P(List<float> v, float q) => v[(int)(q * (v.Count - 1))]; TestContext.WriteLine($"dogfish {P(up[0], .1f):F2}, {P(up[0], .5f):F2}, {P(up[0], .9f):F2} m up at {P(fast[0], .05f):F2}, {P(fast[0], .5f):F2} m/s; skates {P(up[1], .5f):F2}, {P(up[1], .95f):F2} m up at {P(fast[1], .5f):F2}, {P(fast[1], .95f):F2} m/s; nearest to steel {gap:F2}; went {range.Values.Min():F0} to {range.Values.Max():F0} m away");
            Assert.Greater(P(fast[0], .05f), 0.15f, "it never lies still"); Assert.That(P(up[0], .5f), Is.InRange(0.15f, 0.7f)); Assert.Less(P(up[1], .9f), 0.2f); Assert.Less(P(fast[1], .5f), 0.05f); Assert.Greater(gap, 0f);
        }

        static (int took, Dictionary<TraceReason, int> no) Crowd(FishSpecies kind, RigDescriptor rig, float up = 0.05f, float speed = 0.1f, float lux = 60000, float start = -1.5f, float seconds = 60, Action<FishLab, Bait> change = null)
        {   // One fish at a time on open sand, with a bait that drifts by.
            int took = 0; var no = new Dictionary<TraceReason, int>(); object key = new object();
            System.Threading.Tasks.Parallel.For(0, 40, i => { var w = new FishLab { DepthM = -Bed, Tide = 0.15f, Lux = lux, JerseyNtu = 1.1f }; w.Fish.Add(kind, 0.7f + 0.045f * i, new float3(1.5f, Bed + 0.05f, 0.4f), 1000 + (uint)i * 17); var b = new Bait { Rig = rig, Path = t => new float3(start + speed * (float)t, Bed + up, 0), Wobble = 0.6f, LineSeen = 0.15f, Smells = rig.Scent != CompoundProfile.None }; w.Baits.Add(b); w.Lines[1] = new FishLab.Line { RodTip = new float3(0, 2, 0) }; change?.Invoke(w, b); w.Run(seconds, () => w.Heard(TraceReason.Took)); lock (key) { if (w.Heard(TraceReason.Took)) took++; else foreach (var s in w.Said.All) if ((int)s.Reason >= 20 || s.Reason == TraceReason.BelowThreshold) { no.TryGetValue(s.Reason, out int n); no[s.Reason] = n + 1; } } });
            return (took, no);
        }
        [Test] public void PresentationDecides()
        {
            int Row(string name, (int took, Dictionary<TraceReason, int> no) r) { TestContext.WriteLine($"{name,-52} {r.took,2} of 40. Against: " + string.Join(", ", r.no.OrderByDescending(k => k.Value).Select(k => k.Key + " " + k.Value))); return r.took; } var squid = Bait.Squid(1, 0.12f); const float Night = 0.05f;
            foreach (var s in new[] { D, S })
            {
                int day = Row(s.Name + ": 12 cm squid strip on the sand, day", Crowd(s, squid)), still = Row("  the same lying still for 5 minutes, day", Crowd(s, squid, 0.03f, 0, seconds: 300)), night = Row("  the same lying still for 5 minutes, night", Crowd(s, squid, 0.03f, 0, Night, seconds: 300)), up = Row("  the same, 1.5 m up", Crowd(s, squid, 1.5f)), fast = Row("  the same, dragged at 1.2 m/s", Crowd(s, squid, 0.05f, 1.2f, start: -20)), big = Row("  a bait of 40 cm", Crowd(s, Bait.Squid(1, 0.40f))), hard = Row("  a hard lure without scent", Crowd(s, Bait.Hard())), cold = Row("  5 degree water", Crowd(s, squid, change: (w, b) => w.Temp = 5)), air = Row("  water with little oxygen", Crowd(s, squid, change: (w, b) => w.Oxygen = 1.8f));
                Assert.That(day, Is.InRange(14, 40)); if (s == D) Assert.Greater(night, still); else Assert.GreaterOrEqual(night, still - 8); Assert.Less(fast, day * 0.7f); Assert.Less(big, day * 0.5f); Assert.Less(hard, day); Assert.Less(cold, day * 0.7f); Assert.Less(air, day * 0.5f); if (s == S) Assert.Less(up, day * 0.6f);
            }
        }

        [Test] public void ASkateLiesOnTheBaitFirstSoAnEarlyStrikePullsItAway()
        {
            (HookContact end, float weight) Try(float wait, uint seed)
            {
                var w = new FishLab { DepthM = -Bed, Tide = 0.1f }; uint id; for (; ; seed++) { id = w.Fish.Add(S, 1.7f, new float3(1.2f, Bed + 0.05f, 0.2f), seed); var c = Core(w, id); if (c.Full < 0.35f && c.Boldness > 0.5f) break; w.Fish.Remove(id); }
                w.Baits.Add(new Bait { Rig = Bait.Squid(1, 0.12f), Path = t => new float3(0.02f * (float)t, Bed + 0.04f, 0), Wobble = 0.8f, Smells = true }); var l = w.Lines[1] = new FishLab.Line { RodTip = new float3(3, 2, 0), StrikeN = 22, DragN = 22 }; w.Run(90, () => w.Heard(TraceReason.Took)); Assert.IsTrue(w.Heard(TraceReason.Took), w.Story());
                double t0 = w.Now; float3 from = l.Last.MouthPosition; l.StrikeAt = t0 + wait; w.Run(wait); var end = Core(w, id); float still = math.length(end.Vel); w.Run(1.2); return (w.Heard(TraceReason.Hooked) ? HookContact.Hooked : w.Heard(TraceReason.Spat) ? HookContact.Spat : Core(w, id).Contact, still);
            }
            int early = 0, late = 0; for (uint i = 0; i < 8; i++) { var a = Try(1f, 1 + i * 50); var b = Try(5f, 1 + i * 50); if (a.end == HookContact.Hooked) early++; if (b.end == HookContact.Hooked) late++; Assert.Less(a.weight, 0.15f, "it lies still over the bait"); }
            TestContext.WriteLine($"hooked of 8: {early} with a strike after 1 s, {late} after 5 s"); Assert.LessOrEqual(early, 1); Assert.GreaterOrEqual(late, 6);
        }
    }
}
