using System;
using System.Threading.Tasks;
using Leviathan.Core;
using Leviathan.Water;

/// <summary>
/// Depth-averaged current from the bay through Barnegat Inlet to the reef: the shallow water equations on a 20 m grid over the 10 km square, with the drag of the bottom, the real shore, sand bars and jetties.
/// Run until it holds still.
/// </summary>
public sealed class Shallow
{
    public const int N = 500; public const float Cell = 20f, West = -8000, South = -5200; const float G = 9.81f, Mixing = 1.5f;
    public readonly float[] H = new float[N * N], Eta = new float[N * N], U = new float[(N + 1) * N], W = new float[N * (N + 1)]; // U on west-east faces, W on south-north faces
    readonly bool[] uOpen = new bool[(N + 1) * N], wOpen = new bool[N * (N + 1)]; readonly float sign, shelf, inlet;
    static float X(int i) => West + (i + .5f) * Cell;
    static float Z(int j) => South + (j + .5f) * Cell;
    // The jetties as Tools/blender/barnegat.py has them. Nothing flows through them. The sunken end of the north one isn't here: water runs over it.
    static readonly (float x, float z)[][] Jetties = { new[] { (-6300f, 1130f), (-5960f, 810f), (-5650f, 475f) }, new[] { (-6600f, 790f), (-5648f, 12f) } };
    // Across the inlet's throat, from one jetty to the other.
    static readonly (float x, float z) ThroatA = (-5960, 810), ThroatB = (-6229, 487);
    /// <summary>The bay side of the two barrier islands.</summary>
    static bool Bay(float x, float z) => z > -3300 && x < (z > 800 ? -6150 + .12f * (z - 800) : z > 0 ? -6600 : -6500 + .5f * z);
    static bool Stopped(float ax, float az, float bx, float bz)
    {
        foreach (var j in Jetties) for (int k = 1; k < j.Length; k++) { var (px, pz) = j[k - 1]; var (qx, qz) = j[k]; float Side(float x, float z) => (qx - px) * (z - pz) - (qz - pz) * (x - px); float Other(float x, float z) => (bx - ax) * (z - az) - (bz - az) * (x - ax); if (Side(ax, az) * Side(bx, bz) <= 0 && Other(px, pz) * Other(qx, qz) <= 0) return true; }
        return false;
    }
    readonly float bayFlow; // speed over the square root of depth at the rim of the bay, so that the whole tide of the inlet gets through

    /// <summary>sign: +1 flood, -1 ebb. shelf: current over the reef. inlet: average current in the channel to the bay.</summary>
    public Shallow(Bathymetry bed, float sign, float shelf, float inlet)
    {
        this.sign = sign; this.shelf = shelf; this.inlet = inlet;
        for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) { float s = 0; for (int q = 0; q < 16; q++) s += Math.Max(0, -bed.HeightAt(X(i) + ((q & 3) - 1.5f) * 5, Z(j) + ((q >> 2) - 1.5f) * 5)); H[j * N + i] = s / 16 < .4f ? 0 : s / 16; }
        for (int j = 0; j < N; j++) for (int i = 0; i <= N; i++) uOpen[j * (N + 1) + i] = (i == 0 || H[j * N + i - 1] > 0) && (i == N || H[j * N + i] > 0) && (i == 0 || i == N || !Stopped(X(i - 1), Z(j), X(i), Z(j)));
        for (int j = 0; j <= N; j++) for (int i = 0; i < N; i++) wOpen[j * N + i] = (j == 0 || H[(j - 1) * N + i] > 0) && (j == N || H[j * N + i] > 0) && (j == 0 || j == N || !Stopped(X(i), Z(j - 1), X(i), Z(j)));
        // How much water the inlet carries, and how much rim the bay has to pass it on.
        float throat = 0, rim = 0, wide = MathF.Sqrt((ThroatB.x - ThroatA.x) * (ThroatB.x - ThroatA.x) + (ThroatB.z - ThroatA.z) * (ThroatB.z - ThroatA.z)); for (int k = 0; k < 400; k++) { float t = (k + .5f) / 400; throat += Math.Max(0, -bed.HeightAt(ThroatA.x + t * (ThroatB.x - ThroatA.x), ThroatA.z + t * (ThroatB.z - ThroatA.z))) * wide / 400; }
        for (int j = 0; j < N; j++) if (Bay(West, Z(j))) rim += Cell * MathF.Pow(H[j * N], 1.5f); for (int i = 0; i < N; i++) if (Bay(X(i), Z(N - 1))) rim += Cell * MathF.Pow(H[(N - 1) * N + i], 1.5f); Throat = throat; bayFlow = inlet * throat / rim;
        for (int j = 0; j <= N; j++) for (int i = 0; i < N; i++) if (wOpen[j * N + i]) { int row = Math.Min(N - 1, j); W[j * N + i] = !Bay(X(i), Z(row)) ? Along(H[row * N + i]) : j == N ? sign * bayFlow * MathF.Sqrt(H[row * N + i]) : 0; }
    }
    /// <summary>The tide is given as its speed in this depth, where it was measured. Everywhere else it follows from the depth.</summary>
    public const float ShelfDepth = 23.5f;
    /// <summary>Cross-section of the inlet between the jetties, square metres.</summary>
    public readonly float Throat;
    // Pushed by the same slope of the sea everywhere, deeper water runs faster: drag goes with speed squared over depth.
    float Along(float h) => h <= 0 ? 0 : sign * shelf * MathF.Sqrt(h / ShelfDepth);

    static readonly int Parts = Math.Max(4, Environment.ProcessorCount);
    public void Run(float hours)
    {
        float dt = .45f * Cell / MathF.Sqrt(G * 24f); int steps = (int)(hours * 3600 / dt); var u2 = new float[U.Length]; var w2 = new float[W.Length];
        for (int s = 0; s < steps; s++)
        {
            Parallel.For(0, Parts, part =>
            {
                for (int j = N * part / Parts; j < N * (part + 1) / Parts; j++) for (int i = 0; i < N; i++)
                    {
                        int c = j * N + i; float h = H[c]; if (h <= 0) continue; float e = Eta[c];
                        float Fu(int ii) { float f = U[j * (N + 1) + ii]; if (!uOpen[j * (N + 1) + ii]) return 0; int l = Math.Max(0, ii - 1), r = Math.Min(N - 1, ii); return f * (H[j * N + l] + H[j * N + r]) * .5f; }
                        float Fw(int jj) { float f = W[jj * N + i]; if (!wOpen[jj * N + i]) return 0; int l = Math.Max(0, jj - 1), r = Math.Min(N - 1, jj); return f * (H[l * N + i] + H[r * N + i]) * .5f; }
                        Eta[c] = e - dt / Cell * (Fu(i + 1) - Fu(i) + Fw(j + 1) - Fw(j));
                    }
            });
            Parallel.For(0, Parts, part =>
            {
                for (int j = N * part / Parts; j < N * (part + 1) / Parts; j++) for (int i = 0; i <= N; i++)
                    {
                        int f = j * (N + 1) + i; if (!uOpen[f]) { u2[f] = 0; continue; } float h = .5f * (H[j * N + Math.Max(0, i - 1)] + H[j * N + Math.Min(N - 1, i)]);
                        if (i == 0) { u2[f] = Bay(West, Z(j)) ? -sign * bayFlow * MathF.Sqrt(h) : 0; continue; } // flood runs on up the bay
                        if (i == N) { u2[f] = MathF.Sqrt(G / h) * Eta[j * N + N - 1]; continue; } // open ocean: waves leave
                        float u = U[f], w = .25f * (W[j * N + i - 1] + W[j * N + i] + W[(j + 1) * N + i - 1] + W[(j + 1) * N + i]);
                        float l = U[f - 1], r = U[f + 1], d = j > 0 ? (uOpen[f - N - 1] ? U[f - N - 1] : 0) : u, t = j < N - 1 ? (uOpen[f + N + 1] ? U[f + N + 1] : 0) : u;
                        float adv = (u > 0 ? u * (u - l) : u * (r - u)) + (w > 0 ? w * (u - d) : w * (t - u));
                        u2[f] = (u + dt * (-G * (Eta[j * N + i] - Eta[j * N + i - 1]) / Cell - adv / Cell + Mixing * (l + r + d + t - 4 * u) / (Cell * Cell))) / (1 + dt * SeaFormulas.BedDrag(h) * MathF.Sqrt(u * u + w * w) / h);
                    }
                for (int j = (N + 1) * part / Parts; j < (N + 1) * (part + 1) / Parts; j++) for (int i = 0; i < N; i++)
                    {
                        int f = j * N + i; if (!wOpen[f]) { w2[f] = 0; continue; } if (j == 0 || j == N) { w2[f] = W[f]; continue; }
                        float h = .5f * (H[(j - 1) * N + i] + H[j * N + i]), w = W[f], u = .25f * (U[(j - 1) * (N + 1) + i] + U[(j - 1) * (N + 1) + i + 1] + U[j * (N + 1) + i] + U[j * (N + 1) + i + 1]);
                        float d = W[f - N], t = W[f + N], l = i > 0 ? (wOpen[f - 1] ? W[f - 1] : 0) : w, r = i < N - 1 ? (wOpen[f + 1] ? W[f + 1] : 0) : w;
                        float adv = (w > 0 ? w * (w - d) : w * (t - w)) + (u > 0 ? u * (w - l) : u * (r - w));
                        // Along the coast the sea slopes a little everywhere, by just what the bottom takes away over the reef.
                        float push = Bay(X(i), Z(j)) ? 0 : sign * SeaFormulas.BedDrag(ShelfDepth) * shelf * shelf / ShelfDepth;
                        w2[f] = (w + dt * (push - G * (Eta[f] - Eta[f - N]) / Cell - adv / Cell + Mixing * (l + r + d + t - 4 * w) / (Cell * Cell))) / (1 + dt * SeaFormulas.BedDrag(h) * MathF.Sqrt(u * u + w * w) / h);
                    }
            });
            Array.Copy(u2, U, U.Length); Array.Copy(w2, W, W.Length);
        }
    }

    /// <summary>East and north speed at a point.</summary>
    public (float x, float z) At(float x, float z)
    {
        float i = (x - West) / Cell, j = (z - South) / Cell;
        static float Mix(float[] a, int nx, int nz, float i, float j) { i = Math.Clamp(i, 0, nx - 1.001f); j = Math.Clamp(j, 0, nz - 1.001f); int p = (int)i, q = (int)j; i -= p; j -= q; int k = q * nx + p; return (a[k] * (1 - i) + a[k + 1] * i) * (1 - j) + (a[k + nx] * (1 - i) + a[k + nx + 1] * i) * j; }
        return (Mix(U, N + 1, N, i, j - .5f), Mix(W, N, N + 1, i - .5f, j));
    }
}
