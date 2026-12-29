using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

/// <summary>
/// Turbulent water in a box, by the lattice Boltzmann method: 19 directions, recursive regularised collisions, swirls below the grid by Smagorinsky.
/// Walls lie between cells, so steel a few centimetres thick still stops the flow. Water enters at x = 1 with a given profile and leaves at the far end. The sides join up.
/// Lattice units: one cell, one step.
/// </summary>
public sealed unsafe class Lattice : IDisposable
{
    // Opposite directions sit next to each other: 1-2, 3-4, and so on.
    public static readonly int[] Cx = { 0, 1, -1, 0, 0, 0, 0, 1, -1, 1, -1, 1, -1, 1, -1, 0, 0, 0, 0 }, Cy = { 0, 0, 0, 1, -1, 0, 0, 1, -1, -1, 1, 0, 0, 0, 0, 1, -1, 1, -1 }, Cz = { 0, 0, 0, 0, 0, 1, -1, 0, 0, 0, 0, 1, -1, -1, 1, 1, -1, -1, 1 };
    const float W0 = 1f / 3, W1 = 1f / 18, W2 = 1f / 36; static readonly int V = Vector<float>.Count;
    static int Opposite(int q) => q == 0 ? 0 : ((q - 1) ^ 1) + 1;
    /// <summary>The direction with up and down swapped, for the slippery lid.</summary>
    static readonly int[] Flip = new int[19];
    static Lattice() { for (int q = 0; q < 19; q++) for (int r = 0; r < 19; r++) if (Cx[r] == Cx[q] && Cy[r] == -Cy[q] && Cz[r] == Cz[q]) Flip[q] = r; }

    public readonly int Nx, Ny, Nz; readonly int sx, sxy; readonly long cells; float* a, b; readonly long[] shift = new long[19];
    /// <summary>Bit q set: the way in from the neighbour that direction q comes from is blocked. Bits 20 and 21: how many cells above the ground this is, 1 to 3. Bit 31: the cell is solid.</summary>
    readonly uint* Wall; public const uint Solid = 1u << 31;
    public bool IsSolid(int x, int y, int z) => (Wall[At(x, y, z)] & Solid) != 0;
    /// <summary>Marks the three cells above the ground. There the grid is too coarse for the swirls that carry speed down to the bottom, so they are replaced by the mixing length of the log law, 0.4 times the height.</summary>
    public void SetGround(int x, int y, int z, int above) => Wall[At(x, y, z)] |= (uint)above << 20;
    static readonly float[] Mixing = { Smagorinsky * Smagorinsky, .2f * .2f, .6f * .6f, .6f * .6f };
    public void SetWall(int x, int y, int z, uint bits) => Wall[At(x, y, z)] = bits;
    /// <summary>Time sums: three speeds, the sum of their squares, and swirling below the grid.</summary>
    readonly float* Sum; public int Samples { get; private set; }
    /// <summary>Speed of the incoming water by height cell and place across.</summary>
    public Func<int, int, long, (float u, float v, float w)> Inflow; public bool Lid = true;
    /// <summary>Pull of the ground from the log law: friction speed over the speed half a cell away, 0.4 / ln(half a cell / roughness).</summary>
    public float Friction = .08f; public float Viscosity = 2e-4f; const float AtWall = .002f; // stickiness inside the cells on the ground: enough to stay steady, and the slide below makes up for it
    const float Smagorinsky = .1f; public long Steps;

    public Lattice(int nx, int ny, int nz)
    {
        Nx = (nx + V - 1) / V * V; Ny = ny; Nz = nz; sx = Nx + 2; sxy = sx * (ny + 2); cells = (long)sxy * (nz + 2);
        a = (float*)NativeMemory.AlignedAlloc((nuint)(cells * 19 * 4), 64); b = (float*)NativeMemory.AlignedAlloc((nuint)(cells * 19 * 4), 64); Wall = (uint*)NativeMemory.AllocZeroed((nuint)(cells * 4)); Sum = (float*)NativeMemory.AllocZeroed((nuint)(cells * 5 * 4));
        for (int q = 0; q < 19; q++) shift[q] = -(Cx[q] + (long)Cy[q] * sx + (long)Cz[q] * sxy);
    }
    public void Dispose() { NativeMemory.AlignedFree(a); NativeMemory.AlignedFree(b); NativeMemory.Free(Wall); NativeMemory.Free(Sum); }
    /// <summary>Cells count from 1 to N on each axis. 0 and N + 1 are the rim.</summary>
    public long At(int x, int y, int z) => x + (long)y * sx + (long)z * sxy;

    static void Rest(float rho, float u, float v, float w, float* o)
    {
        float s = 1.5f * (u * u + v * v + w * w); for (int q = 0; q < 19; q++) { float c = 3 * (Cx[q] * u + Cy[q] * v + Cz[q] * w); o[q] = (q == 0 ? W0 : q < 7 ? W1 : W2) * rho * (1 + c + .5f * c * c - s); }
    }

    public void Fill(Func<int, int, int, (float u, float v, float w)> speed)
    {
        Parallel.For(0, Nz + 2, z => { float* o = stackalloc float[19]; for (int y = 0; y < Ny + 2; y++) for (int x = 0; x < sx; x++) { long i = At(x, y, z); var (u, v, w) = (Wall[i] & Solid) != 0 ? (0, 0, 0) : speed(x, y, z); Rest(1, u, v, w, o); for (int q = 0; q < 19; q++) a[q * cells + i] = b[q * cells + i] = o[q]; } });
    }

    void Rim()
    {
        Parallel.For(1, Nz + 1, z =>
        {
            float* o = stackalloc float[19];
            for (int y = 1; y <= Ny; y++)
            {
                long i = At(0, y, z); float rho = 0; for (int q = 0; q < 19; q++) rho += a[q * cells + i + 1]; var (u, v, w) = (Wall[i + 1] & Solid) != 0 ? (0, 0, 0) : Inflow(y, z, Steps); Rest(rho, u, v, w, o); for (int q = 0; q < 19; q++) a[q * cells + i] = o[q];
                i = At(Nx + 1, y, z); rho = 0; for (int q = 0; q < 19; q++) rho += a[q * cells + i - 1]; for (int q = 0; q < 19; q++) a[q * cells + i] = a[q * cells + i - 1] / rho; // leaves freely, at even pressure
            }
        });
        Parallel.For(0, 19, q => { float* p = a + q * cells; long row = (long)sxy * 4; Buffer.MemoryCopy(p + At(0, 0, Nz), p + At(0, 0, 0), row, row); Buffer.MemoryCopy(p + At(0, 0, 1), p + At(0, 0, Nz + 1), row, row); });
        if (Lid) Parallel.For(0, Nz + 2, z => { for (int q = 0; q < 19; q++) if (Cy[q] < 0) Buffer.MemoryCopy(a + Flip[q] * cells + At(0, Ny, z), a + q * cells + At(0, Ny + 1, z), sx * 4, sx * 4); });
    }

    public void Step(bool measure)
    {
        Rim(); Parallel.For(1, Nz + 1, z => { for (int y = 1; y <= Ny; y++) for (int x = 1; x <= Nx; x += V) Block(At(x, y, z), measure); });
        float* old = a; a = b; b = old; Steps++; if (measure) Samples++;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] static void Pair(float* o, long cells, long i, int q, Vector<float> cu, Vector<float> stress, Vector<float> rho, Vector<float> still, Vector<float> third, float w)
    {
        Vector<float> even = (still + new Vector<float>(4.5f) * cu * cu) * rho + stress, odd = new Vector<float>(3f) * cu * rho + third; (new Vector<float>(w) * (even + odd)).Store(o + q * cells + i); (new Vector<float>(w) * (even - odd)).Store(o + (q + 1) * cells + i);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)] void Block(long i, bool measure)
    {
        uint any = 0; for (int k = 0; k < V; k++) any |= Wall[i + k]; float* f = stackalloc float[19 * 16]; Vector<float> drag = Vector<float>.Zero, mix = new Vector<float>(Smagorinsky * Smagorinsky); long* sh = stackalloc long[19]; float* src = a;
        if (any != 0)
        {
            float* d = stackalloc float[16], m = stackalloc float[16];
            for (int k = 0; k < V; k++)
            {
                uint w = Wall[i + k]; bool wall = (w >> 20 & 3) == 1; d[k] = (w & 0x7FFFF) != 0 ? 3 * AtWall : 0; m[k] = wall ? 0 : Mixing[w >> 20 & 3]; 
                if ((w & Solid) != 0) { for (int q = 0; q < 19; q++) f[q * V + k] = q == 0 ? W0 : q < 7 ? W1 : W2; continue; }
                float ux = 0, uy = 0, uz = 0, extra = 0;
                if (wall)
                {
                    // Water slides along the ground at just the speed that makes the pull come out as the log law says. It can't go through: the part of the speed that points at a wall is dropped.
                    for (int q = 0; q < 19; q++) { float g = a[q * cells + i + k]; ux += g * Cx[q]; uy += g * Cy[q]; uz += g * Cz[q]; }
                    float slide = 1 - .5f * Friction * Friction * MathF.Sqrt(ux * ux + uy * uy + uz * uz) / AtWall; ux = (w & 6) != 0 ? 0 : ux * slide; uy = (w & 24) != 0 ? 0 : uy * slide; uz = (w & 96) != 0 ? 0 : uz * slide;
                }
                for (int q = 0; q < 19; q++)
                    if ((w >> q & 1) == 0) f[q * V + k] = a[q * cells + i + k + shift[q]];
                    else { float g = 6 * (q < 7 ? W1 : W2) * (Cx[q] * ux + Cy[q] * uy + Cz[q] * uz); extra += g; f[q * V + k] = a[Opposite(q) * cells + i + k] + g; }
                f[k] -= extra; // no water appears or vanishes at an edge
            }
            drag = Vector.Load(d); mix = Vector.Load(m); for (int q = 0; q < 19; q++) sh[q] = q * V; src = f;
        }
        else for (int q = 0; q < 19; q++) sh[q] = q * cells + i + shift[q];
        Vector<float> F(int q) => Vector.Load(src + sh[q]);
        Vector<float> f0 = F(0), f1 = F(1), f2 = F(2), f3 = F(3), f4 = F(4), f5 = F(5), f6 = F(6), f7 = F(7), f8 = F(8), f9 = F(9), f10 = F(10), f11 = F(11), f12 = F(12), f13 = F(13), f14 = F(14), f15 = F(15), f16 = F(16), f17 = F(17), f18 = F(18);
        Vector<float> xy1 = f7 + f8, xy2 = f9 + f10, xz1 = f11 + f12, xz2 = f13 + f14, yz1 = f15 + f16, yz2 = f17 + f18, x = f1 + f2, y = f3 + f4, z = f5 + f6, one = Vector<float>.One, third = new Vector<float>(1f / 3);
        Vector<float> pxx = x + xy1 + xy2 + xz1 + xz2, pyy = y + xy1 + xy2 + yz1 + yz2, pzz = z + xz1 + xz2 + yz1 + yz2, rho = f0 + x + y + z + xy1 + xy2 + xz1 + xz2 + yz1 + yz2, inv = one / rho;
        Vector<float> u = (f1 - f2 + f7 - f8 + f9 - f10 + f11 - f12 + f13 - f14) * inv, v = (f3 - f4 + f7 - f8 - f9 + f10 + f15 - f16 + f17 - f18) * inv, w1 = (f5 - f6 + f11 - f12 - f13 + f14 + f15 - f16 - f17 + f18) * inv;
        // Stress that isn't part of rest, which drives both the relaxation and the swirls below the grid.
        pxx -= rho * (third + u * u); pyy -= rho * (third + v * v); pzz -= rho * (third + w1 * w1); Vector<float> pxy = xy1 - xy2 - rho * u * v, pxz = xz1 - xz2 - rho * u * w1, pyz = yz1 - yz2 - rho * v * w1, two = new Vector<float>(2f), tr = (pxx + pyy + pzz) * third;
        pxx -= tr; pyy -= tr; pzz -= tr; // squeezing dies out at once, so sound doesn't ring in the box
        Vector<float> size = Vector.SquareRoot(pxx * pxx + pyy * pyy + pzz * pzz + two * (pxy * pxy + pxz * pxz + pyz * pyz)) * inv, speed2 = u * u + v * v + w1 * w1;
        Vector<float> t0 = new Vector<float>(.5f + 3 * Viscosity) + drag, tau = new Vector<float>(.5f) * (t0 + Vector.SquareRoot(t0 * t0 + new Vector<float>(18f * 1.41421356f) * mix * size));
        if (measure)
        {
            float* s = Sum + i; (Vector.Load(s) + u).Store(s); (Vector.Load(s + cells) + v).Store(s + cells); (Vector.Load(s + 2 * cells) + w1).Store(s + 2 * cells); (Vector.Load(s + 3 * cells) + speed2).Store(s + 3 * cells);
            Vector<float> nut = (tau - t0) * third; (Vector.Load(s + 4 * cells) + nut * nut).Store(s + 4 * cells);
        }
        // Third order, carried up from the stress (Malaspinas 2015, Jacob and others 2018). It keeps fast, thin water from shaking itself apart.
        Vector<float> keep = one - one / tau, nine = new Vector<float>(9f), xxy = nine * (rho * u * u * v + keep * (two * u * pxy + v * pxx)), xyy = nine * (rho * u * v * v + keep * (two * v * pxy + u * pyy)), xxz = nine * (rho * u * u * w1 + keep * (two * u * pxz + w1 * pxx)), xzz = nine * (rho * u * w1 * w1 + keep * (two * w1 * pxz + u * pzz)), yyz = nine * (rho * v * v * w1 + keep * (two * v * pyz + w1 * pyy)), yzz = nine * (rho * v * w1 * w1 + keep * (two * w1 * pyz + v * pzz));
        keep *= new Vector<float>(4.5f); Vector<float> still = one - new Vector<float>(1.5f) * speed2; pxx *= keep; pyy *= keep; pzz *= keep; pxy *= keep * two; pxz *= keep * two; pyz *= keep * two;
        float* o = b; (new Vector<float>(W0) * rho * still).Store(o + i);
        Pair(o, cells, i, 1, u, pxx, rho, still, -(xyy + xzz), W1); Pair(o, cells, i, 3, v, pyy, rho, still, -(xxy + yzz), W1); Pair(o, cells, i, 5, w1, pzz, rho, still, -(xxz + yyz), W1);
        Pair(o, cells, i, 7, u + v, pxx + pyy + pxy, rho, still, xxy + xyy, W2); Pair(o, cells, i, 9, u - v, pxx + pyy - pxy, rho, still, xyy - xxy, W2); Pair(o, cells, i, 11, u + w1, pxx + pzz + pxz, rho, still, xxz + xzz, W2);
        Pair(o, cells, i, 13, u - w1, pxx + pzz - pxz, rho, still, xzz - xxz, W2); Pair(o, cells, i, 15, v + w1, pyy + pzz + pyz, rho, still, yyz + yzz, W2); Pair(o, cells, i, 17, v - w1, pyy + pzz - pyz, rho, still, yzz - yyz, W2);
    }

    /// <summary>Writes the whole state, so that a stopped run goes on exactly where it was. The old file stays until the new one is complete.</summary>
    public void Save(string path)
    {
        using (var f = new System.IO.FileStream(path + ".new", System.IO.FileMode.Create)) { f.Write(MemoryMarshal.AsBytes<long>(new long[] { Nx, Ny, Nz, Steps, Samples })); foreach (var (p, n) in new[] { ((IntPtr)a, cells * 19), ((IntPtr)Sum, cells * 5) }) for (long at = 0; at < n; at += 1 << 24) f.Write(new ReadOnlySpan<byte>((float*)p + at, (int)Math.Min(1 << 24, n - at) * 4)); }
        System.IO.File.Move(path + ".new", path, true);
    }
    /// <summary>After walls and Fill. False when there is no file or it belongs to another size of box.</summary>
    public bool Load(string path)
    {
        if (!System.IO.File.Exists(path)) return false; using var f = new System.IO.FileStream(path, System.IO.FileMode.Open); var h = new long[5]; f.ReadExactly(MemoryMarshal.AsBytes<long>(h)); if (h[0] != Nx || h[1] != Ny || h[2] != Nz || f.Length != 40 + cells * 24 * 4) return false;
        foreach (var (p, n) in new[] { ((IntPtr)a, cells * 19), ((IntPtr)Sum, cells * 5) }) for (long at = 0; at < n; at += 1 << 24) f.ReadExactly(new Span<byte>((float*)p + at, (int)Math.Min(1 << 24, n - at) * 4)); Steps = h[3]; Samples = (int)h[4]; return true;
    }

    /// <summary>The fastest free cell right now, to see a run go wrong early.</summary>
    public (float speed, int x, int y, int z) Fastest()
    {
        var best = (0f, 0, 0, 0);
        for (int z = 1; z <= Nz; z++) for (int y = 1; y <= Ny; y++) for (int x = 1; x <= Nx; x++)
                {
                    long i = At(x, y, z); if ((Wall[i] & Solid) != 0) continue; float r = 0, u = 0, v = 0, w = 0; for (int q = 0; q < 19; q++) { float g = a[q * cells + i]; r += g; u += g * Cx[q]; v += g * Cy[q]; w += g * Cz[q]; }
                    float s = MathF.Sqrt(u * u + v * v + w * w) / r; if (!(s <= best.Item1)) { best = (s, x, y, z); if (float.IsNaN(s)) return best; }
                }
        return best;
    }

    /// <summary>Average speed and turbulent speed per direction of one cell.</summary>
    public (float u, float v, float w, float rms) Mean(int x, int y, int z)
    {
        long i = At(x, y, z); float n = Math.Max(1, Samples), u = Sum[i] / n, v = Sum[i + cells] / n, w = Sum[i + 2 * cells] / n, below = Sum[i + 4 * cells] / n / (.1f * .1f); // energy below the grid = (stickiness / 0.1 cell)^2
        return (u, v, w, MathF.Sqrt(Math.Max(0, Sum[i + 3 * cells] / n - u * u - v * v - w * w) / 3 + below * 2 / 3));
    }
}
