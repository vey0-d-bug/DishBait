using System;
using Leviathan.Contracts;
using Leviathan.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Water
{
    /// <summary>
    /// The sea surface: wind waves that grow with wind and open water (JONSWAP), flattened by the 23 m deep bottom (TMA), on top of a long ocean swell from the southeast.
    /// Four tiles of 64 x 64 waves cover lengths from half a kilometre to 70 cm. Same seed, wind and time give the same waves on every PC.
    /// Each tile is worked out at a few moments a second with its speed, and joined by curves through both, so asking 240 times a second costs no extra transforms.
    /// </summary>
    public sealed class WaveField : ISurfaceField
    {
        public const int N = 64;
        const int Keys = 8, Fields = 6; // height, east, north, and how fast each changes
        const float G = SeaFormulas.Gravity;
        static readonly float[] Sizes = { 512, 131, 37, 11 };

        sealed class Tile
        {
            public float Size, Step; public float[] Kx = new float[N * N], Kz = new float[N * N], K = new float[N * N], W = new float[N * N], Re = new float[N * N], Im = new float[N * N], G1 = new float[N * N], G2 = new float[N * N];
            public long[] At = new long[Keys]; public float[][] Data = new float[Keys][];
        }
        readonly Tile[] tiles = new Tile[Sizes.Length]; readonly Bathymetry bed; readonly object gate = new object(); readonly float depth;
        readonly float[] surge = new float[17]; readonly float[] re = new float[N * N], im = new float[N * N];
        float2 wind = new float2(float.NaN, 0);

        /// <summary>Average height of the highest third of the waves, metres, in deep water.</summary>
        public float SignificantHeight { get; private set; }
        /// <summary>Steepness of the water surface, wave slopes squared and averaged. Cox and Munk 1954, which includes ripples too small for the tiles.</summary>
        public float SlopeVariance { get; private set; }

        public WaveField(uint seed, Bathymetry bed, float depth = WaterLayers.Depth)
        {
            this.bed = bed; this.depth = depth; var rng = new Rng(seed);
            for (int c = 0; c < tiles.Length; c++)
            {
                var t = tiles[c] = new Tile { Size = Sizes[c] }; float dk = 2 * Mathf.PI / Sizes[c], top = 0;
                // Each tile owns its own range of wave lengths, with at least four grid points to a wave.
                float lo = c == 0 ? 0 : High(c - 1), hi = High(c);
                for (int j = 0; j < N; j++) for (int i = 0; i < N; i++)
                    {
                        int id = j * N + i; float kx = (i < N / 2 ? i : i - N) * dk, kz = (j < N / 2 ? j : j - N) * dk, k = Mathf.Sqrt(kx * kx + kz * kz); t.G1[id] = rng.Gaussian(); t.G2[id] = rng.Gaussian();
                        if (k < 1e-5f || k < lo || k >= hi) continue;
                        t.Kx[id] = kx; t.Kz[id] = kz; t.K[id] = k; t.W[id] = (float)Math.Sqrt(G * k * Math.Tanh(k * depth)); top = Mathf.Max(top, t.W[id]);
                    }
                t.Step = 2 * Mathf.PI / top / 7f; for (int k = 0; k < Keys; k++) { t.At[k] = long.MinValue; t.Data[k] = new float[N * N * Fields]; }
            }
            SetWind(new float2(0, 0));
        }
        static float High(int c) => Mathf.PI * N / Sizes[c] * .5f;

        /// <summary>Tells the sea which wind has built it. Phases stay, so waves grow and turn without a jump you could see.</summary>
        public void SetWind(float2 w)
        {
            if (Math.Abs(w.x - wind.x) < .03f && Math.Abs(w.y - wind.y) < .03f) return;
            lock (gate)
            {
                wind = w; double m0 = 0; var sway = new double[surge.Length]; float u = Mathf.Sqrt(w.x * w.x + w.y * w.y);
                float dx = u > .01f ? w.x / u : 0, dz = u > .01f ? w.y / u : 1;
                // Open water upwind: under a kilometre when it blows off the beach, and the open Atlantic when it blows onshore.
                float open = Mathf.Lerp(Mathf.Log(1.2f), Mathf.Log(150f), Mathf.InverseLerp(.9f, -.5f, dx)), fetch = 1000f * Mathf.Exp(open);
                float U = Mathf.Max(1f, u), wp = 22f * Mathf.Pow(G * G / (U * fetch), 1f / 3f), alpha = .076f * Mathf.Pow(U * U / (fetch * G), .22f) * Mathf.Clamp01(u);
                wp = Mathf.Max(wp, .855f * G / U); // a sea that has grown up stops growing: Pierson and Moskowitz
                foreach (var t in tiles)
                {
                    float dk = 2 * Mathf.PI / t.Size;
                    for (int id = 0; id < N * N; id++)
                    {
                        float k = t.K[id]; if (k == 0) continue; float om = t.W[id], kh = Mathf.Min(20, k * depth), th = (float)Math.Tanh(kh), sh = (float)Math.Sinh(kh);
                        float along = (t.Kx[id] * dx + t.Kz[id] * dz) / k, r = Mathf.Exp(-(om - wp) * (om - wp) / (2 * (om <= wp ? .0049f : .0081f) * wp * wp));
                        float omh = om * Mathf.Sqrt(depth / G), limit = omh <= 1 ? .5f * omh * omh : omh < 2 ? 1 - .5f * (2 - omh) * (2 - omh) : 1; // Kitaigorodskii: shallow water carries less
                        float s = alpha * G * G / Mathf.Pow(om, 5) * Mathf.Exp(-1.25f * Mathf.Pow(wp / om, 4)) * Mathf.Pow(3.3f, r) * limit * (along > 0 ? 2 / Mathf.PI * along * along : 0);
                        s += Swell(om, (t.Kx[id] * SwellX + t.Kz[id] * SwellZ) / k);
                        float group = .5f * om / k * (1 + 2 * kh / Mathf.Max(1e-6f, 2 * sh * (float)Math.Cosh(kh))), e = s * group / k * dk * dk, a = Mathf.Sqrt(e); // S(w) to waves per grid cell
                        t.Re[id] = t.G1[id] * a; t.Im[id] = t.G2[id] * a; m0 += e;
                        for (int d = 0; d < sway.Length; d++) { float up = kh * (1 - d / (surge.Length - 1f)), c = (float)Math.Cosh(up) / sh; sway[d] += e * om * om * c * c; }
                    }
                }
                SignificantHeight = 4 * Mathf.Sqrt((float)m0); for (int d = 0; d < sway.Length; d++) surge[d] = Mathf.Sqrt((float)sway[d] * .5f); // per direction
                SlopeVariance = .003f + .00512f * u; foreach (var t in tiles) for (int k = 0; k < Keys; k++) t.At[k] = long.MinValue;
            }
        }

        // An 8 second swell, 60 cm high, running to the west-northwest. A common summer sea off Jersey; the numbers are an estimate.
        const float SwellHeight = .6f, SwellPeak = 2 * Mathf.PI / 8f, SwellX = -.90f, SwellZ = .436f;
        static float Swell(float om, float along)
        {
            if (along <= 0) return 0; const float width = .055f; float d = (om - SwellPeak) / width, spread = Mathf.Pow(along, 16) * 1.62f; // cos^16, whole = 1
            return SwellHeight * SwellHeight / 16f * Mathf.Exp(-.5f * d * d) / (width * 2.5066f) * spread;
        }

        /// <summary>Rms speed of the waves' sway per direction at this depth, m/s. Long waves reach the bottom, short ones don't.</summary>
        public float Surge(float below) { float x = Mathf.Clamp01(below / depth) * (surge.Length - 1); int i = Mathf.Min(surge.Length - 2, (int)x); return Mathf.Lerp(surge[i], surge[i + 1], x - i); }

        float[] Key(Tile t, long n)
        {
            int slot = (int)(((n % Keys) + Keys) % Keys);
            if (System.Threading.Volatile.Read(ref t.At[slot]) == n) return t.Data[slot];
            lock (gate)
            {
                if (t.At[slot] == n) return t.Data[slot];
                var o = t.Data[slot]; double time = n * (double)t.Step; t.At[slot] = long.MinValue;
                Pair(t, time, o, 0, 0); Pair(t, time, o, 1, 1); Pair(t, time, o, 2, 2);
                System.Threading.Volatile.Write(ref t.At[slot], n); return o;
            }
        }

        // What = 0: height. 1: east shift. 2: north shift. Writes the field at "what" and its rate of change at "what + 3".
        void Pair(Tile t, double time, float[] o, int what, int at)
        {
            for (int id = 0; id < N * N; id++)
            {
                if (t.K[id] == 0) { buf[id] = buf[N * N + id] = 0; continue; }
                double ph = -t.W[id] * time; ph -= Math.Floor(ph / (2 * Math.PI)) * 2 * Math.PI; float c = (float)Math.Cos(ph), s = (float)Math.Sin(ph), x = t.Re[id] * c - t.Im[id] * s, y = t.Re[id] * s + t.Im[id] * c;
                if (what > 0) { float q = (what == 1 ? t.Kx[id] : t.Kz[id]) / t.K[id] / Flat(t, id); (x, y) = (-y * q, x * q); } // i k/|k|: water moves in ellipses, flatter near a shallow bottom
                buf[id] = x; buf[N * N + id] = y;
            }
            // One transform carries two real fields, the shift as its real part and the speed as its imaginary part.
            for (int j = 0; j < N; j++) for (int i = 0; i < N; i++)
                {
                    int id = j * N + i, mi = ((N - j) & N - 1) * N + ((N - i) & N - 1);
                    // Hermitian halves of the two real fields: A = (z + conj z(-k)) / 2 and B = (d + conj d(-k)) / 2, with d = -i w z.
                    float zx = buf[id], zy = buf[N * N + id], mx = buf[mi], my = buf[N * N + mi], w = t.W[id], wm = t.W[mi];
                    float ax = (zx + mx) * .5f, ay = (zy - my) * .5f, bx = (w * zy + wm * my) * .5f, by = (-w * zx + wm * mx) * .5f;
                    re[id] = ax - by; im[id] = ay + bx; // A + iB
                }
            Fft2(re, im); for (int id = 0; id < N * N; id++) { o[id * Fields + at] = re[id]; o[id * Fields + at + 3] = im[id]; }
        }
        static float Flat(Tile t, int id) => t.W[id] * t.W[id] / (G * t.K[id]);
        readonly float[] buf = new float[N * N * 2];

        static readonly float[] Cos = new float[N / 2], Sin = new float[N / 2];
        static WaveField() { for (int i = 0; i < N / 2; i++) { Cos[i] = (float)Math.Cos(2 * Math.PI * i / N); Sin[i] = (float)Math.Sin(2 * Math.PI * i / N); } }

        static void Fft2(float[] re, float[] im)
        {
            Span<float> r = stackalloc float[N], m = stackalloc float[N];
            for (int j = 0; j < N; j++) Fft(re.AsSpan(j * N, N), im.AsSpan(j * N, N));
            for (int i = 0; i < N; i++) { for (int j = 0; j < N; j++) { r[j] = re[j * N + i]; m[j] = im[j * N + i]; } Fft(r, m); for (int j = 0; j < N; j++) { re[j * N + i] = r[j]; im[j * N + i] = m[j]; } }
        }

        static void Fft(Span<float> re, Span<float> im)
        {
            for (int i = 1, j = 0; i < N; i++) { int bit = N >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); } }
            for (int len = 2; len <= N; len <<= 1)
                for (int i = 0, step = N / len, half = len / 2; i < N; i += len)
                    for (int k = 0; k < half; k++)
                    {
                        int a = i + k, b = a + half; float c = Cos[k * step], s = Sin[k * step], tr = re[b] * c - im[b] * s, ti = re[b] * s + im[b] * c;
                        re[b] = re[a] - tr; im[b] = im[a] - ti; re[a] += tr; im[a] += ti;
                    }
        }

        [ThreadStatic] static Moment[] scratch;
        struct Moment { public float[] A, B; public float U, Dt, Scale; }

        // Height and sideways shift of the water that rests at (x, z), and how fast it moves.
        static void Move(ReadOnlySpan<Moment> now, float x, float z, out float3 shift, out float3 speed)
        {
            float sx = 0, sy = 0, sz = 0, vx = 0, vy = 0, vz = 0;
            for (int c = 0; c < now.Length; c++)
            {
                ref readonly var m = ref now[c]; float u = x * m.Scale, v = z * m.Scale, fu = MathF.Floor(u), fv = MathF.Floor(v); int i = (int)fu, j = (int)fv; u -= fu; v -= fv; const int M = N - 1;
                int p = ((j & M) * N + (i & M)) * Fields, q = ((j & M) * N + (i + 1 & M)) * Fields, r = ((j + 1 & M) * N + (i & M)) * Fields, s = ((j + 1 & M) * N + (i + 1 & M)) * Fields;
                float wp = (1 - u) * (1 - v), wq = u * (1 - v), wr = (1 - u) * v, ws = u * v, t = m.U, t2 = t * t, t3 = t2 * t;
                float h1 = 3 * t2 - 2 * t3, h0 = 1 - h1, g0 = (t3 - 2 * t2 + t) * m.Dt, g1 = (t3 - t2) * m.Dt, d1 = 6 * (t - t2) / m.Dt, e0 = 3 * t2 - 4 * t + 1, e1 = 3 * t2 - 2 * t;
                float[] A = m.A, B = m.B; float F(float[] a, int f) => a[p + f] * wp + a[q + f] * wq + a[r + f] * wr + a[s + f] * ws;
                float ay = F(A, 0), ax = F(A, 1), az = F(A, 2), aty = F(A, 3), atx = F(A, 4), atz = F(A, 5), by = F(B, 0), bx = F(B, 1), bz = F(B, 2), bty = F(B, 3), btx = F(B, 4), btz = F(B, 5);
                sy += ay * h0 + by * h1 + aty * g0 + bty * g1; sx += ax * h0 + bx * h1 + atx * g0 + btx * g1; sz += az * h0 + bz * h1 + atz * g0 + btz * g1;
                vy += (by - ay) * d1 + aty * e0 + bty * e1; vx += (bx - ax) * d1 + atx * e0 + btx * e1; vz += (bz - az) * d1 + atz * e0 + btz * e1;
            }
            shift = new float3(sx, sy, sz); speed = new float3(vx, vy, vz);
        }

        void At(double time, Span<Moment> now)
        {
            for (int c = 0; c < tiles.Length; c++) { var t = tiles[c]; double k = time / t.Step; long n = (long)Math.Floor(k); now[c] = new Moment { A = Key(t, n), B = Key(t, n + 1), U = (float)(k - n), Dt = t.Step, Scale = N / t.Size }; }
        }

        /// <summary>Waves break down to a bit over half the water depth on their way to the beach.</summary>
        float Shore(float x, float z) => SignificantHeight < .01f ? 1 : Mathf.Clamp01(.55f * bed.DepthAt(x, z) / SignificantHeight);

        public SurfaceSample Sample(float x, float z, double time)
        {
            var now = scratch ??= new Moment[4]; At(time, now); return Sample(now, x, z);
        }

        SurfaceSample Sample(ReadOnlySpan<Moment> now, float x, float z)
        {
            float k = Shore(x, z), px = x, pz = z; float3 s, v;
            for (int i = 0; i < 3; i++) { Move(now, px, pz, out s, out _); px = x - s.x * k; pz = z - s.z * k; }
            // The slope comes from three points evenly round this one, so it isn't shifted to one side.
            const float e = .13f, c30 = .8660254f * e, s30 = .5f * e; Move(now, px, pz, out s, out v); Move(now, px, pz + e, out var o, out _); Move(now, px + c30, pz - s30, out var a, out _); Move(now, px - c30, pz - s30, out var b, out _);
            float ax = 2 * c30 + (a.x - b.x) * k, ay = (a.y - b.y) * k, az = (a.z - b.z) * k, bx = (o.x - (a.x + b.x) * .5f) * k, by = (o.y - (a.y + b.y) * .5f) * k, bz = 1.5f * e + (o.z - (a.z + b.z) * .5f) * k;
            float nx = by * az - bz * ay, ny = bz * ax - bx * az, nz = bx * ay - by * ax, l = 1f / MathF.Sqrt(nx * nx + ny * ny + nz * nz);
            return new SurfaceSample { Height = s.y * k, Normal = new float3(nx * l, ny * l, nz * l), OrbitalVelocity = new float3(v.x * k, v.y * k, v.z * k) };
        }

        public static int TileCount => Sizes.Length;
        public static float TileSize(int tile) => Sizes[tile];
        /// <summary>
        /// Shift of every grid point of one tile at one moment, east, up, north, for the graphics card: N x N x 3 floats, rows running north. Add the four tiles up at the same resting point.
        /// Drawing the water from this is what makes the visible waves the same function as Sample.
        /// </summary>
        public void CopyTile(int tile, double time, Span<float> into)
        {
            var now = scratch ??= new Moment[4]; At(time, now); var one = new ReadOnlySpan<Moment>(now, tile, 1); float d = Sizes[tile] / N;
            for (int j = 0, o = 0; j < N; j++) for (int i = 0; i < N; i++) { Move(one, i * d, j * d, out var s, out _); into[o++] = s.x; into[o++] = s.y; into[o++] = s.z; }
        }
    }
}
