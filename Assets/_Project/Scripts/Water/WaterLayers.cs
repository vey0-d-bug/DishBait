using System;
using Leviathan.Contracts;
using Leviathan.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Water
{
    /// <summary>
    /// The slow side of the reef's water, on the world clock: warm and cold layer, clarity, wind-driven current and the sea the wind has built up.
    /// It is one small record, so the host can send it to a joining player and both have the same water.
    /// </summary>
    public struct WaterState
    {
        public float SurfaceTempC, DeepTempC, ThermoclineDepth, Ntu;
        /// <summary>Wind-driven current along the reef near the bottom and up, m/s. Plus is north, like the flood.</summary>
        public float WindCurrent;
        /// <summary>Wind as the waves have felt it over the last hours, m/s, east and north.</summary>
        public float2 SeaWind;
        /// <summary>Wind of the last ten minutes, which drags the top of the water along.</summary>
        public float2 DriftWind;
    }

    /// <summary>
    /// How weather changes the water. Late summer about a kilometre and more off Barnegat Light. Wind and sun set how thick the warm layer is, not the depth of the bottom: off Tuckerton the cold water
    /// lies under it at 23 m and comes in to 12 m when the wind blows up the coast (Chant and others 2004, who found the change 3 to 5 m thick). Compared with a mooring in 24 m of water off Tuckerton in July 2000:
    /// 12 to 26 degrees, 28.5 to 32.5 ppt, a warm layer of 5 to 14 m, currents of 15 cm/s on average and 44 at most.
    /// </summary>
    public static class WaterLayers
    {
        public const float ThermoclineWidth = 4.5f, SalinityPpt = 31.5f;
        /// <summary>The coast's slow drift to the southwest, about 4 cm/s. Kohut and others 2004.</summary>
        public const float CoastalDrift = -.04f;

        public static WaterState Settled(in WeatherState w, float depth)
        {
            var s = new WaterState { DeepTempC = 12.5f, SeaWind = East(w), DriftWind = East(w), WindCurrent = CoastalDrift };
            s.SurfaceTempC = SurfaceTarget(w); s.ThermoclineDepth = ThermoclineTarget(w); s.WindCurrent = WindCurrentTarget(w, depth); s.Ntu = NtuTarget(w, 0); return s;
        }

        static float2 East(in WeatherState w) { Vector3 v = w.WindVector; return new float2(v.x, v.z); }
        static float SurfaceTarget(in WeatherState w) => 21f + .15f * w.AirTemp - .06f * w.WindSpeed - .8f * w.Rain;

        /// <summary>
        /// Depth of the middle of the change, metres. Wind stirs the warm layer deeper. Wind blowing north along the coast also pushes warm water out to sea and lifts the cold layer, the summer upwelling
        /// Jersey anglers know, and wind blowing south presses it down. In a day, 5 m/s along the coast moves about 0.4 square metres of water a second, which is a few metres of layer over the first
        /// kilometres. The numbers keep usual winds inside the 5 to 14 m that the Tuckerton mooring saw. On a 15 m bottom this decides whether the flounder lie in cold or warm water.
        /// </summary>
        static float ThermoclineTarget(in WeatherState w) { float north = w.WindVector.z; return Mathf.Clamp(8f + .3f * w.WindSpeed - .12f * north * w.WindSpeed, 4f, 21f); }

        /// <summary>Usual tidal speed near the bottom, m/s. It adds to the drag that a wind-driven current feels.</summary>
        const float TideStir = .11f;
        /// <summary>Steady state of wind push against bottom drag, u * sqrt(u^2 + tide^2) = push: about 1.6 cm/s for each m/s of wind along the coast.</summary>
        static float WindCurrentTarget(in WeatherState w, float depth)
        {
            float push = AirDrag(w.WindSpeed) * 1.22f / 1025f * w.WindSpeed * w.WindVector.z / SeaFormulas.BedDrag(depth);
            const float t = TideStir * TideStir; return CoastalDrift + Mathf.Sign(push) * Mathf.Sqrt((Mathf.Sqrt(t * t + 4 * push * push) - t) * .5f);
        }

        /// <summary>Drag of the sea surface on the wind. Large and Pond 1981.</summary>
        static float AirDrag(float wind) => wind < 11f ? .0012f : (.49f + .065f * Mathf.Min(wind, 26f)) * .001f;

        /// <summary>
        /// Clarity in dry weather. A diver sees a wreck from about 25 ft. Divers Alert Network gives 15 to 20 ft as the New Jersey average, so this is a good day there. Mike's wish: murky as it should be there,
        /// but not to the letter, and a tad clearer than the 20 ft tried first. 1.1 would be 20 ft, 1.5 would be 16.
        /// </summary>
        public const float DryNtu = .8f;
        /// <summary>Silt that waves lift off the bottom, and what rain washes out of the bay. Estimate. The .4 keeps rain and storms far murkier than dry weather.</summary>
        static float NtuTarget(in WeatherState w, float bedSpeed) { float stirred = 1.8f * w.Rain + 30f * Mathf.Pow(Mathf.Max(0, bedSpeed - .08f), 1.5f); return DryNtu + stirred + .4f * Mathf.Clamp01(stirred); }

        /// <summary>hours = hours on the world clock. depth = metres of water over the reef. bedSpeed = rms speed of the waves' sway at the bottom.</summary>
        public static void Step(ref WaterState s, float hours, in WeatherState w, float depth, float bedSpeed, float sunHeight)
        {
            float K(float tau) => 1f - Mathf.Exp(-hours / tau);
            // The sun warms the top by up to a degree or so on a still afternoon.
            float sun = Mathf.Max(0, sunHeight) * (1f - .7f * w.Cloud) * Mathf.Clamp01(1.3f - w.WindSpeed / 9f) * 1.6f;
            s.SurfaceTempC = Mathf.Lerp(s.SurfaceTempC, SurfaceTarget(w) + sun, K(10f)); s.ThermoclineDepth = Mathf.Lerp(s.ThermoclineDepth, ThermoclineTarget(w), K(20f));
            s.DeepTempC = Mathf.Lerp(s.DeepTempC, 12.5f, K(48f)); s.WindCurrent = Mathf.Lerp(s.WindCurrent, WindCurrentTarget(w, depth), K(9f));
            float ntu = NtuTarget(w, bedSpeed); s.Ntu = Mathf.Lerp(s.Ntu, ntu, K(ntu > s.Ntu ? 1.5f : 8f)); // up in an hour or two, down overnight
            float2 e = East(w); float a = K(w.WindSpeed > Mathf.Sqrt(s.SeaWind.x * s.SeaWind.x + s.SeaWind.y * s.SeaWind.y) ? 2.5f : 6f), b = K(.2f);
            s.SeaWind = new float2(Mathf.Lerp(s.SeaWind.x, e.x, a), Mathf.Lerp(s.SeaWind.y, e.y, a)); s.DriftWind = new float2(Mathf.Lerp(s.DriftWind.x, e.x, b), Mathf.Lerp(s.DriftWind.y, e.y, b));
        }

        /// <summary>
        /// Oxygen, mg/l. The warm layer breathes with the air. Below it, rotting algae use up about a third by late summer. That share is an estimate.
        /// The warm layer cuts the cold one off, so oxygen falls exactly where temperature does.
        /// </summary>
        public static float Oxygen(float tempC, float surfaceC, float deepC)
        {
            float below = Mathf.Clamp01((surfaceC - tempC) / Mathf.Max(.1f, surfaceC - deepC));
            return SeaFormulas.OxygenSaturation(tempC, SalinityPpt) * (1f - .34f * below);
        }

        /// <summary>The thin top layer that the wind drags along: 1.5% of its speed at the surface, turned 14 degrees to the right (radar off Jersey, Kohut and others 2004).</summary>
        public static float2 SurfaceDrift(in WaterState s)
        {
            const float c = .9703f, n = .2419f; float x = s.DriftWind.x, z = s.DriftWind.y;
            return new float2((x * c + z * n) * .015f, (z * c - x * n) * .015f);
        }
        public const float SurfaceDriftDepth = 2.5f;
    }
}
