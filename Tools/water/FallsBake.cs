using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Leviathan.Core;
using Leviathan.Water;

/// <summary>Works out the water of Big Falls at low, normal and high water.</summary>
public static class FallsBake
{
    public const float Cell = .5f; public const int Nx = 256, Nz = 512; const float West = -64, South = -128;
    static float X(int i) => West + (i + .5f) * Cell; static float Z(int k) => South + (k + .5f) * Cell;

    public static Rapids Flat(Bathymetry bed, float flow, float seconds, float average)
    {
        var clock = Stopwatch.StartNew(); var r = Empty(bed, flow); var b = r.Bed; for (int k = 0; k < Nz; k++) for (int i = 0; i < Nx; i++) { int c = k * Nx + i; float level = Z(k) > 46.5f ? 3.1f + .004f * (Z(k) - 46.5f) : Math.Min(0, .65f + SlopeOf(Z(k))); r.H[c] = Math.Abs(X(i)) < 55 && (Z(k) < 46.5f || Z(k) > 53 || X(i) < 44) ? Math.Max(0, level - b[c]) : 0; }
        float sum = 0; r.Share = new float[Nx]; for (int i = 0; i < Nx; i++) sum += r.Share[i] = MathF.Pow(r.H[(Nz - 1) * Nx + i], 5 / 3f); for (int i = 0; i < Nx; i++) r.Share[i] /= sum * Cell;
        double t = 0; int n = 0; while (t < seconds) { t += r.Step(false); n++; } r.Forget(); while (t < seconds + average) { t += r.Step(true); n++; }
        double level0 = 0, area = 0, up = 0, upn = 0; for (int k = 0; k < Nz; k++) for (int i = 0; i < Nx; i++) { int c = k * Nx + i; double h = r.MeanH[c] / r.Weight; if (h < .3 || Math.Abs(X(i)) > 40) continue; if (Z(k) > -30 && Z(k) < 36) { level0 += h + b[c]; area++; } if (Z(k) > 52 && Z(k) < 60 && X(i) < 38) { up += h + b[c]; upn++; } }
        double ladder = 0; for (int i = 0; i < Nx; i++) if (X(i) > 44.5f && X(i) < 49.5f) ladder -= r.South[(int)((47 - South) / Cell) * (Nx + 1) + i] * Cell / r.Weight;
        Console.WriteLine($"{flow} m3/s: pool level {level0 / area:0.000} m, river above {up / upn:0.000}, ladder carries {ladder:0.00} m3/s; through z = 60 {r.Through((int)((60 - South) / Cell)):0.00}, 0 {r.Through((int)((0 - South) / Cell)):0.00}, -50 {r.Through((int)((-50 - South) / Cell)):0.00}, rim {r.Through(0):0.00}; {n} steps, {clock.Elapsed.TotalSeconds:0} s"); return r;
    }
    static Rapids Empty(Bathymetry bed, float flow)
    {
        var b = new float[Nx * Nz]; for (int k = 0; k < Nz; k++) for (int i = 0; i < Nx; i++) { float s = 0, lo = 99, hi = -99; for (int q = 0; q < 4; q++) { float h = bed.HeightAt(X(i) + ((q & 1) - .5f) * .25f, Z(k) + ((q >> 1) - .5f) * .25f); s += h / 4; lo = Math.Min(lo, h); hi = Math.Max(hi, h); } b[k * Nx + i] = hi - lo < .7f ? s : s > (lo + hi) / 2 - .01f ? hi : lo; } // a cliff stays a cliff
        return new Rapids(Nx, Nz, Cell, b) { Inflow = flow };
    }
    static float SlopeOf(float z) => z < -56 ? .0105f * (z + 56) - .65f : -.65f;

    // ---- the falling water --------------------------------------------------------------------------------------------

    /// <summary>The curtain in one half-metre strip of the falls. Flow is in m3/s for the strip.</summary>
    public struct Strip { public float Lip, Crest, Depth, Flow, Speed, Level, Landing; public bool Wet => Flow > 1e-4f; }
    static bool Above(Rapids r, int i, int k) => Z(k) > 40 && r.Bed[k * Nx + i] > 1.2f && X(i) < 44 && r.MeanH[k * Nx + i] / r.Weight > .002;
    static bool Below(Rapids r, int i, int k) { int c = k * Nx + i; double h = r.MeanH[c] / r.Weight; return Z(k) < 47.5f && h > .06 && h + r.Bed[c] < 1 && !(X(i) > 44 && Z(k) > 37.5f) && r.Bed[c] < 1; }

    public static Strip[] Curtain(Rapids r)
    {
        var o = new Strip[Nx]; var weight = new float[Nx];
        void Add(int i, int up, float q, float z, float across) { if (q <= 0) return; float h = (float)(r.MeanH[up] / r.Weight); ref var s = ref o[i]; s.Lip += q * z; s.Crest += q * r.Bed[up]; s.Depth += q * h; s.Speed += q * across / Math.Max(.02f, h); weight[i] += q; }
        for (int k = 1; k < Nz; k++) for (int i = 1; i < Nx; i++)
            {
                int c = k * Nx + i, e = k * (Nx + 1) + i; bool me = Above(r, i, k), west = Above(r, i - 1, k), south = Above(r, i, k - 1); float w = (float)(r.West[e] / r.Weight) * Cell, s = (float)(r.South[e] / r.Weight) * Cell; if (Z(k) < 40 || Z(k) > 53) continue;
                if (me && !south) Add(i, c, -s, South + k * Cell, -s / Cell); if (me && !west) Add(i - 1, c, -w, Z(k), -w / Cell); if (!me && west) Add(i, c - 1, w, Z(k), w / Cell);
            }
        for (int i = 0; i < Nx; i++)
        {
            ref var s = ref o[i]; float q = weight[i]; if (q < 1e-4f) { s = default; continue; } s.Lip /= q; s.Crest /= q; s.Depth /= q; s.Speed = Math.Clamp(s.Speed / q, .3f, 5f); s.Flow = q; int land = -1;
            for (int k = (int)((s.Lip - South) / Cell); k > 0 && land < 0; k--) if (Below(r, i, k)) land = k; int l = land * Nx + i; s.Level = (float)(r.MeanH[l] / r.Weight) + r.Bed[l]; float fall = MathF.Sqrt(2 * Math.Max(.2f, s.Crest + s.Depth / 2 - s.Level) / 9.81f);
            s.Landing = Math.Min(s.Lip - s.Speed * fall, Z(land) - .25f);
        }
        return o;
    }

    // ---- the pool in 3D -----------------------------------------------------------------------------------------------

    public const int Lowest = 132, Rows = 220, Layers = 20; public const float Dy = .25f, Floor = -4.25f; // z from -62 to 48
    /// <summary>Thinner water than this stays with the flat model: the shore, the ledge and rocks just under the surface. Its water crosses into the 3D pool and back just as the flat model has it. At the foot of the falls everything is 3D.</summary>
    const float Shallow = .3f, Foot = 40;
    const float AirShare = .72f; // air dragged down with each part of falling water: the most that moving water can carry with it (void share 0.42, Bureau of Reclamation PAP-0488)

    public static Pool Deep(Rapids r, Strip[] falls, float seconds, float average, Action<Pool> look = null)
    {
        var clock = Stopwatch.StartNew(); var bed = new float[Nx * Rows]; var top = new float[Nx * Rows]; for (int k = 0; k < Rows; k++) for (int i = 0; i < Nx; i++) { int c = (k + Lowest) * Nx + i, q = k * Nx + i; bed[q] = r.Bed[c]; top[q] = Below(r, i, k + Lowest) && (r.MeanH[c] / r.Weight > Shallow || Z(k + Lowest) > Foot) ? (float)(r.MeanH[c] / r.Weight) + r.Bed[c] : r.Bed[c] - 1; }
        var p = new Pool(Nx, Layers, Rows, Cell, Dy, Floor, bed, top) { Roughness = r.Roughness }; double into = 0;
        for (int again = 0; again < 9; again++) { var lost = p.Puddles(); int n = 0; for (int k = 0; k < Rows; k++) for (int i = 0; i < Nx; i++) if (lost[(k + 1) * p.Nx + i + 1]) { top[k * Nx + i] = bed[k * Nx + i] - 1; n++; } if (n == 0) break; Console.WriteLine($"  left out {n} columns in puddles"); p = new Pool(Nx, Layers, Rows, Cell, Dy, Floor, bed, top) { Roughness = r.Roughness }; }
        int Q(int i, int k) => (k + 1) * p.Nx + i + 1; float Mean(double[] a, int e) => (float)(a[e] / r.Weight);
        // the way out: each column gets its share of the river, faster above than at the bed
        double Leave(double scale) { double s = 0; for (int i = 0; i < Nx; i++) { int q = Q(i, 0); if (p.First(q) == 0) continue; float want = Math.Max(0, -Mean(r.South, Lowest * (Nx + 1) + i)) * Cell * (float)scale, sum = 0; for (int pass = 0; pass < 2; pass++) for (int j = p.First(q); j <= p.Last(q); j++) { int c = p.At(i + 1, j, 1); float open = p.Fill[c], a = Math.Max(.03f, (j - .5f - p.BedOf(q)) * Dy), law = MathF.Log(Math.Max(1.5f, a / p.Roughness)); if (pass == 0) sum += law * open * Dy * Cell; else p.Fix('w', c, -want * law / sum, open); } s += want; } return s; }
        for (int i = 0; i < Nx; i++)
        {
            var s = falls[i]; if (!s.Wet) continue; float at = (s.Landing - South) / Cell - .5f - Lowest; int k0 = (int)MathF.Floor(at); float drop = MathF.Sqrt(2 * 9.81f * Math.Max(.2f, s.Crest + s.Depth / 2 - s.Level)), f = at - k0; if (p.First(Q(i, k0 + 1)) == 0) { k0--; f = 1; } while (p.First(Q(i, k0)) == 0 || p.First(Q(i, k0 + 1)) == 0 && f > 0) { k0--; f = 1; if (k0 < 100) throw new Exception($"nowhere to land at x = {X(i)}"); }
            for (int n = 0; n < 2; n++)
            {
                float q = s.Flow * (n == 0 ? 1 - f : f); if (q <= 1e-6f) continue; int col = Q(i, k0 + n), l = p.Last(col), c = p.At(i + 1, l, k0 + n + 1); p.Fix('v', c + p.Up, -q / (Cell * Cell), 1); into += q; int deep = Math.Min(3, l - p.First(col) + 1); float volume = 0; for (int d = 0; d < deep; d++) volume += p.Fill[c - d * p.Up] * Cell * Cell * Dy;
                for (int d = 0; d < deep; d++) { int g = c - d * p.Up; p.PushY[g] -= q * Math.Max(0, drop - q / (Cell * Cell)) / volume; p.PushZ[g] -= q * s.Speed / volume; p.Bubbles[g] += AirShare * q / (deep * Cell * Cell * Dy); }
            }
        }
        int mouth = (int)((37.5f - South) / Cell) - Lowest; // the last step of the ladder
        for (int i = 0; i < Nx; i++) if (X(i) > 44) { int q = Q(i, mouth - 1); float flow = -Mean(r.South, (Lowest + mouth) * (Nx + 1) + i) * Cell; if (flow <= 1e-5f || p.First(q) == 0) continue; int l = p.Last(q), deep = Math.Min(3, l - p.First(q) + 1); float open = 0; for (int d = 0; d < deep; d++) open += p.Fill[p.At(i + 1, l - d, mouth)]; for (int d = 0; d < deep; d++) { int c = p.At(i + 1, l - d, mouth); p.Fix('w', c + p.North, -flow / (Cell * Dy * open), p.Fill[c]); } into += flow; }
        for (int k = 0; k < Rows; k++) for (int i = 1; i < Nx - 1; i++) // the edge of the shallows
            {
                int q = Q(i, k), e = (k + Lowest) * (Nx + 1) + i; if (p.First(q) == 0) continue;
                void Side(char axis, int di, int dk, int far, float flow) { if (k + dk < 0 || k + dk >= Rows || p.First(Q(i + di, k + dk)) > 0 || Math.Min(Z(k + Lowest), Z(k + dk + Lowest)) > Foot || dk > 0 && k + 1 == mouth && X(i) > 44 || flow == 0) return; float open = 0; for (int j = p.First(q); j <= p.Last(q); j++) open += p.Fill[p.At(i + 1, j, k + 1)]; for (int j = p.First(q); j <= p.Last(q); j++) { int c = p.At(i + 1, j, k + 1); p.Fix(axis, c + far, flow / (open * Dy), p.Fill[c]); } into += flow * Cell * (far == 0 ? 1 : -1); }
                Side('u', -1, 0, 0, Mean(r.West, e)); Side('u', 1, 0, 1, Mean(r.West, e + 1)); Side('w', 0, -1, 0, Mean(r.South, e)); Side('w', 0, 1, p.North, Mean(r.South, e + Nx + 1));
            }
        double gone = Leave(1); Leave(into / gone); p.Ready(); Console.WriteLine($"  into the pool {into:0.00} m3/s, out as seen from above {gone:0.00}");
        for (int k = 1; k <= Rows; k++) for (int i = 1; i <= Nx; i++) for (int j = 1; j <= Layers; j++) { int c = p.At(i, j, k), e = (k - 1 + Lowest) * (Nx + 1) + i - 1, a = (k - 1 + Lowest) * Nx + i - 1; if (!p.Wet[c]) continue; float h = Math.Max(.3f, (float)(r.MeanH[a] / r.Weight)); if (p.Wet[c - 1]) p.U[c] = Mean(r.West, e) / h; if (p.Wet[c - p.North]) p.W[c] = Mean(r.South, e) / h; }
        if (seconds + average <= 0) return p; int steps = 0; long its = 0; double told = 0; while (p.Time < seconds + average)
        {
            p.Step(p.Time > seconds); steps++; its += p.LastIterations; if (!(p.Fastest().speed < 200)) throw new Exception($"the pool blew up at {p.Time:0.0} s");
            if (clock.Elapsed.TotalSeconds > told) { told += 30; var (f, c) = p.Fastest(); double e = 0, m = 0; for (int q = 0; q < p.Eta.Length; q++) if (p.First(q) > 0) { e += p.Eta[q]; m++; } Console.WriteLine($"  {p.Time:0} s of water after {clock.Elapsed.TotalSeconds:0} s, {steps} steps, {(double)its / steps:0.0} rounds each, fastest {f:0.0}/s at x {West + (c % p.North % p.Nx - .5f) * Cell:0.0} y {Floor + (c % p.North / p.Nx - .5f) * Dy:0.0} z {South + (c / p.North - .5f + Lowest) * Cell:0.0}, surface {e / m * 100:0.0} cm"); look?.Invoke(p); }
        }
        p.Average(); Console.WriteLine($"  pool done: {p.Time:0} s of water in {clock.Elapsed.TotalSeconds:0} s, {steps} steps, last closing took {p.LastIterations} rounds"); return p;
    }

    // ---- the file the game reads --------------------------------------------------------------------------------------

    const int FirstX = 8, FirstZ = 56, OutX = 240, OutZ = 384; // x from -60 to 60, z from -100 to 92
    static short Pack(double v, float units) => (short)Math.Clamp(Math.Round(v * units), -32767, 32767);

    public static RiverField Join(float[] flows, Rapids[] flat, Strip[][] falls, Pool[] pools)
    {
        int n = flows.Length; var bed = new short[OutX * OutZ]; var surface = new short[n][]; var current = new short[n][]; var strips = new float[n][];
        for (int k = 0; k < OutZ; k++) for (int i = 0; i < OutX; i++) bed[k * OutX + i] = Pack(flat[0].Bed[(k + FirstZ) * Nx + i + FirstX], RiverField.Heights);
        for (int l = 0; l < n; l++)
        {
            var r = flat[l]; var p = pools[l]; var top = surface[l] = new short[OutX * OutZ]; var o = current[l] = new short[OutX * OutZ * RiverField.Layers * 4]; Array.Fill(top, RiverField.DryMark);
            strips[l] = new float[OutX * RiverField.StripParts]; for (int i = 0; i < OutX; i++) { var s = falls[l][i + FirstX]; if (s.Wet) new[] { s.Lip, s.Crest, s.Depth, s.Flow, s.Speed, s.Level, s.Landing }.CopyTo(strips[l], i * RiverField.StripParts); }
            var lifts = Lift(p);
            double Deep(int c) => r.MeanH[c] / r.Weight; double High(int c) => Deep(c) + r.Bed[c];
            Parallel.For(0, OutZ, k =>
            {
                const int L = RiverField.Layers; var v = new double[L, 4];
                for (int i = 0; i < OutX; i++)
                {
                    int gx = i + FirstX, gz = k + FirstZ, c = gz * Nx + gx, e = gz * (Nx + 1) + gx, at = k * OutX + i, col = 0; double h = Deep(c), level = High(c), qx, qz; Array.Clear(v);
                    if (gz >= Lowest && gz < Lowest + Rows) { col = (gz - Lowest + 1) * p.Nx + gx + 1; if (p.First(col) == 0) col = 0; }
                    if (col > 0) { double lift = lifts[(gz - Lowest) * Nx + gx]; h += lift; level += lift; } if (h < .03) continue;
                    if (col > 0)
                    {
                        // layers of the 3D pool, moved onto the ten that bend with bed and surface
                        qx = qz = 0; double b = p.BedOf(col), t = p.TopOf(col), per = L / (t - b);
                        for (int j = p.First(col); j <= p.Last(col); j++)
                        {
                            int q = p.At(gx + 1, j, gz - Lowest + 1); double lo = (Math.Max(j - 1, b) - b) * per, hi = (Math.Min(j, t) - b) * per; if (j == p.First(col)) lo = 0; if (j == p.Last(col)) hi = L; if (hi <= lo) continue;
                            double fx = .5 * (p.U[q] * p.Au[q] + p.U[q + 1] * p.Au[q + 1]) * Dy, fz = .5 * (p.W[q] * p.Aw[q] + p.W[q + p.North] * p.Aw[q + p.North]) * Dy; qx += fx; qz += fz; double tall = (hi - lo) / per * Dy; int d = q;
                            // A top cell whose neighbour's surface lies a layer lower is a dead end. The water there really runs like the water just under it.
                            if (j == p.Last(col) && j > p.First(col)) { bool Shut(int o) => p.First(col + o) > 0 && p.Last(col + o) < j; if (Shut(1) || Shut(-1) || Shut(p.Nx) || Shut(-p.Nx)) { d = q - p.Up; double under = Math.Min(1, j - 1 - Math.Max(j - 2, b)) * Dy; fx = .5 * (p.U[d] * p.Au[d] + p.U[d + 1] * p.Au[d + 1]) * tall / under * Dy; fz = .5 * (p.W[d] * p.Aw[d] + p.W[d + p.North] * p.Aw[d + p.North]) * tall / under * Dy; } }
                            double up = .5 * (p.V[q] * p.Av[q] + p.V[q + p.Up] * p.Av[q + p.Up]), churn = p.Turbulence(d);
                            for (int m = (int)lo; m < Math.Min(L, Math.Ceiling(hi)); m++) { double part = Math.Min(hi, m + 1) - Math.Max(lo, m); if (part <= 0) continue; v[m, 0] += fx / tall * part; v[m, 1] += up * part; v[m, 2] += fz / tall * part; v[m, 3] += churn * part; }
                        }
                    }
                    else
                    {
                        qx = .5 * (r.West[e] + r.West[e + 1]) / r.Weight; qz = .5 * (r.South[e] + r.South[e + Nx + 1]) / r.Weight; double Tilt(Func<int, double> f, int d) { double a = Deep(c + d) > .03 && Deep(c - d) > .03 ? (f(c + d) - f(c - d)) / 2 : 0; return Math.Abs(a) > .35 ? 0 : a / Cell; }
                        double bx = Tilt(q => r.Bed[q], 1), bz = Tilt(q => r.Bed[q], Nx), sx = Tilt(High, 1), sz = Tilt(High, Nx); for (int m = 0; m < L; m++) { double s = (m + .5) / L, f = Shape((float)(s * h), (float)h); v[m, 0] = qx / h * f; v[m, 2] = qz / h * f; v[m, 1] = v[m, 0] * (bx + (sx - bx) * s) + v[m, 2] * (bz + (sz - bz) * s); }
                    }
                    if (col > 0 && Z(gz) < -48) { double near = Math.Clamp((-48 - Z(gz)) / 13, 0, 1); for (int m = 0; m < L; m++) { double f = Shape((float)((m + .5) / L * h), (float)h); v[m, 0] += (qx / h * f - v[m, 0]) * near; v[m, 2] += (qz / h * f - v[m, 2]) * near; } } // no seam where the 3D pool hands over to the riffle
                    // Each column carries exactly its share when read the way the game reads it.
                    for (int a = 0; a < 3; a += 2) { double got = v[L - 1, a] * .5 / L + v[0, a] * (RiverField.Whole((float)h) - 1 + .5 / L); for (int m = 0; m < L - 1; m++) got += .5 * (v[m, a] + v[m + 1, a]) / L; double add = ((a == 0 ? qx : qz) / h - got) / RiverField.Whole((float)h); for (int m = 0; m < L; m++) v[m, a] += add; }
                    double mean = Math.Sqrt(qx * qx + qz * qz) / h, drag = Math.Sqrt(Rapids.Drag((float)h, r.Roughness)); top[at] = Pack(level, RiverField.Heights);
                    for (int m = 0; m < L; m++) { double open = 1.785 * drag * mean * Math.Exp(-(m + .5) / L); int g = (at * L + m) * 4; o[g] = Pack(v[m, 0], RiverField.Units); o[g + 1] = Pack(v[m, 1], RiverField.Units); o[g + 2] = Pack(v[m, 2], RiverField.Units); o[g + 3] = Pack(Math.Sqrt(v[m, 3] * v[m, 3] + open * open), RiverField.Units); } // Nezu and Nakagawa 1993, as on the reef
                }
            });
        }
        return new RiverField(X(FirstX), Z(FirstZ), Cell, OutX, OutZ, flows, bed, surface, current, strips);
    }
    /// <summary>
    /// Boils and dips of the pool's surface. The slope of the river as a whole comes from the flat model, which is checked against an even slope; the pool adds only what differs from its own average
    /// over six metres around, 15 cm at most.
    /// </summary>
    static float[] Lift(Pool p)
    {
        var o = new float[Nx * Rows]; Parallel.For(0, Rows, k =>
        {
            for (int i = 0; i < Nx; i++) { int q = (k + 1) * p.Nx + i + 1; if (p.First(q) == 0) continue; double s = 0; int n = 0; for (int b = Math.Max(0, k - 12); b <= Math.Min(Rows - 1, k + 12); b++) for (int a = Math.Max(0, i - 12); a <= Math.Min(Nx - 1, i + 12); a++) { int r = (b + 1) * p.Nx + a + 1; if (p.First(r) > 0) { s += p.Se[r]; n++; } } o[k * Nx + i] = (float)Math.Clamp((p.Se[q] - s / n) / p.Weight, -.15, .15); }
        }); return o;
    }
    static float Shape(float above, float depth) { float z = RiverField.Roughness; return above <= z ? 0 : MathF.Log(above / z) / (MathF.Log(Math.Max(depth / z, 9f)) - 1); }

    /// <summary>Works out one level and keeps it in the work folder. The three levels don't need each other, so they can run side by side.</summary>
    public static void Level(string heights, string work, float flow, float settle, float average)
    {
        var r = Flat(Bathymetry.Load(heights), flow, 900, 60); var fall = Curtain(r); var p = Deep(r, fall, settle, average); using var f = new System.IO.BinaryWriter(System.IO.File.Create(System.IO.Path.Combine(work, $"level{flow:0}.new")));
        void D(double[] a) { foreach (double x in a) f.Write(x); } void S(float[] a) { foreach (float x in a) f.Write(x); } f.Write(r.Weight); D(r.MeanH); D(r.West); D(r.South); f.Write(p.Weight); D(p.Su); D(p.Sv); D(p.Sw); D(p.Se); D(p.Sk); D(p.Sa); f.Close(); System.IO.File.Move(System.IO.Path.Combine(work, $"level{flow:0}.new"), System.IO.Path.Combine(work, $"level{flow:0}"), true);
    }
    /// <summary>Puts the levels together into the one file the game reads.</summary>
    public static void Pack(string heights, string work, float[] flows, string output)
    {
        var bed = Bathymetry.Load(heights); var flat = new Rapids[flows.Length]; var falls = new Strip[flows.Length][]; var pools = new Pool[flows.Length];
        for (int l = 0; l < flows.Length; l++)
        {
            using var f = new System.IO.BinaryReader(new System.IO.BufferedStream(System.IO.File.OpenRead(System.IO.Path.Combine(work, $"level{flows[l]:0}")), 1 << 20)); void D(double[] a) { for (int i = 0; i < a.Length; i++) a[i] = f.ReadDouble(); }
            var r = flat[l] = Empty(bed, flows[l]); r.Restore(f.ReadDouble()); D(r.MeanH); D(r.West); D(r.South); falls[l] = Curtain(r); var p = pools[l] = Deep(r, falls[l], 0, 0); p.Weight = f.ReadDouble(); D(p.Su); D(p.Sv); D(p.Sw); D(p.Se); D(p.Sk); D(p.Sa); p.Average(); Console.WriteLine($"{flows[l]} m3/s closed in {p.LastIterations} rounds");
        }
        Join(flows, flat, falls, pools).Save(output); Console.WriteLine($"wrote {output}: {new System.IO.FileInfo(output).Length / 1e6:0.0} MB");
    }
}
