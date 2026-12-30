using System;
using System.IO;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.FishSim;
using Leviathan.Landing;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.Landing
{
    /// <summary>The drawn bag. Set NET_POSES to a folder to write the poses that Tools/blender/landing_net.py draws.</summary>
    public sealed class BagTests
    {
        const float Dt = 1f / 60; static NetView Net(float3 at, quaternion turn) => new NetView { Hoop = at, Rotation = turn, Out = true };
        static float3 P(BagCloth b, int r, int c) { b.Bone(r, c, out var p, out _); return p; }
        static float Low(BagCloth b) => Enumerable.Range(0, BagCloth.Count).Min(i => P(b, i / BagCloth.Columns, i % BagCloth.Columns).y);
        static float Longest(BagCloth b) { float m = 0; for (int r = 1; r < BagCloth.Rows; r++) for (int c = 0; c < BagCloth.Columns; c++) m = math.max(m, math.distance(P(b, r, c), P(b, r - 1, c)) / math.distance(BagCloth.Rest(r, c), BagCloth.Rest(r - 1, c))); return m; }
        static void Write(string name, BagCloth b, float3 minus = default)
        {
            string to = Environment.GetEnvironmentVariable("NET_POSES"); if (string.IsNullOrEmpty(to)) return; Directory.CreateDirectory(to);
            File.WriteAllLines(Path.Combine(to, name + ".txt"), Enumerable.Range(0, BagCloth.Count).Select(i => { b.Bone(i / BagCloth.Columns, i % BagCloth.Columns, out var p, out var q); p -= minus; return FormattableString.Invariant($"{p.x} {p.y} {p.z} {q.value.x} {q.value.y} {q.value.z} {q.value.w}"); }));
        }
        static HookedView Fish(float l, float y) => new HookedView { Mouth = new float3(0.02f, y + 0.03f, l * 0.47f), Middle = new float3(0.02f, y, 0), Tail = new float3(0.02f, y + 0.03f, -l * 0.47f), Up = math.normalize(new float3(0.25f, 1, 0)), LengthM = l, HalfWide = 0.21f * l, HalfHigh = 0.0375f * l };

        [Test] public void Hangs_at_its_length_and_comes_to_rest()
        {
            var b = new BagCloth(); var n = Net(new float3(0, 2, 0), quaternion.identity); for (int i = 0; i < 300; i++) b.Step(n, false, default, 0, default, Dt); Assert.AreEqual(1.25f, Low(b), 0.04f); Assert.Less(Longest(b), 1.04f); var was = P(b, 5, 3); b.Step(n, false, default, 0, default, Dt); Assert.Less(math.distance(was, P(b, 5, 3)), 2e-3f); Write("empty", b);
        }
        [Test] public void Hangs_down_when_the_hoop_is_tilted_and_trails_in_a_current()
        {
            var b = new BagCloth(); var n = Net(new float3(0, 2, 0), quaternion.RotateX(math.radians(50))); for (int i = 0; i < 300; i++) b.Step(n, false, default, 0, default, Dt); var end = P(b, 6, 0); Assert.Less(end.y, 1.45f); Assert.Less(Longest(b), 1.05f); Write("tilted", b);
            n = Net(new float3(0, -0.6f, 0), quaternion.identity); b = new BagCloth(); for (int i = 0; i < 300; i++) b.Step(n, false, default, 0, new float3(0.5f, 0, 0), Dt); Assert.Greater(P(b, 6, 0).x, 0.25f, "the current carries it"); Write("current", b);
        }
        [Test] public void Lies_round_a_fish()
        {
            var b = new BagCloth(); var n = Net(new float3(0, 2, 0), quaternion.identity); var f = Fish(0.5f, 1.36f); for (int i = 0; i < 300; i++) b.Step(n, true, f, 0, default, Dt); Assert.Less(Longest(b), 1.12f); Write("fish", b);
            for (int i = BagCloth.Columns; i < BagCloth.Count; i++) { var p = P(b, i / BagCloth.Columns, i % BagCloth.Columns); if (p.y > 1.4f) continue; Assert.Less(p.y, 1.42f); float along = math.abs(p.z) / 0.235f; if (along < 0.6f && math.abs(p.x) < 0.07f) Assert.Less(p.y, 1.36f + 0.03f, "under the fish, not through it"); }
        }
        /// <summary>How far a point sticks out of the bag as seen from the middle of the hoop, m. Below zero it is inside.</summary>
        static float Out(BagCloth b, float3 from, float3 q)
        {
            float3 ray = q - from; float far = math.length(ray), mesh = -1; ray /= far;
            for (int r = 1; r < BagCloth.Rows; r++) for (int c = 0; c < BagCloth.Columns; c++) { int e = (c + 1) % BagCloth.Columns; mesh = math.max(mesh, math.max(Through(from, ray, P(b, r - 1, c), P(b, r - 1, e), P(b, r, c)), Through(from, ray, P(b, r - 1, e), P(b, r, e), P(b, r, c)))); }
            return mesh < 0 ? -1 : far - mesh;
        }
        static float Through(float3 o, float3 d, float3 a, float3 b, float3 c)
        {
            float3 n = math.cross(b - a, c - a); float k = math.dot(n, d); if (math.abs(k) < 1e-9f) return -1; float t = math.dot(n, a - o) / k; float3 p = o + d * t; bool In(float3 u, float3 v) => math.dot(math.cross(v - u, p - u), n) >= 0; return t > 0 && In(a, b) && In(b, c) && In(c, a) ? t : -1;
        }
        [TestCase(0.6f)] [TestCase(1.4f)] [TestCase(3f)] public void Holds_the_fish_of_a_real_landing(float kg)
        {
            using var s = new LandingSea(); s.Hook(kg); s.BringUp(); s.Net.Mate(1, true); var bag = new BagCloth(); HookedView f = default; NetView n = default; float worst = -1; int seen = 0, beats = 0;
            s.Run(150, () => s.Caught.Count > 0 || !s.On, () => { s.Lead(); if (!s.Net.TryGetNet(1, out n)) return; f = s.Look(); bag.Step(n, f.Hold.Any, f, 0, default, Dt); if (f.Hold.Bagged && n.Hoop.y > 0.3f) { seen++; float o1 = Out(bag, n.Hoop, f.Mouth), o2 = Out(bag, n.Hoop, f.Tail); worst = math.max(worst, math.max(o1, o2)); if (math.max(o1, o2) > 0.03f) beats++; } });
            Console.WriteLine($"{kg} kg, {f.LengthM:F2} m: {seen} frames above the water, sticks out {worst * 1000:F0} mm, {beats} frames over 30 mm, mesh {Longest(bag):F2}, mouth {f.Mouth - n.Hoop}, tail {f.Tail - n.Hoop}, up {f.Up}"); Assert.AreEqual(1, s.Caught.Count); Assert.Greater(seen, 10); Assert.Less(Longest(bag), 1.25f); Assert.Less(worst, 0.08f); Assert.LessOrEqual(beats, 3, "a hard beat of the tail may poke through for a moment, no more"); Write("landed" + kg, bag, n.Hoop - new float3(0, 2, 0));
            string to = Environment.GetEnvironmentVariable("NET_POSES"); if (!string.IsNullOrEmpty(to)) File.WriteAllLines(Path.Combine(to, "landed" + kg + "_fish.txt"), new[] { f.Mouth - n.Hoop, f.Tail - n.Hoop, f.Up }.Select(q => FormattableString.Invariant($"{q.x} {q.y} {q.z}")));
        }
        [Test] public void Never_breaks_when_swung_hard()
        {
            var b = new BagCloth(); for (int i = 0; i < 1200; i++) { float t = i * Dt; var n = Net(new float3(math.sin(9 * t), 0.3f * math.sin(23 * t), math.cos(7 * t)), quaternion.RotateX(2 * math.sin(5 * t))); b.Step(n, i % 200 > 100, Fish(0.6f, -0.4f), 0, new float3(1, 0, 0), i % 97 == 0 ? 0.2f : Dt); Assert.IsTrue(math.isfinite(P(b, 6, 0).x)); Assert.Less(Longest(b), 1.21f); }
        }
    }
}
