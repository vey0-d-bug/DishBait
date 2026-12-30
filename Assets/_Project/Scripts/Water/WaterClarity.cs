using System;
using Leviathan.Contracts;
using Leviathan.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Water
{
    /// <summary>
    /// What is dissolved and floating in the water, turned into how much light it takes away and scatters. Bands are 620, 530 and 450 nm.
    /// Only absorption and scattering are stored; WaterFormulas turns them into sight range and daylight at depth.
    /// </summary>
    public static class WaterClarity
    {
        static readonly float3 Nm = new float3(620, 530, 450);
        /// <summary>Pure water, per metre. Pope and Fry 1997.</summary>
        internal static readonly float3 PureWater = new float3(.2755f, .0434f, .0092f);
        /// <summary>Living algae per metre at 1 mg of chlorophyll in a cubic metre. Shape after Bricaud and others 1995: strong in blue, weak in green, a little in red.</summary>
        static readonly float3 Algae = new float3(.009f, .011f, .036f);
        /// <summary>Summer algae a few kilometres off Jersey, mg of chlorophyll in a cubic metre. Estimate.</summary>
        public const float Chlorophyll = 2.5f;
        /// <summary>Yellow stain from rivers and marshes at 440 nm, per metre. Estimate.</summary>
        public const float Stain440 = .12f;
        /// <summary>Scattering by particles in green light for each NTU, per metre. Estimate: about 1.1 mg of silt and algae per litre for each NTU, and half a square metre of scattering per gram.</summary>
        public const float ScatteringPerNtu = .55f;
        public const float PhaseG = .924f; // average cosine of Petzold's harbour and coastal measurements

        public static float3 Absorption(float ntu)
        {
            float algae = MathF.Pow(Chlorophyll, .65f);
            float Band(float nm, float pure, float a) => pure + a * algae + Stain440 * MathF.Exp(-.0165f * (nm - 440)) + .035f * ntu * MathF.Exp(-.011f * (nm - 440));
            return new float3(Band(Nm.x, PureWater.x, Algae.x), Band(Nm.y, PureWater.y, Algae.y), Band(Nm.z, PureWater.z, Algae.z));
        }

        public static float3 Scattering(float ntu)
        {
            float Band(float nm) => ScatteringPerNtu * ntu * MathF.Pow(550f / nm, .6f) + .0019f * MathF.Pow(550f / nm, 4.32f); // particles, then the water itself
            return new float3(Band(Nm.x), Band(Nm.y), Band(Nm.z));
        }

        /// <summary>Metres at which a white disc lowered from a boat disappears. Tyler 1968: 8.7 / (c + Kd), in green light.</summary>
        /// <summary>From how far a diver makes out a wreck, in metres: 4.8 over the light lost in each metre. Davies-Colley 1988, as in Zaneveld and Pegau 2003.</summary>
        public static float DiverSight(float ntu) { float3 c = Absorption(ntu) + Scattering(ntu); return 4.8f / math.dot(c, LuxShare); }
        public static float SecchiDepth(float3 a, float3 b) => 8.7f / (WaterFormulas.Beam(a, b).y + WaterFormulas.Kd(a, b).y);

        /// <summary>Which part of daylight's brightness falls in each band: daylight times the eye's sensitivity, split at 575 and 490 nm.</summary>
        public static readonly float3 LuxShare = new float3(.40f, .56f, .04f);

        /// <summary>From the sun to the ground. The same path as SectorRig's sun, with the Jersey scene's settings (118 degrees at 7:42, 46 degrees at noon).</summary>
        public static Vector3 SunDirection(float hour, out float elevationDegrees)
        {
            elevationDegrees = Mathf.Asin(Mathf.Sin((hour - 6f) / 12f * Mathf.PI) * Mathf.Sin(46f * Mathf.Deg2Rad)) * Mathf.Rad2Deg;
            return -(Quaternion.Euler(-elevationDegrees, 118f + (hour - 7.7f) * 14f, 0) * Vector3.forward);
        }

        /// <summary>Daylight just under the surface, lux on a level square metre: sun and sky, less clouds, less what the surface throws back. Moon and stars at night. sunShare = the part that comes straight from the sun.</summary>
        public static float SurfaceLux(float elevationDegrees, float cloud, float rain, float moonPhase, float ripple, out float sunShare)
        {
            float s = Mathf.Sin(elevationDegrees * Mathf.Deg2Rad), sun = 0, sky;
            if (s > .01f) { float air = 1f / (s + .15f * MathF.Pow(elevationDegrees + 3.885f, -1.253f)); sun = 128000f * MathF.Exp(-.21f * air) * s; }
            sky = elevationDegrees > 0 ? 400f + 15500f * MathF.Sqrt(Mathf.Max(0, s)) : 400f * MathF.Pow(10f, elevationDegrees * .29f); // twilight: 400 lx at sunset, about 3 at -7 degrees
            float full = (1f - Mathf.Cos(moonPhase * 2 * Mathf.PI)) * .5f, night = .001f + .2f * MathF.Pow(full, 3f); // a half moon gives far less than half
            float clouds = (1f - .75f * MathF.Pow(cloud, 3.4f)) * (1f - .4f * rain); // Kasten and Czeplak 1980
            // Waves let low sunlight in that a flat surface would throw back.
            float t = 1f - Mathf.Lerp(Fresnel(Mathf.Max(.01f, s)), Mathf.Min(.2f, Fresnel(Mathf.Max(.01f, s))), ripple);
            float direct = Mathf.Lerp(1f, .05f, cloud * cloud);
            float straight = sun * direct * t, day = straight + (sun * (1 - direct) + sky) * .93f, dark = night * .93f;
            sunShare = day > dark ? straight / day : 0; return Mathf.Max(dark, day) * clouds;
        }

        public static float SurfaceLux(float elevationDegrees, float cloud, float rain, float moonPhase, float ripple) => SurfaceLux(elevationDegrees, cloud, rain, moonPhase, ripple, out _);

        /// <summary>Share of light thrown back by a flat water surface. The argument is the sine of the sun's height.</summary>
        public static float Fresnel(float cosIn)
        {
            const float n = WaterFormulas.IoR; float ct = MathF.Sqrt(1f - (1f - cosIn * cosIn) / (n * n)), a = (cosIn - n * ct) / (cosIn + n * ct), b = (ct - n * cosIn) / (ct + n * cosIn);
            return (a * a + b * b) * .5f;
        }
    }
}
