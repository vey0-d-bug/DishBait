using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.FishSim
{
    /// <summary>
    /// The four distance senses. Each turns what physically reaches the fish into a ratio: signal divided by what this fish can just notice.
    /// At 1 it barely notices, below 1 it knows nothing. No function here knows about players, casts, lure names or chance.
    /// </summary>
    public static class Senses
    {
        // ---- sight -------------------------------------------------------------------------------------------------

        /// <summary>How strongly a cone with its peak at this wavelength answers to light of another wavelength (Govardovskii 2000, vitamin A1 pigment, main band).</summary>
        public static float Cone(float peakNm, float nm)
        {
            float x = peakNm / nm, a = 0.8795f + 0.0459f * math.exp(-(peakNm - 300f) * (peakNm - 300f) / 11940f);
            float alpha = 1f / (math.exp(69.7f * (a - x)) + math.exp(28f * (0.922f - x)) + math.exp(-14.9f * (1.104f - x)) + 0.674f);
            float b1 = 189f + 0.315f * peakNm, b2 = -40.5f + 0.195f * peakNm, d = (nm - b1) / b2;
            return alpha + 0.26f * math.exp(-d * d);
        }
        /// <summary>A cone's answer to the three light bands of the contracts, 620, 530 and 450 nm. The three add up to 1.</summary>
        public static float3 ConeBands(float peakNm) { var b = new float3(Cone(peakNm, 620), Cone(peakNm, 530), Cone(peakNm, 450)); return b / (b.x + b.y + b.z); }

        public struct Light { public float3 AtSurface; public float3 Kd, Beam; }

        /// <summary>Contrast this fish needs for something large, against a background this bright (cd/m2).</summary>
        public static float NeededContrast(FishSpecies s, float background)
        {
            float half = s.HalfLight; if (s.HalfLightNight > 0f) half *= math.pow(s.HalfLightNight / s.HalfLight, math.saturate(-math.log10(math.max(1e-9f, background)) * 0.5f)); // it changes over between 1 and 0.01 cd/m2, dusk [E]
            return s.BestContrast * (1f + math.sqrt(half / math.max(1e-9f, background)));
        }

        /// <summary>Share of a contrast that is left because the thing is small. Below a critical size light is summed over an area (Ricco's law).</summary>
        public static float SizeShare(FishSpecies s, float diameter, float metres)
        {
            float critical = 3f / s.Acuity * (math.PI / 180f / 60f), angle = diameter / math.max(0.01f, metres), k = angle / critical;
            return k >= 1f ? 1f : k * k;
        }

        public struct Seen { public float Ratio, LineRatio, Metres, Background; public bool Blocked; }

        /// <summary>
        /// Contrast of an object under water against what lies behind it, in the two colour channels of this eye. Everything about light comes from the water workstream:
        /// how much survives the path (o), how much daylight reaches the object (o) and the water's own glow (the shared formulas).
        /// </summary>
        public static Seen Sight(FishSpecies s, float3 eye, float3 target, in OpticalSample o, in WaterGpuConstants w, float bottomY, float3 bottomReflect,
            float area, float3 reflect, float flash, float lineMm, float lineVisibility, bool moving)
        {
            var r = default(Seen); float3 to = target - eye; r.Metres = math.length(to);
            float t = math.max(o.Transmittance.x, math.max(o.Transmittance.y, o.Transmittance.z));
            if (t <= 0f) { r.Blocked = true; return r; }
            float3 dir = to / math.max(1e-4f, r.Metres), kd = WaterFormulas.Kd(w.AbsorptionPerMetre, w.ScatteringPerMetre), beam = WaterFormulas.Beam(w.AbsorptionPerMetre, w.ScatteringPerMetre);
            float3 down = o.DownwellingLux, surface = down / WaterFormulas.Transmittance(kd, math.max(0f, -target.y));
            // The object: its own colour lit by the daylight that gets there, dimmed on the way, plus the glow of the water in between.
            // From below you see its shaded side, from above its lit one, and no solid thing is evenly lit, so it has a lighter and a darker part [E].
            float lit = dir.y > 0 ? math.lerp(0.35f, 0.08f, dir.y) : math.lerp(0.35f, 1f, -dir.y); float3 between = WaterFormulas.Glow(w.AbsorptionPerMetre, w.ScatteringPerMetre, w.PhaseG, surface, w.SunDirection, -eye.y, dir, r.Metres), full = down / math.PI * o.Transmittance;
            float3 light = full * (reflect * lit * 1.5f + flash * 1.5f) + between, dark = full * (reflect * lit * 0.5f) + between;
            // Behind it: open water, or the bottom when the line of sight runs into it.
            float3 behind; float hit = dir.y < -1e-3f ? math.max(r.Metres, (bottomY - eye.y) / dir.y) : -1f;
            if (hit > 0f && hit < 60f) behind = surface * WaterFormulas.Transmittance(kd, math.max(0f, -bottomY)) * bottomReflect / math.PI * WaterFormulas.Transmittance(beam, hit) + WaterFormulas.Glow(w.AbsorptionPerMetre, w.ScatteringPerMetre, w.PhaseG, surface, w.SunDirection, -eye.y, dir, hit);
            else behind = WaterFormulas.Glow(w.AbsorptionPerMetre, w.ScatteringPerMetre, w.PhaseG, surface, w.SunDirection, -eye.y, dir, -1f);
            float best = 0;
            for (int c = 0; c < 2; c++) { float3 k = c == 0 ? s.BandsA : s.BandsB; float b = math.max(1e-12f, math.dot(behind, k)); best = math.max(best, math.max(math.abs(math.dot(light, k) - b), math.abs(math.dot(dark, k) - b)) / b * (c == 0 ? s.ConeWeight.x : s.ConeWeight.y)); }
            r.Background = behind.x + behind.y + behind.z;
            float need = NeededContrast(s, r.Background), size = SizeShare(s, 2f * math.sqrt(math.max(0f, area) / math.PI), r.Metres);
            r.Ratio = best * size / need * (moving ? 1f : 0.5f); // a still thing is about twice as hard to notice [E]
            // The line is long and thin: only its thickness is below what the eye resolves, and eyes find long lines far thinner than single points [E].
            float thin = math.min(1f, lineMm * 0.001f / math.max(0.05f, r.Metres) / (1f / s.Acuity * (math.PI / 180f / 60f) * 0.1f));
            r.LineRatio = lineVisibility * o.ContrastRatio * thin / need;
            return r;
        }

        /// <summary>A dark shape above, a boat or a person, against the bright surface.</summary>
        public static float Silhouette(FishSpecies s, in OpticalSample o, float metres, float area, bool aboveWater)
        {
            if (aboveWater && o.InsideSnellsWindow == 0) return 0f;
            float bright = (o.DownwellingLux.x + o.DownwellingLux.y + o.DownwellingLux.z) / math.PI;
            return o.ContrastRatio * (1f - 0.7f * o.SurfaceRippleFactor) * SizeShare(s, 2f * math.sqrt(area / math.PI), metres) / NeededContrast(s, bright * math.max(o.Transmittance.y, 0f));
        }

        /// <summary>How suddenly a shape comes: how fast it grows in the eye, plus how fast it sweeps across, less for something that looks small. rad/s. It is taken over the ground, because a fish knows its own movement.</summary>
        public static float Suddenness(float3 to, float3 velocity, float size)
        {
            float r = math.max(0.3f, math.length(to)); float3 dir = to / r; float along = math.dot(velocity, dir);
            return math.max(0f, -along) * size / (r * r) + math.length(velocity - dir * along) / r * math.min(1f, size / r);
        }

        /// <summary>Share of light the bottom sends back, 620, 530 and 450 nm. Silt, sand and gravel as drawn, the rest [E]</summary>
        public static float3 BottomColour(SubstrateId b) => b switch
        {
            SubstrateId.Silt => new float3(0.112f, 0.101f, 0.077f), SubstrateId.Sand => new float3(0.206f, 0.189f, 0.151f), SubstrateId.Gravel => new float3(0.213f, 0.191f, 0.152f), // average colours of the drawn Jersey bottom, docs/SEAFLOOR.md [M]
            SubstrateId.DenseWeed => new float3(0.05f, 0.08f, 0.03f), SubstrateId.ArtificialReef => new float3(0.10f, 0.08f, 0.06f), _ => new float3(0.16f, 0.15f, 0.13f)
        };

        // ---- hearing -----------------------------------------------------------------------------------------------

        const float Density = 1025f, SoundSpeed = 1500f;

        /// <summary>Quietest water movement this ear notices at a frequency, m/s2.</summary>
        public static float HearingThreshold(FishSpecies s, float hz)
        {
            if (hz <= s.HearFlatTo) return s.HearAccel;
            float octaves = math.log2(hz / s.HearFlatTo), top = math.log2(s.HearTop / s.HearFlatTo);
            return s.HearAccel * math.pow(10f, 40f * octaves / top / 20f); // 40 dB worse at the top of its range [R, read off the curve]
        }

        /// <summary>
        /// Loudness as a ratio to the threshold. A fish without a bladder doesn't hear pressure, only the water moving to and fro; one with a bladder hears both.
        /// Close to the source that movement is far stronger than the pressure alone suggests; the (kr) term is that near field.
        /// </summary>
        public static float Hearing(FishSpecies s, in AcousticImpulseEvent e, float metres, float windSpeed)
        {
            float r = math.max(0.3f, metres), p = math.pow(10f, e.SplDb / 20f) * 1e-6f / r; // Pa
            float lo = math.max(1f, e.FreqHzBand.x), hi = math.max(lo * 1.01f, e.FreqHzBand.y), sum = 0; const int N = 8;
            float noise = math.pow(10f, (72f + 1.2f * windSpeed) / 20f) * 1e-6f; // sea noise near 100 Hz in the band an ear sums over [E]
            for (int i = 0; i < N; i++)
            {   // The sound's energy is spread evenly over its band.
                float f = lo + (hi - lo) * (i + 0.5f) / N, k = 2f * math.PI * f / SoundSpeed, a = p / (Density * r) * math.sqrt(1f + k * r * k * r);
                float q = 2f * math.PI * f * noise / (Density * SoundSpeed), need = HearingThreshold(s, f); need = math.sqrt(need * need + q * q);
                float loud = a * a / (need * need); if (s.HearPascal > 0f) { float least = s.HearPascal * HearingThreshold(s, f) / s.HearAccel; loud = math.max(loud, p * p / (least * least + noise * noise)); } // whichever way it hears better
                sum += loud / N;
            }
            return math.sqrt(sum * math.saturate(math.max(0.01f, e.DurationSeconds) / 0.1f));
        }

        // ---- lateral line ------------------------------------------------------------------------------------------

        /// <summary>Water pushed aside by a moving or wobbling body. It fades with the cube of the distance, so this sense ends at about a body length.</summary>
        public static float LateralLine(FishSpecies s, float volume, float speed, float wobbleHz, float wobbleSize, float metres, float turbulence, float ownSpeed)
        {
            float radius = math.pow(3f * volume / (4f * math.PI), 1f / 3f), r = math.max(metres, radius * 1.05f), near = radius * radius * radius / (2f * r * r * r);
            float swing = 2f * math.PI * wobbleHz * wobbleSize, u = math.sqrt(speed * speed + swing * swing) * near, a = 2f * math.PI * wobbleHz * swing * near;
            float hidden = 1e-3f * turbulence + 3e-4f * ownSpeed, skin = math.sqrt(s.SkinFlow * s.SkinFlow + hidden * hidden), canal = s.CanalAccel * (1f + 0.1f * hidden / s.SkinFlow); // drowned by eddies and by its own swimming [E]
            return math.max(u / skin, a / canal);
        }

        /// <summary>Does it know which way the water runs? Its side line feels it, and in the light it sees the bottom go by. A smooth dogfish without either loses a scent trail [M] Gardiner 2007.</summary>
        public static bool KnowsCurrent(FishSpecies s, float3 flow, float light, float offBottom) => math.length(flow) > 100f * s.SkinFlow || offBottom < 3f && NeededContrast(s, light * 0.25f / math.PI) < 0.3f; // [E]

        // ---- smell -------------------------------------------------------------------------------------------------

        /// <summary>Weakest scent it follows. Hunger sharpens it about three thousand times in sablefish, evenly on a log scale.</summary>
        public static float SmellThreshold(FishSpecies s, float hunger) => math.exp(math.lerp(math.log(s.SmellFed), math.log(s.SmellStarved), math.saturate(hunger)));
        public static bool IsFood(CompoundProfile c) => c == CompoundProfile.CutFish || c == CompoundProfile.Squid || c == CompoundProfile.LiveBait || c == CompoundProfile.Chum || c == CompoundProfile.ScentedPlastic;
    }
}
