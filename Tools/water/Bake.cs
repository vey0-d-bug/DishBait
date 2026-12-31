using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Leviathan.Core;
using Leviathan.Water;
using Unity.Mathematics;
using UnityEngine;

/// <summary>Works out the current of the Jersey reef and writes it for the game: first the whole map, then the reef with its wrecks in 3D, once for flood and once for ebb.</summary>
public static class Bake
{
    // The box: 1 m x 0.5 m x 1 m cells round all ten wrecks, from below the lowest sand to the surface.
    const int Bx = 124, By = 50, Bz = 124, MapN = 501; static readonly float3 Size = new float3(Bx, By * .5f, Bz);
    /// <summary>Depth-averaged current in 23.5 m of water at the biggest spring flood, m/s. Charts give 8 to 20 cm/s for the main tide in this part of the ocean; an ordinary one here peaks near 12.</summary>
    const float ShelfSpeed = .21f;
    /// <summary>Average speed in the inlet at the biggest spring tide. NOAA's station in it (ACT4001) runs up to 3.1 knots on the flood and 3.3 on the ebb at the surface in mid channel; the average over the channel is near 0.7 of that.</summary>
    const float InletSpeed = 1.14f, LatticeSpeed = .09f, LidAbove = 6f; // metres from the top of the highest wreck to the lid; above it the current is as in open water

    const float West = -58, South = -48; static float3 Origin; static float Lid;

    public static void Run(string heights, string output, float cell, float turnovers)
    {
        var bed = Bathymetry.Load(heights); var wrecks = new WreckShapes(bed); var map = new short[2][]; var box = new short[2][];
        // The box reaches from just below the lowest sand, in steps of half a metre, to the surface or above.
        float deepest = 0, top = -100; for (int k = 0; k <= Bz; k++) for (int i = 0; i <= Bx; i++) deepest = Math.Min(deepest, bed.HeightAt(West + i, South + k)); foreach (var w in Middle(wrecks)) top = Math.Max(top, w.Position.y + w.Height);
        Origin = new float3(West, MathF.Floor(deepest * 2) / 2 - .5f, South); if (Origin.y + Size.y < 0) throw new Exception($"the box is {Size.y} m high, and the bottom goes down to {deepest:0.0} m"); Lid = Math.Min(-1, top + LidAbove); Console.WriteLine($"reef {ReefWater.MeanDepth(bed):0.0} m deep, {-deepest:0.0} at most, wrecks up to {top:0.0}, lid at {Lid:0.0}");
        for (int state = 0; state < 2; state++)
        {
            var clock = Stopwatch.StartNew(); var flat = new Shallow(bed, state == 0 ? 1 : -1, ShelfSpeed, InletSpeed); flat.Run(5);
            map[state] = new short[MapN * MapN * 2]; for (int j = 0; j < MapN; j++) for (int i = 0; i < MapN; i++) { float x = Shallow.West + i / (MapN - 1f) * Shallow.N * Shallow.Cell, z = Shallow.South + j / (MapN - 1f) * Shallow.N * Shallow.Cell; var (u, w) = bed.DepthAt(x, z) > .2f ? flat.At(x, z) : (0, 0); map[state][(j * MapN + i) * 2] = Pack(u); map[state][(j * MapN + i) * 2 + 1] = Pack(w); }
            var (ru, rw) = flat.At(4, 14); var (iu, iw) = flat.At(-6094, 648); Console.WriteLine($"{(state == 0 ? "flood" : "ebb")}: reef {ru:0.000} east {rw:0.000} north m/s, inlet {MathF.Sqrt(iu * iu + iw * iw):0.00} m/s in the middle of its {flat.Throat:0} m2, {clock.Elapsed.TotalSeconds:0} s");
            string part = output + (state == 0 ? ".flood" : ".ebb"); // a finished state is kept, so a stopped run goes on from there
            if (System.IO.File.Exists(part)) box[state] = MemoryMarshal.Cast<byte, short>(System.IO.File.ReadAllBytes(part)).ToArray();
            else { box[state] = Reef(bed, wrecks, flat, ru, rw, cell, turnovers, part + ".half"); System.IO.File.WriteAllBytes(part, MemoryMarshal.AsBytes<short>(box[state]).ToArray()); System.IO.File.Delete(part + ".half"); }
        }
        new FlowField(Shallow.N * Shallow.Cell, MapN, map[0], map[1], Origin, Size, Bx, By, Bz, box[0], box[1], new float2(Shallow.West + Shallow.N * Shallow.Cell / 2, Shallow.South + Shallow.N * Shallow.Cell / 2)).Save(output); Console.WriteLine($"wrote {output}: {new System.IO.FileInfo(output).Length / 1e6:0.0} MB");
    }
    /// <summary>Only the map, as plain east and north speeds in rows from the south, to look at.</summary>
    public static void Map(string heights, string folder)
    {
        var bed = Bathymetry.Load(heights); Parallel.For(0, 2, state => { var clock = Stopwatch.StartNew(); var flat = new Shallow(bed, state == 0 ? 1 : -1, ShelfSpeed, InletSpeed); flat.Run(5); var o = new float[MapN * MapN * 2]; for (int k = 0; k < MapN * MapN; k++) (o[2 * k], o[2 * k + 1]) = flat.At(Shallow.West + k % MapN * 20f, Shallow.South + k / MapN * 20f); System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, state == 0 ? "flood.f32" : "ebb.f32"), MemoryMarshal.AsBytes<float>(o).ToArray()); var (ru, rw) = flat.At(4, 14); Console.WriteLine($"throat {flat.Throat:0} m2, reef {ru:0.000} {rw:0.000}, {clock.Elapsed.TotalSeconds:0} s"); });
    }
    /// <summary>The ten in the middle of the reef. Those further out are too small and too far apart to change each other's current.</summary>
    static WreckShapes.Wreck[] Middle(WreckShapes w) => w.All[..WorldLayout.Reef.Length];
    static short Pack(float v) => (short)Math.Clamp(MathF.Round(v * FlowField.Units), -32767, 32767);

    static short[] Reef(Bathymetry bed, WreckShapes wrecks, Shallow flat, float ru, float rw, float cell, float turnovers, string half)
    {
        var clock = Stopwatch.StartNew(); float speed = MathF.Sqrt(ru * ru + rw * rw), sx = ru / speed, sz = rw / speed; // the lattice's x runs with the current, its z across it
        float s0 = 1e9f, s1 = -1e9f, t0 = 1e9f, t1 = -1e9f; foreach (var w in Middle(wrecks)) { float s = w.Position.x * sx + w.Position.z * sz, t = -w.Position.x * sz + w.Position.z * sx; s0 = Math.Min(s0, s - 9); s1 = Math.Max(s1, s + 9); t0 = Math.Min(t0, t - 9); t1 = Math.Max(t1, t + 9); }
        s0 -= 24; s1 += 42; t0 -= 20; t1 += 20; float low = Origin.y + .1f, depth = ReefWater.MeanDepth(bed), flatBed = -depth; int nx = (int)((s1 - s0) / cell), ny = (int)((Lid - low) / cell), nz = (int)((t1 - t0) / cell); cell = (Lid - low) / ny;
        using var l = new Lattice(nx, ny, nz); l.Friction = SeaFormulas.Karman / MathF.Log(.5f * cell / SeaFormulas.BedRoughness);
        Vector3 World(float x, float y, float z) { float s = s0 + (x - .5f) * cell, t = t0 + (z - .5f) * cell; return new Vector3(s * sx - t * sz, low + (y - .5f) * cell, s * sz + t * sx); }
        // Near the rim the sand is level, so that the sides fit together.
        float Sand(float x, float z) { Vector3 p = World(x, 1, z); float rim = Math.Min(Math.Min(x, l.Nx - x), Math.Min(z, l.Nz - z)) * cell; return Mathf.Lerp(flatBed, bed.HeightAt(p.x, p.z), Mathf.Clamp01((rim - 2) / 8)); }
        Parallel.For(0, l.Nz + 2, z => { for (int x = 0; x < l.Nx + 2; x++) { float h = Sand(x, z); for (int y = 0; y < l.Ny + 2; y++) if (y == 0 || low + (y - .5f) * cell < h) l.SetWall(x, y, z, Lattice.Solid); } });
        Parallel.For(1, l.Nz + 1, z =>
        {
            for (int y = 1; y <= l.Ny; y++) for (int x = 1; x <= l.Nx; x++)
                {
                    if (l.IsSolid(x, y, z)) continue; uint m = 0; Vector3 p = World(x, y, z); bool steel = wrecks.Distance(p, 2 * cell) < 1.5f * cell;
                    for (int q = 1; q < 19; q++) { int a = x - Lattice.Cx[q], b = y - Lattice.Cy[q], c = z - Lattice.Cz[q]; if (l.IsSolid(a, b, c) || steel && wrecks.Blocks(p, World(a, b, c), 0)) m |= 1u << q; }
                    if (m != 0) l.SetWall(x, y, z, m);
                    for (int up = 3; up > 0; up--) if (y - up >= 0 && l.IsSolid(x, y - up, z)) { for (int k = up; k > 0; k--) if (l.IsSolid(x, y - k, z)) up = k; l.SetGround(x, y, z, up); break; }
                }
        });
        float Law(int y) => LatticeSpeed * SeaFormulas.Profile(Math.Max(.1f, low + (y - .5f) * cell - flatBed), depth);
        var law = new float[l.Ny + 2]; var churn = new float[l.Ny + 2]; for (int y = 1; y <= l.Ny; y++) { law[y] = Law(y); churn[y] = LatticeSpeed * SeaFormulas.OpenTurbulence(low + (y - .5f) * cell - flatBed, depth); }
        // The water that arrives is already turbulent, as open tidal flow is. The swirls are worked out on a coarse sheet that slides in with the current.
        var swirls = new Turbulence(77, 5 * cell, 14f, 24); l.Inflow = (y, z, n) => { float3 q = swirls.At(new float3(-n * LatticeSpeed * cell, y * cell, z * cell), 0); return (law[y] + q.x * churn[y], q.y * churn[y], q.z * churn[y]); };
        l.Fill((x, y, z) => (y < 1 || y > l.Ny ? 0 : law[y], 0, 0)); long pass = (long)(l.Nx / LatticeSpeed), settle = (long)(1.2 * pass), end = settle + (long)(turnovers * pass);
        if (l.Load(half)) Console.WriteLine($"  goes on from step {l.Steps} of {end}"); long began = l.Steps; clock.Restart(); var kept = Stopwatch.StartNew();
        for (long n = began; n < end; n++) { if (kept.Elapsed.TotalMinutes > 5) { l.Save(half); kept.Restart(); } l.Step(n >= settle && n % 6 == 0); if (n % 1000 == 999) { var f = l.Fastest(); if (!(f.speed < .5f)) throw new Exception($"the flow blew up at step {n}: {f}"); } if (n == began + 200) Console.WriteLine($"  {l.Nx} x {l.Ny} x {l.Nz} cells of {cell:0.00} m, {end} steps, {200.0 * l.Nx * l.Ny * l.Nz / clock.Elapsed.TotalSeconds / 1e6:0} million cells a second, about {(end - began) * clock.Elapsed.TotalSeconds / 200 / 60:0} min"); }

        var o = new short[Bx * By * Bz * 4]; var speeds = new (float x, float z)[Bx * Bz]; for (int k = 0; k < Bz; k++) for (int i = 0; i < Bx; i++) speeds[k * Bx + i] = flat.At(Origin.x + i + .5f, Origin.z + k + .5f);
        Parallel.For(0, Bz, k =>
        {
            for (int i = 0; i < Bx; i++)
            {
                float x = Origin.x + i + .5f, z = Origin.z + k + .5f, ground = bed.HeightAt(x, z); var (mu, mw) = speeds[k * Bx + i]; float local = MathF.Sqrt(mu * mu + mw * mw), edge = Mathf.Clamp01((Math.Min(Math.Min(i, Bx - 1 - i), Math.Min(k, Bz - 1 - k)) - .5f) / 6f); int first = -1;
                for (int j = 0; j < By; j++)
                {
                    float y = Origin.y + (j + .5f) * .5f, above = y - ground; int at = ((k * By + j) * Bx + i) * 4; if (above <= .02f) continue; if (first < 0) first = j;
                    float s = x * sx + z * sz, t = -x * sz + z * sx; var (u, v, w, r) = Cells(l, (s - s0) / cell + .5f, (y - low) / cell + .5f, (t - t0) / cell + .5f); float g = local / LatticeSpeed, inside = edge * Mathf.Clamp01((Lid - .5f - y) / 3f); // to m/s
                    float f = SeaFormulas.Profile(above, -ground), open = SeaFormulas.OpenTurbulence(above, -ground) * local; float3 calm = new float3(mu * f, 0, mw * f), reef = new float3((u * sx - w * sz) * g, v * g, (u * sz + w * sx) * g);
                    o[at] = Pack(Mathf.Lerp(calm.x, reef.x, inside)); o[at + 1] = Pack(Mathf.Lerp(0, reef.y, inside)); o[at + 2] = Pack(Mathf.Lerp(calm.z, reef.z, inside)); o[at + 3] = Pack(Mathf.Lerp(open, Math.Max(r * g, .3f * open), inside));
                }
                // Cells inside the sand hold half of the first free one, so that the current right on the bottom comes out as the log law has it.
                for (int j = 0; j < first; j++) for (int c = 0; c < 4; c++) { int from = ((k * By + first) * Bx + i) * 4 + c; o[((k * By + j) * Bx + i) * 4 + c] = (short)(c == 1 ? 0 : c == 3 ? o[from] : o[from] / 2); }
            }
        });
        Console.WriteLine($"  done in {clock.Elapsed.TotalMinutes:0.0} min"); return o;
    }

    // Average of the free lattice cells round a point.
    static (float, float, float, float) Cells(Lattice l, float x, float y, float z)
    {
        int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y), k = (int)MathF.Floor(z); x -= i; y -= j; z -= k; float a = 0, b = 0, c = 0, d = 0, sum = 1e-6f;
        for (int q = 0; q < 8; q++)
        {
            int p = Math.Clamp(i + (q & 1), 1, l.Nx), r = Math.Clamp(j + (q >> 1 & 1), 1, l.Ny), s = Math.Clamp(k + (q >> 2), 1, l.Nz); if (l.IsSolid(p, r, s)) continue;
            float g = ((q & 1) == 0 ? 1 - x : x) * ((q >> 1 & 1) == 0 ? 1 - y : y) * ((q >> 2) == 0 ? 1 - z : z); var m = l.Mean(p, r, s); a += g * m.u; b += g * m.v; c += g * m.w; d += g * m.rms; sum += g;
        }
        return (a / sum, b / sum, c / sum, d / sum);
    }

    /// <summary>A small run that is stopped, saved, loaded and finished has to end exactly like one that wasn't stopped. Returns the largest difference.</summary>
    public static float Resume()
    {
        string file = System.IO.Path.GetTempFileName(); Lattice Make() { var l = new Lattice(48, 16, 24); for (int z = 0; z < l.Nz + 2; z++) for (int x = 0; x < l.Nx + 2; x++) l.SetWall(x, 0, z, Lattice.Solid); for (int z = 1; z <= l.Nz; z++) for (int x = 1; x <= l.Nx; x++) { uint m = 0; for (int q = 1; q < 19; q++) if (Lattice.Cy[q] > 0) m |= 1u << q; l.SetWall(x, 1, z, m); l.SetGround(x, 1, z, 1); } var s = new Turbulence(3, 5, 8, 20); l.Inflow = (y, z, n) => { float3 q = s.At(new float3(-n * .09f, y, z), 0); return (.09f + q.x * .008f, q.y * .008f, q.z * .008f); }; l.Fill((x, y, z) => (.09f, 0, 0)); return l; }
        using var a = Make(); for (int n = 0; n < 1500; n++) { if (n == 700) a.Save(file); a.Step(n % 3 == 0); } using var b = Make(); if (!b.Load(file)) return float.NaN; for (int n = 700; n < 1500; n++) b.Step(n % 3 == 0); System.IO.File.Delete(file);
        float off = 0; for (int z = 1; z <= a.Nz; z++) for (int y = 1; y <= a.Ny; y++) for (int x = 1; x <= a.Nx; x++) { var p = a.Mean(x, y, z); var q = b.Mean(x, y, z); off = MathF.Max(off, MathF.Abs(p.u - q.u) + MathF.Abs(p.v - q.v) + MathF.Abs(p.w - q.w) + MathF.Abs(p.rms - q.rms)); } return off;
    }

    /// <summary>
    /// A box across the current on open ground, "wide" times as wide as it is high, and as long as high. Wind tunnel: the water turns round for 1.8 W / (1 + 0.24 W / H) behind it
    /// (Fackrell and Pearce 1981, as the ADMS air quality model uses it): 1.45 heights for a cube and 4.4 for a closed subway car lying across.
    /// </summary>
    public static float Car(int h, int wide)
    {
        int nx = 20 * h, ny = 5 * h, nz = (wide + 9) * h, x0 = 5 * h, z0 = 9 * h / 2, z1 = z0 + wide * h; using var l = new Lattice(nx, ny, nz) { Friction = SeaFormulas.Karman / MathF.Log(.5f / (h * 1e-3f)) };
        bool Block(int x, int y, int z) => y < 1 || x > x0 && x <= x0 + h && y <= h && z > z0 && z <= z1;
        for (int z = 0; z < l.Nz + 2; z++) for (int y = 0; y < ny + 2; y++) for (int x = 0; x < l.Nx + 2; x++) if (Block(x, y, z)) l.SetWall(x, y, z, Lattice.Solid);
        for (int z = 1; z <= l.Nz; z++) for (int y = 1; y <= ny; y++) for (int x = 1; x <= l.Nx; x++) if (!l.IsSolid(x, y, z)) { uint m = 0; for (int q = 1; q < 19; q++) if (l.IsSolid(x - Lattice.Cx[q], y - Lattice.Cy[q], z - Lattice.Cz[q])) m |= 1u << q; if (m != 0) l.SetWall(x, y, z, m); if (y <= 3) l.SetGround(x, y, z, y); }
        float Law(int y) => LatticeSpeed * MathF.Log((y - .5f) / (h * 1e-3f)) / MathF.Log(5e3f);
        var swirls = new Turbulence(3, 5, 1.5f * h, 20); l.Inflow = (y, z, n) => { float3 q = swirls.At(new float3(-n * LatticeSpeed, y, z), 0); const float k = .08f * LatticeSpeed; return (Law(y) + q.x * k, q.y * k, q.z * k); };
        l.Fill((x, y, z) => (y < 1 || y > ny ? 0 : Law(y), 0, 0)); long pass = (long)(l.Nx / LatticeSpeed); for (long n = 0; n < 6 * pass; n++) l.Step(n > 2 * pass && n % 4 == 0);
        for (int x = Math.Min(l.Nx - 2, x0 + 13 * h); x > x0 + h; x--) { float u = 0, v = 0; int mid = (z0 + z1) / 2; for (int z = mid; z <= mid + 1; z++) { u += l.Mean(x, 1, z).u; v += l.Mean(x + 1, 1, z).u; } if (u < 0 && v >= 0) return (x - .5f - u / (v - u) - x0 - h) / h; }
        return float.NaN;
    }

    /// <summary>
    /// The lattice against a measured flow: a cube on the floor of a channel twice its height. Behind it the water turns round for 1.61 cube heights (Martinuzzi and Tropea 1993), and
    /// published large-swirl simulations get 1.38 to 1.69.
    /// </summary>
    public static float Cube(int h)
    {
        int nx = 11 * h, ny = 2 * h, nz = 7 * h, x0 = 3 * h, z0 = 3 * h; using var l = new Lattice(nx, ny, nz) { Lid = false, Friction = .4f / MathF.Log(.5f / (h * 1e-4f)), Viscosity = 1e-4f };
        bool Block(int x, int y, int z) => y < 1 || y > ny || x > x0 && x <= x0 + h && y <= h && z > z0 && z <= z0 + h;
        for (int z = 0; z < l.Nz + 2; z++) for (int y = 0; y < ny + 2; y++) for (int x = 0; x < l.Nx + 2; x++) if (Block(x, y, z)) l.SetWall(x, y, z, Lattice.Solid);
        for (int z = 1; z <= l.Nz; z++) for (int y = 1; y <= ny; y++) for (int x = 1; x <= l.Nx; x++) if (!l.IsSolid(x, y, z)) { uint m = 0; for (int q = 1; q < 19; q++) if (l.IsSolid(x - Lattice.Cx[q], y - Lattice.Cy[q], z - Lattice.Cz[q])) m |= 1u << q; if (m != 0) l.SetWall(x, y, z, m); int up = Math.Min(y, ny + 1 - y); if (up <= 3) l.SetGround(x, y, z, up); }
        float Law(int y) { float d = Math.Min(y - .5f, ny + .5f - y) / h; return LatticeSpeed * 1.14f * MathF.Pow(d, 1 / 7f); }
        var swirls = new Turbulence(3, 5, 1.5f * h, 20); l.Inflow = (y, z, n) => { float3 q = swirls.At(new float3(-n * LatticeSpeed, y, z), 0); const float k = .08f * LatticeSpeed; return (Law(y) + q.x * k, q.y * k, q.z * k); };
        l.Fill((x, y, z) => (y < 1 || y > ny ? 0 : Law(y), 0, 0)); long pass = (long)(l.Nx / LatticeSpeed); for (long n = 0; n < 7 * pass; n++) l.Step(n > 2 * pass && n % 4 == 0);
        // The last place, going downstream, where water near the floor still runs back.
        for (int x = Math.Min(l.Nx - 2, x0 + 6 * h); x > x0 + h; x--) { float u = 0, v = 0; for (int z = z0 + h / 2; z <= z0 + h / 2 + 1; z++) { u += l.Mean(x, 1, z).u; v += l.Mean(x + 1, 1, z).u; } if (u < 0 && v >= 0) return (x - .5f - u / (v - u) - x0 - h) / h; }
        return float.NaN;
    }
}
