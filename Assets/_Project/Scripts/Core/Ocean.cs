using System;
using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>
    /// Deterministic multi-cascade FFT sea (JONSWAP spectrum) that runs without a GPU. Seed, wind and time fix every wave,
    /// so the server and all clients compute the same swell from the clock they share.
    /// </summary>
    public sealed class OceanFft
    {
        public const int N = 64;
        sealed class Cascade { public float Size; public float[] HRe = new float[N * N], HIm = new float[N * N], W = new float[N * N], Kx = new float[N * N], Kz = new float[N * N]; public float[] Y = new float[N * N], Dx = new float[N * N], Dz = new float[N * N]; }
        readonly Cascade[] cascades; readonly float choppiness;
        public readonly float WindSpeed, WindDirection; public readonly uint Seed;
        public double Time { get; private set; } = double.NaN;
        public float SignificantHeight { get; private set; }

        public OceanFft(uint seed, float windSpeed, float windDirection, float fetchKm = 60f, float chop = 1.1f, params float[] sizes)
        {
            Seed = seed; WindSpeed = windSpeed; WindDirection = windDirection; choppiness = chop;
            if (sizes.Length == 0) sizes = new[] { 256f, 61f, 17f };
            cascades = new Cascade[sizes.Length]; var rng = new Rng(seed); double m0 = 0;
            float U = Mathf.Max(0.5f, windSpeed), F = fetchKm * 1000f, g = 9.81f;
            float wp = 22f * Mathf.Pow(g * g / (U * F), 1f / 3f), alpha = 0.076f * Mathf.Pow(U * U / (F * g), 0.22f);
            float dirX = Mathf.Sin(windDirection * Mathf.Deg2Rad), dirZ = Mathf.Cos(windDirection * Mathf.Deg2Rad);
            for (int c = 0; c < sizes.Length; c++)
            {
                var k = cascades[c] = new Cascade { Size = sizes[c] }; float dk = 2f * Mathf.PI / sizes[c];
                // Each band owns its own range of wave numbers, so energy is not counted twice.
                float lo = c == 0 ? 0 : Mathf.PI * N / sizes[c - 1] * 0.7f, hi = c == sizes.Length - 1 ? float.MaxValue : Mathf.PI * N / sizes[c] * 0.7f;
                for (int j = 0; j < N; j++)
                    for (int i = 0; i < N; i++)
                    {
                        int id = j * N + i; float kx = (i < N / 2 ? i : i - N) * dk, kz = (j < N / 2 ? j : j - N) * dk, len = Mathf.Sqrt(kx * kx + kz * kz);
                        float g1 = rng.Gaussian(), g2 = rng.Gaussian(); k.Kx[id] = kx; k.Kz[id] = kz;
                        if (len < 1e-5f || len < lo || len >= hi || i == N / 2 || j == N / 2) continue;
                        float w = Mathf.Sqrt(g * len), sigma = w <= wp ? 0.07f : 0.09f, r = Mathf.Exp(-(w - wp) * (w - wp) / (2 * sigma * sigma * wp * wp));
                        float s = alpha * g * g / Mathf.Pow(w, 5) * Mathf.Exp(-1.25f * Mathf.Pow(wp / w, 4)) * Mathf.Pow(3.3f, r);
                        float cos = (kx * dirX + kz * dirZ) / len, spread = cos > 0 ? 2f / Mathf.PI * cos * cos : 0;
                        float sk = s * spread * (g / (2f * w)) / len * dk * dk; // S(w) to S(k) per cell
                        float a = Mathf.Sqrt(Mathf.Max(0, sk) * 0.5f);
                        k.HRe[id] = g1 * a; k.HIm[id] = g2 * a; k.W[id] = w; m0 += sk;
                    }
            }
            SignificantHeight = 4f * Mathf.Sqrt((float)m0);
        }

        readonly float[] ar = new float[N * N], ai = new float[N * N], br = new float[N * N], bi = new float[N * N];

        public void Evaluate(double time)
        {
            if (time == Time) return; Time = time;
            foreach (var c in cascades)
            {
                // The real part of the transform of one-sided waves is the surface. Y and Dx share one FFT, Dz uses the second.
                for (int id = 0; id < N * N; id++)
                {
                    double ph = -c.W[id] * time; ph -= Math.Floor(ph / (2 * Math.PI)) * 2 * Math.PI;
                    float cs = (float)Math.Cos(ph), sn = (float)Math.Sin(ph), re = c.HRe[id] * cs - c.HIm[id] * sn, im = c.HRe[id] * sn + c.HIm[id] * cs;
                    ar[id] = re; ai[id] = im;
                }
                RealPart(c.Y);
                Displace(c, c.Kx, c.Dx); Displace(c, c.Kz, c.Dz);
            }
        }

        void Displace(Cascade c, float[] axis, float[] into)
        {
            double time = Time;
            for (int id = 0; id < N * N; id++)
            {
                float len = Mathf.Sqrt(c.Kx[id] * c.Kx[id] + c.Kz[id] * c.Kz[id]);
                if (len < 1e-5f) { ar[id] = ai[id] = 0; continue; }
                double ph = -c.W[id] * time; ph -= Math.Floor(ph / (2 * Math.PI)) * 2 * Math.PI;
                float cs = (float)Math.Cos(ph), sn = (float)Math.Sin(ph), re = c.HRe[id] * cs - c.HIm[id] * sn, im = c.HRe[id] * sn + c.HIm[id] * cs, q = axis[id] / len * choppiness;
                ar[id] = -im * q; ai[id] = re * q; // i * k/|k| * h
            }
            RealPart(into);
        }

        void RealPart(float[] into) { Fft2(ar, ai); Array.Copy(ar, into, N * N); }

        static void Fft2(float[] re, float[] im)
        {
            Span<float> r = stackalloc float[N], m = stackalloc float[N];
            for (int j = 0; j < N; j++) { for (int i = 0; i < N; i++) { r[i] = re[j * N + i]; m[i] = im[j * N + i]; } Fft(r, m); for (int i = 0; i < N; i++) { re[j * N + i] = r[i]; im[j * N + i] = m[i]; } }
            for (int i = 0; i < N; i++) { for (int j = 0; j < N; j++) { r[j] = re[j * N + i]; m[j] = im[j * N + i]; } Fft(r, m); for (int j = 0; j < N; j++) { re[j * N + i] = r[j]; im[j * N + i] = m[j]; } }
        }

        static void Fft(Span<float> re, Span<float> im)
        {
            for (int i = 1, j = 0; i < N; i++) { int bit = N >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); } }
            for (int len = 2; len <= N; len <<= 1)
            {
                float ang = 2 * Mathf.PI / len, wr = Mathf.Cos(ang), wi = Mathf.Sin(ang);
                for (int i = 0; i < N; i += len)
                {
                    float cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = a + len / 2; float tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - tr; im[b] = im[a] - ti; re[a] += tr; im[a] += ti; float nr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = nr;
                    }
                }
            }
        }

        static float Sample(float[] f, float size, float x, float z)
        {
            float u = x / size * N, v = z / size * N; int i = Mathf.FloorToInt(u), j = Mathf.FloorToInt(v); float fu = u - i, fv = v - j; int m = N - 1;
            float a = f[(j & m) * N + (i & m)], b = f[(j & m) * N + (i + 1 & m)], c = f[(j + 1 & m) * N + (i & m)], d = f[(j + 1 & m) * N + (i + 1 & m)];
            return Mathf.Lerp(Mathf.Lerp(a, b, fu), Mathf.Lerp(c, d, fu), fv);
        }

        public Vector3 DisplacementAt(float x, float z) { Vector3 s = Vector3.zero; foreach (var c in cascades) s += new Vector3(Sample(c.Dx, c.Size, x, z), Sample(c.Y, c.Size, x, z), Sample(c.Dz, c.Size, x, z)); return s; }

        /// <summary>Surface height at a world point. Undoes the sideways motion of the crests by fixed-point search.</summary>
        public float HeightAt(float x, float z)
        {
            float px = x, pz = z; Vector3 d = default;
            for (int i = 0; i < 4; i++) { d = DisplacementAt(px, pz); px = x - d.x; pz = z - d.z; }
            return DisplacementAt(px, pz).y;
        }
    }

    /// <summary>Rigid boat held up by many hull points, each pushed by the water above it.</summary>
    public sealed class BoatBody
    {
        public Vector3 Pos, Vel, AngVel; public Quaternion Rot = Quaternion.identity;
        public readonly float Mass, Length, Beam, Draft; public float Throttle, Steer;
        public float MaxThrust;
        readonly Vector3[] hull; readonly Vector3 inertia; readonly float pointArea;
        public int HullPoints => hull.Length; public float SubmergedShare { get; private set; }

        public BoatBody(float mass, float length, float beam, float maxThrust, int nx = 4, int nz = 7)
        {
            Mass = mass; Length = length; Beam = beam; MaxThrust = maxThrust;
            Draft = mass / (1025f * length * beam * 0.72f); hull = new Vector3[nx * nz];
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
                {
                    float z = (j + 0.5f) / nz - 0.5f, taper = 1f - Mathf.Pow(Mathf.Max(0, z * 2f), 2.2f) * 0.7f;
                    hull[j * nx + i] = new Vector3(((i + 0.5f) / nx - 0.5f) * beam * taper, -Draft, z * length);
                }
            pointArea = length * beam * 0.72f / hull.Length;
            inertia = new Vector3(mass / 12f * (length * length * 0.8f + 1.5f), mass / 12f * (length * length + beam * beam), mass / 12f * (beam * beam * 1.4f + 1.5f));
        }

        public void Step(float dt, Func<float, float, float> water)
        {
            int n = Mathf.Clamp(Mathf.CeilToInt(dt * 120f), 1, 60); float h = dt / n;
            for (int s = 0; s < n; s++) Sub(h, water);
        }

        void Sub(float dt, Func<float, float, float> water)
        {
            Vector3 force = Vector3.down * (Mass * 9.81f), torque = Vector3.zero; int wet = 0; float share = 1f / hull.Length;
            foreach (var p in hull)
            {
                Vector3 r = Rot * p, w = Pos + r; float depth = water(w.x, w.z) - w.y; if (depth <= 0) continue; wet++;
                Vector3 v = Vel + Vector3.Cross(AngVel, r);
                float lift = 1025f * 9.81f * pointArea * Mathf.Min(depth, 1.6f) - v.y * Mass * share * 3.2f;
                Vector3 f = Vector3.up * lift; force += f; torque += Vector3.Cross(r, f);
            }
            SubmergedShare = wet * share;
            Vector3 fwd = Rot * Vector3.forward, right = Rot * Vector3.right; fwd.y = 0; right.y = 0; fwd.Normalize(); right.Normalize();
            float vf = Vector3.Dot(Vel, fwd), vr = Vector3.Dot(Vel, right);
            if (SubmergedShare > 0.05f)
            {
                force += fwd * (Throttle * MaxThrust - vf * Mathf.Abs(vf) * MaxThrust / 160f - vf * Mass * 0.06f) - right * (vr * Mass * 1.4f);
                torque += Vector3.up * (Steer * (0.35f + Mathf.Min(1f, Mathf.Abs(vf) / 6f)) * inertia.y * 0.9f);
            }
            Vector3 local = Quaternion.Inverse(Rot) * torque, lw = Quaternion.Inverse(Rot) * AngVel;
            lw += new Vector3(local.x / inertia.x, local.y / inertia.y, local.z / inertia.z) * dt;
            lw = new Vector3(lw.x * Mathf.Exp(-1.1f * dt), lw.y * Mathf.Exp(-1.6f * dt), lw.z * Mathf.Exp(-1.3f * dt));
            Vel += force / Mass * dt; Pos += Vel * dt; AngVel = Rot * lw;
            float a = AngVel.magnitude; if (a > 1e-6f) Rot = (Quaternion.AngleAxis(a * dt * Mathf.Rad2Deg, AngVel / a) * Rot).normalized;
        }
    }
}
