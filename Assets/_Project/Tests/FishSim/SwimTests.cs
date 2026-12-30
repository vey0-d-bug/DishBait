using System;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    /// <summary>How a fish that isn't on a hook swims, startles and looks while it does. The measured numbers are in "How a flounder travels" in docs/FISH_SENSES.md.</summary>
    public class SwimTests
    {
        const float Bed = -14;
        static FishAgentState[] All(FishLab w) { var s = new FishAgentState[64]; int n = w.Fish.CopyAgents(s); return s.Take(n).ToArray(); }

        [Test] public void AFlounderBeatsUpAndGlidesDown()
        {
            var kind = FishSpecies.SummerFlounder; var w = new FishLab { DepthM = 14, Temp = kind.TempOpt }; w.People.Add(new AnglerPresence { HeadPosition = new float3(12, 2, 0), ShadowPoint = new float3(50, 0, 0) }); w.Fish.Populate(kind, 16, default, 12, 1.2f, 0.6f, 3f, 5);
            var glides = new List<(float run, float drop, float speed)>(); var from = new Dictionary<uint, (float3 at, double t)>(); var was = new Dictionary<uint, float3>(); int moving = 0, all = 0, beating = 0; float top = 0, jerk = 0, slow = 9, fast = 0; bool told = false; double said = -1;
            w.Run(600, () =>
            {
                foreach (var a in All(w))
                {
                    w.Fish.TryGetDetail(a.FishId, out var d); float speed = math.length(a.Velocity.xz), high = a.Position.y - Bed; all++; if (speed > 0.15f) { moving++; if (d.Swing > 0.2f) beating++; slow = math.min(slow, speed); fast = math.max(fast, speed); } top = math.max(top, high);
                    if (was.TryGetValue(a.FishId, out var v)) jerk += math.length(a.Velocity.xz - v.xz) * 60f > 3.2f ? 1 : 0; was[a.FishId] = a.Velocity;
                    bool gliding = speed > 0.2f && d.Swing < 0.1f && a.Velocity.y < -0.01f; if (gliding && !from.ContainsKey(a.FishId)) from[a.FishId] = (a.Position, w.Now); else if (!gliding && from.TryGetValue(a.FishId, out var g)) { from.Remove(a.FishId); float run = math.distance(a.Position.xz, g.at.xz); if (run > 0.1f) glides.Add((run, g.at.y - a.Position.y, run / (float)(w.Now - g.t))); }
                    if (a.FishId == 1 && speed > 0.05f) told = true; if (told && speed > 0.05f && a.FishId == 1 && w.Now - said > 0.5 && w.Now < 120) { said = w.Now; TestContext.WriteLine($"  {w.Now:F1} s {a.Activity} {speed:F2} m/s, {high * 100:F0} cm up, tail {d.Swing:F2}"); }
                }
                return false;
            });
            var big = glides.Where(g => g.drop > 0.3f).ToArray(); TestContext.WriteLine($"moving {100f * moving / all:F0} % of the time, beating {100f * beating / moving:F0} % of that; up to {top:F2} m; {slow:F2} to {fast:F2} m/s; {jerk:F0} sudden changes of speed (another fish in the way); {glides.Count} glides, {big.Length} of over 30 cm, longest {glides.Max(g => g.run):F1} m, {(big.Length > 0 ? big.Average(g => g.run / g.drop) : 0):F1} m a metre at {(big.Length > 0 ? big.Average(g => g.speed) : 0):F2} m/s");
            Assert.Greater(big.Length, 10); Assert.That(big.Average(g => g.run / g.drop), Is.InRange(2.3f, 4f)); Assert.That(big.Average(g => g.speed), Is.InRange(0.34f, 0.64f)); Assert.LessOrEqual(top, 1.95f); Assert.Less(jerk, 15); Assert.That((float)beating / moving, Is.InRange(0.3f, 0.8f));
        }

        [TestCase(FishSpecies.SummerFlounderId)] [TestCase(FishSpecies.SmoothDogfishId)] [TestCase(FishSpecies.ClearnoseSkateId)]
        public void AStartledFishShootsOff(ushort id)
        {
            var kind = FishSpecies.Get(id); var w = new FishLab { DepthM = 14, Temp = kind.TempOpt }; w.People.Add(new AnglerPresence { HeadPosition = new float3(12, 2, 0), ShadowPoint = new float3(50, 0, 0) }); uint me = w.Fish.Add(kind, 1.2f, new float3(0, Bed + 0.05f, 0), 3); w.Run(4); FishAgentState Me() => All(w).First(a => a.FishId == me); var start = Me().Position; double t0 = 0; float peak = 0, peakAt = 0, bend = 0, moved = 0, last = 0, high = 0; var story = new List<string>(); double said = 0;
            w.SoundLog.Post(new AcousticImpulseEvent { Time = w.Now, Origin = start + new float3(1.5f, 0, 0.6f), FreqHzBand = new float2(40, 300), SplDb = 185, DurationSeconds = 0.05f }); w.Run(2, () => Me().Activity == FishActivity.Flee); Assert.AreEqual(FishActivity.Flee, Me().Activity); t0 = w.Now; start = Me().Position;
            w.Run(8, () => { var a = Me(); w.Fish.TryGetDetail(me, out var d); float v = math.length(a.Velocity), t = (float)(w.Now - t0); if (v > peak) { peak = v; peakAt = t; } bend = math.max(bend, math.abs(d.Bend)); if (t < 0.25f) moved = math.distance(a.Position, start); if (a.Activity == FishActivity.Flee) last = v; high = math.max(high, a.Position.y - Bed); if (w.Now >= said) { said = w.Now + (t < 0.5f ? 0.05 : 0.3); story.Add($"  {t:F2} s {a.Activity} {v:F2} m/s {(a.Position.y - Bed) * 100:F0} cm up, bend {d.Bend:F2}, tail {d.Swing:F2}, {math.distance(a.Position, start):F1} m away"); } return a.Activity != FishActivity.Flee; });
            TestContext.WriteLine($"{kind.Name}: fastest {peak:F1} m/s after {peakAt:F2} s, body bent by {bend * 57.3f:F0} degrees, {moved:F2} m in the first quarter second, up to {high:F1} m\n" + string.Join("\n", story));
            Assert.Greater(peak, 1.15f * kind.Burst); Assert.Less(peakAt, 0.7f); Assert.Greater(bend, kind.Plan.Wings ? 0.4f : 0.9f); if (kind.GlideFrom > 0) Assert.Less(last, 0.6f * peak);
        }

        /// <summary>What the picture gets: the bend of the joints, put together to a body.</summary>
        [TestCase(FishSpecies.SummerFlounderId, 0.08f, 0.16f)] [TestCase(FishSpecies.BlackSeaBassId, 0.13f, 0.22f)] [TestCase(FishSpecies.SmoothDogfishId, 0.13f, 0.26f)] [TestCase(FishSpecies.BluefishId, 0.13f, 0.22f)]
        public void TheTailOfAFreeFishSwings(ushort id, float least, float most)
        {
            var kind = FishSpecies.Get(id); var q = new float[SpineShape.N]; float lo = 9, hi = -9; float[] at = { .20f, .27f, .34f, .41f, .48f, .55f, .62f, .69f, .76f, .83f, .90f, 1 };
            var ys = new List<float[]>(); for (int k = 0; k < 64; k++) { kind.Plan.Pose(kind.Plan.Easy, k * 2f * math.PI / 64, 0, q); float a = kind.Plan.Head(kind.Plan.Easy, k * 2f * math.PI / 64, 0), y = 0; var line = new float[12]; for (int i = 1; i < 12; i++) { a += q[i]; y += math.sin(a) * (at[i] - at[i - 1]); line[i] = y; } ys.Add(line); lo = math.min(lo, y); hi = math.max(hi, y); }
            int First(int i) { int best = 0; for (int k = 0; k < 64; k++) if (ys[k][i] > ys[best][i]) best = k; return best; } float lag = ((First(11) - First(7) + 64) % 64) / 64f;
            TestContext.WriteLine($"{kind.Name}: tail tip {hi - lo:F2} lengths from side to side, {lag:F2} of a beat behind the body at 0.69"); Assert.That(hi - lo, Is.InRange(least, most)); Assert.That(lag, Is.InRange(0.1f, 0.6f));
        }
    }
}
