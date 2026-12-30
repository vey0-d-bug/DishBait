using System;
using Unity.Mathematics;

namespace Leviathan.Water
{
    /// <summary>
    /// Swirls of many sizes that never squeeze the water together (Fung and others 1992, "kinematic simulation"). Neighbouring points move alike, which is what draws scent
    /// out into strands instead of a round cloud. The same seed gives the same swirls on every PC. Each direction has a root-mean-square speed of 1; the caller scales it.
    /// </summary>
    public sealed class Turbulence
    {
        readonly int n; readonly float[] kx, ky, kz, ax, ay, az, bx, by, bz, w;

        public Turbulence(uint seed, float smallest = .35f, float largest = 9f, int modes = 20)
        {
            n = modes; kx = new float[n]; ky = new float[n]; kz = new float[n]; ax = new float[n]; ay = new float[n]; az = new float[n]; bx = new float[n]; by = new float[n]; bz = new float[n]; w = new float[n];
            var rng = new Core.Rng(seed); double sum = 0; var amp = new double[n];
            // Energy per swirl size falls as k^-5/3 (Kolmogorov). On a geometric ladder each step holds k^-2/3 of it.
            for (int i = 0; i < n; i++) { double k = 2 * Math.PI / largest * Math.Pow(largest / smallest, i / (n - 1.0)); amp[i] = Math.Pow(k, -2.0 / 3); sum += amp[i]; }
            for (int i = 0; i < n; i++)
            {
                double k = 2 * Math.PI / largest * Math.Pow(largest / smallest, i / (n - 1.0)), a = Math.Sqrt(3 * amp[i] / sum); // two waves of mean square a^2/2 each, over three directions
                Direction(rng, out double x, out double y, out double z); kx[i] = (float)(k * x); ky[i] = (float)(k * y); kz[i] = (float)(k * z);
                Across(rng, x, y, z, a, out ax[i], out ay[i], out az[i]); Across(rng, x, y, z, a, out bx[i], out by[i], out bz[i]);
                w[i] = (float)(.5 * k * Math.Sqrt(3 * amp[i] / sum)); // small swirls turn over faster
            }
        }

        static void Direction(Core.Rng r, out double x, out double y, out double z) { y = 2 * r.Value - 1; double a = 2 * Math.PI * r.Value, s = Math.Sqrt(Math.Max(0, 1 - y * y)); x = s * Math.Cos(a); z = s * Math.Sin(a); }
        static void Across(Core.Rng r, double x, double y, double z, double size, out float ox, out float oy, out float oz)
        {
            double cx, cy, cz, l; do { Direction(r, out double p, out double q, out double s); cx = y * s - z * q; cy = z * p - x * s; cz = x * q - y * p; l = Math.Sqrt(cx * cx + cy * cy + cz * cz); } while (l < .05);
            ox = (float)(cx / l * size); oy = (float)(cy / l * size); oz = (float)(cz / l * size);
        }

        /// <summary>age = metres of swirling done so far, that is, seconds times the local speed of the swirls.</summary>
        public float3 At(float3 p, float age)
        {
            float x = 0, y = 0, z = 0;
            for (int i = 0; i < n; i++)
            {
                float a = kx[i] * p.x + ky[i] * p.y + kz[i] * p.z + w[i] * age, c = MathF.Cos(a), s = MathF.Sin(a);
                x += ax[i] * c + bx[i] * s; y += ay[i] * c + by[i] * s; z += az[i] * c + bz[i] * s;
            }
            return new float3(x, y, z);
        }
    }
}
