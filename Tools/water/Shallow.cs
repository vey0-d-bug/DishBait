using System;
using System.Threading.Tasks;
using Leviathan.Core;
using Leviathan.Water;

/// <summary>
/// Depth-averaged current over the whole 2.4 km map: the shallow water equations on a 12 m grid, with the drag of the bottom, the beach, the inlet and its two jetties.
/// Run until it holds still. The surface is made softer than real (gravity 2 instead of 9.81), which changes how fast it settles but not where, because the current is far slower than either wave.
/// </summary>
public sealed class Shallow
{
    public const int N = 200; public const float Cell = 12f; const float G = 2f, Mixing = .4f;
    public readonly float[] H = new float[N * N], Eta = new float[N * N], U = new float[(N + 1) * N], W = new float[N * (N + 1)]; // U on west-east faces, W on south-north faces
    readonly bool[] uOpen = new bool[(N + 1) * N], wOpen = new bool[N * (N + 1)]; readonly float sign, shelf, inlet;
    static float Centre(int i) => (i + .5f - N / 2f) * Cell;

    /// <summary>sign: +1 flood, -1 ebb. shelf: current over the reef. inlet: average current in the channel to the bay.</summary>
    public Shallow(Bathymetry bed, float sign, float shelf, float inlet)
    {
        this.sign = sign; this.shelf = shelf; this.inlet = inlet;
        for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) { float s = 0; for (int q = 0; q < 16; q++) s += Math.Max(0, -bed.HeightAt(Centre(i) + ((q & 3) - 1.5f) * 3, Centre(j) + ((q >> 2) - 1.5f) * 3)); H[j * N + i] = s / 16 < .4f ? 0 : s / 16; }
        for (int j = 0; j < N; j++) for (int i = 0; i <= N; i++) uOpen[j * (N + 1) + i] = (i == 0 || H[j * N + i - 1] > 0) && (i == N || H[j * N + i] > 0);
        for (int j = 0; j <= N; j++) for (int i = 0; i < N; i++) { float x = Centre(i), z = (j - N / 2) * Cell; bool jetty = x > -1005 && x < -743 && (Math.Abs(z - 52) < Cell / 2 || Math.Abs(z - 188) < Cell / 2); wOpen[j * N + i] = !jetty && (j == 0 || H[(j - 1) * N + i] > 0) && (j == N || H[j * N + i] > 0); }
        for (int j = 0; j <= N; j++) for (int i = 0; i < N; i++) if (wOpen[j * N + i]) W[j * N + i] = Along(H[Math.Min(N - 1, j) * N + i]) * (Centre(i) < -1100 ? 0 : 1);
    }
    /// <summary>The tide is given as its speed in this depth, where it was measured. Everywhere else it follows from the depth.</summary>
    public const float ShelfDepth = 23.5f;
    // Pushed by the same slope of the sea everywhere, deeper water runs faster: drag goes with speed squared over depth.
    float Along(float h) => h <= 0 ? 0 : sign * shelf * MathF.Sqrt(h / ShelfDepth);

    public void Run(float hours)
    {
        float dt = .45f * Cell / MathF.Sqrt(G * 37f); int steps = (int)(hours * 3600 / dt); var u2 = new float[U.Length]; var w2 = new float[W.Length];
        for (int s = 0; s < steps; s++)
        {
            Parallel.For(0, 4, part =>
            {
                for (int j = N * part / 4; j < N * (part + 1) / 4; j++) for (int i = 0; i < N; i++)
                    {
                        int c = j * N + i; float h = H[c]; if (h <= 0) continue; float e = Eta[c];
                        float Fu(int ii) { float f = U[j * (N + 1) + ii]; if (!uOpen[j * (N + 1) + ii]) return 0; int l = Math.Max(0, ii - 1), r = Math.Min(N - 1, ii); return f * (H[j * N + l] + H[j * N + r]) * .5f; }
                        float Fw(int jj) { float f = W[jj * N + i]; if (!wOpen[jj * N + i]) return 0; int l = Math.Max(0, jj - 1), r = Math.Min(N - 1, jj); return f * (H[l * N + i] + H[r * N + i]) * .5f; }
                        Eta[c] = e - dt / Cell * (Fu(i + 1) - Fu(i) + Fw(j + 1) - Fw(j));
                    }
            });
            Parallel.For(0, 4, part =>
            {
                for (int j = N * part / 4; j < N * (part + 1) / 4; j++) for (int i = 0; i <= N; i++)
                    {
                        int f = j * (N + 1) + i; if (!uOpen[f]) { u2[f] = 0; continue; } float h = .5f * (H[j * N + Math.Max(0, i - 1)] + H[j * N + Math.Min(N - 1, i)]);
                        if (i == 0) { float zz = Centre(j); u2[f] = zz > 52 && zz < 188 ? -sign * inlet : 0; continue; } // flood runs into the bay
                        if (i == N) { u2[f] = MathF.Sqrt(G / h) * Eta[j * N + N - 1]; continue; } // open ocean: waves leave
                        float u = U[f], w = .25f * (W[j * N + i - 1] + W[j * N + i] + W[(j + 1) * N + i - 1] + W[(j + 1) * N + i]);
                        float l = U[f - 1], r = U[f + 1], d = j > 0 ? (uOpen[f - N - 1] ? U[f - N - 1] : 0) : u, t = j < N - 1 ? (uOpen[f + N + 1] ? U[f + N + 1] : 0) : u;
                        float adv = (u > 0 ? u * (u - l) : u * (r - u)) + (w > 0 ? w * (u - d) : w * (t - u));
                        u2[f] = (u + dt * (-G * (Eta[j * N + i] - Eta[j * N + i - 1]) / Cell - adv / Cell + Mixing * (l + r + d + t - 4 * u) / (Cell * Cell))) / (1 + dt * SeaFormulas.BedDrag(h) * MathF.Sqrt(u * u + w * w) / h);
                    }
                for (int j = (N + 1) * part / 4; j < (N + 1) * (part + 1) / 4; j++) for (int i = 0; i < N; i++)
                    {
                        int f = j * N + i; if (!wOpen[f]) { w2[f] = 0; continue; } if (j == 0 || j == N) { w2[f] = W[f]; continue; }
                        float h = .5f * (H[(j - 1) * N + i] + H[j * N + i]), w = W[f], u = .25f * (U[(j - 1) * (N + 1) + i] + U[(j - 1) * (N + 1) + i + 1] + U[j * (N + 1) + i] + U[j * (N + 1) + i + 1]);
                        float d = W[f - N], t = W[f + N], l = i > 0 ? (wOpen[f - 1] ? W[f - 1] : 0) : w, r = i < N - 1 ? (wOpen[f + 1] ? W[f + 1] : 0) : w;
                        float adv = (w > 0 ? w * (w - d) : w * (t - w)) + (u > 0 ? u * (w - l) : u * (r - w));
                        // Along the coast the sea slopes a little everywhere, by just what the bottom takes away over the reef.
                        float push = sign * SeaFormulas.BedDrag(ShelfDepth) * shelf * shelf / ShelfDepth;
                        w2[f] = (w + dt * (push - G * (Eta[f] - Eta[f - N]) / Cell - adv / Cell + Mixing * (l + r + d + t - 4 * w) / (Cell * Cell))) / (1 + dt * SeaFormulas.BedDrag(h) * MathF.Sqrt(u * u + w * w) / h);
                    }
            });
            Array.Copy(u2, U, U.Length); Array.Copy(w2, W, W.Length);
        }
    }

    /// <summary>East and north speed at a point.</summary>
    public (float x, float z) At(float x, float z)
    {
        float i = x / Cell + N / 2f, j = z / Cell + N / 2f;
        static float Mix(float[] a, int nx, int nz, float i, float j) { i = Math.Clamp(i, 0, nx - 1.001f); j = Math.Clamp(j, 0, nz - 1.001f); int p = (int)i, q = (int)j; i -= p; j -= q; int k = q * nx + p; return (a[k] * (1 - i) + a[k + 1] * i) * (1 - j) + (a[k + nx] * (1 - i) + a[k + nx + 1] * i) * j; }
        return (Mix(U, N + 1, N, i, j - .5f), Mix(W, N, N + 1, i - .5f, j));
    }
}
