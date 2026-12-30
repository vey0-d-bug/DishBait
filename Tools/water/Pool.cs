using System;
using System.Collections.Generic;
using System.Threading.Tasks;

/// <summary>
/// Water in 3D under a surface that need not be level: the pool below the falls. Incompressible flow on a staggered grid whose bottom and top cells are cut to fit bed and surface.
/// Large eddies are followed, small ones are a mixing length, bubbles lift the water they are in, and the surface itself may rise and fall a little (Casulli's semi-implicit way), which also gives boils.
/// What enters and leaves is set edge by edge, so the flow through the pool is known exactly.
/// </summary>
public sealed class Pool
{
    const float G = 9.81f, Karman = .4f; public readonly int Nx, Ny, Nz, Up, North, Count; public readonly float D, Dy, Low; readonly float[] bed, top;
    /// <summary>Speed east at the west face of a cell, up at its floor, north at its south face; and the air in it, as a share.</summary>
    public float[] U, V, W, Air; public readonly float[] Eta; public readonly float[] Au, Av, Aw, Fill; public readonly bool[] Wet; readonly bool[] fu, fv, fw;
    readonly float[] u0, v0, w0, u1, v1, w1, p, nutH, nutV; float[] air2; readonly int[][] lu, lv, lw, lc; readonly int[] first, last; public readonly float[] PushX, PushY, PushZ, Bubbles;
    public float Roughness = .008f, Rise = .25f, Longest = .09f; public double Time; public int LastIterations; public bool RigidLid, Slippery;
    public readonly double[] Su, Sv, Sw, Se, Sk, Sa; public double Weight; // sums over time

    /// <summary>bed and top per column, rows going north. A column is dry where top is not above bed. low: floor of the grid.</summary>
    public Pool(int nx, int ny, int nz, float d, float dy, float low, float[] bed, float[] top, Func<int, int, int, bool> solid = null)
    {
        Nx = nx + 2; Ny = ny + 2; Nz = nz + 2; Up = Nx; North = Nx * Ny; Count = North * Nz; D = d; Dy = dy; Low = low; int n = Count, cols = Nx * Nz; this.bed = new float[cols]; this.top = new float[cols];
        float[] A() => new float[n]; U = A(); V = A(); W = A(); Air = A(); Au = A(); Av = A(); Aw = A(); Fill = A(); u0 = A(); v0 = A(); w0 = A(); u1 = A(); v1 = A(); w1 = A(); p = A(); nutH = A(); nutV = A(); air2 = A(); PushX = A(); PushY = A(); PushZ = A(); Bubbles = A(); Eta = new float[cols]; Wet = new bool[n]; fu = new bool[n]; fv = new bool[n]; fw = new bool[n];
        Su = new double[n]; Sv = new double[n]; Sw = new double[n]; Se = new double[cols]; Sk = new double[n]; Sa = new double[n]; first = new int[cols]; last = new int[cols];
        // Bed and surface are moved by less than a fifth of a cell where they would leave a sliver.
        for (int k = 0; k < nz; k++) for (int i = 0; i < nx; i++)
            {
                int q = (k + 1) * Nx + i + 1; float b = (bed[k * nx + i] - low) / dy, t = (top[k * nx + i] - low) / dy; if (t - b < .2f) { this.bed[q] = this.top[q] = 0; continue; }
                float fb = MathF.Floor(b), ft = MathF.Floor(t); if (b - fb > .65f) b = b - fb > .82f ? fb + 1 : fb + .65f; if (t - ft < .35f) t = t - ft < .18f ? ft : ft + .35f; if (t <= b) { t = MathF.Max(t, b + .35f); }
                this.bed[q] = b; this.top[q] = t;
            }
        for (int k = 1; k < Nz - 1; k++) for (int j = 1; j < Ny - 1; j++) for (int i = 1; i < Nx - 1; i++) { int q = k * Nx + i, c = At(i, j, k); float f = Math.Clamp(Math.Min(j, this.top[q]) - Math.Max(j - 1, this.bed[q]), 0, 1); if (f < .01f || solid != null && solid(i, j, k)) f = 0; Fill[c] = f; Wet[c] = f > 0; }
        for (int k = 1; k < Nz; k++) for (int j = 1; j < Ny; j++) for (int i = 1; i < Nx; i++)
                {
                    int c = At(i, j, k), q = k * Nx + i; if (!Wet[c]) continue;
                    float Side(int o, int r) => Wet[o] ? Math.Max(.05f, Math.Min(Math.Min(j, .5f * (this.top[q] + this.top[r])) - Math.Max(j - 1, Math.Max(this.bed[q], this.bed[r])), Math.Min(Fill[c], Fill[o]))) : 0;
                    Au[c] = Side(c - 1, q - 1); Aw[c] = Side(c - North, q - Nx); Av[c] = Wet[c - Up] ? 1 : 0;
                }
        // Distance to the bed, and which cells touch the ground.
        for (int k = 1; k < Nz - 1; k++) for (int i = 1; i < Nx - 1; i++) { int q = k * Nx + i, f = 0, l = 0; for (int j = 1; j < Ny - 1; j++) if (Wet[At(i, j, k)]) { if (f == 0) f = j; l = j; } first[q] = f; last[q] = l; }
        lu = Lists(Au, 1); lv = Lists(Av, Up); lw = Lists(Aw, North); lc = new int[Nz][]; for (int k = 0; k < Nz; k++) { var a = new List<int>(); for (int c = k * North; c < (k + 1) * North; c++) if (Wet[c]) a.Add(c); lc[k] = a.ToArray(); }
        r = A(); z = A(); s = A(); ap = A(); cu = A(); cv = A(); cw = A(); diag = A(); tri = A();
    }
    int[][] Lists(float[] open, int side) { var o = new int[Nz][]; for (int k = 0; k < Nz; k++) { var a = new List<int>(); for (int c = k * North; c < (k + 1) * North; c++) if (open[c] > 0 && Wet[c] && Wet[c - side]) a.Add(c); o[k] = a.ToArray(); } return o; }
    public int At(int i, int j, int k) => k * North + j * Up + i;
    public float BedOf(int q) => bed[q]; public float TopOf(int q) => top[q]; public int First(int q) => first[q]; public int Last(int q) => last[q];
    /// <summary>Columns that no open face connects to the biggest body of water. A puddle can't get rid of what falls into it, so it must not be part of the pool.</summary>
    public bool[] Puddles()
    {
        var part = new int[Count]; int parts = 0, big = 0, most = 0; var todo = new Stack<int>();
        for (int s0 = 0; s0 < Count; s0++) { if (!Wet[s0] || part[s0] != 0) continue; parts++; int n = 0; part[s0] = parts; todo.Push(s0); while (todo.Count > 0) { int c = todo.Pop(); n++; void Go(int o, float open) { if (open > 0 && Wet[o] && part[o] == 0) { part[o] = parts; todo.Push(o); } } Go(c - 1, Au[c]); Go(c + 1, Au[c + 1]); Go(c - Up, Av[c]); Go(c + Up, Av[c + Up]); Go(c - North, Aw[c]); Go(c + North, Aw[c + North]); } if (n > most) { most = n; big = parts; } }
        var o = new bool[Nx * Nz]; for (int c = 0; c < Count; c++) if (Wet[c] && part[c] != big) o[c / North * Nx + c % North % Nx] = true; return o;
    }
    /// <summary>Sets the flow through a face for good. area: how much of the face is open. The face may lead into a dry cell: that is where water enters or leaves.</summary>
    public void Fix(char axis, int c, float speed, float open) { var (f, a, v) = axis == 'u' ? (fu, Au, U) : axis == 'v' ? (fv, Av, V) : (fw, Aw, W); f[c] = true; a[c] = open; v[c] = speed; }
    public void Ready() { foreach (var (l, f) in new[] { (lu, fu), (lv, fv), (lw, fw) }) for (int k = 0; k < Nz; k++) l[k] = Array.FindAll(l[k], c => !f[c]); }

    // Upwind slope of f along one axis, third order where the water reaches far enough.
    static unsafe float Slope(float* f, float* open, int c, int d, float v)
    {
        if (v == 0) return 0; if (v < 0) { d = -d; } float f0 = f[c]; if (open[c - d] <= 0) return 0; float m = f[c - d]; float g = open[c + d] > 0 && open[c - 2 * d] > 0 ? (2 * f[c + d] + 3 * f0 - 6 * m + f[c - 2 * d]) * (1f / 6) : f0 - m; return Math.Abs(v) * g;
    }
    // The same along the speed's own direction, where a closed face is a wall the water stands still at.
    static unsafe float Ahead(float* f, float* open, int c, int d, float v)
    {
        if (v == 0) return 0; if (v < 0) d = -d; float f0 = f[c]; if (open[c - d] <= 0) return Math.Abs(v) * f0; float m = f[c - d]; return Math.Abs(v) * (2 * f[c + d] + 3 * f0 - 6 * m + f[c - 2 * d]) * (1f / 6);
    }
    static unsafe float Bend(float* f, float* open, int c, int d) { float f0 = f[c], s = 0; if (open[c - d] > 0) s += f[c - d] - f0; if (open[c + d] > 0) s += f[c + d] - f0; return s; }

    unsafe void Mixing()
    {
        float lh = .17f * MathF.Pow(D * D * Dy, 1 / 3f), lh2 = lh * lh;
        Parallel.For(1, Nz - 1, k =>
        {
            fixed (float* u = U, v = V, w = W) foreach (int c in lc[k])
                {
                    int q = k * Nx + (c - k * North) % Nx, j = (c - k * North) / Nx; float h = Math.Max(.1f, top[q] - bed[q]) * Dy, a = Math.Clamp((j - .5f - bed[q]) * Dy, .05f * h, h), l = Slippery ? lh : Math.Min(Karman * a * MathF.Sqrt(Math.Max(.05f, 1 - a / h)), Longest * h);
                    float ux = (u[c + 1] - u[c]) / D, wz = (w[c + North] - w[c]) / D, vy = (v[c + Up] - v[c]) / Dy, uz = ((u[c + North] + u[c + North + 1]) - (u[c - North] + u[c - North + 1])) / (4 * D), wx = ((w[c + 1] + w[c + 1 + North]) - (w[c - 1] + w[c - 1 + North])) / (4 * D);
                    bool lo = Wet[c - Up], hi = Wet[c + Up]; float uy = 0, wy = 0; if (lo || hi) { int a1 = hi ? c + Up : c, a0 = lo ? c - Up : c; float g = 1 / (2 * Dy * (lo && hi ? 2 : 1)); uy = (u[a1] + u[a1 + 1] - u[a0] - u[a0 + 1]) * g; wy = (w[a1] + w[a1 + North] - w[a0] - w[a0 + North]) * g; }
                    float hs = 2 * (ux * ux + wz * wz + vy * vy) + (uz + wx) * (uz + wx), vs = uy * uy + wy * wy; nutH[c] = Math.Min(lh2 * MathF.Sqrt(hs + vs), .5f); nutV[c] = Math.Min(l * l * MathF.Sqrt(vs) + lh2 * MathF.Sqrt(hs), .3f);
                }
        });
    }

    unsafe void Push(float[] U, float[] V, float[] W, float[] ou, float[] ov, float[] ow, float dt, bool pressure)
    {
        float hd = 1 / D, hy = 1 / Dy, d2 = hd * hd, y2 = hy * hy, ps = pressure ? dt : 0;
        Parallel.For(1, Nz - 1, k =>
        {
            fixed (float* u = U, v = V, w = W, au = Au, av = Av, aw = Aw, P = p, nh = nutH, nv = nutV, b0 = this.U, b1 = this.V, b2 = this.W)
            {
                foreach (int c in lu[k])
                {
                    float vv = .25f * (v[c] + v[c - 1] + v[c + Up] + v[c - 1 + Up]), ww = .25f * (w[c] + w[c - 1] + w[c + North] + w[c - 1 + North]), a = u[c], g = 0; float conv = Ahead(u, au, c, 1, a) * hd + Slope(u, au, c, Up, vv) * hy + Slope(u, au, c, North, ww) * hd;
                    float h = .5f * (nh[c] + nh[c - 1]); g = h * d2 * (Bend(u, au, c, 1) + Bend(u, au, c, North)); if (au[c - Up] > 0) g += .25f * (nv[c] + nv[c - 1] + nv[c - Up] + nv[c - 1 - Up]) * y2 * (u[c - Up] - a); if (au[c + Up] > 0) g += .25f * (nv[c] + nv[c - 1] + nv[c + Up] + nv[c - 1 + Up]) * y2 * (u[c + Up] - a);
                    float drag = Ground(c, au, c - Up, Fill[c] + Fill[c - 1], a, ww, North, au); ou[c] = (b0[c] + dt * (g - conv + .5f * (PushX[c] + PushX[c - 1])) - ps * (P[c] - P[c - 1]) * hd) / (1 + dt * drag);
                }
                foreach (int c in lw[k])
                {
                    float vv = .25f * (v[c] + v[c - North] + v[c + Up] + v[c - North + Up]), uu = .25f * (u[c] + u[c - North] + u[c + 1] + u[c - North + 1]), a = w[c], g; float conv = Ahead(w, aw, c, North, a) * hd + Slope(w, aw, c, Up, vv) * hy + Slope(w, aw, c, 1, uu) * hd;
                    float h = .5f * (nh[c] + nh[c - North]); g = h * d2 * (Bend(w, aw, c, 1) + Bend(w, aw, c, North)); if (aw[c - Up] > 0) g += .25f * (nv[c] + nv[c - North] + nv[c - Up] + nv[c - North - Up]) * y2 * (w[c - Up] - a); if (aw[c + Up] > 0) g += .25f * (nv[c] + nv[c - North] + nv[c + Up] + nv[c - North + Up]) * y2 * (w[c + Up] - a);
                    float drag = Ground(c, aw, c - Up, Fill[c] + Fill[c - North], a, uu, 1, aw); ow[c] = (b2[c] + dt * (g - conv + .5f * (PushZ[c] + PushZ[c - North])) - ps * (P[c] - P[c - North]) * hd) / (1 + dt * drag);
                }
                foreach (int c in lv[k])
                {
                    float uu = .25f * (u[c] + u[c + 1] + u[c - Up] + u[c + 1 - Up]), ww = .25f * (w[c] + w[c + North] + w[c - Up] + w[c + North - Up]), a = v[c]; float conv = Ahead(v, av, c, Up, a) * hy + Slope(v, av, c, 1, uu) * hd + Slope(v, av, c, North, ww) * hd;
                    float h = .5f * (nh[c] + nh[c - Up]), g = h * (d2 * (Bend(v, av, c, 1) + Bend(v, av, c, North)) + y2 * Bend(v, av, c, Up)); float lift = G * .5f * (Air[c] + Air[c - Up]);
                    ov[c] = b1[c] + dt * (g - conv + lift + .5f * (PushY[c] + PushY[c - Up])) - ps * (P[c] - P[c - Up]) * hy;
                }
            }
        });
    }
    // Pull of the bed under a face, and of walls beside it, from the log law, as a rate.
    unsafe float Ground(int c, float* open, int under, float fill2, float a, float b, int side, float* o2)
    {
        if (Slippery) return 0; float speed = MathF.Sqrt(a * a + b * b), t = 0; if (open[under] <= 0) { float y = Math.Max(.1f, .5f * fill2) * Dy, l = Karman / (MathF.Log(Math.Max(3f, y / Roughness)) - 1f + 1e-3f); l = Math.Min(l, .5f); t += l * l * speed / y; }
        float ls = Karman / (MathF.Log(Math.Max(3f, D / Roughness)) - 1f); if (o2[c - side] <= 0) t += ls * ls * Math.Abs(a) / D; if (o2[c + side] <= 0) t += ls * ls * Math.Abs(a) / D; return t;
    }

    void Bubble(float dt)
    {
        Parallel.For(1, Nz - 1, k =>
        {
            float[] a = Air, n = air2;
                foreach (int c in lc[k])
                {
                    float F(float s, int up, int down) => s > 0 ? s * a[up] : s * a[down]; // small eddies spread them too
                    float Mix(int o, float open, float d, float nu) => open > 0 && Wet[o] ? nu * open / d * (a[o] - a[c]) : 0;
                    float g = (F(U[c] * Au[c], c - 1, c) - F(U[c + 1] * Au[c + 1], c, c + 1) + F(W[c] * Aw[c], c - North, c) - F(W[c + North] * Aw[c + North], c, c + North)) / D;
                    g += (Mix(c - 1, Au[c], D, nutH[c]) + Mix(c + 1, Au[c + 1], D, nutH[c]) + Mix(c - North, Aw[c], D, nutH[c]) + Mix(c + North, Aw[c + North], D, nutH[c])) / D;
                    float lo = Wet[c - Up] ? F(V[c] + Rise, c - Up, c) : 0, hi = Wet[c + Up] ? F(V[c + Up] + Rise, c, c + Up) : Rise * a[c]; // at the surface bubbles burst
                    if (Wet[c - Up]) g += nutV[c] / Dy * (a[c - Up] - a[c]) / Dy; if (Wet[c + Up]) g += nutV[c] / Dy * (a[c + Up] - a[c]) / Dy;
                    // the water that squeezes into or out of a cell while the surface moves carries its own air
                    float div = (U[c + 1] * Au[c + 1] - U[c] * Au[c] + W[c + North] * Aw[c + North] - W[c] * Aw[c]) / D + ((Wet[c + Up] ? V[c + Up] : 0) - (Wet[c - Up] ? V[c] : 0)) / Dy;
                    n[c] = Math.Clamp(a[c] + dt / Math.Max(.35f, Fill[c]) * (g + (lo - hi) / Dy + a[c] * div + Bubbles[c]), 0, .42f);
                }
        });
        (Air, air2) = (air2, Air);
    }

    // ---- pressure: conjugate gradients, with every column solved exactly as the first guess
    readonly float[] r, z, s, ap, cu, cv, cw, diag, tri; float built = -1; bool lidBuilt;
    void Build(float dt)
    {
        if (built == dt && lidBuilt == RigidLid) return; built = dt; lidBuilt = RigidLid; Array.Clear(cu); Array.Clear(cv); Array.Clear(cw); Array.Clear(diag); float sx = dt * Dy, sy = dt * D * D / Dy;
        for (int k = 1; k < Nz - 1; k++) { foreach (int c in lu[k]) cu[c] = sx * Au[c]; foreach (int c in lw[k]) cw[c] = sx * Aw[c]; foreach (int c in lv[k]) cv[c] = sy * Av[c]; }
        for (int k = 1; k < Nz - 1; k++) foreach (int c in lc[k]) { diag[c] = cu[c] + cu[c + 1] + cv[c] + cv[c + Up] + cw[c] + cw[c + North]; int q = k * Nx + (c - k * North) % Nx; if (!RigidLid && (c - k * North) / Nx == last[q]) diag[c] += D * D / (G * dt); if (diag[c] <= 0) diag[c] = 1; }
        Parallel.For(1, Nz - 1, k => { foreach (int c in lc[k]) tri[c] = 1 / (diag[c] * (RigidLid ? 1.0001f : 1) - cv[c] * cv[c] * tri[c - Up]); });
    }
    unsafe void Guess() => Parallel.For(1, Nz - 1, k => { var l = lc[k]; fixed (float* Z = z, R = r, T = tri, C = cv) { foreach (int c in l) Z[c] = (R[c] + C[c] * Z[c - Up]) * T[c]; for (int n = l.Length - 1; n >= 0; n--) { int c = l[n]; Z[c] += T[c] * C[c + Up] * Z[c + Up]; } } });
    double Dot(float[] a, float[] b) { var t = new double[Nz]; Parallel.For(1, Nz - 1, k => { double x = 0; foreach (int c in lc[k]) x += a[c] * (double)b[c]; t[k] = x; }); double q = 0; foreach (double x in t) q += x; return q; }
    unsafe void Times(float[] a, float[] o) => Parallel.For(1, Nz - 1, k => { fixed (float* A = a, O = o, x = cu, y = cv, w = cw, d = diag) foreach (int c in lc[k]) O[c] = d[c] * A[c] - x[c] * A[c - 1] - x[c + 1] * A[c + 1] - y[c] * A[c - Up] - y[c + Up] * A[c + Up] - w[c] * A[c - North] - w[c + North] * A[c + North]; });

    /// <summary>Makes the flow close: what enters a cell leaves it, or lifts the surface. worst: largest leak allowed, as a speed over a whole cell side.</summary>
    unsafe void Close(float dt, float worst, int most)
    {
        Build(dt); float ax = Dy * D, ay = D * D;
        Parallel.For(1, Nz - 1, k => { foreach (int c in lc[k]) { float g = ax * (U[c + 1] * Au[c + 1] - U[c] * Au[c] + W[c + North] * Aw[c + North] - W[c] * Aw[c]) + ay * (V[c + Up] * Av[c + Up] - V[c] * Av[c]); int q = k * Nx + (c - k * North) % Nx; if (!RigidLid && (c - k * North) / Nx == last[q]) g -= ay * Eta[q] / dt; r[c] = -g; } });
        // P is pressure over density. Both sides are in m3/s.
        Parallel.For(1, Nz - 1, k => { foreach (int c in lc[k]) s[c] = p[c]; }); Times(s, ap); Parallel.For(1, Nz - 1, k => { foreach (int c in lc[k]) r[c] -= ap[c]; }); Guess(); Parallel.For(1, Nz - 1, k => { foreach (int c in lc[k]) s[c] = z[c]; }); double rz = Dot(r, z); int n = 0;
        for (; n < most; n++)
        {
            var big = new float[Nz]; Parallel.For(1, Nz - 1, k => { float m = 0; foreach (int c in lc[k]) m = Math.Max(m, Math.Abs(r[c])); big[k] = m; }); float w0 = 0; foreach (float m in big) w0 = Math.Max(w0, m); if (w0 < worst * ay) break;
            Times(s, ap); double sap = Dot(s, ap); if (sap <= 0) break; float al = (float)(rz / sap); Parallel.For(1, Nz - 1, k => { foreach (int c in lc[k]) { p[c] += al * s[c]; r[c] -= al * ap[c]; } });
            Guess(); double next = Dot(r, z); float be = (float)(next / rz); rz = next; Parallel.For(1, Nz - 1, k => { foreach (int c in lc[k]) s[c] = z[c] + be * s[c]; });
        }
        LastIterations = n;
        Parallel.For(1, Nz - 1, k => { foreach (int c in lu[k]) U[c] -= dt / D * (p[c] - p[c - 1]); foreach (int c in lw[k]) W[c] -= dt / D * (p[c] - p[c - North]); foreach (int c in lv[k]) V[c] -= dt / Dy * (p[c] - p[c - Up]); });
        if (!RigidLid) Parallel.For(1, Nz - 1, k => { for (int i = 1; i < Nx - 1; i++) { int q = k * Nx + i; if (last[q] > 0) Eta[q] = p[At(i, last[q], k)] / G; } });
    }

    public (float speed, int cell) Fastest() { var t = new (float, int)[Nz]; Parallel.For(1, Nz - 1, k => { foreach (int c in lc[k]) { float m = (Math.Abs(U[c]) + Math.Abs(W[c])) / D + Math.Abs(V[c]) / Dy; if (!(m <= t[k].Item1)) t[k] = (m, c); } }); var b = (0f, 0); foreach (var x in t) if (!(x.Item1 <= b.Item1)) b = x; return b; }

    public float Step(bool measure, float courant = .7f, float longest = .08f)
    {
        float dt = Math.Min(longest, courant / Math.Max(1e-3f, Fastest().speed)); dt = MathF.Pow(2, MathF.Floor(MathF.Log2(dt) * 4) / 4); // in few sizes, so that the pressure's numbers can be kept
        Mixing(); foreach (var (a, b) in new[] { (U, u0), (V, v0), (W, w0), (U, u1), (V, v1), (W, w1) }) Array.Copy(a, b, Count);
        Push(U, V, W, u0, v0, w0, .5f * dt, true); Push(u0, v0, w0, u1, v1, w1, dt, false); Array.Copy(u1, U, Count); Array.Copy(v1, V, Count); Array.Copy(w1, W, Count);
        Close(dt, 2e-3f, 60); Bubble(dt); Time += dt;
        if (measure) { Weight += dt; Parallel.For(1, Nz - 1, k => { foreach (int c in lc[k]) { float a = U[c], b = V[c], d = W[c]; Su[c] += a * dt; Sv[c] += b * dt; Sw[c] += d * dt; Sa[c] += Air[c] * dt; float n = Math.Max(nutH[c], 0) / (.1f * MathF.Pow(D * D * Dy, 1 / 3f)); Sk[c] += (a * a + b * b + d * d + 2 * n * n) * dt; } for (int i = 1; i < Nx - 1; i++) Se[k * Nx + i] += Eta[k * Nx + i] * dt; }); }
        return dt;
    }
    /// <summary>Turns the averages into the flow itself, closed to within a hair under a surface that stands still.</summary>
    public void Average()
    {
        float w = (float)(1 / Weight); Parallel.For(1, Nz - 1, k => { foreach (int c in lu[k]) U[c] = (float)(Su[c] * w); foreach (int c in lv[k]) V[c] = (float)(Sv[c] * w); foreach (int c in lw[k]) W[c] = (float)(Sw[c] * w); foreach (int c in lc[k]) Air[c] = (float)(Sa[c] * w); });
        Array.Clear(p); RigidLid = true; Close(1, 2e-6f, 4000);
    }
    /// <summary>Turbulent speed per direction in a cell.</summary>
    public float Turbulence(int c) { double w = 1 / Weight, u = Su[c] * w, v = Sv[c] * w, d = Sw[c] * w; return (float)Math.Sqrt(Math.Max(0, Sk[c] * w - u * u - v * v - d * d) / 3); }
}
