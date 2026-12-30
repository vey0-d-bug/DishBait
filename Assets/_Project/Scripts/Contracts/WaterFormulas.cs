using System;
using Unity.Mathematics;

namespace Leviathan.Contracts
{
    /// <summary>
    /// The only formulas for light, temperature and current in water. hlsl/LeviathanFormulas.hlsl holds the same ones, and a test compares the two.
    /// Nothing else in the project may work these out.
    /// </summary>
    public static class WaterFormulas
    {
        /// <summary>Loss per metre along a line of sight: absorption plus scattering. Sight range and the path tracer use this.</summary>
        public static float3 Beam(float3 a, float3 b) => new float3(a.x + b.x, a.y + b.y, a.z + b.z);

        /// <summary>Loss of daylight per metre of depth. Kirk 1984 for a high sun. Always less than Beam, because forward-scattered light still arrives.</summary>
        public static float3 Kd(float3 a, float3 b) => new float3(Kd(a.x, b.x), Kd(a.y, b.y), Kd(a.z, b.z));
        static float Kd(float a, float b) => (float)Math.Sqrt(a * a + 0.255f * a * b);

        /// <summary>Beer-Lambert: share of light left after this many metres.</summary>
        public static float3 Transmittance(float3 perMetre, float metres)
            => new float3((float)Math.Exp(-perMetre.x * metres), (float)Math.Exp(-perMetre.y * metres), (float)Math.Exp(-perMetre.z * metres));

        /// <summary>
        /// Added in version 3. Water velocity at height y. baked is the flood map's velocity there when WaterGpuConstants.FlowScale is 0 or more, and the ebb map's when it is less.
        /// The baked turbulence scales with the size of flowScale.
        /// </summary>
        public static float3 Current(float3 baked, float flowScale, float2 surfaceDrift, float surfaceDriftDepth, float y)
        {
            float s = Math.Abs(flowScale), top = (float)Math.Exp(Math.Min(0f, y) / Math.Max(0.01f, surfaceDriftDepth));
            return new float3(baked.x * s + surfaceDrift.x * top, baked.y * s, baked.z * s + surfaceDrift.y * top);
        }

        /// <summary>Refractive index of water.</summary>
        public const float IoR = 1.333f;

        /// <summary>
        /// Loss per metre of whatever still stands out from the water behind it, for an eye looking along a direction with this y.
        /// Looking up it is less than Beam and looking down it is more, because the water behind gets brighter towards the surface.
        /// </summary>
        public static float3 ViewLoss(float3 a, float3 b, float directionY)
        {
            float3 c = Beam(a, b), kd = Kd(a, b);
            return new float3(Math.Max(1e-4f, c.x - kd.x * directionY), Math.Max(1e-4f, c.y - kd.y * directionY), Math.Max(1e-4f, c.z - kd.z * directionY));
        }

        /// <summary>Share of an object's contrast against open water that is left after this many metres, per band. directionY is that of the unit vector from the eye to the object.</summary>
        public static float3 Contrast(float3 a, float3 b, float directionY, float metres) => Transmittance(ViewLoss(a, b, directionY), metres);

        /// <summary>Which way sunlight travels under a flat surface. Takes WaterGpuConstants.SunDirection.</summary>
        public static float3 SunInWater(float3 sunDirection)
        {
            float x = sunDirection.x / IoR, z = sunDirection.z / IoR;
            return new float3(x, -(float)Math.Sqrt(1f - x * x - z * z), z);
        }

        /// <summary>Henyey-Greenstein: share of scattered light per steradian at this angle to its old direction.</summary>
        public static float Phase(float g, float cosine) => (1f - g * g) / (12.5663706f * (float)Math.Pow(Math.Max(1e-4f, 1f + g * g - 2f * g * cosine), 1.5));

        /// <summary>
        /// The water's own glow: daylight the water sends to the eye along one line of sight, in units of daylight per steradian (lux gives cd/m2).
        /// An object seen through water looks like its own light times Transmittance(Beam), plus this. The background of open water is this with metres below 0.
        /// daylight = just under the surface, per level square metre. eyeDepth in metres. direction = unit vector from the eye. metres below 0 = no end.
        /// Light that scatters again spreads wider: that share is (b/c) squared, with forwardness 0.56. Both are fitted to a simulation that follows every bounce
        /// (tests/glow_sim.cpp), and are typically within 1.5 times of it. It leaves out shadows, moving light shafts and the bottom's own light.
        /// </summary>
        public static float3 Glow(float3 a, float3 b, float phaseG, float3 daylight, float3 sunDirection, float eyeDepth, float3 direction, float metres)
        {
            float3 sun = SunInWater(sunDirection), c = Beam(a, b), loss = ViewLoss(a, b, direction.y), left = Transmittance(Kd(a, b), Math.Max(0f, eyeDepth));
            float cosine = -(sun.x * direction.x + sun.y * direction.y + sun.z * direction.z), once = Phase(phaseG, cosine), again = Phase(0.56f, cosine);
            return new float3(Glow(b.x, c.x, once, again, daylight.x * left.x, loss.x, metres, sun.y), Glow(b.y, c.y, once, again, daylight.y * left.y, loss.y, metres, sun.y),
                Glow(b.z, c.z, once, again, daylight.z * left.z, loss.z, metres, sun.y));
        }
        static float Glow(float b, float c, float once, float again, float daylight, float loss, float metres, float sunY)
        {
            float share = b / Math.Max(1e-4f, c); share *= share;
            float path = metres < 0f ? 1f / loss : (float)(1.0 - Math.Exp(-loss * metres)) / loss;
            return b * (once * (1f - share) + again * share) * daylight * path / -sunY;
        }

        /// <summary>
        /// Added in version 6. How many times daylight has been scattered on its way down to this depth, on average, per band. The share that never was is exp(-this), and
        /// WaterGpuConstants.SunShare times that is the part that still throws a sharp shadow. The rest still throws a soft one: one scattering turns light by only a few degrees.
        /// For one ray towards the light: draw the number of scatterings n from a Poisson draw with this mean, turn the sun's ray by TurnCosine(ScatterG(phaseG, n), u), any angle around, and see
        /// whether something is in the way. Start 1 - SunShare of the rays from the sky, evenly by level area over the 48.6 degree window. Leave out only rays from behind the surface itself.
        /// In the water's glow no surface is there: keep every ray, those from below too, and see GlowTimes and GlowBehind.
        /// Fitted to tests/shadow_sim.cpp, which follows every bounce past a boat and a wreck: within 0.1 of the light on a level surface.
        /// </summary>
        public static float3 Scatterings(float3 a, float3 b, float3 sunDirection, float depth)
        {
            float3 c = Beam(a, b), kd = Kd(a, b); float slant = -1f / SunInWater(sunDirection).y, d = Math.Max(0f, depth);
            return new float3(Math.Max(0f, (c.x * slant - kd.x) * d), Math.Max(0f, (c.y * slant - kd.y) * d), Math.Max(0f, (c.z * slant - kd.z) * d));
        }

        /// <summary>
        /// Added in version 6. Forwardness of one straight ray that stands in for a path with this many scatterings. Many turns add up to one with forwardness g to the power of their number;
        /// 0.7 because a real path bends on its way and a ray doesn't; never below 0.42 because light that turned further has mostly been swallowed.
        /// </summary>
        public static float ScatterG(float phaseG, float times) => times <= 0f ? 1f : Math.Max(0.42f, (float)Math.Pow(phaseG, 0.7f * times));

        /// <summary>Added in version 6. Cosine of a random turn with forwardness g (Henyey-Greenstein), for a random number u from 0 to 1.</summary>
        public static float TurnCosine(float g, float u)
        {
            if (g > 0.9999f) return 1f; if (g < 1e-3f) return 2f * u - 1f;
            float s = (1f - g * g) / (1f - g + 2f * g * u); return Math.Min(1f, Math.Max(-1f, (1f + g * g - s * s) / (2f * g)));
        }

        /// <summary>
        /// Added in version 6. Which rays make shade in the water's glow. cosineToSun is that between the line of sight and the way to the sun under water: -dot(SunInWater, direction).
        /// A share GlowBehind of the rays goes on along the line of sight, turned by TurnCosine(phaseG, u). The others are the rays of Scatterings, with GlowTimes as the mean of the draw, because light
        /// that comes nearly straight from the sun to the eye has been scattered fewer times. Every ray counts the same, so one ray a pixel is right on average, and with nothing in the way Glow is unchanged.
        /// Under a boat, typically within 0.06 of the followed light in clear and 0.12 in murky New Jersey water, at worst 0.23 and 0.30. The misses are on the bright side.
        /// </summary>
        public static float GlowTimes(float times, float cosineToSun) => times * (1f - 0.7f * (float)Math.Pow(Math.Max(0f, cosineToSun), 12));
        /// <summary>Added in version 6. See GlowTimes. times is what Scatterings gives.</summary>
        public static float GlowBehind(float times, float cosineToSun) => 0.72f / (1f + times / 12f) * Math.Min(1f, 2f * (1f - cosineToSun));

        /// <summary>
        /// Added in version 6. Share of a light pattern made at the surface, such as the dancing light under waves, that is left on a level surface at this depth, for the sun's part of the light.
        /// size = metres from one bright line to the next. Fine patterns fade first. Within 0.11 of the same simulation up to 5 m in size, and too low for bigger ones below 12 m.
        /// </summary>
        public static float3 PatternLeft(float3 a, float3 b, float phaseG, float3 sunDirection, float depth, float size)
        {
            float3 m = Scatterings(a, b, sunDirection, depth); float path = Math.Max(0f, depth) / -SunInWater(sunDirection).y, q = 6.2831853f * (1f - phaseG) / (float)Math.Sqrt(phaseG) * path / Math.Max(1e-3f, size);
            float still = path * (q < 1e-3f ? 1f - 0.5f * q : (1f - (float)Math.Exp(-q)) / q);
            return new float3((float)Math.Exp(Math.Min(0f, b.x * still - m.x)), (float)Math.Exp(Math.Min(0f, b.y * still - m.y)), (float)Math.Exp(Math.Min(0f, b.z * still - m.z)));
        }

        /// <summary>Smooth step from surface to deep temperature. Width is the thickness of the changing layer.</summary>
        public static float TemperatureC(float depth, float surfaceC, float deepC, float thermoclineDepth, float thermoclineWidth)
            => surfaceC + (deepC - surfaceC) / (1f + (float)Math.Exp(-(depth - thermoclineDepth) / (thermoclineWidth * 0.35f)));
    }

    /// <summary>
    /// What DLSS 5 may change, per mask class. x = structure (fine detail), y = tone (broad colour and light), both 0..1.
    /// These are starting values from docs/06 section 5.2. Workstream 06 tunes them, but never above zero for the first three classes.
    /// </summary>
    public static class NeuralMaskPolicy
    {
        public static float2 For(NeuralMaskClass c) => c switch
        {
            NeuralMaskClass.WaterSurface => new float2(0.4f, 0.1f),
            NeuralMaskClass.WetFish => new float2(0.75f, 0.2f),
            NeuralMaskClass.FoliageTerrain => new float2(0.7f, 0.2f),
            NeuralMaskClass.BoatTackle => new float2(0.6f, 0.2f),
            NeuralMaskClass.Angler => new float2(0.3f, 0.1f),
            _ => new float2(0f, 0f), // Unassigned, ExcludeMfdHud, ExcludeLine
        };

        /// <summary>Tone is switched off for anything seen through water, whatever its class: water colour and lure colour are fishing information.</summary>
        public static float2 For(NeuralMaskClass c, float waterMetres)
        {
            float2 m = For(c);
            return waterMetres > 0f ? new float2(m.x, 0f) : m;
        }
    }
}
