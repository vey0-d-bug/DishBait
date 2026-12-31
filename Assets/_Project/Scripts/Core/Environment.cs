using System;
using UnityEngine;

namespace Leviathan.Core
{
    public enum SectorId : byte { AlpineLake = 0, TimberlineMarina = 1, NordicFjord = 2, ChinookRun = 3, JerseyReef = 4 }
    public enum WeatherPreset : byte { GoldenDawn, ClearDay, BlueHour, Overcast, Rain, Cat4Storm }

    public static class SectorInfo
    {
        public static readonly string[] Names = { "ALPINE LAKE - SECTOR 4", "TIMBERLINE MARINA", "NORDIC FJORD", "CHINOOK RUN", "JERSEY SHORE REEF" };
        public static readonly string[] Scenes = { "AlpineLake", "TimberlineMarina", "NordicFjord", "ChinookRun", "JerseyReef" };
        public static readonly string[] HeightFiles = { "alpine.lvh", "marina.lvh", "fjord.lvh", "river.lvh", "jersey.lvh" };
        public const int Count = 5;
        public static bool IsSea(SectorId s) => s is SectorId.NordicFjord or SectorId.JerseyReef;
        public static string Name(SectorId s) => Names[(int)s];
    }

    /// <summary>World time shared by everyone. One in-game day lasts DayLengthSeconds of real time.</summary>
    public sealed class WorldClock
    {
        public const double SecondsPerDay = 86400.0;
        public double DayLengthSeconds = 2880.0;
        public double Seconds; // in-game seconds since day 0
        public WorldClock(float startHour = 7.7f) { Seconds = startHour * 3600.0; }
        public void Step(float dt) => Seconds += dt * SecondsPerDay / DayLengthSeconds;
        public float Hour => (float)(Seconds % SecondsPerDay / 3600.0);
        public int Day => DayOf(Seconds); public static int DayOf(double seconds) => (int)(seconds / SecondsPerDay);
        public void SetHour(float hour) => Seconds = Day * SecondsPerDay + Mathf.Repeat(hour, 24f) * 3600.0;
        /// <summary>Tidal current of a coastal sector, m/s. It turns every 6.2 hours, and is slack in between.</summary>
        public Vector3 Tide(SectorId s) => TideAt(s, Seconds);
        public static Vector3 TideAt(SectorId s, double Seconds) { if (!SectorInfo.IsSea(s)) return Vector3.zero; float k = Mathf.Sin((float)(Seconds / 3600.0 % 12.42 / 12.42 * 2 * Math.PI)); return Quaternion.Euler(0, 25, 0) * Vector3.forward * (k * (s == SectorId.JerseyReef ? 0.62f : 0.45f)); }
        public string Text { get { float h = Hour; int hh = (int)h, mm = (int)((h - hh) * 60); int d = hh % 12 == 0 ? 12 : hh % 12; return $"{d:00}:{mm:00} {(hh < 12 ? "AM" : "PM")}"; } }

        /// <summary>0..1 lunar phase, 0 = new moon, 0.5 = full moon.</summary>
        public float MoonPhase => (float)(Seconds / SecondsPerDay % 29.53 / 29.53);

        /// <summary>
        /// Solunar index 0..1. Major periods sit at moon overhead and underfoot, minor ones at moonrise and moonset,
        /// and new or full moons strengthen both.
        /// </summary>
        public float Solunar
        {
            get
            {
                float transit = Mathf.Repeat(12f + MoonPhase * 24f, 24f), h = Hour;
                float major = Mathf.Max(Bump(h, transit, 1.2f), Bump(h, transit + 12f, 1.2f));
                float minor = Mathf.Max(Bump(h, transit + 6f, 0.7f), Bump(h, transit + 18f, 0.7f)) * 0.55f;
                float strength = 0.65f + 0.35f * Mathf.Abs(Mathf.Cos(MoonPhase * Mathf.PI * 2f));
                return Mathf.Clamp01(Mathf.Max(major, minor) * strength);
            }
        }
        static float Bump(float h, float c, float w) { float d = Mathf.Abs(Mathf.DeltaAngle(h * 15f, c * 15f)) / 15f; return Mathf.Exp(-d * d / (2 * w * w)); }
    }

    [Serializable]
    public struct WeatherState
    {
        public float WindSpeed;      // m/s
        public float WindDirection;  // degrees the wind blows toward, 0 = +Z, clockwise
        public float Rain;           // 0..1
        public float Cloud;          // 0..1
        public float Mist;           // 0..1
        public float Lightning;      // strikes per minute
        public float AirTemp;        // C
        public float Pressure;       // hPa

        public Vector3 WindVector => Quaternion.Euler(0, WindDirection, 0) * Vector3.forward * WindSpeed;
        public float WindKnots => WindSpeed * 1.94384f;
        public string WindCompass { get { string[] n = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" }; return n[Mathf.RoundToInt(Mathf.Repeat(WindDirection + 180f, 360f) / 45f) % 8]; } }

        public static WeatherState Of(WeatherPreset p) => p switch
        {
            WeatherPreset.GoldenDawn => new WeatherState { WindSpeed = 2.2f, WindDirection = 225, Cloud = 0.25f, Mist = 0.8f, AirTemp = 8, Pressure = 1016 },
            WeatherPreset.ClearDay => new WeatherState { WindSpeed = 4.1f, WindDirection = 225, Cloud = 0.2f, Mist = 0.25f, AirTemp = 16, Pressure = 1020 },
            WeatherPreset.BlueHour => new WeatherState { WindSpeed = 1.8f, WindDirection = 260, Cloud = 0.45f, Mist = 0.5f, AirTemp = 10, Pressure = 1012 },
            WeatherPreset.Overcast => new WeatherState { WindSpeed = 5.5f, WindDirection = 250, Cloud = 0.8f, Mist = 0.35f, AirTemp = 11, Pressure = 1006 },
            WeatherPreset.Rain => new WeatherState { WindSpeed = 8f, WindDirection = 245, Rain = 0.6f, Cloud = 0.95f, Mist = 0.45f, AirTemp = 9, Pressure = 998 },
            _ => new WeatherState { WindSpeed = 24f, WindDirection = 200, Rain = 1f, Cloud = 1f, Mist = 0.6f, Lightning = 9f, AirTemp = 5, Pressure = 972 },
        };

        public static WeatherState Lerp(in WeatherState a, in WeatherState b, float t) => new WeatherState
        {
            WindSpeed = Mathf.Lerp(a.WindSpeed, b.WindSpeed, t), WindDirection = Mathf.LerpAngle(a.WindDirection, b.WindDirection, t),
            Rain = Mathf.Lerp(a.Rain, b.Rain, t), Cloud = Mathf.Lerp(a.Cloud, b.Cloud, t), Mist = Mathf.Lerp(a.Mist, b.Mist, t),
            Lightning = Mathf.Lerp(a.Lightning, b.Lightning, t), AirTemp = Mathf.Lerp(a.AirTemp, b.AirTemp, t), Pressure = Mathf.Lerp(a.Pressure, b.Pressure, t)
        };
    }

    /// <summary>Weather of one sector: moves toward a preset, and gusts around it.</summary>
    public sealed class WeatherSim
    {
        public WeatherPreset Preset { get; private set; }
        public WeatherState Now { get; private set; }
        public float PressureTrend { get; private set; } // hPa per hour, smoothed
        WeatherState basis; readonly Rng rng; float gust, gustTarget, gustTimer, lightningTimer;
        public event Action<Vector3, uint> Lightning;

        public WeatherSim(WeatherPreset p, ulong seed) { rng = new Rng(seed); Preset = p; basis = Now = WeatherState.Of(p); }
        public void SetPreset(WeatherPreset p, bool instant = false) { Preset = p; if (instant) basis = Now = WeatherState.Of(p); }

        public void Step(float dt)
        {
            float before = basis.Pressure;
            basis = WeatherState.Lerp(basis, WeatherState.Of(Preset), 1f - Mathf.Exp(-dt / 20f));
            if (dt > 0) PressureTrend = Mathf.Lerp(PressureTrend, (basis.Pressure - before) / dt * 120f, 1f - Mathf.Exp(-dt / 5f));
            gustTimer -= dt;
            if (gustTimer <= 0) { gustTimer = rng.Range(2f, 7f); gustTarget = rng.Range(-0.18f, 0.28f); }
            gust = Mathf.Lerp(gust, gustTarget, 1f - Mathf.Exp(-dt / 1.5f));
            var s = basis; s.WindSpeed *= 1f + gust; Now = s;
            if (Now.Lightning > 0.2f)
            {
                lightningTimer -= dt;
                if (lightningTimer <= 0)
                {
                    lightningTimer = -Mathf.Log(Mathf.Max(1e-4f, rng.Value)) * 60f / Now.Lightning;
                    float a = rng.Range(-0.7f, 0.7f), d = rng.Range(900f, 2200f);
                    Lightning?.Invoke(new Vector3(Mathf.Sin(a) * d, 0, Mathf.Cos(a) * d), (uint)rng.Next());
                }
            }
        }
    }

    /// <summary>Physical and chemical state of one water body.</summary>
    public sealed class Hydrology
    {
        public readonly SectorId Sector;
        public float SurfaceTemp { get; private set; }
        public float DeepTemp { get; }
        public float ThermoclineDepth { get; private set; }
        public float ThermoclineWidth { get; }
        public float Turbidity { get; private set; }
        public float Hatch { get; private set; }

        public Hydrology(SectorId s)
        {
            Sector = s;
            bool sea = SectorInfo.IsSea(s), jersey = s == SectorId.JerseyReef;
            SurfaceTemp = jersey ? 20f : sea ? 8.5f : 11f; DeepTemp = jersey ? 12.5f : sea ? 5.5f : 4.2f;
            ThermoclineDepth = jersey ? 9f : sea ? 28f : 7.5f; ThermoclineWidth = jersey ? 4f : sea ? 8f : 2.2f;
            Turbidity = sea ? 0.25f : 0.08f;
        }

        public void Step(float dt, WorldClock clock, in WeatherState w)
        {
            bool sea = SectorInfo.IsSea(Sector), jersey = Sector == SectorId.JerseyReef;
            float sun = Mathf.Max(0, Mathf.Sin((clock.Hour - 6f) / 12f * Mathf.PI)) * (1f - 0.7f * w.Cloud);
            float surfTarget = (jersey ? 14.5f : sea ? 7.5f : 8f) + 0.25f * w.AirTemp + 3f * sun;
            float k = 1f - Mathf.Exp(-dt / 240f);
            SurfaceTemp = Mathf.Lerp(SurfaceTemp, surfTarget, k);
            // Wind mixes the top layer and pushes the thermocline down.
            ThermoclineDepth = Mathf.Lerp(ThermoclineDepth, (jersey ? 6.5f : sea ? 24f : 6.5f) + w.WindSpeed * (sea ? 0.6f : 0.35f), k);
            Turbidity = Mathf.Lerp(Turbidity, Mathf.Clamp01((sea ? 0.2f : 0.06f) + 0.35f * w.Rain + 0.012f * w.WindSpeed), 1f - Mathf.Exp(-dt / 90f));
            // Insects hatch around dawn and dusk, in light wind and mild air.
            float dawn = Mathf.Exp(-Mathf.Pow((clock.Hour - 7.5f) / 1.8f, 2)), dusk = Mathf.Exp(-Mathf.Pow((clock.Hour - 19.5f) / 2f, 2));
            float hatch = Mathf.Max(dawn, dusk) * Mathf.Clamp01(1.2f - w.WindSpeed / 9f) * Mathf.Clamp01((w.AirTemp - 2f) / 10f) * (1f - w.Rain);
            Hatch = Mathf.Lerp(Hatch, sea ? 0 : hatch, 1f - Mathf.Exp(-dt / 60f));
        }

        public float TemperatureAt(float depth) => Mathf.Lerp(SurfaceTemp, DeepTemp, 1f / (1f + Mathf.Exp(-(depth - ThermoclineDepth) / (ThermoclineWidth * 0.35f))));

        /// <summary>Dissolved oxygen in mg/l: saturation falls with temperature, and is used up below the thermocline.</summary>
        public float OxygenAt(float depth)
        {
            float t = TemperatureAt(depth);
            float sat = 14.62f - 0.3898f * t + 0.006969f * t * t - 5.896e-5f * t * t * t;
            float below = Mathf.Clamp01((depth - ThermoclineDepth) / (ThermoclineDepth * 3f));
            return sat * (SectorInfo.IsSea(Sector) ? 0.85f : 1f) * (1f - 0.55f * below);
        }

        /// <summary>Beer-Lambert light left at a depth, 0..1.</summary>
        public float LightAt(float depth) => Mathf.Exp(-depth * (0.07f + 0.6f * Turbidity));
    }
}
