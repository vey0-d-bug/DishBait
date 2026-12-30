using System;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Electronics
{
    /// <summary>How sound travels in sea water and what comes back from it. Everything is worked out from temperature, salt, depth and bottom type.</summary>
    public static class SeaSound
    {
        /// <summary>The unit turns time into depth with this one speed, as real units do. Colder or fresher water therefore makes it read slightly deep.</summary>
        public const float UnitSpeed = 1500f;
        /// <summary>Acoustic impedance of sea water in MRayl.</summary>
        public const float WaterImpedance = 1.54f;

        /// <summary>Speed of sound, m/s. Mackenzie 1981.</summary>
        public static float Speed(float t, float s, float depth) =>
            (float)(1448.96 + 4.591 * t - 5.304e-2 * t * t + 2.374e-4 * t * t * t + 1.340 * (s - 35) + 1.630e-2 * depth + 1.675e-7 * depth * depth - 1.025e-2 * t * (s - 35) - 7.139e-13 * t * depth * depth * depth);

        /// <summary>Sound soaked up by the water, dB per metre one way. Francois and Garrison 1982, at pH 8.</summary>
        public static float AbsorptionDb(float kHz, float t, float s, float depth)
        {
            double f = kHz, z = depth, f2 = f * f, kelvin = 273 + t, c = 1412 + 3.21 * t + 1.19 * s + 0.0167 * z;
            double salt = Math.Max(0, s);
            double a1 = 8.86 / c * Math.Pow(10, 0.78 * 8 - 5), f1 = 2.8 * Math.Sqrt(salt / 35) * Math.Pow(10, 4 - 1245 / kelvin);
            double a2 = 21.44 * salt / c * (1 + 0.025 * t), p2 = 1 - 1.37e-4 * z + 6.2e-9 * z * z, r2 = 8.17 * Math.Pow(10, 8 - 1990 / kelvin) / (1 + 0.0018 * (salt - 35));
            double a3 = t <= 20 ? 4.937e-4 - 2.59e-5 * t + 9.11e-7 * t * t - 1.50e-8 * t * t * t : 3.964e-4 - 1.146e-5 * t + 1.45e-7 * t * t - 6.5e-10 * t * t * t;
            double p3 = 1 - 3.83e-5 * z + 4.9e-10 * z * z;
            double boric = f1 > 0 ? a1 * f1 * f2 / (f1 * f1 + f2) : 0;
            return (float)((boric + a2 * p2 * r2 * f2 / (r2 * r2 + f2) + a3 * p3 * f2) / 1000);
        }

        /// <summary>Share of the sound pressure thrown back where water meets a material.</summary>
        public static float Reflection(float impedance) => (impedance - WaterImpedance) / (impedance + WaterImpedance);

        /// <summary>
        /// Reflection and roughness of each bottom type, in the order of SubstrateId. The impedances are typical textbook values for the material. The roughness
        /// is our estimate, chosen so that hard and coarse bottoms give a longer tail. The mean of both is what makes soft and hard bottom look different.
        /// </summary>
        public static float4 Ground(SubstrateId id)
        {
            switch (id)
            {
                case SubstrateId.Silt: return Of(2.1f, 0.15f);
                case SubstrateId.Gravel: return Of(3.7f, 0.45f);
                case SubstrateId.Cobble: return Of(5.0f, 0.65f);
                case SubstrateId.Bedrock: return Of(9.0f, 0.50f);
                case SubstrateId.Timber: return Of(2.4f, 0.60f);
                case SubstrateId.DenseWeed: return Of(1.75f, 0.90f);
                case SubstrateId.ArtificialReef: return Of(20f, 0.45f);
                default: return Of(3.1f, 0.22f); // sand
            }
        }
        static float4 Of(float impedance, float rough) => new float4(Reflection(impedance), rough, 0, 0);

        /// <summary>
        /// Share of sound sent straight back by a cubic metre of water, linear. Three causes: drifting plankton and silt, the sharp change of temperature in a
        /// thermocline together with the life that gathers on it, and bubbles that wind stirs in under the surface. The three strengths are estimates to be tuned by eye.
        /// </summary>
        public static float WaterEcho(float turbidityNtu, float tempChangePerMetre, float depth, float wind)
        {
            double drift = 1.2e-8 * (0.5 + 0.5 * Math.Max(0, turbidityNtu));
            double layer = 3e-6 * tempChangePerMetre * tempChangePerMetre;
            double bubbles = 2e-4 * Math.Pow(Math.Max(0, wind) / 10, 3) * Math.Exp(-Math.Max(0, depth) / 0.6);
            return (float)(drift + layer + bubbles);
        }
    }
}
