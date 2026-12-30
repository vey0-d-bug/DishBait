using System;
using System.IO;
using System.Linq;
using System.Text;
using Leviathan.Contracts;
using Leviathan.Electronics;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests
{
    /// <summary>Drifts a boat over the real reef: the game's own depth map and wreck models, as Tools/blender writes them. Set REEF to that folder and run "test.sh --filter Reef". See README.md.</summary>
    [Explicit] public class ReefPicture
    {
        static readonly (float x, float z, float yaw, float roll, int kind)[] Wrecks = { (3, 13, 24, 7, 0), (-13, 6, 78, -5, 1), (15, 24, 112, 12, 2), (-6, 29, 8, 3, 3), (24, 4, 64, -14, 1), (-24, 26, 140, 6, 2), (9, 42, 85, -4, 1), (-17, -14, 30, 9, 3), (34, 30, 20, -7, 2), (13, -16, 155, 4, 1) }; // WorldLayout.Reef

        static (float3[] P, int[] T) Steel(string file)
        {
            using var r = new BinaryReader(File.OpenRead(file)); Assert.AreEqual("LVM2", Encoding.ASCII.GetString(r.ReadBytes(4))); int n = r.ReadInt32(), subs = r.ReadInt32(); r.ReadInt32(); var p = new float3[n]; for (int i = 0; i < n; i++) p[i] = new float3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); r.BaseStream.Seek(n * 20L, SeekOrigin.Current); var all = Enumerable.Empty<int>();
            for (int s = 0; s < subs; s++) { string m = Encoding.ASCII.GetString(r.ReadBytes(r.ReadInt32())); var t = new int[r.ReadInt32()]; for (int i = 0; i < t.Length; i++) t[i] = r.ReadInt32(); if (m == "ReefSteel" || m == "ReefIron") all = all.Concat(t); } return (p, all.ToArray());
        }
        static quaternion Euler(float x, float y, float z) // Unity's order: z, then x, then y
        {
            quaternion Q(float ax, float ay, float az, float deg) { float h = deg * MathF.PI / 360, s = MathF.Sin(h); return new quaternion(ax * s, ay * s, az * s, MathF.Cos(h)); } return SpaceFormulas.Turn(Q(0, 1, 0, y), SpaceFormulas.Turn(Q(1, 0, 0, x), Q(0, 0, 1, z)));
        }

        [TestCase("cone")] [TestCase("fan")] public void Drift(string which)
        {
            string reef = Environment.GetEnvironmentVariable("REEF"); var view = which == "fan" ? SonarView.DownScan : SonarView.Chirp2D; const int size = 1601; float[] h; using (var f = new BinaryReader(File.OpenRead(Path.Combine(reef, "world/jersey.lvh")))) { f.ReadInt32(); Assert.AreEqual(size, f.ReadInt32()); Assert.AreEqual(2400f, f.ReadSingle()); h = new float[size * size]; for (int i = 0; i < h.Length; i++) h[i] = f.ReadSingle(); }
            float Bed(float x, float z) { float u = (x + 1200) / 1.5f, v = (z + 1200) / 1.5f; int i = (int)u, j = (int)v; u -= i; v -= j; float A(int a, int b) => h[b * size + a]; return (A(i, j) * (1 - u) + A(i + 1, j) * u) * (1 - v) + (A(i, j + 1) * (1 - u) + A(i + 1, j + 1) * u) * v; }
            using var w = new SonarWorld(size, 1.5f, (x, z) => h[(int)Math.Round((z + 1200) / 1.5f) * size + (int)Math.Round((x + 1200) / 1.5f)], (x, z) => SubstrateId.Sand) { SurfaceC = 21, DeepC = 12, LayerDepth = 14, LayerWidth = 5, Ntu = 2, Wind = 5 };
            string[] names = { "Locomotive", "SubwayCar0", "SubwayCar1", "SubwayCar2" }; for (uint i = 0; i < 4; i++) { var (p, t) = Steel(Path.Combine(reef, "meshes/reef", names[i] + ".lvm")); w.Sonar.Shapes.Register(16 + i, p, t); }
            var clock = System.Diagnostics.Stopwatch.StartNew(); while (!w.Sonar.Shapes.Ready) { System.Threading.Thread.Sleep(10); w.Sonar.Shapes.Refresh(); } TestContext.WriteLine($"{w.Sonar.Shapes.TriangleCount} triangles sorted in {clock.ElapsedMilliseconds} ms, on {Gpu.Name}");
            foreach (var (x, z, yaw, roll, kind) in Wrecks) { float y = 1e9f; for (int i = -7; i <= 7; i++) y = Math.Min(y, Bed(x + MathF.Sin(yaw * MathF.PI / 180) * i, z + MathF.Cos(yaw * MathF.PI / 180) * i)); w.Things.Add(new AcousticSceneProxy { MeshId = 16u + (uint)kind, Position = new float3(x, y + (kind == 0 ? -.05f : .02f), z), Rotation = Euler(kind == 0 ? -1.5f : 1.2f, yaw, roll), Scale = new float3(1, 1, 1), ImpedanceMRayl = 46, Roughness = 0.5f }); }

            var r = new Random(3); float R(float a, float b) => a + (float)r.NextDouble() * (b - a);
            for (int i = 0; i < 70; i++) { var c = Wrecks[r.Next(Wrecks.Length)]; float x = c.x + R(-6, 6), z = c.z + R(-6, 6), len = R(.25f, .5f); w.Things.Add(new AcousticSceneProxy { Position = new float3(x, Bed(x, z) + R(3.5f, 9), z), Rotation = Euler(0, R(0, 360), 0), Scale = new float3(len * .2f, len * .34f, len), ImpedanceMRayl = 1.6f, Roughness = .3f, SwimBladderRadius = len * .085f }); } // sea bass over the wrecks
            for (int i = 0; i < 60; i++) { float x = R(-35, 50), z = R(-20, 45); w.Things.Add(new AcousticSceneProxy { Position = new float3(x, Bed(x, z) + .02f, z), Rotation = Euler(0, R(0, 360), 0), Scale = new float3(.2f, .035f, .42f), ImpedanceMRayl = 1.6f, Roughness = .4f }); } // flounder on the sand

            w.Only(view); w.Set = new SonarSettings { AutoTune = 1, Stabilised = 1, FrequencyKHz = view == SonarView.DownScan ? 455 : 200 }; float dx = 16 / MathF.Sqrt(305), dz = 7 / MathF.Sqrt(305);
            w.Run(1024, k => { float t = (float)w.Time, s = -16 + .75f * t; w.BoatTurn = Euler(1.5f * MathF.Sin(t * 1.1f), 66, 3 * MathF.Sin(t * .9f)); w.BoatAt = new float3(-13 + dx * s, .18f * MathF.Sin(t * 1.3f), 6 + dz * s); });
            var px = w.Pixels(view); string to = Path.Combine(Environment.GetEnvironmentVariable("OUT") ?? "/tmp", "reef-" + which + ".raw"); File.WriteAllBytes(to, System.Runtime.InteropServices.MemoryMarshal.AsBytes(px.AsSpan()).ToArray()); w.Sonar.TryGetDepth(view, out float deep); TestContext.WriteLine($"{to}: 1024 x 512, 4 floats, bottom row first. Unit reads {deep:0.0} m, bed {-Bed(w.BoatAt.x, w.BoatAt.z):0.0} m, range {w.Frame(view).RangeM}"); Assert.IsEmpty(UnityEngine.Debug.Lines);
        }
    }
}
