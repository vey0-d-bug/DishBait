using System;
using Leviathan.Contracts;
using Leviathan.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Water
{
    /// <summary>The slow side of the river on the world clock. One small record, so the host can send it to a player who joins.</summary>
    public struct RiverState
    {
        /// <summary>Water in the river, m3/s.</summary>
        public float Flow;
        public float TempC, Ntu;
        /// <summary>Brown stain from the bogs, per metre at 440 nm.</summary>
        public float Stain;
    }

    /// <summary>
    /// All water at Big Falls, behind the same questions as ReefWater, so rod, line, fish and picture need to know nothing new. The current and the surface come from one RiverField at one flow.
    /// The scheduler calls Step. Questions may come from any thread between steps.
    /// y = 0 is the pool at 70 m3/s. The river's real surface is WaterColumnSample.SurfaceY; above the falls it is about 3 m higher. Depth is minus the height of the ground, so it is below zero above the
    /// falls and high in the ladder. The water is SurfaceY + Depth deep.
    /// </summary>
    public sealed class RiverWater : IWaterField, IOpticalField, ISurfaceField, IFallingWater, IFallStripSource, IOdorField, IAcousticProxySource, ISolidField, ISimModule
    {
        public readonly Bathymetry Bed; public readonly BottomMap Bottom; public readonly RiverField River; public readonly ScentPlume Scent; readonly IWaterContext context; readonly ISkySource sky; readonly OdorPuffEmit[] mail = new OdorPuffEmit[64];
        RiverState state; WaterGpuConstants constants; float3 a, b; uint world; bool started; long cursor; double lastClock = double.NaN; readonly ScentPlume.KeepOut keepOut; readonly ScentPlume.FlowAt flowAt;

        /// <summary>The box of current the graphics card gets: pool, falls and riffle, half a metre by a quarter by half a metre.</summary>
        public const int BoxX = 224, BoxY = 22, BoxZ = 296; public static readonly float3 BoxOrigin = new float3(-56, -4.25f, -100), BoxSize = new float3(112, 5.5f, 148);

        public WeatherSample Weather { get; private set; }
        public WaterGpuConstants Constants => constants;
        public RiverState State => state;

        public RiverWater(IWaterContext context, ISkySource sky, Bathymetry bed, RiverField river, BottomMap bottom, uint seed)
        {
            this.context = context; this.sky = sky; Bed = bed; River = river; Bottom = bottom; Scent = new ScentPlume(seed ^ 0x5CE47u); keepOut = KeepOut; flowAt = Carry; Reset();
        }
        /// <summary>Loads the two baked files from Resources/Water. Main thread only, as Unity asks.</summary>
        public static RiverWater Create(IWaterContext context, ISkySource sky, Bathymetry bed, uint seed) => new RiverWater(context, sky, bed, RiverField.Load(File("bigfalls_river")), BottomMap.Load(File("bigfalls_bottom")), seed);
        static byte[] File(string name) => (Resources.Load<TextAsset>("Water/" + name) ?? throw new InvalidOperationException($"Resources/Water/{name}.bytes is missing. Run Tools/water/bigfalls.sh.")).bytes;

        // ---- time ---------------------------------------------------------------------------------------------------

        public SimLoops Loops => SimLoops.Macro | SimLoops.Odor | SimLoops.Meso;
        void Reset()
        {
            world = context.Session.WorldNumber; started = true; Scent.Clear(); while (context.Odors.Read(ref cursor, mail, out _) > 0) { } lastClock = double.NaN; var w = sky.Weather;
            state = new RiverState { Flow = Mathf.Lerp(70, River.Most, w.Rain), TempC = TempTarget(w) }; state.Ntu = NtuTarget(w); state.Stain = StainTarget; Refresh();
        }
        /// <summary>Takes over the host's river, so everyone has the same water.</summary>
        public void Restore(in RiverState s) { if (!started || context.Session.WorldNumber != world) Reset(); state = s; Refresh(); }
        /// <summary>Sets the river's flow at once, for tests and for a menu. m3/s.</summary>
        public void SetFlow(float flow) { state.Flow = Math.Clamp(flow, River.Least, River.Most); Refresh(); }

        // Everything in the next four lines is an estimate. A salmon river in July: 12 to 18 degrees, clear but tea-coloured, and browner and higher after rain.
        static float TempTarget(in WeatherState w) => Mathf.Clamp(11f + .3f * w.AirTemp - 1.5f * w.Rain, 8, 20);
        float NtuTarget(in WeatherState w) => .7f + 2.5f * w.Rain + 1.5f * Mathf.InverseLerp(70, 100, state.Flow);
        float StainTarget => Mathf.Lerp(.5f, 1.3f, Mathf.InverseLerp(River.Least, River.Most, state.Flow));
        const float RiseHours = 1f, FallHours = 14f; // up in an hour or so, down over a day

        public void Step(SimLoops loop, double time, float dt)
        {
            if (context.Session.WorldNumber != world) Reset(); if (loop == SimLoops.Odor) { StepScent(time, dt); return; } if (loop == SimLoops.Meso) { Refresh(); return; } if (loop != SimLoops.Macro) return;
            double clock = sky.ClockSeconds; float hours = (float)((clock - lastClock) / 3600); lastClock = clock; var w = sky.Weather; if (float.IsNaN(hours) || hours < 0) hours = 0; hours = Math.Min(hours, 48); float K(float tau) => 1f - Mathf.Exp(-hours / tau);
            float want = w.Rain > .05f ? Mathf.Lerp(70, River.Most, w.Rain) : state.Flow > 70 ? 68 : River.Least; state.Flow = Mathf.Lerp(state.Flow, want, K(want > state.Flow ? RiseHours : state.Flow > 70 ? FallHours : 96)); // a dry week brings it down to low water
            state.TempC = Mathf.Lerp(state.TempC, TempTarget(w), K(10)); float ntu = NtuTarget(w); state.Ntu = Mathf.Lerp(state.Ntu, ntu, K(ntu > state.Ntu ? 1f : 8f)); state.Stain = Mathf.Lerp(state.Stain, StainTarget, K(3)); Refresh();
        }

        void Refresh()
        {
            var w = sky.Weather; double clock = sky.ClockSeconds; Vector3 v = w.WindVector, sun = WaterClarity.SunDirection((float)(clock % WorldClock.SecondsPerDay / 3600), out float high); const float ripple = .75f; // a river this quick is always broken up
            a = Absorption(state.Ntu, state.Stain); b = WaterClarity.Scattering(state.Ntu); Weather = new WeatherSample { Wind = new float3(v.x, 0, v.z), SunDirection = new float3(sun.x, sun.y, sun.z), AirTempC = w.AirTemp, PressureHpa = w.Pressure, Cloud = w.Cloud, Rain = w.Rain };
            constants = new WaterGpuConstants
            {
                AbsorptionPerMetre = a, ScatteringPerMetre = b, PhaseG = WaterClarity.PhaseG, TurbidityNtu = state.Ntu, SurfaceTempC = state.TempC, DeepTempC = state.TempC, ThermoclineDepth = 100, ThermoclineWidth = 1, MapOrigin = new float2(-Bed.Size / 2, -Bed.Size / 2), MapSize = Bed.Size, MapTexel = Bed.Size / (Bed.Resolution - 1),
                FlowOrigin = BoxOrigin, FlowSize = BoxSize, TidePhase = 0, FlowScale = 1, SurfaceDriftDepth = 1, SalinityPpt = 0, SunDirection = Weather.SunDirection, SurfaceLux = WaterClarity.SurfaceLux(high, w.Cloud, w.Rain, (float)(clock / WorldClock.SecondsPerDay % 29.53 / 29.53), ripple, out float share)
            };
            constants.SunShare = share;
        }
        /// <summary>Fresh water: pure water, the bogs' stain and silt, for 620, 530 and 450 nm.</summary>
        public static float3 Absorption(float ntu, float stain) { float3 w = WaterClarity.PureWater; float B(float nm, float pure) => pure + stain * MathF.Exp(-.0165f * (nm - 440)) + .035f * ntu * MathF.Exp(-.011f * (nm - 440)); return new float3(B(620, w.x), B(530, w.y), B(450, w.z)); }

        // ---- questions ----------------------------------------------------------------------------------------------

        public WaterColumnSample Sample(float3 pos)
        {
            float ground = Bed.HeightAt(pos.x, pos.z); float3 f = River.At(pos, ground, state.Flow, out float t, out float level); var kind = Bottom.At(pos.x, pos.z); if (level <= ground + .005f) return new WaterColumnSample { Depth = -ground, SurfaceY = ground, Substrate = kind };
            return new WaterColumnSample { Depth = -ground, SurfaceY = level, Flow = f, Turbulence = t, TempC = state.TempC, DissolvedOxygenMgL = SeaFormulas.OxygenSaturation(state.TempC, 0) / 1.025f, SalinityPpt = 0, TurbidityNtu = state.Ntu, Substrate = kind };
        }
        public void Sample(ReadOnlySpan<float3> pos, Span<WaterColumnSample> into) { for (int i = 0; i < pos.Length; i++) into[i] = Sample(pos[i]); }

        /// <summary>Height of the river's surface, sloping as it does. Ripples are left to the picture. On dry land it is the ground less a hand's breadth, so nothing there counts as wet.</summary>
        public SurfaceSample Sample(float x, float z, double time)
        {
            float h = Height(x, z); const float e = .5f; float ex = Height(x + e, z) - Height(x - e, z), ez = Height(x, z + e) - Height(x, z - e); if (Math.Abs(ex) > .5f) ex = 0; if (Math.Abs(ez) > .5f) ez = 0; // no slope across the lip of the falls
            float n = 1 / MathF.Sqrt(ex * ex + ez * ez + 4 * e * e); return new SurfaceSample { Height = h, Normal = new float3(-ex * n, 2 * e * n, -ez * n) };
        }
        float Height(float x, float z) { float g = Bed.HeightAt(x, z); return River.Level(x, z, g, state.Flow, out float h) ? h : g - .1f; }
        /// <summary>The water of the falls while it is in the air: its speed, and its share of the space. All zero outside the curtain.</summary>
        FallingWaterSample IFallingWater.Sample(float3 pos) => Fall(pos);
        void IFallingWater.Sample(ReadOnlySpan<float3> pos, Span<FallingWaterSample> into) { for (int i = 0; i < pos.Length; i++) into[i] = Fall(pos[i]); }
        FallingWaterSample Fall(float3 pos) => River.Falling(pos, state.Flow, out float3 speed, out float share) ? new FallingWaterSample { Velocity = speed, Share = share } : default;
        /// <summary>The same curtain as strips of half a metre, from west to east. Strips without water have Flow 0.</summary>
        public int CopyStrips(Span<FallStrip> into) { int n = Math.Min(into.Length, River.Nx); for (int i = 0; i < n; i++) into[i] = River.StripAt(i, state.Flow); return n; }

        // Boulders, ledges and the ladder are all part of the ground, so nothing stands on it.
        SolidSample ISolidField.Sample(float3 pos) => new SolidSample { Distance = 10, Normal = new float3(0, 1, 0) };
        void ISolidField.Sample(ReadOnlySpan<float3> pos, Span<SolidSample> into) { for (int i = 0; i < pos.Length; i++) into[i] = new SolidSample { Distance = 10, Normal = new float3(0, 1, 0) }; }
        public int WriteProxies(Span<AcousticSceneProxy> into) => 0;

        /// <summary>How something at src looks to an eye at dst. As on the reef, but the surface lies where the river has it at the wetter of the two places.</summary>
        public OpticalSample Query(float3 src, float3 dst)
        {
            float s0 = Height(src.x, src.z), s1 = Height(dst.x, dst.z), top = src.y < s0 ? s0 : dst.y < s1 ? s1 : Math.Max(s0, s1); float3 p = new float3(src.x, src.y - top, src.z), q = new float3(dst.x, dst.y - top, dst.z); float3 lit = WaterFormulas.Transmittance(WaterFormulas.Kd(a, b), Math.Max(0, -p.y)), share = WaterClarity.LuxShare; float lux = constants.SurfaceLux;
            var o = new OpticalSample { SurfaceRippleFactor = .75f, DownwellingLux = new float3(lux * share.x * lit.x, lux * share.y * lit.y, lux * share.z * lit.z) }; float3 from = p, to = q; float through = 1;
            if (p.y > 0 != q.y > 0) { float3 cross = ReefWater.Bend(p.y > 0 ? p : q, p.y > 0 ? q : p, out through); if (Hidden(p.y > 0 ? p : q, cross, top)) return o; if (p.y > 0) from = cross; else to = cross; }
            if (Hidden(from, to, top)) return o; if (p.y > 0 && q.y > 0) { o.Transmittance = new float3(1, 1, 1); o.ContrastRatio = 1; return o; }
            float dx = from.x - to.x, dy = from.y - to.y, dz = from.z - to.z, d = MathF.Sqrt(dx * dx + dy * dy + dz * dz); float3 left = WaterFormulas.Transmittance(WaterFormulas.Beam(a, b), d); const float Least = 1e-30f; // blocked is 0, and nothing else is
            o.Transmittance = new float3(Math.Max(Least, left.x * through), Math.Max(Least, left.y * through), Math.Max(Least, left.z * through)); o.ContrastRatio = Math.Clamp(WaterFormulas.Contrast(a, b, d > 1e-4f ? dy / d : 0, d).y * through, Least, 1); o.InsideSnellsWindow = (byte)(p.y > 0 && through > .1f ? 1 : 0); return o;
        }
        bool Hidden(float3 p, float3 q, float top)
        {
            float dx = q.x - p.x, dy = q.y - p.y, dz = q.z - p.z, d = MathF.Sqrt(dx * dx + dy * dy + dz * dz); if (d < .1f) return false; int n = Math.Min(300, 1 + (int)(d / .2f)); float skin = Math.Min(.4f, .04f / d);
            for (int i = 0; i <= n; i++) { float t = Mathf.Lerp(skin, 1 - skin, i / (float)n); if (Bed.HeightAt(p.x + dx * t, p.z + dz * t) > p.y + dy * t + top + .02f) return true; } return false;
        }

        // ---- scent --------------------------------------------------------------------------------------------------

        float3 Carry(float3 p, out float turbulence) => River.At(p, Bed.HeightAt(p.x, p.z), state.Flow, out turbulence, out _);
        void StepScent(double time, float dt)
        {
            float3 mean = Carry(new float3(5, -.8f, 0), out float t); Scent.Step(dt, mean, t, flowAt, keepOut);
            for (int n; (n = context.Odors.Read(ref cursor, mail, out _)) > 0;) for (int i = 0; i < n; i++) { double old = time - mail[i].Time; if (old > -1 && old < 2) Scent.Add(mail[i], (float)Math.Max(0, old), flowAt, keepOut); }
        }
        float3 KeepOut(float3 from, float3 to) { float g = Bed.HeightAt(to.x, to.z); if (!River.Level(to.x, to.z, g, state.Flow, out float top) || top - g < .05f) return from; to.y = Math.Clamp(to.y, g + .02f, top - .02f); return to; }
        OdorSample IOdorField.Sample(float3 pos) { float3 f = Carry(pos, out float t); return Scent.Sample(pos, f, t); }

        // ---- for the graphics card ------------------------------------------------------------------------------------

        /// <summary>Fills rows [from, to) of the box with the current at this flow: the very numbers Sample gives in the middle of each cell. x runs fastest, then y, then north. Safe on any thread.</summary>
        public void FillBox(float flow, float4[] into, int from, int to)
        {
            for (int k = from; k < to; k++) for (int i = 0; i < BoxX; i++) { float x = BoxOrigin.x + (i + .5f) * BoxSize.x / BoxX, z = BoxOrigin.z + (k + .5f) * BoxSize.z / BoxZ, g = Bed.HeightAt(x, z); for (int j = 0; j < BoxY; j++) { float3 f = River.At(new float3(x, BoxOrigin.y + (j + .5f) * BoxSize.y / BoxY, z), g, flow, out float t, out _); into[(k * BoxY + j) * BoxX + i] = new float4(f.x, f.y, f.z, t); } }
        }
        /// <summary>Fills a map of the surface's height, one value for every column of the river file. Dry ground gets -1000.</summary>
        public void FillSurface(float flow, float[] into) { for (int k = 0; k < River.Nz; k++) for (int i = 0; i < River.Nx; i++) { float x = River.X0 + i * River.Cell, z = River.Z0 + k * River.Cell; into[k * River.Nx + i] = River.Level(x, z, Bed.HeightAt(x, z), flow, out float h) ? h : -1000; } }
    }
}
