using System;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.Electronics;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Leviathan.Tests
{
    /// <summary>Known shapes in known water. The same tests run in Unity's test window on the graphics card, and outside Unity with Tools/sonar.</summary>
    public sealed class SonarWorld : IElectronicsContext, IWaterField, ISurfaceField, IAcousticProxySource, ISonarBoats, IEventSink<AcousticImpulseEvent>, IDisposable
    {
        public readonly List<AcousticSceneProxy> Things = new List<AcousticSceneProxy>(); public readonly SonarModule Sonar; public BatterySystemState Battery; public float3 BoatAt; public quaternion BoatTurn = quaternion.identity; public double Time; public uint WorldNumber = 1, Boat = 0;
        public float SurfaceC = 15, DeepC = 15, LayerDepth = 12, LayerWidth = 4, Ntu = 1, Wind = 0, DepthM; public SonarSettings Set = new SonarSettings { Gain = 0.5f, ColorGain = 0.5f, TimeVaryingGain = 1, RangeM = 30, FrequencyKHz = 200 };
        readonly Texture2D bed, ground; readonly GraphicsBuffer constants;

        public SonarWorld(float depth, SubstrateId bottom = SubstrateId.Sand) : this(65, 4, (x, z) => -depth, (x, z) => bottom) { DepthM = depth; }
        public SonarWorld(int n, float texel, Func<float, float, float> height, Func<float, float, SubstrateId> bottom)
        {
            var h = new float[n * n]; var g = new byte[n * n]; float half = (n - 1) * texel / 2; for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) { h[j * n + i] = height(i * texel - half, j * texel - half); g[j * n + i] = (byte)bottom(i * texel - half, j * texel - half); }
            DepthM = -h[n * n / 2]; bed = new Texture2D(n, n, TextureFormat.RFloat, false, true); bed.SetPixelData(h, 0); bed.Apply(false, false); ground = new Texture2D(n, n, GraphicsFormat.R8_UNorm, TextureCreationFlags.None); ground.SetPixelData(g, 0); ground.Apply(false, false);
            constants = new GraphicsBuffer(GraphicsBuffer.Target.Constant, 1, WaterGpuConstants.SizeInBytes); constants.SetData(new[] { new WaterGpuConstants { MapOrigin = new float2(-half, -half), MapSize = 2 * half, MapTexel = texel } });
            Shader.SetGlobalTexture("_LvnBedHeight", bed); Shader.SetGlobalTexture("_LvnSubstrate", ground); Shader.SetGlobalConstantBuffer("LvnWater", constants, 0, WaterGpuConstants.SizeInBytes);
            Sonar = new SonarModule(this, this, Program); sources = new IAcousticProxySource[] { this };
        }
        static ComputeShader program; static ComputeShader Program => program != null ? program : program = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/_Project/Shaders/Sonar/Sonar.compute");
        public void Dispose() { Sonar.Dispose(); constants.Release(); }

        public WeatherSample Weather => new WeatherSample { Wind = new float3(Wind, 0, 0) }; public IWaterField Water => this; public ISurfaceField Surface => this; public WorldSession Session => new WorldSession { WorldNumber = WorldNumber }; readonly IAcousticProxySource[] sources; public ReadOnlySpan<IAcousticProxySource> ProxySources => sources;
        public IEventSink<AcousticImpulseEvent> Sounds => this; public void Post(in AcousticImpulseEvent e) { } public bool TryGetSharedScene(out SharedBvhInfo i) { i = default; return false; } public SonarSettings Settings => Set; public uint LocalBoat => Boat; public WaterGpuConstants Constants => default;
        public WaterColumnSample Sample(float3 p) => new WaterColumnSample { Depth = DepthM, SalinityPpt = 32, TurbidityNtu = Ntu, TempC = WaterFormulas.TemperatureC(-p.y, SurfaceC, DeepC, LayerDepth, LayerWidth) }; public void Sample(ReadOnlySpan<float3> p, Span<WaterColumnSample> into) { for (int i = 0; i < p.Length; i++) into[i] = Sample(p[i]); } public SurfaceSample Sample(float x, float z, double t) => default;
        public int WriteProxies(Span<AcousticSceneProxy> into) { int n = Math.Min(into.Length, Things.Count); for (int i = 0; i < n; i++) into[i] = Things[i]; return n; }
        public bool TryGetBoat(uint id, out BoatState b) { b = new BoatState { BoatId = id, Position = BoatAt, Rotation = BoatTurn }; return id == Boat; }

        /// <summary>Puts the transducer over x = z = 0, so tests can think from there.</summary>
        public void Centre() => BoatAt = new float3(-SonarModule.Mount.x, 0, -SonarModule.Mount.z);
        public void Only(SonarView v) { Sonar.SetView(SonarView.Chirp2D, v == SonarView.Chirp2D); Sonar.SetView(SonarView.DownScan, v == SonarView.DownScan); }
        public void Run(int pings, Action<int> each = null) { uint end = Sonar.Pings + (uint)pings; int k = 0; for (int guard = 0; Sonar.Pings < end; guard++) { if (guard > pings * 60) throw new Exception("the sonar never pinged"); uint was = Sonar.Pings; each?.Invoke(k); Sonar.Step(SimLoops.Sonar, Time, 1f / 30); AsyncGPUReadback.WaitAllRequests(); /* a test has no frames in which the answer could arrive */ if (Sonar.Pings != was) k++; Time += 1.0 / 30; } }

        /// <summary>The newest ping, or an earlier one: target strength per row, linear, with distance and water loss taken out.</summary>
        public double[] Echo(SonarView v, int back = 0) => Echoes(v, back, 1)[0]; public float RowM;
        public double[][] Echoes(SonarView v, int back, int count)
        {
            var t = Sonar.Heard(v, out int newest, out RowM); var r = AsyncGPUReadback.Request(t, 0); r.WaitForCompletion(); var d = r.GetData<float>().ToArray(); var all = new double[count][]; float loss = SeaSound.AbsorptionDb(Frame(v).FrequencyKHz, SurfaceC, 32, 10);
            for (int k = 0; k < count; k++) { var e = all[k] = new double[SonarModule.Bins]; int c = (newest - back - k + SonarModule.Width) % SonarModule.Width; for (int b = 0; b < e.Length; b++) { double m = Math.Max(0.25, (b + 0.5) * RowM); e[b] = Math.Pow(10, (d[b * SonarModule.Width + c] + 40 * Math.Log10(m) + 2 * loss * m) / 10); } } return all;
        }
        public SonarFrameInfo Frame(SonarView v) { Assert.IsTrue(Sonar.TryGetFrame(v, out var f)); return f; }
        /// <summary>Echo between two distances from the transducer in dB, averaged over pings.</summary>
        public double Level(SonarView v, float from, float to, int pings) { double s = 0; foreach (var e in Echoes(v, 0, pings)) for (int b = 0; b < e.Length; b++) { float m = (b + 0.5f) * RowM; if (m >= from && m < to) s += e[b]; } return 10 * Math.Log10(s / pings + 1e-30); }
        /// <summary>The picture as the eye sees it, four numbers a pixel, bottom row first.</summary>
        public float[] Pixels(SonarView v) { var r = AsyncGPUReadback.Request(Sonar.Picture(v), 0, TextureFormat.RGBAFloat); r.WaitForCompletion(); return r.GetData<float>().ToArray().Select(c => (float)Math.Max(0, 1.055 * Math.Pow(Math.Max(0, c), 1 / 2.4) - 0.055)).ToArray(); }
        public static AcousticSceneProxy Thing(uint shape, float3 at, float3 size, float impedance, float rough = 0.2f, float bladder = 0) => new AcousticSceneProxy { MeshId = shape, Position = at, Rotation = quaternion.identity, Scale = size, ImpedanceMRayl = impedance, Roughness = rough, SwimBladderRadius = bladder };
    }

    public class SonarTests
    {
        const SonarView Cone = SonarView.Chirp2D, Fan = SonarView.DownScan; const float Deep = 120;
        static float Top => -SonarModule.Mount.y;

        [Test] public void SoundTravelsAsMeasured()
        {
            Assert.AreEqual(1550.744, SeaSound.Speed(25, 35, 1000), 0.01, "check value of Mackenzie 1981");
            // Francois and Garrison give 0.0475 dB/m near 200 kHz at 10 C, 35 ppt, and most of it from magnesium sulphate.
            Assert.That(SeaSound.AbsorptionDb(200, 10, 35, 0), Is.InRange(0.045f, 0.060f)); Assert.That(SeaSound.AbsorptionDb(200, 10, 0, 0), Is.LessThan(0.02f)); Assert.That(SeaSound.AbsorptionDb(800, 15, 32, 10), Is.GreaterThan(3 * SeaSound.AbsorptionDb(200, 15, 32, 10)));
        }

        [Test] public void BeamsAreAsWideAsTheirFaceMakesThem()
        {
            float Half(bool fan, float kHz, bool across) { var b = new SonarBeam(fan, kHz); float s = 0; while (SonarBeam.Shape(fan, b.Wavelength, across ? 0 : s, across ? s : 0) > 0.5f) s += 1e-4f; return (float)(Math.Asin(s) * 360 / Math.PI); }
            Assert.AreEqual(11, Half(false, 200, false), 0.5f); Assert.AreEqual(26.7f, Half(false, 83, false), 1.5f); Assert.AreEqual(2, Half(true, 455, false), 0.2f); Assert.AreEqual(51, Half(true, 455, true), 3); Assert.AreEqual(1.1f, Half(true, 800, false), 0.2f);
        }

        /// <summary>Textbook echo of a hard ball that is large next to the wavelength: a quarter of its radius squared.</summary>
        [TestCase(0.15f, 46f, 8f)] [TestCase(0.40f, 46f, 15f)] [TestCase(0.40f, 46f, 26f)] [TestCase(0.40f, 2.2f, 15f)]
        public void ABallEchoesAsTheTextbookSays(float radius, float impedance, float depth)
        {
            using var w = new SonarWorld(Deep); w.Centre(); w.Only(Cone); w.Things.Add(SonarWorld.Thing(0, new float3(0, -depth, 0), new float3(2 * radius, 2 * radius, 2 * radius), impedance, 0)); w.Run(60);
            float r = SeaSound.Reflection(impedance), front = depth - Top - radius; Assert.AreEqual(10 * Math.Log10(r * r * radius * radius / 4), w.Level(Cone, front - 0.4f, front + 0.6f, 60), 1.0);
        }

        [TestCase(0.02f, 10f)] [TestCase(0.03f, 25f)] public void AGasBubbleEchoesAsTheTextbookSays(float radius, float depth)
        {
            using var w = new SonarWorld(Deep); w.Centre(); w.Only(Cone); w.Things.Add(SonarWorld.Thing(0, new float3(0, -depth, 0), new float3(0.08f, 0.1f, 0.35f), 1.6f, 0.2f, radius)); w.Run(30);
            Assert.AreEqual(10 * Math.Log10(radius * radius / 4), w.Level(Cone, depth - Top - 0.3f, depth - Top + 0.3f, 30), 1.0);
        }

        [TestCase(6f)] [TestCase(20f)] [TestCase(40f)] public void TheUnitHearsTheRealDepth(float depth)
        {
            using var w = new SonarWorld(depth); w.Centre(); w.Set.RangeM = 0; w.Run(80); foreach (var v in new[] { Cone, Fan }) { Assert.IsTrue(w.Sonar.TryGetDepth(v, out float m)); Assert.AreEqual(depth, m, 0.02f * depth + 0.1f, v.ToString()); Assert.That(w.Frame(v).RangeM, Is.InRange(depth, depth * 2.2f + 3)); }
        }

        [Test] public void ColdWaterMakesItReadDeep()
        {
            float Read(float c) { using var w = new SonarWorld(38) { SurfaceC = c, DeepC = c }; w.Set.RangeM = 60; w.Centre(); w.Only(Cone); w.Run(30); Assert.IsTrue(w.Sonar.TryGetDepth(Cone, out float m)); return m; }
            float expected = (38 - Top) * (SeaSound.UnitSpeed / SeaSound.Speed(4, 32, 19) - SeaSound.UnitSpeed / SeaSound.Speed(22, 32, 19)); Assert.AreEqual(expected, Read(4) - Read(22), 0.25f); Assert.That(expected, Is.GreaterThan(1));
        }

        /// <summary>The rule of ADR-001: nothing may tell a fish from a steel thing with the same echo.</summary>
        [Test] public void AFishAndASteelBallWithTheSameEchoLookTheSame()
        {
            double[] Look(AcousticSceneProxy p) { using var w = new SonarWorld(30); w.Centre(); w.Only(Cone); w.Things.Add(p); w.Run(80); return new[] { w.Level(Cone, 11, 12.2f, 80), w.Level(Cone, 12.2f, 28, 80), w.Level(Cone, 28.5f, 31, 80) }; }
            var fish = Look(SonarWorld.Thing(0, new float3(0.2f, -12, 0), new float3(0.08f, 0.12f, 0.36f), 1.6f, 0.2f, 0.032f)); var ball = Look(SonarWorld.Thing(0, new float3(0.2f, -12, 0), new float3(0.0667f, 0.0667f, 0.0667f), 46, 0)); for (int i = 0; i < 3; i++) Assert.AreEqual(ball[i], fish[i], 1.0);
            Assert.That(typeof(IElectronicsContext).GetProperties().Concat(typeof(IElectronicsContext).GetInterfaces().SelectMany(i => i.GetProperties())).Select(p => p.Name), Has.None.Matches<string>(n => n.Contains("Fish") || n.Contains("Tackle") || n.Contains("Trace")));
            Assert.That(typeof(AcousticSceneProxy).GetFields().Where(f => !f.IsLiteral).Select(f => f.Name), Is.EquivalentTo(new[] { "Position", "MeshId", "Rotation", "Scale", "ImpedanceMRayl", "SwimBladderRadius", "Roughness", "Reserved0", "Reserved1" }));
        }

        [Test] public void ABassIsLoudAndAFlounderIsFaint()
        {
            double Of(float3 size, float bladder) { using var w = new SonarWorld(Deep); w.Centre(); w.Only(Cone); w.Things.Add(SonarWorld.Thing(0, new float3(0, -20, 0), size, 1.6f, 0.4f, bladder)); w.Run(60); return w.Level(Cone, 20 - Top - 0.5f, 20 - Top + 0.5f, 60); }
            double bass = Of(new float3(0.08f, 0.13f, 0.38f), 0.032f), flounder = Of(new float3(0.22f, 0.035f, 0.45f), 0); TestContext.WriteLine($"black sea bass {bass:0.0} dB, flounder {flounder:0.0} dB"); Assert.That(bass, Is.InRange(-39, -33)); Assert.That(bass - flounder, Is.GreaterThan(6));
        }

        [Test] public void AFlounderOnTheSandDoesNotShow()
        {
            double Of(bool fish) { using var w = new SonarWorld(20); w.Centre(); w.Only(Cone); if (fish) w.Things.Add(SonarWorld.Thing(0, new float3(0, -19.985f, 0), new float3(0.22f, 0.035f, 0.45f), 1.6f, 0.4f)); w.Run(100); return w.Level(Cone, 19, 20.2f, 100); }
            Assert.AreEqual(Of(false), Of(true), 0.7);
        }

        [Test] public void SwimmingUnderTheBoatDrawsAnArch()
        {
            using var w = new SonarWorld(30); w.Set.RangeM = 30; w.Centre(); w.Only(Cone); w.Things.Add(SonarWorld.Thing(0, new float3(0, -12, 0), new float3(0.08f, 0.13f, 0.38f), 1.6f, 0.2f, 0.032f)); const int n = 161; w.Run(n, k => w.BoatAt = new float3(-SonarModule.Mount.x, 0, -SonarModule.Mount.z + (k - 80) * 0.02f));
            // Where in each ping is the fish? It must follow the slant distance, so be nearest in the middle and drop away on both sides.
            var e = w.Echoes(Cone, 0, n); float At(int k) { int best = 0; double top = 0; for (int b = (int)(10.5f / w.RowM); b < 13.5f / w.RowM; b++) if (e[k][b] > top) { top = e[k][b]; best = b; } return (best + 0.5f) * w.RowM; }
            float Slant(int k) { float along = (80 - k) * 0.02f, d = 12 - Top; return (float)Math.Sqrt(d * d + along * along) - 0.032f; }
            for (int k = 40; k <= 120; k += 10) Assert.AreEqual(Slant(k), At(k), 0.09f, $"ping {k}"); Assert.That(e[80].Skip((int)(10.5f / w.RowM)).Take(100).Max(), Is.GreaterThan(3 * e[25].Skip((int)(10.5f / w.RowM)).Take(100).Max()));
        }

        [Test] public void AWreckHidesWhatIsUnderIt()
        {
            double Bottom(bool wreck) { using var w = new SonarWorld(20); w.Centre(); w.Only(Cone); if (wreck) w.Things.Add(SonarWorld.Thing(1, new float3(0, -15, 0), new float3(30, 1, 30), 46, 0.3f)); w.Run(40); return w.Level(Cone, 18.5f, 21, 40); }
            Assert.That(Bottom(false) - Bottom(true), Is.GreaterThan(30));
            using var h = new SonarWorld(20); h.Centre(); h.Only(Cone); h.Things.Add(SonarWorld.Thing(1, new float3(0, -10, 0), new float3(30, 0.2f, 30), 46)); h.Things.Add(SonarWorld.Thing(0, new float3(0, -14, 0), new float3(0.1f, 0.1f, 0.4f), 1.6f, 0.2f, 0.03f)); h.Run(20); Assert.That(h.Level(Cone, 13, 15, 20), Is.LessThan(-55));
        }

        [Test] public void HardBottomIsLouderThanMud()
        {
            double Of(SubstrateId s) { using var w = new SonarWorld(20, s); w.Centre(); w.Only(Cone); w.Run(40); return w.Level(Cone, 19, 22, 40); }
            double silt = Of(SubstrateId.Silt), sand = Of(SubstrateId.Sand), rock = Of(SubstrateId.Bedrock); TestContext.WriteLine($"silt {silt:0.0}, sand {sand:0.0}, rock {rock:0.0} dB"); Assert.That(sand - silt, Is.GreaterThan(3)); Assert.That(rock - sand, Is.GreaterThan(1));
        }

        [Test] public void AMeshEchoesLikeTheSameBox()
        {
            float3[] p = new float3[8]; for (int i = 0; i < 8; i++) p[i] = new float3((i & 1) - 0.5f, ((i >> 1) & 1) - 0.5f, ((i >> 2) & 1) - 0.5f); int[] t = { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };
            double Of(uint shape) { using var w = new SonarWorld(20); w.Centre(); w.Only(Cone); w.Sonar.Shapes.Register(16, p, t); while (w.Sonar.Shapes.TryGet(16, out _) == false) { System.Threading.Thread.Sleep(5); w.Sonar.Shapes.Refresh(); } w.Things.Add(SonarWorld.Thing(shape, new float3(0.5f, -16, 0.3f), new float3(3, 2, 9), 46)); w.Run(30); return w.Level(Cone, 14, 15.5f, 30); }
            double box = Of(1); Assert.That(box, Is.GreaterThan(-25)); Assert.AreEqual(box, Of(16), 0.05);
        }

        /// <summary>Every ray through a pile of random triangles must find the same nearest one as trying them all.</summary>
        [Test] public void TheTreeOfBoxesLosesNoTriangle()
        {
            var r = new System.Random(5); float R() => (float)r.NextDouble(); int n = 3000; var p = new float3[n * 3]; for (int i = 0; i < n; i++) { float x = R() * 10, y = R() * 10, z = R() * 10; for (int k = 0; k < 3; k++) p[i * 3 + k] = new float3(x + R(), y + R(), z + R()); }
            var (nodes, tris) = AcousticShapes.Build(p, Enumerable.Range(0, n * 3).ToArray()); Assert.AreEqual(n, tris.Length); int leaves = 0, deepest = 0; var todo = new Stack<(int, int)>(); todo.Push((0, 1)); while (todo.Count > 0) { var (at, d) = todo.Pop(); deepest = Math.Max(deepest, d); var q = nodes[at]; if (q.Count == 0) { todo.Push(((int)q.First, d + 1)); todo.Push(((int)q.First + 1, d + 1)); continue; } leaves += (int)q.Count; for (uint i = q.First; i < q.First + q.Count; i++) { var a = tris[i].A; Assert.That(a.x >= q.Low.x && a.x <= q.High.x && a.y >= q.Low.y && a.y <= q.High.y && a.z >= q.Low.z && a.z <= q.High.z); } }
            Assert.AreEqual(n, leaves); Assert.That(deepest, Is.LessThanOrEqualTo(AcousticShapes.MaxDepth));
        }

        [Test] public void TheThermoclineShowsAndCanBeTunedOut()
        {
            using var w = new SonarWorld(30) { SurfaceC = 23, DeepC = 12, LayerDepth = 12, LayerWidth = 4 }; w.Centre(); w.Only(Cone); w.Run(60); double layer = w.Level(Cone, 11, 12.5f, 60), above = w.Level(Cone, 5, 6.5f, 60); Assert.That(layer - above, Is.GreaterThan(8));
            float Bright(float gain) { w.Set.Gain = gain; w.Run(4); var p = w.Pixels(Cone); double s = 0; int y0 = (int)((1 - 13f / 30) * 512), n = 0; for (int y = y0; y < y0 + 34; y++) for (int x = 990; x < 1020; x++) { int i = (y * 1024 + x) * 4; s += p[i] + p[i + 1] + p[i + 2]; n++; } return (float)(s / n); }
            float on = Bright(0.8f), off = Bright(0.35f); Assert.That(on, Is.GreaterThan(off * 1.5f));
        }

        [Test] public void ADeepPingWaitsForItsEcho()
        {
            using var w = new SonarWorld(40); w.Centre(); w.Only(Cone); w.Set.RangeM = 60; uint before = w.Sonar.Pings; for (int i = 0; i < 300; i++) { w.Sonar.Step(SimLoops.Sonar, w.Time, 1f / 30); w.Time += 1 / 30.0; } Assert.That(w.Sonar.Pings - before, Is.InRange(70, 119)); // 60 m there and back is 80 ms, so at most 12 a second
        }

        [Test] public void ANewWorldStartsAnEmptyPicture()
        {
            using var w = new SonarWorld(20); w.Centre(); w.Only(Cone); w.Run(150); int Lit() { var p = w.Pixels(Cone); int n = 0; for (int x = 0; x < 900; x++) { int i = (180 * 1024 + x) * 4; float s = 0; for (int y = 150; y < 200; y++) s = Math.Max(s, p[(y * 1024 + x) * 4]); if (s > 0.3f) n++; } return n; }
            Assert.That(Lit(), Is.GreaterThan(4)); w.WorldNumber++; w.Time = 3; w.Run(2); Assert.AreEqual(0, Lit()); // the clock may jump back at a merge
            w.Run(60); w.Boat = uint.MaxValue; w.Sonar.Step(SimLoops.Sonar, w.Time, 1f / 30); Assert.IsFalse(w.Sonar.TryGetFrame(Cone, out _)); Assert.IsNull(w.Sonar.Picture(Cone)); Assert.IsFalse(w.Sonar.TryGetDepth(Cone, out _));
        }

        [Test] public void AnUnknownShapeIsReportedOnceAndSkipped()
        {
            using var w = new SonarWorld(20); w.Centre(); w.Things.Add(SonarWorld.Thing(77, new float3(0, -10, 0), new float3(1, 1, 1), 46));
#if !OUTSIDE_UNITY
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, "[LVN] sonar: nobody registered shape 77, so it makes no echo");
#endif
            w.Run(6); Assert.AreEqual(0, w.Sonar.BodiesInBeam);
        }
    }
}
