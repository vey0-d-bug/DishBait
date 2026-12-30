using System;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    /// <summary>Bluefish: a school that roams through open water above the cold layer, with teeth that shear bait and leader.</summary>
    public class BluefishTests
    {
        static readonly FishSpecies B = FishSpecies.Bluefish; const float Bed = -16;
        static FishCore Core(FishLab w, uint id) { var bytes = new byte[FishModule.PacketBytes]; Assert.Greater(w.Fish.Pack(id, w.Player, bytes), 0); return FishModule.Peek(bytes); }
        static FishAgentState[] All(FishLab w) { var s = new FishAgentState[256]; return s.Take(w.Fish.CopyAgents(s)).ToArray(); }
        static float Middle(IEnumerable<float> v) { var l = v.OrderBy(x => x).ToList(); return l[l.Count / 2]; }
        static FishLab Sea(float lux = 60000) { var w = new FishLab { DepthM = -Bed, Tide = 0.15f, Temp = 21, LayerDepth = 10, Lux = lux, JerseyNtu = 1.1f }; w.People.Add(new AnglerPresence { HeadPosition = new float3(0, 2, 0), ShadowPoint = default }); return w; }

        static SpineOutput Swim(float kg, float speed, float seconds, out float3 half, float3 toward = default)
        {
            float L = B.LengthFor(kg); SpineShape.Build(B, L, kg, out var b); var a = SpineState.At(new float3(0, -10, 0), new float3(1, 0, 0), new float3(0, 1, 0), default, true); SpineOutput o = default; half = default; int n = (int)(seconds * 240);
            for (int i = 0; i < n; i++) { o = Spine.Step(ref a, b, new SpineInput { Toward = math.lengthsq(toward) > 0 ? toward : new float3(1, 0, 0), Speed = speed, Strength = 1, SurfaceY = 0, BottomY = -40 }, 1f / 240); if (i == n / 2) half = o.Centre; } return o;
        }
        [TestCase(1.8f)] [TestCase(2.6f)] [TestCase(4.5f)]
        public void ItsBodySwims(float kg)
        {
            float L = B.LengthFor(kg); foreach (float want in new[] { 0.7f, 1.4f }) { var o = Swim(kg, want / L, 12, out var h); float v = math.length(o.Centre - h) / 6; TestContext.WriteLine($"{kg} kg {L * 100:F0} cm wants {want} m/s, swims {v:F2}, up {o.Up.y:F2}"); Assert.That(v, Is.InRange(want * 0.7f, want * 1.3f)); Assert.Greater(o.Up.y, 0.8f); }
            var f = Swim(kg, 12, 8, out var g); float top = math.length(f.Centre - g) / 4; TestContext.WriteLine($"   flat out {top:F2} m/s = {top / L:F1} lengths/s"); Assert.That(top, Is.InRange(2.2f, 6f)); Assert.Less(Swim(kg, 2, 6, out _, new float3(-1, 0, 0.01f)).Velocity.x, -0.2f);
        }
        [Test] public void NoPullMakesItExplode()
        {
            foreach (bool deep in new[] { true, false }) foreach (float kg in new[] { 1f, 2.6f, 6f })
            {
                float worst = 0, high = 0; var rng = new System.Random(3); SpineShape.Build(B, B.LengthFor(kg), kg, out var b); var a = SpineState.At(new float3(0, -3, 0), new float3(0, 0, 1), new float3(0, 1, 0), default, true);
                for (int i = 0; i < 240 * 30; i++)
                {
                    float k = (i % 200 < 20 ? 3.3f : 0.7f) * B.JawN * math.pow(kg, 1f / 3f); if (!deep && high > 2) k = 0;
                    var o = Spine.Step(ref a, b, new SpineInput { LineN = new float3((float)rng.NextDouble() - .5f, (float)rng.NextDouble(), (float)rng.NextDouble() - .5f) * k, Toward = math.normalize(new float3(math.sin(i * .01f), -.3f, math.cos(i * .013f))), Speed = 7, Strength = 1, Shake = i % 500 < 200 ? 1 : 0, SurfaceY = deep ? 1000 : 0, BottomY = -4 }, 1f / 240);
                    high = o.Centre.y; worst = math.max(worst, math.length(o.Velocity)); Assert.IsTrue(math.isfinite(math.csum(o.Centre)) && worst < 25, $"{kg} kg, deep {deep}, step {i}: {worst} m/s");
                }
                TestContext.WriteLine($"{kg} kg, deep {deep}: fastest {worst:F1} m/s");
            }
        }

        struct Shoal { public float Gap, Wide, Speed, Aligned, Up, Far, Alone; }
        static Shoal Life(float lux, uint seed)
        {
            var w = Sea(lux); w.Fish.Populate(B, 30, default, 8, 2.6f, 1.8f, 4.5f, seed); var gaps = new List<float>(); var wide = new List<float>(); var speed = new List<float>(); var way = new List<float>(); var up = new List<float>(); float far = 0; int alone = 0, count = 0, t = 0;
            w.Run(600, () =>
            {
                if (++t % 300 != 0) return false; var all = All(w); float3 mid = default, dir = default; foreach (var a in all) { mid += a.Position / all.Length; dir += math.normalizesafe(a.Velocity) / all.Length; } far = math.max(far, math.length(mid.xz)); if (t < 7200) return false;
                foreach (var a in all) { float near = all.Where(b => b.FishId != a.FishId).Min(b => math.distance(a.Position, b.Position)); gaps.Add(near); count++; if (near > 7) alone++; wide.Add(math.distance(a.Position, mid)); speed.Add(math.length(a.Velocity)); up.Add(a.Position.y); } way.Add(math.length(dir)); return false;
            });
            return new Shoal { Gap = Middle(gaps), Wide = Middle(wide), Speed = Middle(speed), Aligned = Middle(way), Up = Middle(up), Far = far, Alone = (float)alone / count };
        }
        [Test] public void TheySchoolByDayAndLoosenAtNightAboveTheColdLayer()
        {
            var r = new Shoal[4]; System.Threading.Tasks.Parallel.For(0, 4, i => r[i] = Life(i < 2 ? 60000 : 0.01f, 3 + (uint)i % 2)); for (int i = 0; i < 4; i++) TestContext.WriteLine($"{(i < 2 ? "day  " : "night")}: {r[i].Gap:F2} m to the nearest, half within {r[i].Wide:F1} m of the middle, {r[i].Speed:F2} m/s, {r[i].Aligned:F2} the same way, {-r[i].Up:F1} m deep, up to {r[i].Far:F0} m from the start, {r[i].Alone:P0} alone");
            for (int i = 0; i < 2; i++) { Assert.That(r[i].Gap, Is.InRange(0.3f, 1.2f)); Assert.Less(r[i].Wide, 8f); Assert.Greater(r[i].Aligned, 0.8f); Assert.Less(r[i].Alone, 0.05f); Assert.Greater(r[i].Far, 40f); Assert.Greater(r[i + 2].Gap, r[i].Gap * 1.2f); Assert.Less(r[i + 2].Speed, r[i].Speed * 0.85f); }
            foreach (var s in r) Assert.Greater(s.Up, -10.5f, "above the cold layer");
        }

        [Test] public void ASchoolComesPastAFewTimesAnHour()
        {
            var passes = new int[4]; System.Threading.Tasks.Parallel.For(0, 4, i => { var w = Sea(); var home = new float2(37 * i, -21 * i); w.Fish.Populate(B, 3, home, 4, 2.6f, 1.8f, 4.5f, 11 + (uint)i); bool here = true; int t = 0; w.Run(3600, () => { if (++t % 60 != 0) return false; float d = All(w).Min(a => math.distance(a.Position.xz, home)); if (!here && d < 25) { here = true; passes[i]++; } else if (d > 45) here = false; return false; }); });
            TestContext.WriteLine("times within 25 m of the reef in an hour, four schools: " + string.Join(" ", passes)); foreach (int p in passes) Assert.That(p, Is.InRange(1, 15));
        }

        static int Crowd(RigDescriptor rig, Func<double, float3> path, out string no, float lux = 60000, Action<FishLab, Bait> change = null)
        {   // A school of twelve comes by the bait. Counted is whether one of them takes it.
            int took = 0; var why = new Dictionary<TraceReason, int>(); object key = new object();
            System.Threading.Tasks.Parallel.For(0, 24, i => { var w = Sea(lux); w.Fish.Populate(B, 12, new float2(-5, 0), 3, 2.6f, 1.8f, 4.5f, 100 + (uint)i * 31); var b = new Bait { Rig = rig, Path = path, Wobble = 2f, LineSeen = 0.15f, Smells = rig.Scent != CompoundProfile.None }; w.Baits.Add(b); change?.Invoke(w, b); w.Run(60, () => w.Heard(TraceReason.Took)); lock (key) { if (w.Heard(TraceReason.Took)) took++; else foreach (var s in w.Said.All) if ((int)s.Reason >= 20 || s.Reason == TraceReason.BelowThreshold) { why.TryGetValue(s.Reason, out int n); why[s.Reason] = n + 1; } } });
            no = string.Join(", ", why.OrderByDescending(k => k.Value).Select(k => k.Key + " " + k.Value)); return took;
        }
        [Test] public void PresentationDecides()
        {
            int Row(string name, RigDescriptor rig, Func<double, float3> path, float lux = 60000, Action<FishLab, Bait> change = null) { int n = Crowd(rig, path, out string no, lux, change); TestContext.WriteLine($"{name,-46} {n,2} of 24 schools. Against: {no}"); return n; }
            var jig = Bait.Hard(); Func<double, float3> Drift(float y) => t => new float3(-3 + 0.15f * (float)t, y, 0); Func<double, float3> Wind(float y, float v) => t => new float3(6 - v * (float)(t % (12 / v)), y, 0);
            int fast = Row("metal wound at 1.8 m/s, 6 m down", jig, Wind(-6, 1.8f), 60000, (w, b) => b.Flash = 0.5f), slow = Row("metal hanging still, 6 m down", jig, t => new float3(-1, -6, 0), 60000, (w, b) => b.Wobble = 0), squid = Row("12 cm squid strip drifting, 6 m down", Bait.Squid(), Drift(-6)), cold = Row("the same on the bottom, in the cold", Bait.Squid(), Drift(Bed + 0.1f)), night = Row("metal wound at 1.8 m/s, night", jig, Wind(-6, 1.8f), 0.05f, (w, b) => b.Flash = 0.5f), murk = Row("metal wound at 1.8 m/s, thick water", jig, Wind(-6, 1.8f), 60000, (w, b) => { w.JerseyNtu = 6; b.Flash = 0.5f; });
            Assert.GreaterOrEqual(fast, 16); Assert.Greater(fast, slow); Assert.GreaterOrEqual(squid, 12); Assert.Less(cold, squid); Assert.Less(night, fast * 0.6f); Assert.LessOrEqual(murk, fast);
        }

        static (FishLab w, FishLab.Line l, uint id) Bite(float bait, uint seed)
        {
            for (int tries = 0; tries < 30; tries++, seed++)
            {   // a lone fish on its rounds may well swim the other way
                var w = Sea(); uint id = w.Fish.Add(B, 2.6f, new float3(-2, -6, 0), seed); if (Core(w, id).Full > 0.4f) continue;
                w.Baits.Add(new Bait { Rig = Bait.Squid(1, bait), Path = t => new float3(0.2f * (float)t, -6, 0), Wobble = 2, Flash = 0.3f, Smells = true }); var l = w.Lines[1] = new FishLab.Line { RodTip = new float3(12, 2, 0), DragN = 25, StrikeN = 22, Rest = 0.1f }; w.Run(30, () => w.Heard(TraceReason.Took)); if (w.Heard(TraceReason.Took)) return (w, l, id);
            }
            throw new AssertionException("no bite in 30 tries");
        }
        [Test] public void ALongStripLosesItsTailWithoutAHook()
        {
            var a = Bite(0.30f, 1); a.w.Run(1); Assert.IsTrue(a.w.Heard(TraceReason.Spat), a.w.Story()); Assert.IsTrue(a.w.Fish.TryTakeBittenOff(1, out float share)); TestContext.WriteLine($"{share:P0} of a 30 cm strip gone"); Assert.That(share, Is.InRange(0.2f, 0.67f)); Assert.IsFalse(a.w.Fish.TryTakeBittenOff(1, out _), "told once");
            var b = Bite(0.12f, 1); b.w.Run(1); Assert.IsFalse(b.w.Fish.TryTakeBittenOff(1, out _)); Assert.IsFalse(b.w.Heard(TraceReason.Spat), "a short one is swallowed whole");
        }
        [Test] public void ASwallowedHookPutsTheLeaderAcrossTheTeeth()
        {
            float Work(float wait, uint seed, out float seconds) { var a = Bite(0.12f, seed); a.l.StrikeAt = a.w.Now + wait; a.l.Reel = 0.6f; a.w.Run(wait + 1); float sum = 0; seconds = 0; if (!a.w.Heard(TraceReason.Hooked)) return -1; double t0 = a.w.Now; a.w.Run(30, () => { if (a.w.Fish.TryTakeTeeth(1, out float n)) sum += n; return !a.w.Fish.TryGetHookedFish(1, out _); }); seconds = (float)(a.w.Now - t0); return sum / math.max(1, seconds) * 30; }
            var quick = new List<float>(); var late = new List<float>(); for (uint i = 0; i < 6; i++) { float q = Work(0.3f, 1 + i * 40, out _), d = Work(4f, 1 + i * 40, out _); if (q >= 0) quick.Add(q); if (d >= 0) late.Add(d); }
            TestContext.WriteLine($"work of the teeth in 30 s, N m: struck at once {string.Join(" ", quick.Select(x => x.ToString("F1")))}; swallowed {string.Join(" ", late.Select(x => x.ToString("F1")))}"); Assert.GreaterOrEqual(quick.Count, 4); Assert.GreaterOrEqual(late.Count, 4); Assert.Greater(Middle(late), 3 * Middle(quick));
        }
    }
}
