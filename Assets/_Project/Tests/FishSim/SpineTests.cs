using System;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    public class SpineTests
    {
        static SpineOutput Swim(float kg, float speed, float seconds, float3 line, out float3 from, out float power, Action<int, SpineOutput> each = null, float3 toward = default, float strength = 1)
        {
            var s = FishSpecies.SummerFlounder; float L = s.LengthFor(kg); SpineShape.Build(s, L, kg, out var b); var a = SpineState.At(new float3(0, -10, 0), new float3(1, 0, 0), new float3(0, 1, 0), default); SpineOutput o = default; from = default; power = 0; int n = (int)(seconds * 240);
            for (int i = 0; i < n; i++) { o = Spine.Step(ref a, b, new SpineInput { LineN = line, Toward = math.lengthsq(toward) > 0 ? toward : new float3(1, 0, 0), Speed = speed, Strength = strength, SurfaceY = 0, BottomY = -40 }, 1f / 240); if (i == n / 2) from = o.Centre; if (i >= n / 2) power += o.MusclePower / (n / 2); each?.Invoke(i, o); }
            return o;
        }
        [Test] public void TheSkeletonWeighsWhatTheFishWeighs() { var s = FishSpecies.SummerFlounder; SpineShape.Build(s, s.LengthFor(2), 2, out var b); Assert.AreEqual(2, b.Mass, 1e-4); }

        [TestCase(0.6f)] [TestCase(1.5f)] [TestCase(4.5f)]
        public void ItSwimsByBendingAndReachesTheSpeedItWants(float kg)
        {
            float L = FishSpecies.SummerFlounder.LengthFor(kg); foreach (float want in new[] { 0.4f, 0.8f }) { var o = Swim(kg, want / L, 14, default, out var from, out float power); float v = math.length((o.Centre - from).xz) / 7f; TestContext.WriteLine($"{kg} kg {L * 100:F0} cm wants {want} m/s, swims {v:F2} m/s on {power:F2} W, depth change {o.Centre.y + 10:F2} m"); Assert.That(v, Is.InRange(want * 0.75f, want * 1.25f)); }
            var f = Swim(kg, 9, 8, default, out var g, out float p); float top = math.length(f.Centre - g) / 4f; TestContext.WriteLine($"   flat out {top:F2} m/s = {top / L:F1} lengths/s on {p / kg:F1} W/kg"); Assert.That(top, Is.InRange(1.0f, 3.2f));
        }
        [Test] public void AStillFishSinksAndStaysFlat() { var o = Swim(1.5f, 0, 6, default, out _, out _); TestContext.WriteLine($"sank to {o.Centre.y:F2}, up {o.Up.y:F2}"); Assert.Less(o.Centre.y, -10.3f); Assert.Greater(o.Up.y, 0.8f); }
        [Test] public void ItTurnsAroundOnItsOwnMuscles() { var o = Swim(1.5f, 2, 8, default, out _, out _, null, new float3(-1, 0, 0.01f)); TestContext.WriteLine($"heading {o.Forward.x:F2} {o.Forward.y:F2} {o.Forward.z:F2}"); Assert.Less(o.Velocity.x, -0.2f); }
        [Test] public void ItHoldsAgainstAPullUntilThePullIsTooHard()
        {
            var weak = Swim(1.5f, 9, 6, new float3(-4, 0, 0), out var a, out _); var hard = Swim(1.5f, 9, 6, new float3(-45, 0, 0), out var b, out _); TestContext.WriteLine($"against 4 N {(weak.Centre.x - a.x) / 3:F2} m/s, against 45 N {(hard.Centre.x - b.x) / 3:F2} m/s"); Assert.Greater(weak.Centre.x, a.x); Assert.Less(hard.Centre.x, b.x);
        }
        /// <summary>Fish that drop into the water in any position. Muscles can't add much in half a second, so none may be faster then than its fall made it. Flounder and skates once shot off at up to 16 m/s, because a part that dived in got the motion of the water beside it for nothing.</summary>
        [TestCase((ushort)7)] [TestCase((ushort)8)] [TestCase((ushort)10)] [TestCase((ushort)11)] [TestCase((ushort)12)]
        public void AFishThatFallsInDoesntComeOutFaster(ushort id)
        {
            var s = FishSpecies.Get(id); int fast = 0; float worst = 0, top = 0; var key = new object(); System.Threading.Tasks.Parallel.For(0, 120, k =>
            {
                var r = new System.Random(k * 7 + 1); float U(float a, float b) => a + (b - a) * (float)r.NextDouble(); float3 Any() => new float3(U(-1, 1), U(-1, 1), U(-1, 1)); float kg = U(0.6f, 3); SpineShape.Build(s, s.LengthFor(kg), kg, out var b);
                var a = SpineState.At(new float3(0, U(0.4f, 1.5f), 0), math.normalize(Any()), math.normalize(Any()), new float3(U(-1.5f, 1.5f), U(-1, 1), U(-1.5f, 1.5f)), !s.Flat); float3 to = math.normalize(new float3(U(-1, 1), U(-0.5f, 0.2f), U(-1, 1))); float v0 = 0, y0 = 0, most = 0, quick = 0;
                for (int i = 0; i < 240; i++) { var o = Spine.Step(ref a, b, new SpineInput { Toward = to, Speed = 3, Strength = 0.7f, SurfaceY = 0, BottomY = -14 }, 1f / 240); float v = math.length(o.Velocity); if (i == 0) { v0 = v; y0 = o.Centre.y; } most = math.max(most, v / math.sqrt(v0 * v0 + 19.62f * math.max(0, y0 - o.Centre.y) + 1)); quick = math.max(quick, v); }
                lock (key) { if (most > 1.1f) fast++; worst = math.max(worst, most); top = math.max(top, quick); }
            });
            TestContext.WriteLine($"{s.Name}: {fast} of 120 faster than their fall, at most {worst:F2} times; fastest {top:F1} m/s"); Assert.AreEqual(0, fast);
        }
        [Test] public void NoPullMakesItExplode()
        {
            // Yanks in a new random direction every step. At the surface a yank can throw it out of the water, and the line then goes slack above the rod, as a real one would. Steps eight times finer give the same top speeds, about 20 m/s for the smallest fish under a pull of 25 times its weight.
            var s = FishSpecies.SummerFlounder;
            foreach (bool deep in new[] { true, false }) foreach (float kg in new[] { 0.4f, 2f, 10f })
            {
                float worst = 0, high = 0; var rng = new System.Random(3); SpineShape.Build(s, s.LengthFor(kg), kg, out var b); var a = SpineState.At(new float3(0, -3, 0), new float3(0, 0, 1), new float3(0, 1, 0), default);
                for (int i = 0; i < 240 * 30; i++)
                {
                    float k = (i % 200 < 20 ? 2 * 1.5f * 2.2f : 0.7f) * s.JawN * math.pow(kg, 1f / 3f); /* no jaw passes on more than this */ if (!deep && high > 2) k = 0;
                    var o = Spine.Step(ref a, b, new SpineInput { LineN = new float3((float)rng.NextDouble() - .5f, (float)rng.NextDouble(), (float)rng.NextDouble() - .5f) * k, Toward = math.normalize(new float3(math.sin(i * .01f), -.3f, math.cos(i * .013f))), Speed = 5, Strength = 1, Shake = i % 500 < 200 ? 1 : 0, SurfaceY = deep ? 1000 : 0, BottomY = -4 }, 1f / 240);
                    high = o.Centre.y; worst = math.max(worst, math.length(o.Velocity)); Assert.IsTrue(math.isfinite(math.csum(o.Centre)) && worst < 25, $"{kg} kg, deep {deep}, step {i}: {worst} m/s"); Assert.Greater(o.Centre.y, -4.3f);
                }
                TestContext.WriteLine($"{kg} kg, deep {deep}: fastest {worst:F1} m/s");
            }
        }
    }
}
