using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Leviathan.Contracts;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Leviathan.Electronics
{
    /// <summary>Where the boats are. The game's own boats answer this when the parts are joined.</summary>
    public interface ISonarBoats { bool TryGetBoat(uint boatId, out BoatState boat); }

    /// <summary>
    /// Workstream 04, bottom sonar: the cone (Chirp2D) and the thin fan (DownScan), both looking down from the player's boat. It is handed shapes and water and
    /// nothing else, so what shows up on the screen is what sound brings back. All heavy work is in Sonar.compute, a ping at a time.
    /// </summary>
    public sealed class SonarModule : ISimModule, ISonarReadout, IDisposable
    {
        public const int Bins = 1024, Width = 1024, Height = 512, Rays = 8192, ColumnSteps = 64; const int Views = 2;
        /// <summary>Where the transducer sits on the boat: near the stern, off the middle, just under the hull.</summary>
        public static readonly float3 Mount = new float3(0.45f, -0.35f, -3.9f);
        static readonly float[] Ranges = { 6, 10, 15, 20, 30, 40, 50, 60, 80, 100, 150, 200, 300, 400 };

        [StructLayout(LayoutKind.Sequential)] struct Body { public uint Root; public float3 Centre, Half; public float Reach; }

        sealed class View
        {
            public SonarView Kind; public bool On = true; public RenderTexture Picture, History; public GraphicsBuffer Columns, Unit; public readonly float4[] Info = new float4[Width]; public SonarBeam Beam;
            public int Newest = -1, Filled, Reading; public double Next; public float Range, Bottom; public bool Found, Shown; public SonarFrameInfo Frame; public string Global;
        }

        readonly IElectronicsContext ctx; readonly ISonarBoats boats; readonly ComputeShader cs; readonly int kClear, kListen, kAim, kSum, kGather, kSound, kDraw;
        readonly View[] views = new View[Views]; readonly GraphicsBuffer echo, shut, open, ground, column; GraphicsBuffer proxyBuffer, bodyBuffer;
        AcousticSceneProxy[] all = new AcousticSceneProxy[4096]; readonly List<AcousticSceneProxy> kept = new List<AcousticSceneProxy>(), small = new List<AcousticSceneProxy>(), soft = new List<AcousticSceneProxy>(); readonly List<Body> keptBody = new List<Body>(), smallBody = new List<Body>(), softBody = new List<Body>();
        readonly float3[] at = new float3[ColumnSteps]; readonly WaterColumnSample[] water = new WaterColumnSample[ColumnSteps]; readonly float4[] steps = new float4[ColumnSteps]; readonly HashSet<uint> missing = new HashSet<uint>();
        uint world, boat = uint.MaxValue, ping; int turn; double last = double.NegativeInfinity; bool begun, toldNoMap;

        /// <summary>Register the wreck meshes here, once.</summary>
        public AcousticShapes Shapes { get; } = new AcousticShapes();
        /// <summary>Shows depth in feet instead of metres.</summary>
        public bool Feet = true;
        /// <summary>Pings sent, and bodies heard by the last one. For tests and the log.</summary>
        public uint Pings => ping; public int BodiesInBeam { get; private set; }
        public SimLoops Loops => SimLoops.Sonar;

        public SonarModule(IElectronicsContext context, ISonarBoats boatSource, ComputeShader shader)
        {
            ctx = context; boats = boatSource; cs = shader; kClear = cs.FindKernel("Clear"); kListen = cs.FindKernel("Listen"); kAim = cs.FindKernel("Aim"); kSum = cs.FindKernel("Sum"); kGather = cs.FindKernel("Gather"); kSound = cs.FindKernel("Sound"); kDraw = cs.FindKernel("Draw");
            echo = Buffer(Bins * 2, 4); shut = Buffer(Bins, 4); open = Buffer(Bins, 4); column = Buffer(ColumnSteps, 16); ground = Buffer(9, 16); var g = new float4[9]; for (int i = 0; i < 9; i++) g[i] = SeaSound.Ground((SubstrateId)i); ground.SetData(g);
            for (int i = 0; i < Views; i++) views[i] = new View { Kind = i == 0 ? SonarView.Chirp2D : SonarView.DownScan, Global = i == 0 ? "_LvnSonarChirp2D" : "_LvnSonarDownScan", Columns = Buffer(Width, 16), Unit = Buffer(1, 16) }; Forget();
        }
        static GraphicsBuffer Buffer(int count, int stride) => new GraphicsBuffer(GraphicsBuffer.Target.Structured, count, stride);
        static RenderTexture Texture(int w, int h, RenderTextureFormat f, string name) { var t = new RenderTexture(w, h, 0, f, RenderTextureReadWrite.Linear) { enableRandomWrite = true, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = name }; t.Create(); return t; }

        /// <summary>Turns one picture on or off. A picture that no screen shows costs nothing while it is off.</summary>
        public void SetView(SonarView view, bool on) { foreach (var v in views) if (v.Kind == view && v.On != on) { v.On = on; Forget(v); } }

        public bool TryGetFrame(SonarView view, out SonarFrameInfo info)
        {
            foreach (var v in views) if (v.Kind == view && v.Shown) { info = v.Frame; return true; } info = default; return false;
        }
        /// <summary>The picture itself, also set as the shader texture named in the contracts. Null until there is one.</summary>
        public RenderTexture Picture(SonarView view) { foreach (var v in views) if (v.Kind == view && v.Shown) return v.Picture; return null; }
        /// <summary>What the receiver heard before any colour: power in dB, one column per ping, one row per 1024th of the range. For tests and tuning.</summary>
        public RenderTexture Heard(SonarView view, out int newestColumn, out float metresPerRow) { foreach (var v in views) if (v.Kind == view && v.Shown) { newestColumn = v.Newest; metresPerRow = v.Info[v.Newest].x; return v.History; } newestColumn = -1; metresPerRow = 0; return null; }
        /// <summary>Water depth as the unit heard it, a few frames old. False while it has no bottom.</summary>
        public bool TryGetDepth(SonarView view, out float metres) { foreach (var v in views) if (v.Kind == view && v.Shown && v.Found) { metres = v.Bottom + v.Info[v.Newest].y; return true; } metres = 0; return false; }

        void Forget() { foreach (var v in views) Forget(v); }
        void Forget(View v)
        {
            v.Newest = -1; v.Filled = 0; v.Next = double.NegativeInfinity; v.Range = 0; v.Bottom = 0; v.Found = v.Shown = false; v.Reading++; v.Frame = default; v.Unit.SetData(new float4[1]);
        }

        public void Step(SimLoops loop, double time, float dt)
        {
            if (loop != SimLoops.Sonar) return;
            uint w = ctx.Session.WorldNumber, b = ctx.LocalBoat; if (!begun || w != world || b != boat || time < last) { Forget(); world = w; boat = b; begun = true; } last = time;
            if (b == uint.MaxValue || !boats.TryGetBoat(b, out var state)) { if (views[0].Shown || views[1].Shown) Forget(); return; }
            if (Shader.GetGlobalTexture("_LvnBedHeight") == null || Shader.GetGlobalTexture("_LvnSubstrate") == null) { if (!toldNoMap) { toldNoMap = true; Debug.LogWarning("[LVN] sonar: waiting for the depth and bottom-type maps"); } return; }
            // One picture per tick, taking turns, and never before the last echo is home: at 40 m that takes 53 ms, so deep water scrolls slower, as it does on the water.
            for (int i = 0; i < Views; i++) { var v = views[(turn + i) % Views]; if (!v.On || time + 1e-6 < v.Next) continue; turn = (turn + i + 1) % Views; Ping(v, state, time); return; }
        }

        void Ping(View v, in BoatState state, double time)
        {
            if (v.Picture == null) { v.Picture = Texture(Width, Height, RenderTextureFormat.ARGBHalf, v.Global); v.History = Texture(Width, Bins, RenderTextureFormat.RFloat, v.Global + " history"); }
            if (!v.Picture.IsCreated() || !v.History.IsCreated()) { v.Picture.Create(); v.History.Create(); Forget(v); } // the graphics card was reset
            var set = ctx.Settings; bool fan = v.Kind == SonarView.DownScan; float kHz = fan ? (set.FrequencyKHz >= 300 && set.FrequencyKHz <= 1200 ? set.FrequencyKHz : 455) : (set.FrequencyKHz >= 40 && set.FrequencyKHz <= 260 ? set.FrequencyKHz : 200);
            if (v.Beam.KHz != kHz) v.Beam = new SonarBeam(fan, kHz); var beam = v.Beam; float range = Range(v, set); ping++; Shapes.Refresh();

            float3 mount = SpaceFormulas.Out(state.Position, state.Rotation, Mount), across = SpaceFormulas.Turn(state.Rotation, new float3(1, 0, 0)), down = SpaceFormulas.Turn(state.Rotation, new float3(0, -1, 0)), along = SpaceFormulas.Turn(state.Rotation, new float3(0, 0, 1));
            float stepM = FillColumn(mount, range, kHz); Collect(mount, across, down, along, range, beam);

            // Heave: a stabilised unit knows how high the boat rides and shifts each ping by it. Without that, waves show up as a wavy bottom.
            float draft = set.Stabilised != 0 ? Math.Max(0, -mount.y) : -Mount.y; int x = (v.Newest + 1) % Width; float binM = range * SeaSoundMargin / Bins; int half = Math.Min(ColumnSteps - 1, (int)(range * 0.6f / stepM)); v.Info[x] = new float4(binM, draft, steps[half].x, (float)time); v.Columns.SetData(v.Info, x, x, 1);

            cs.SetVector("_MountAt", V(mount)); cs.SetVector("_Across", V(across)); cs.SetVector("_Down", V(down)); cs.SetVector("_Along", V(along)); cs.SetInt("_Fan", fan ? 1 : 0); cs.SetInt("_Rays", Rays); cs.SetInt("_Bins", Bins); cs.SetInt("_Ping", (int)ping); cs.SetInt("_ColumnX", x);
            cs.SetFloat("_SinAlong", beam.SinAlong); cs.SetFloat("_SinAcross", beam.SinAcross); cs.SetFloat("_Wavelength", beam.Wavelength); cs.SetFloat("_SolidAngle", beam.SolidAngle); cs.SetFloat("_Noise", beam.Noise); cs.SetFloat("_PulseM", beam.PulseM); cs.SetFloat("_RangeM", range); cs.SetFloat("_BinM", binM);
            cs.SetFloat("_FaceAlong", fan ? SonarBeam.FanAlong : SonarBeam.ConeFace); cs.SetFloat("_FaceAcross", fan ? SonarBeam.FanAcross : SonarBeam.ConeFace); cs.SetInt("_ColumnSteps", ColumnSteps); cs.SetFloat("_ColumnStepM", stepM);

            cs.SetBuffer(kClear, "_Echo", echo); cs.SetBuffer(kClear, "_Shut", shut); cs.Dispatch(kClear, (Bins + 63) / 64, 1, 1);
            Scene(kListen); cs.SetBuffer(kListen, "_Shut", shut); cs.Dispatch(kListen, (Rays + 63) / 64, 1, 1);
            int aimed = BodiesInBeam - cone; if (aimed > 0) { Scene(kAim); cs.Dispatch(kAim, aimed, 1, 1); }
            cs.SetBuffer(kSum, "_Shut", shut); cs.SetBuffer(kSum, "_Open", open); cs.Dispatch(kSum, 1, 1, 1);
            cs.SetBuffer(kGather, "_Echo", echo); cs.SetBuffer(kGather, "_Open", open); cs.SetBuffer(kGather, "_Column", column); cs.SetTexture(kGather, "_History", v.History); cs.Dispatch(kGather, (Bins + 63) / 64, 1, 1);
            cs.SetBuffer(kSound, "_Column", column); cs.SetBuffer(kSound, "_Unit", v.Unit); cs.SetTexture(kSound, "_History", v.History); cs.Dispatch(kSound, 1, 1, 1);
            v.Newest = x; v.Filled = Math.Min(Width, v.Filled + 1); Paint(v, set, range);

            int ask = v.Reading; AsyncGPUReadback.Request(v.Unit, r => { if (r.hasError || ask != v.Reading) return; var u = r.GetData<float4>()[0]; v.Found = u.z > 0; if (v.Found) v.Bottom = u.x; });
            v.Next = time + Math.Max(1.0 / SimRates.SonarHz, 2.1 * range / SeaSound.UnitSpeed); v.Shown = true; Shader.SetGlobalTexture(v.Global, v.Picture);
            v.Frame = new SonarFrameInfo { Time = time, MountPosition = mount, MountRotation = state.Rotation, RangeM = range, FrequencyKHz = kHz, Width = Width, Height = Height, View = v.Kind, BoatId = boat };
        }
        const float SeaSoundMargin = 1.02f; // a little more than the shown range, so that slow cold water can't cut off the lowest row

        void Paint(View v, in SonarSettings set, float range)
        {
            cs.SetInt("_Newest", v.Newest); cs.SetInt("_Filled", v.Filled); cs.SetInt("_Width", Width); cs.SetInt("_Height", Height); cs.SetInt("_Cols", Width); cs.SetInt("_Palette", set.Palette == 0 && v.Kind == SonarView.DownScan ? 1 : set.Palette % 4); cs.SetInt("_Auto", set.AutoTune != 0 ? 1 : 0); cs.SetInt("_Feet", Feet ? 1 : 0);
            cs.SetFloat("_ShowM", range); cs.SetFloat("_Gain", Clamp01(set.Gain)); cs.SetFloat("_ColorGain", Clamp01(set.ColorGain)); cs.SetFloat("_Tvg", Clamp01(set.TimeVaryingGain)); cs.SetFloat("_Reject", Clamp01(set.NoiseRejection));
            cs.SetTexture(kDraw, "_History", v.History); cs.SetTexture(kDraw, "_Picture", v.Picture); cs.SetBuffer(kDraw, "_Columns", v.Columns); cs.SetBuffer(kDraw, "_Unit", v.Unit); cs.Dispatch(kDraw, Width / 8, Height / 8, 1);
        }

        void Scene(int k)
        {
            cs.SetBuffer(k, "_Echo", echo); cs.SetBuffer(k, "_Nodes", Shapes.Nodes); cs.SetBuffer(k, "_Tris", Shapes.Triangles); cs.SetBuffer(k, "_LvnAcousticProxies", proxyBuffer); cs.SetBuffer(k, "_Bodies", bodyBuffer); cs.SetBuffer(k, "_Ground", ground); cs.SetBuffer(k, "_Column", column);
        }
        static Vector4 V(float3 a) => new Vector4(a.x, a.y, a.z, 0);
        static float Clamp01(float a) => a < 0 ? 0 : a > 1 ? 1 : a;

        /// <summary>The player's range, or with 0 or AutoTune the unit's own: the next step that leaves some room under the bottom it heard.</summary>
        static float Range(View v, in SonarSettings set)
        {
            if (set.RangeM > 0 && set.AutoTune == 0) return Math.Min(400, Math.Max(3, set.RangeM)); if (!v.Found) { if (v.Range <= 0) return v.Range = 60; if (v.Filled > 30 && v.Filled % 30 == 0) v.Range = Next(v.Range + 1); return v.Range; }
            float need = v.Bottom * 1.18f + 1; if (need > v.Range || need < v.Range * 0.62f) v.Range = Next(need * 1.02f); return v.Range;
        }
        static float Next(float need) { foreach (float r in Ranges) if (r >= need) return r; return Ranges[Ranges.Length - 1]; }

        /// <summary>Reads the shared water once per ping at 64 depths under the boat. Returns the metres between them.</summary>
        float FillColumn(float3 mount, float range, float kHz)
        {
            float step = (range * 1.06f + 2) / (ColumnSteps - 1); for (int i = 0; i < ColumnSteps; i++) at[i] = new float3(mount.x, -i * step, mount.z); ctx.Water.Sample(at, water); float bottom = Math.Max(0.5f, water[0].Depth), wind = (float)Math.Sqrt(Dot(ctx.Weather.Wind, ctx.Weather.Wind)); double loss = 0, slow = 0; int from = Math.Min(ColumnSteps - 2, (int)Math.Max(0, -mount.y / step));
            for (int i = 0; i < ColumnSteps; i++)
            {
                var s = water[i]; float depth = i * step, change = i + 1 < ColumnSteps && depth + step < bottom ? Math.Abs(water[i + 1].TempC - s.TempC) / step : 0; if (i >= from) { loss += SeaSound.AbsorptionDb(kHz, s.TempC, s.SalinityPpt, depth); slow += SeaSound.UnitSpeed / SeaSound.Speed(s.TempC, s.SalinityPpt, depth); }
                int n = Math.Max(1, i - from + 1); steps[i] = new float4((float)(i >= from ? loss / n : 0), (float)(i >= from ? slow / n : 1), SeaSound.WaterEcho(s.TurbidityNtu, change, depth, wind), 0);
            }
            for (int i = 0; i < from; i++) steps[i] = new float4(steps[from].x, steps[from].y, steps[i].z, 0); column.SetData(steps); return step;
        }
        static float Dot(float3 a, float3 b) => a.x * b.x + a.y * b.y + a.z * b.z;

        int cone, hard;
        /// <summary>
        /// Keeps the shapes that touch the beam, and sorts them three ways: hard and large (the rays of the whole beam find them), hard and small, and soft. Sorting is
        /// by size and material alone. Small and soft ones get rays of their own.
        /// </summary>
        void Collect(float3 mount, float3 across, float3 down, float3 along, float range, in SonarBeam beam)
        {
            kept.Clear(); small.Clear(); soft.Clear(); keptBody.Clear(); smallBody.Clear(); softBody.Clear();
            foreach (var source in ctx.ProxySources)
            {
                int n = source.WriteProxies(all); while (n >= all.Length) { all = new AcousticSceneProxy[all.Length * 2]; n = source.WriteProxies(all); }
                for (int i = 0; i < n; i++)
                {
                    ref readonly var p = ref all[i]; Body b = default; float3 s = p.Scale; float3 half = new float3(Math.Abs(s.x) / 2, Math.Abs(s.y) / 2, Math.Abs(s.z) / 2);
                    if (p.MeshId >= AcousticShapes.FirstMesh)
                    {
                        if (!Shapes.TryGet(p.MeshId, out var shape)) { if (Shapes.Ready && missing.Add(p.MeshId)) Debug.LogWarning($"[LVN] sonar: nobody registered shape {p.MeshId}, so it makes no echo"); continue; }
                        b.Root = shape.Root; b.Centre = new float3(shape.Centre.x * s.x, shape.Centre.y * s.y, shape.Centre.z * s.z); half = new float3(shape.Half.x * Math.Abs(s.x), shape.Half.y * Math.Abs(s.y), shape.Half.z * Math.Abs(s.z));
                    }
                    else if (p.MeshId > AcousticShapes.Box) { if (missing.Add(p.MeshId)) Debug.LogWarning($"[LVN] sonar: shape {p.MeshId} doesn't exist"); continue; }
                    if (half.x <= 0 || half.y <= 0 || half.z <= 0) continue;
                    b.Half = half; b.Reach = p.MeshId == 0 ? Math.Max(half.x, Math.Max(half.y, half.z)) : (float)Math.Sqrt(Dot(half, half));
                    float3 c = SpaceFormulas.Out(p.Position, p.Rotation, b.Centre), d = new float3(c.x - mount.x, c.y - mount.y, c.z - mount.z); float dist = (float)Math.Sqrt(Dot(d, d)), r = b.Reach; if (dist - r > range * 1.05f) continue;
                    if (dist > r) { float u = Math.Abs(Dot(d, along)), w = Math.Abs(Dot(d, across)), room = r + 1e-3f; if (Dot(d, down) < -r || u > beam.SinAlong * dist + room || w > beam.SinAcross * dist + room || (!beam.Fan && Math.Sqrt(u * u + w * w) > beam.SinAlong * dist + room)) continue; }
                    float reflect = SeaSound.Reflection(p.ImpedanceMRayl); if (reflect * reflect < 0.1f) { soft.Add(p); softBody.Add(b); } else if (r < 0.05f * dist) { small.Add(p); smallBody.Add(b); } else { kept.Add(p); keptBody.Add(b); }
                }
            }
            cone = kept.Count; kept.AddRange(small); keptBody.AddRange(smallBody); hard = kept.Count; kept.AddRange(soft); keptBody.AddRange(softBody); BodiesInBeam = kept.Count;
            if (proxyBuffer == null || proxyBuffer.count < kept.Count) { proxyBuffer?.Release(); bodyBuffer?.Release(); int size = Math.Max(64, kept.Count * 2); proxyBuffer = Buffer(size, 64); bodyBuffer = Buffer(size, 32); }
            if (kept.Count > 0) { proxyBuffer.SetData(kept); bodyBuffer.SetData(keptBody); } cs.SetInt("_Large", cone); cs.SetInt("_Hard", hard); cs.SetInt("_Count", kept.Count);
        }

        public void Dispose()
        {
            foreach (var v in views) { v.Reading++; v.Columns.Release(); v.Unit.Release(); if (v.Picture != null) { v.Picture.Release(); v.History.Release(); } v.Shown = false; }
            echo.Release(); shut.Release(); open.Release(); ground.Release(); column.Release(); proxyBuffer?.Release(); bodyBuffer?.Release(); Shapes.Dispose();
        }
    }
}
