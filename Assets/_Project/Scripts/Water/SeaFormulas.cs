using System;

namespace Leviathan.Water
{
    /// <summary>Published formulas for sea water. Everything here is a plain function of its inputs.</summary>
    public static class SeaFormulas
    {
        public const float Gravity = 9.81f, Karman = .4f;
        /// <summary>Roughness length of sand with wave ripples, metres. Gives a drag of about 0.003 in 23 m of water, the usual value on the shelf.</summary>
        public const float BedRoughness = .005f;

        /// <summary>Drag of the bottom on the depth-averaged current, from the log law.</summary>
        public static float BedDrag(float depth) { float l = Karman / (MathF.Log(Math.Max(.2f, depth) / BedRoughness) - 1f); return l * l; }

        /// <summary>Speed at a height above the bottom as a multiple of the depth average (log law).</summary>
        public static float Profile(float above, float depth) => above <= BedRoughness ? 0f : MathF.Log(Math.Min(above, depth) / BedRoughness) / (MathF.Log(Math.Max(.2f, depth) / BedRoughness) - 1f);

        /// <summary>Turbulent speed per direction in open flow, as a multiple of the depth-averaged speed. Nezu and Nakagawa 1993.</summary>
        public static float OpenTurbulence(float above, float depth) => 1.785f * MathF.Sqrt(BedDrag(depth)) * MathF.Exp(-Math.Clamp(above / Math.Max(.2f, depth), 0, 1));

        /// <summary>Oxygen that sea water holds in contact with air, mg/l. Garcia and Gordon 1992, Benson and Krause constants, at one atmosphere.</summary>
        public static float OxygenSaturation(float tempC, float salinity)
        {
            double t = Math.Log((298.15 - tempC) / (273.15 + tempC));
            double c = 5.80871 + t * (3.20291 + t * (4.17887 + t * (5.10006 + t * (-9.86643e-2 + t * 3.80369))));
            c += salinity * (-7.01577e-3 + t * (-7.70028e-3 + t * (-1.13864e-2 + t * -9.51519e-3))) - 2.75915e-7 * salinity * salinity;
            return (float)(Math.Exp(c) * 1.025 * 31.998e-3); // micromol/kg to mg/l
        }

        /// <summary>Speed of sound, m/s. Medwin 1975.</summary>
        public static float SoundSpeed(float t, float salinity, float depth) => 1449.2f + 4.6f * t - .055f * t * t + .00029f * t * t * t + (1.34f - .01f * t) * (salinity - 35f) + .016f * depth;

        /// <summary>Sound soaked up by sea water, dB per kilometre. Ainslie and McColm 1998, at pH 8.</summary>
        public static float SoundAbsorption(float hz, float t, float salinity, float depth)
        {
            double f = hz / 1000.0, f1 = .78 * Math.Sqrt(salinity / 35) * Math.Exp(t / 26), f2 = 42 * Math.Exp(t / 17), z = depth / 1000.0, f2q = f * f;
            return (float)(.106 * f1 * f2q / (f1 * f1 + f2q) + .52 * (1 + t / 43) * (salinity / 35) * f2 * f2q / (f2 * f2 + f2q) * Math.Exp(-z / 6) + .00049 * f2q * Math.Exp(-(t / 27 + z / 17)));
        }

        /// <summary>
        /// Loudness lost on the way, dB. Sound spreads as a ball until it fills the water from top to bottom, and as a flat ring from there on.
        /// Subtract it from AcousticImpulseEvent.SplDb. Below about 750 / depth Hz shallow water carries sound worse than this says.
        /// </summary>
        public static float SoundLoss(float metres, float hz, float t, float salinity, float waterDepth)
        {
            float r = Math.Max(1f, metres), ball = Math.Min(r, Math.Max(1f, waterDepth));
            return 20f * MathF.Log10(ball) + 10f * MathF.Log10(r / ball) + SoundAbsorption(hz, t, salinity, waterDepth * .5f) * r / 1000f;
        }

        /// <summary>Wave number for a wave of this angular frequency in water of this depth. Solves w^2 = g k tanh(k h).</summary>
        public static float WaveNumber(float w, float depth)
        {
            double k = w * w / Gravity; k = k / Math.Sqrt(Math.Tanh(k * depth));
            for (int i = 0; i < 6; i++) { double th = Math.Tanh(k * depth); k -= (Gravity * k * th - w * w) / (Gravity * (th + k * depth * (1 - th * th))); }
            return (float)k;
        }
    }
}
