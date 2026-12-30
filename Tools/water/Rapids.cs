using System;
using System.Threading.Tasks;

/// <summary>
/// River seen from above: depth and depth-averaged speed on square cells, with a sloping surface, shallow fast water, dry banks and drops. Shallow water equations, finite volumes:
/// HLL for depth and the speed across an edge, upwind for the speed along it, and the well-balanced bed step of Audusse and others 2004. Water is only ever moved from cell to cell, so none is lost.
/// Over a drop, water leaves as it does over a real lip (critical flow) and lands without gaining speed from the height, which it loses in the plunge.
/// </summary>
public sealed class Rapids
{
    const float G = 9.81f, Dry = 1e-3f; public readonly int Nx, Nz; public readonly float Cell; public readonly float[] Bed, H, Qx, Qz; // Q: speed times depth
    /// <summary>Flow per metre through the west and the south edge of each cell, averaged since Forget. Index as cells, one more row and column.</summary>
    public readonly double[] West, South, MeanH; double weight; readonly float[] fw, fs, mwL, mwR, tw, msL, msR, ts;
    /// <summary>Roughness length of the bed, metres: a thirtieth of the size of its stones.</summary>
    public float Roughness = .008f; public float Inflow; public float[] Share; // Share: how the inflow spreads over the cells of the last row
    public Rapids(int nx, int nz, float cell, float[] bed) { Nx = nx; Nz = nz; Cell = cell; Bed = bed; int n = nx * nz, e = (nx + 1) * (nz + 1); H = new float[n]; Qx = new float[n]; Qz = new float[n]; MeanH = new double[n]; West = new double[e]; South = new double[e]; fw = new float[e]; fs = new float[e]; mwL = new float[e]; mwR = new float[e]; tw = new float[e]; msL = new float[e]; msR = new float[e]; ts = new float[e]; }
    public static float Drag(float depth, float roughness) { float l = .4f / (MathF.Log(Math.Max(depth / roughness, 9f)) - 1f); return l * l; }
    public void Forget() { weight = 0; Array.Clear(West); Array.Clear(South); Array.Clear(MeanH); }
    public double Weight => weight; public void Restore(double w) => weight = w;

    // Depth flux f; speed-across flux as each side feels it, bed step included; and the speed along the edge that goes with the water.
    static void Edge(float hl, float ql, float tl, float zl, float hr, float qr, float tr, float zr, out float f, out float ml, out float mr, out float t)
    {
        float ul = hl > Dry ? ql / hl : 0, ur = hr > Dry ? qr / hr : 0, vl = hl > Dry ? tl / hl : 0, vr = hr > Dry ? tr / hr : 0, z = Math.Max(zl, zr), a = Math.Max(0, hl + zl - z), b = Math.Max(0, hr + zr - z);
        if (a <= 0 && b <= 0) { f = 0; t = 0; ml = .5f * G * hl * hl; mr = .5f * G * hr * hr; return; }
        float ca = MathF.Sqrt(G * a), cb = MathF.Sqrt(G * b), s1, s2;
        if (a <= 0) { s1 = ur - 2 * cb; s2 = ur + cb; } else if (b <= 0) { s1 = ul - ca; s2 = ul + 2 * ca; } else { float us = .5f * (ul + ur) + ca - cb, cs = Math.Max(0, .5f * (ca + cb) + .25f * (ul - ur)); s1 = Math.Min(ul - ca, us - cs); s2 = Math.Max(ur + cb, us + cs); }
        float fa = a * ul, fb = b * ur, pa = fa * ul + .5f * G * a * a, pb = fb * ur + .5f * G * b * b, m;
        if (s1 >= 0) { f = fa; m = pa; } else if (s2 <= 0) { f = fb; m = pb; } else { float k = 1 / (s2 - s1); f = (s2 * fa - s1 * fb + s1 * s2 * (b - a)) * k; m = (s2 * pa - s1 * pb + s1 * s2 * (fb - fa)) * k; }
        ml = m + .5f * G * (hl * hl - a * a); mr = m + .5f * G * (hr * hr - b * b); t = f * (f > 0 ? vl : vr);
    }

    /// <summary>One step. Water comes in through the north rim and falls off the south one. Returns the seconds it covered.</summary>
    public float Step(bool measure)
    {
        var top = new float[Nz];
        Parallel.For(0, Nz, k => { float m = 0; for (int i = 0; i < Nx; i++) { int c = k * Nx + i; float h = H[c]; if (h > Dry) m = Math.Max(m, (Math.Abs(Qx[c]) + Math.Abs(Qz[c])) / h + 1.42f * MathF.Sqrt(G * h)); } top[k] = m; });
        float fast = 1e-3f; foreach (float m in top) fast = Math.Max(fast, m); float dt = Math.Min(.1f, .45f * Cell / fast), r = dt / Cell;
        Parallel.For(0, Nz + 1, k =>
        {
            int e = k * (Nx + 1);
            if (k < Nz) for (int i = 0; i <= Nx; i++, e++)
                {
                    int c = k * Nx + i; if (i == 0 || i == Nx) { int d = i == 0 ? c : c - 1; fw[e] = tw[e] = 0; mwL[e] = mwR[e] = .5f * G * H[d] * H[d]; continue; }
                    if (H[c - 1] <= Dry && H[c] <= Dry) { fw[e] = tw[e] = mwL[e] = mwR[e] = 0; continue; } Edge(H[c - 1], Qx[c - 1], Qz[c - 1], Bed[c - 1], H[c], Qx[c], Qz[c], Bed[c], out fw[e], out mwL[e], out mwR[e], out tw[e]);
                }
            e = k * (Nx + 1);
            for (int i = 0; i < Nx; i++, e++)
            {
                int c = k * Nx + i;
                if (k == Nz) { float h = H[c - Nx], q = -Inflow * (Share?[i] ?? 0); fs[e] = q; ts[e] = 0; msL[e] = q * q / Math.Max(.05f, h) + .5f * G * h * h; }
                else if (k == 0) { if (H[c] <= Dry) { fs[e] = ts[e] = msR[e] = 0; } else Edge(0, 0, 0, Bed[c] - 5, H[c], Qz[c], Qx[c], Bed[c], out fs[e], out msL[e], out msR[e], out ts[e]); }
                else if (H[c - Nx] <= Dry && H[c] <= Dry) fs[e] = ts[e] = msL[e] = msR[e] = 0;
                else Edge(H[c - Nx], Qz[c - Nx], Qx[c - Nx], Bed[c - Nx], H[c], Qz[c], Qx[c], Bed[c], out fs[e], out msL[e], out msR[e], out ts[e]);
            }
        });
        Parallel.For(0, Nz, k =>
        {
            for (int i = 0; i < Nx; i++)
            {
                int c = k * Nx + i, e = k * (Nx + 1) + i, n = e + Nx + 1; float h = H[c] - r * (fw[e + 1] - fw[e] + fs[n] - fs[e]); if (h <= 0 && H[c] <= 0) continue;
                float qx = Qx[c] - r * (mwL[e + 1] - mwR[e] + ts[n] - ts[e]), qz = Qz[c] - r * (msL[n] - msR[e] + tw[e + 1] - tw[e]);
                if (h <= Dry) { h = Math.Max(0, h); qx = qz = 0; } else { float s = MathF.Sqrt(qx * qx + qz * qz) / h, d = 1 / (1 + dt * Drag(h, Roughness) * s / h); qx *= d; qz *= d; }
                H[c] = h; Qx[c] = qx; Qz[c] = qz; if (measure) MeanH[c] += h * dt;
            }
            if (measure) for (int e = k * (Nx + 1); e < (k + 1) * (Nx + 1); e++) { West[e] += fw[e] * dt; South[e] += fs[e] * dt; }
        });
        if (measure) { for (int e = Nz * (Nx + 1); e < (Nz + 1) * (Nx + 1); e++) South[e] += fs[e] * dt; weight += dt; }
        return dt;
    }
    /// <summary>Water going south through a row of south edges, m3/s, averaged.</summary>
    public double Through(int k) { double s = 0; for (int i = 0; i < Nx; i++) s -= South[k * (Nx + 1) + i]; return s * Cell / weight; }
}
