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
    const int Bx = 124, By = 50, Bz = 124, MapN = 201; static readonly float3 Origin = new float3(-58, -25, -48), Size = new float3(Bx, By * .5f, Bz);
    /// <summary>Average speed in the inlet at the biggest spring tide. NOAA predicts up to 2.8 knots in mid channel at the surface; the average over the channel is near 0.7 of that.</summary>
    const float InletSpeed = 1f, LatticeSpeed = .09f, Lid = -13f; // the wrecks reach up to -19; above the lid the current is as in open water

    public static void Run(string heights, string output, float cell, float turnovers)
    {
        var bed = Bathymetry.Load(heights); var wrecks = new WreckShapes(bed); var map = new short[2][]; var box = new short[2][];
        for (int state = 0; state < 2; state++)
        {
            var clock = Stopwatch.StartNew(); var flat = new Shallow(bed, state == 0 ? 1 : -1, ReefWater.Reference, InletSpeed); flat.Run(6);
            map[state] = new short[MapN * MapN * 2]; for (int j = 0; j < MapN; j++) for (int i = 0; i < MapN; i++) { float x = (i / (MapN - 1f) - .5f) * bed.Size, z = (j / (MapN - 1f) - .5f) * bed.Size; var (u, w) = bed.DepthAt(x, z) > .2f ? flat.At(x, z) : (0, 0); map[state][(j * MapN + i) * 2] = Pack(u); map[state][(j * MapN + i) * 2 + 1] = Pack(w); }
            var (ru, rw) = flat.At(4, 14); var (iu, iw) = flat.At(-1000, 120); Console.WriteLine($"{(state == 0 ? "flood" : "ebb")}: reef {ru:0.000} east {rw:0.000} north m/s, inlet {iu:0.00} m/s, {clock.Elapsed.TotalSeconds:0} s");
            string part = output + (state == 0 ? ".flood" : ".ebb"); // a finished state is kept, so a stopped run goes on from there
            if (System.IO.File.Exists(part)) box[state] = MemoryMarshal.Cast<byte, short>(System.IO.File.ReadAllBytes(part)).ToArray();
            else { box[state] = Reef(bed, wrecks, flat, ru, rw, cell, turnovers); System.IO.File.WriteAllBytes(part, MemoryMarshal.AsBytes<short>(box[state]).ToArray()); }
        }
        new FlowField(bed.Size, MapN, map[0], map[1], Origin, Size, Bx, By, Bz, box[0], box[1]).Save(output); Console.WriteLine($"wrote {output}: {new System.IO.FileInfo(output).Length / 1e6:0.0} MB");
    }
    static short Pack(float v) => (short)Math.Clamp(MathF.Round(v * FlowField.Units), -32767, 32767);

    static short[] Reef(Bathymetry bed, WreckShapes wrecks, Shallow flat, float ru, float rw, float cell, float turnovers)
    {
        var clock = Stopwatch.StartNew(); float speed = MathF.Sqrt(ru * ru + rw * rw), sx = ru / speed, sz = rw / speed; // the lattice's x runs with the current, its z across it
        float s0 = 1e9f, s1 = -1e9f, t0 = 1e9f, t1 = -1e9f; foreach (var w in wrecks.All) { float s = w.Position.x * sx + w.Position.z * sz, t = -w.Position.x * sz + w.Position.z * sx; s0 = Math.Min(s0, s - 9); s1 = Math.Max(s1, s + 9); t0 = Math.Min(t0, t - 9); t1 = Math.Max(t1, t + 9); }
        s0 -= 24; s1 += 42; t0 -= 20; t1 += 20; float low = -24.9f, flatBed = -WaterLayers.Depth; int nx = (int)((s1 - s0) / cell), ny = (int)((Lid - low) / cell), nz = (int)((t1 - t0) / cell); cell = (Lid - low) / ny;
        using var l = new Lattice(nx, ny, nz); l.Friction = SeaFormulas.Karman / MathF.Log(.5f * cell / SeaFormulas.BedRoughness);
        Vector3 World(float x, float y, float z) { float s = s0 + (x - .5f) * cell, t = t0 + (z - .5f) * cell; return new Vector3(s * sx - t * sz, low + (y - .5f) * cell, s * sz + t * sx); }
        // Near the rim the sand is level, so that the sides fit together.
        float Sand(float x, float z) { Vector3 p = World(x, 1, z); float rim = Math.Min(Math.Min(x, l.Nx - x), Math.Min(z, l.Nz - z)) * cell; return Mathf.Lerp(flatBed, bed.HeightAt(p.x, p.z), Mathf.Clamp01((rim - 2) / 8)); }
        Parallel.For(0, l.Nz + 2, z => { for (int x = 0; x < l.Nx + 2; x++) { float h = Sand(x, z); for (int y = 0; y < l.Ny + 2; y++) if (y == 0 || low + (y - .5f) * cell < h) l.SetWall(x, y, z, Lattice.Solid); } });
        Parallel.For(1, l.Nz + 1, z =>
        {
            for (int y = 1; y <= l.Ny; y++) for (int x = 1; x <= l.Nx; x++)
                {
                    if (l.IsSolid(x, y, z)) continue; uint m = 0; Vector3 p = World(x, y, z); bool steel = p.y < -17 && wrecks.Distance(p, 2 * cell) < 1.5f * cell;
                    for (int q = 1; q < 19; q++) { int a = x - Lattice.Cx[q], b = y - Lattice.Cy[q], c = z - Lattice.Cz[q]; if (l.IsSolid(a, b, c) || steel && wrecks.Blocks(p, World(a, b, c), 0)) m |= 1u << q; }
                    if (m != 0) l.SetWall(x, y, z, m);
                    for (int up = 3; up > 0; up--) if (y - up >= 0 && l.IsSolid(x, y - up, z)) { for (int k = up; k > 0; k--) if (l.IsSolid(x, y - k, z)) up = k; l.SetGround(x, y, z, up); break; }
                }
        });
        float Law(int y) => LatticeSpeed * SeaFormulas.Profile(Math.Max(.1f, low + (y - .5f) * cell - flatBed), WaterLayers.Depth);
        var law = new float[l.Ny + 2]; var churn = new float[l.Ny + 2]; for (int y = 1; y <= l.Ny; y++) { law[y] = Law(y); churn[y] = LatticeSpeed * SeaFormulas.OpenTurbulence(low + (y - .5f) * cell - flatBed, WaterLayers.Depth); }
        // The water that arrives is already turbulent, as open tidal flow is. The swirls are worked out on a coarse sheet that slides in with the current.
        var swirls = new Turbulence(77, 5 * cell, 14f, 24); l.Inflow = (y, z, n) => { float3 q = swirls.At(new float3(-n * LatticeSpeed * cell, y * cell, z * cell), 0); return (law[y] + q.x * churn[y], q.y * churn[y], q.z * churn[y]); };
        l.Fill((x, y, z) => (y < 1 || y > l.Ny ? 0 : law[y], 0, 0)); long pass = (long)(l.Nx / LatticeSpeed), settle = (long)(1.2 * pass), end = settle + (long)(turnovers * pass);
        for (long n = 0; n < end; n++) { l.Step(n >= settle && n % 6 == 0); if (n % 1000 == 999) { var f = l.Fastest(); if (!(f.speed < .5f)) throw new Exception($"the flow blew up at step {n}: {f}"); } if (n == 200) Console.WriteLine($"  {l.Nx} x {l.Ny} x {l.Nz} cells of {cell:0.00} m, {end} steps, {200.0 * l.Nx * l.Ny * l.Nz / clock.Elapsed.TotalSeconds / 1e6:0} million cells a second, about {end * clock.Elapsed.TotalSeconds / 200 / 60:0} min"); }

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
