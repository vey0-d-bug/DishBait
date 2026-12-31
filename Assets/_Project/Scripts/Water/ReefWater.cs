using System;
using Leviathan.Contracts;
using Leviathan.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Water
{
    /// <summary>Clock and weather of the place, from the server's WorldClock and WeatherSim, or on a guest's PC from what the host sent.</summary>
    public interface ISkySource { double ClockSeconds { get; } WeatherState Weather { get; } }

    /// <summary>
    /// Workstream 01 of ADR-001: all water of the Jersey reef. Everybody asks this one object for depth, bottom, current, warmth, clarity, light, waves and scent, so no two systems can disagree.
    /// The scheduler calls Step. Questions may come from any thread between steps.
    /// </summary>
    public sealed class ReefWater : IWaterField, IOpticalField, ISurfaceField, IOdorField, IAcousticProxySource, ISolidField, ISimModule
    {
        public readonly Bathymetry Bed; public readonly BottomMap Bottom; public readonly FlowField Currents; public readonly WreckShapes Wrecks; public readonly WaveField Waves; public readonly ScentPlume Scent;
        readonly IWaterContext context; readonly ISkySource sky; readonly OdorPuffEmit[] mail = new OdorPuffEmit[64];
        WaterState state; WaterGpuConstants constants; float3 a, b; uint world; bool started; long cursor; double lastClock = double.NaN; float ripple;

        /// <summary>1 = the real tide. The player's switch for a stronger or weaker one.</summary>
        public float TideStrength = 1f;
        /// <summary>The middle of the square of ground that is on the graphics card. WaterGpu moves it along with the player.</summary>
        public float2 Window;
        public WeatherSample Weather { get; private set; }
        public WaterGpuConstants Constants => constants;
        public WaterState State => state;

        public ReefWater(IWaterContext context, ISkySource sky, Bathymetry bed, FlowField currents, BottomMap bottom, uint seed)
        {
            this.context = context; this.sky = sky; Bed = bed; Currents = currents; Depth = MeanDepth(bed); Reference = MeanSpeed(currents); Bottom = bottom; Wrecks = new WreckShapes(bed); Waves = new WaveField(seed, bed, Depth); Scent = new ScentPlume(seed ^ 0x5CE47u); keepOut = KeepOut; flowAt = Carry;
            Reset();
        }

        /// <summary>Loads the two baked files from Resources/Water. Main thread only, as Unity asks.</summary>
        public static ReefWater Create(IWaterContext context, ISkySource sky, Bathymetry bed, uint seed)
            => new ReefWater(context, sky, bed, FlowField.Load(File("jersey_flow")), BottomMap.Load(File("jersey_bottom")), seed);
        static byte[] File(string name) => (Resources.Load<TextAsset>("Water/" + name) ?? throw new InvalidOperationException($"Resources/Water/{name}.bytes is missing. Run Tools/water/make.sh.")).bytes;

        // ---- time ---------------------------------------------------------------------------------------------------

        public SimLoops Loops => SimLoops.Macro | SimLoops.Odor | SimLoops.Meso;

        /// <summary>Forget everything. Used at the start and at every merge or split of worlds.</summary>
        void Reset()
        {
            world = context.Session.WorldNumber; started = true; Scent.Clear(); while (context.Odors.Read(ref cursor, mail, out _) > 0) { } // scent still in the queue belongs to the old world, whatever its clock said
            lastClock = double.NaN; state = WaterLayers.Settled(sky.Weather, Depth); Waves.SetWind(state.SeaWind); Refresh();
        }

        /// <summary>Takes over the host's water after a merge, so a guest has the same layers, clarity and waves.</summary>
        public void Restore(in WaterState s) { if (!started || context.Session.WorldNumber != world) Reset(); state = s; Waves.SetWind(s.SeaWind); Refresh(); }

        public void Step(SimLoops loop, double time, float dt)
        {
            if (context.Session.WorldNumber != world) Reset();
            if (loop == SimLoops.Macro) StepLayers(); else if (loop == SimLoops.Odor) StepScent(time, dt); else if (loop == SimLoops.Meso) Refresh();
        }

        void StepLayers()
        {
            double clock = sky.ClockSeconds; float hours = (float)((clock - lastClock) / 3600); lastClock = clock; var w = sky.Weather;
            if (float.IsNaN(hours)) hours = 0; if (hours < 0 || hours > 3) { state = WaterLayers.Settled(w, Depth); hours = 0; } // somebody set the clock
            WaterLayers.Step(ref state, hours, w, Depth, Waves.Surge(Depth), Mathf.Sin(sunHeight * Mathf.Deg2Rad)); Waves.SetWind(state.SeaWind); Refresh();
        }
        float sunHeight;

        void Refresh()
        {
            var w = sky.Weather; double clock = sky.ClockSeconds; Vector3 v = w.WindVector, sun = WaterClarity.SunDirection((float)(clock % WorldClock.SecondsPerDay / 3600), out sunHeight);
            float tide = Tide.Phase(clock); 
            // How far waves tilt the surface, against the roughly 17 degrees at which a picture through it is quite broken up.
            ripple = 1f - Mathf.Exp(-Mathf.Sqrt(Waves.SlopeVariance) / .15f); a = WaterClarity.Absorption(state.Ntu); b = WaterClarity.Scattering(state.Ntu);
            Weather = new WeatherSample { Wind = new float3(v.x, 0, v.z), SunDirection = new float3(sun.x, sun.y, sun.z), AirTempC = w.AirTemp, PressureHpa = w.Pressure, Cloud = w.Cloud, Rain = w.Rain };
            constants = new WaterGpuConstants
            {
                AbsorptionPerMetre = a, ScatteringPerMetre = b, PhaseG = WaterClarity.PhaseG, TurbidityNtu = state.Ntu, SurfaceTempC = state.SurfaceTempC, DeepTempC = state.DeepTempC, ThermoclineDepth = state.ThermoclineDepth, ThermoclineWidth = WaterLayers.ThermoclineWidth,
                MapOrigin = new float2(Window.x - Bed.Size / 2, Window.y - Bed.Size / 2), MapSize = Bed.Size, MapTexel = Bed.Size / (Bed.Resolution - 1), FlowOrigin = Currents.Origin, FlowSize = Currents.Size, TidePhase = tide, FlowScale = tide * TideStrength + state.WindCurrent / Reference, SurfaceDrift = WaterLayers.SurfaceDrift(state), SurfaceDriftDepth = WaterLayers.SurfaceDriftDepth, SalinityPpt = WaterLayers.SalinityPpt,
                SunDirection = Weather.SunDirection, SurfaceLux = WaterClarity.SurfaceLux(sunHeight, w.Cloud, w.Rain, (float)(clock / WorldClock.SecondsPerDay % 29.53 / 29.53), ripple, out float sunShare)
            };
            constants.SunShare = sunShare;
        }

        /// <summary>Metres of water over the reef, and the depth-averaged current there at the biggest spring flood in the baked map, m/s. Both follow from the files, so a new seabed needs no change here.</summary>
        public readonly float Depth, Reference;
        static readonly float2 Middle = new float2(4, 14); const float Around = 40f;
        public static float MeanDepth(Bathymetry bed) { float s = 0; for (int j = -8; j <= 8; j++) for (int i = -8; i <= 8; i++) s += bed.DepthAt(Middle.x + i * Around / 8, Middle.y + j * Around / 8); return s / 289; }
        static float MeanSpeed(FlowField f) { float x = 0, z = 0; for (int j = -4; j <= 4; j++) for (int i = -4; i <= 4; i++) { float2 m = f.Map(Middle.x + i * Around / 4, Middle.y + j * Around / 4, true); x += m.x / 81; z += m.y / 81; } return Math.Max(.01f, MathF.Sqrt(x * x + z * z)); }

        // ---- questions ----------------------------------------------------------------------------------------------

        float3 Flow(float3 p, float bed, out float turbulence)
        {
            float scale = constants.FlowScale; float3 f = Currents.At(p, bed, scale >= 0, out turbulence); turbulence *= Math.Abs(scale); return WaterFormulas.Current(f, scale, constants.SurfaceDrift, constants.SurfaceDriftDepth, p.y);
        }

        /// <summary>What pushes a drifting boat: the tide of the reef, and what the tide here has more or less than there. Reads only what never changes, so any thread may ask.</summary>
        public Vector3 Stream(float x, float z, Vector3 tide)
        {
            float phase = Tide.Phase(sky.ClockSeconds) * TideStrength; float2 here = Currents.Map(x, z, phase >= 0), there = Currents.Map(Middle.x, Middle.y, phase >= 0); phase = Math.Abs(phase); return tide + new Vector3((here.x - there.x) * phase, 0, (here.y - there.y) * phase);
        }

        public WaterColumnSample Sample(float3 pos)
        {
            // Depth down to the sand as it is drawn, ripples and all: this is where sinkers and fish come to rest. The current map only knows the bottom every 1.5 m.
            float bed = Bed.HeightAt(pos.x, pos.z), depth = Math.Max(0, -Bed.SandAt(pos.x, pos.z)), below = Math.Max(0, -pos.y); if (depth <= 0) return new WaterColumnSample { Substrate = Bottom.At(pos.x, pos.z) };
            float3 f = Flow(pos, bed, out float t); float s = Waves.Surge(below), temp = WaterFormulas.TemperatureC(below, state.SurfaceTempC, state.DeepTempC, state.ThermoclineDepth, WaterLayers.ThermoclineWidth);
            return new WaterColumnSample { Depth = depth, Flow = f, Turbulence = MathF.Sqrt(t * t + s * s), TempC = temp, DissolvedOxygenMgL = WaterLayers.Oxygen(temp, state.SurfaceTempC, state.DeepTempC), SalinityPpt = WaterLayers.SalinityPpt, TurbidityNtu = state.Ntu, Substrate = Wrecks.Covers(pos.x, pos.z) ? SubstrateId.ArtificialReef : Bottom.At(pos.x, pos.z) };
        }
        public void Sample(ReadOnlySpan<float3> pos, Span<WaterColumnSample> into) { for (int i = 0; i < pos.Length; i++) into[i] = Sample(pos[i]); }

        /// <summary>The surface as the game draws it. Without one, as on a server or in a test, the waves of this module count.</summary>
        public ISurfaceField Drawn;
        public SurfaceSample Sample(float x, float z, double time) => Drawn != null ? Drawn.Sample(x, z, time) : Waves.Sample(x, z, time);
        SolidSample ISolidField.Sample(float3 pos) => Wrecks.Sample(pos);
        void ISolidField.Sample(ReadOnlySpan<float3> pos, Span<SolidSample> into) { for (int i = 0; i < pos.Length; i++) into[i] = Wrecks.Sample(pos[i]); }
        public int WriteProxies(Span<AcousticSceneProxy> into) => Wrecks.WriteProxies(into);

        /// <summary>
        /// How something at src looks to an eye at dst. All zero when the bottom or a wreck stands between them; murk alone never gives exactly zero.
        /// Between air and water the light takes the bent path, and the surface throws part of it back.
        /// </summary>
        public OpticalSample Query(float3 src, float3 dst)
        {
            float3 kd = WaterFormulas.Kd(a, b), lit = WaterFormulas.Transmittance(kd, Math.Max(0, -src.y)), share = WaterClarity.LuxShare; float lux = constants.SurfaceLux;
            var o = new OpticalSample { SurfaceRippleFactor = ripple, DownwellingLux = new float3(lux * share.x * lit.x, lux * share.y * lit.y, lux * share.z * lit.z) };
            float3 from = src, to = dst; float through = 1; // the part of the way that is under water
            if (src.y > 0 != dst.y > 0) { float3 cross = Bend(src.y > 0 ? src : dst, src.y > 0 ? dst : src, out through); if (src.y > 0) from = cross; else to = cross; }
            if (Hidden(from, to)) return o;
            if (src.y > 0 && dst.y > 0) { o.Transmittance = new float3(1, 1, 1); o.ContrastRatio = 1; return o; }
            float dx = from.x - to.x, dy = from.y - to.y, dz = from.z - to.z, d = MathF.Sqrt(dx * dx + dy * dy + dz * dz); float3 left = WaterFormulas.Transmittance(WaterFormulas.Beam(a, b), d);
            const float Least = 1e-30f; // blocked is 0, and nothing else is
            o.Transmittance = new float3(Math.Max(Least, left.x * through), Math.Max(Least, left.y * through), Math.Max(Least, left.z * through)); o.ContrastRatio = Math.Clamp(WaterFormulas.Contrast(a, b, d > 1e-4f ? dy / d : 0, d).y * through, Least, 1);
            o.InsideSnellsWindow = (byte)(src.y > 0 && through > .1f ? 1 : 0); return o;
        }

        /// <summary>Where a ray between a point in the air and one in the water crosses the surface (Snell), and the share of light that gets through (Fresnel).</summary>
        static float3 Bend(float3 air, float3 water, out float through)
        {
            float dx = water.x - air.x, dz = water.z - air.z, r = MathF.Sqrt(dx * dx + dz * dz), h = air.y, d = Math.Max(1e-4f, -water.y), lo = 0, hi = r;
            for (int i = 0; i < 24; i++) { float m = (lo + hi) * .5f, q = r - m; if (m / MathF.Sqrt(m * m + h * h) < WaterFormulas.IoR * q / MathF.Sqrt(q * q + d * d)) lo = m; else hi = m; }
            float x = (lo + hi) * .5f; through = 1 - WaterClarity.Fresnel(h / MathF.Sqrt(x * x + h * h)); float k = r > 1e-5f ? x / r : 0; return new float3(air.x + dx * k, 0, air.z + dz * k);
        }

        bool Hidden(float3 p, float3 q)
        {
            float dx = q.x - p.x, dy = q.y - p.y, dz = q.z - p.z, d = MathF.Sqrt(dx * dx + dy * dy + dz * dz); if (d < 2.5f * WreckShapes.Skin) return false;
            int n = Math.Min(160, 1 + (int)(d / .75f)); float skin = WreckShapes.Skin / d; // the depth map has a point every 1.5 m
            for (int i = 0; i <= n; i++) { float t = Mathf.Lerp(skin, 1 - skin, i / (float)n); float x = p.x + dx * t, z = p.z + dz * t, y = p.y + dy * t + .03f; if (Bed.HeightAt(x, z) > y && Bed.SandAt(x, z) > y) return true; } // a bait in the trough of a ripple isn't hidden by a map that knows no ripples
            return Wrecks.Blocks(new Vector3(p.x, p.y, p.z), new Vector3(q.x, q.y, q.z));
        }

        // ---- scent --------------------------------------------------------------------------------------------------

        readonly ScentPlume.KeepOut keepOut; readonly ScentPlume.FlowAt flowAt;
        float3 Carry(float3 p, out float turbulence) => Flow(p, Bed.HeightAt(p.x, p.z), out turbulence);

        void StepScent(double time, float dt)
        {
            var middle = new float3(0, -Depth * .6f, 0); float3 mean = Carry(middle, out float t); Scent.Step(dt, mean, t, flowAt, keepOut);
            for (int n; (n = context.Odors.Read(ref cursor, mail, out _)) > 0;)
                for (int i = 0; i < n; i++) { double old = time - mail[i].Time; if (old > -1 && old < 2) Scent.Add(mail[i], (float)Math.Max(0, old), flowAt, keepOut); } // anything older belongs to another world or a stall
        }

        float3 KeepOut(float3 from, float3 to)
        {
            to.y = Math.Clamp(to.y, Bed.HeightAt(to.x, to.z) + .02f, -.02f); var p = new Vector3(to.x, to.y, to.z); float d = Wrecks.Distance(p, .5f); if (d >= .02f) return to;
            const float e = .03f; var n = new Vector3(Wrecks.Distance(p + new Vector3(e, 0, 0), .5f) - d, Wrecks.Distance(p + new Vector3(0, e, 0), .5f) - d, Wrecks.Distance(p + new Vector3(0, 0, e), .5f) - d).normalized; p += n * (.04f - d);
            return Wrecks.Distance(p, .5f) > 0 ? new float3(p.x, p.y, p.z) : from;
        }

        OdorSample IOdorField.Sample(float3 pos) { float3 f = Flow(pos, Bed.HeightAt(pos.x, pos.z), out float t); return Scent.Sample(pos, f, t); }
    }
}
