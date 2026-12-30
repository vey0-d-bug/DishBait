using System;
using System.IO;
using System.IO.Compression;
using Leviathan.Contracts;
using Leviathan.Core;
using Unity.Mathematics;

namespace Leviathan.Water
{
    /// <summary>
    /// The water of Big Falls at low, normal and high river, worked out ahead of time by Tools/water. One source for the drawn water, the fly line and the fish.
    /// Columns stand half a metre apart. Each has the height of the surface and ten layers of current from bed to surface, so the layers bend with the ground and the slope of the river.
    /// Between two levels it blends the amount of water, not the speed. So at every flow in between, just that much passes every line across the river.
    /// </summary>
    public sealed class RiverField
    {
        const uint Magic = 0x3152564Cu; // "LVR1"
        public const int Layers = 10; public const short DryMark = short.MinValue;
        /// <summary>Whole numbers in the file to 1 m/s, and to 1 m of height.</summary>
        public const float Units = 4000f, Heights = 1000f;
        /// <summary>Roughness length of the bed, metres: a thirtieth of the size of its stones.</summary>
        public const float Roughness = .008f;
        /// <summary>Where the surface drops more than this from one column to the next, it is a fall or a step and nothing is blended across it.</summary>
        const float Cliff = .35f;

        public readonly float X0, Z0, Cell; public readonly int Nx, Nz; // middle of the south-west column
        /// <summary>River flow of each worked-out level, m3/s, rising.</summary>
        public readonly float[] Flows;
        /// <summary>Height of the bed under each column, and of the surface at each level (DryMark = dry).</summary>
        public readonly short[] Bed; public readonly short[][] Surface;
        /// <summary>East, up, north, and turbulent speed per direction. Layer runs fastest, then east, then north.</summary>
        public readonly short[][] Current;
        /// <summary>The falling water, one strip for every column across. Rows of StripParts numbers.</summary>
        public readonly float[][] Falls; public const int StripParts = 7;

        /// <summary>One strip of the falls, as wide as a column. Metres, m3/s and m/s.</summary>
        public struct Strip
        {
            /// <summary>z of the lip, height of the rock there, and depth of water going over it.</summary>
            public float Lip, Crest, Depth;
            /// <summary>Water in this strip, and how fast it leaves the lip.</summary>
            public float Flow, Speed;
            /// <summary>Height of the pool where it lands, and z of that place.</summary>
            public float Level, Landing;
        }

        public RiverField(float x0, float z0, float cell, int nx, int nz, float[] flows, short[] bed, short[][] surface, short[][] current, float[][] falls)
        {
            if (flows.Length < 2 || surface.Length != flows.Length || current.Length != flows.Length || falls.Length != flows.Length || bed.Length != nx * nz) throw new ArgumentException("river data doesn't match its size");
            for (int l = 0; l < flows.Length; l++) if (surface[l].Length != nx * nz || current[l].Length != nx * nz * Layers * 4 || falls[l].Length != nx * StripParts || l > 0 && flows[l] <= flows[l - 1]) throw new ArgumentException("river data doesn't match its size");
            X0 = x0; Z0 = z0; Cell = cell; Nx = nx; Nz = nz; Flows = flows; Bed = bed; Surface = surface; Current = current; Falls = falls;
        }

        /// <summary>Lowest and highest flow this file knows.</summary>
        public float Least => Flows[0]; public float Most => Flows[Flows.Length - 1];
        void Between(float flow, out int l, out float t) { flow = Math.Clamp(flow, Least, Most); l = 0; while (l < Flows.Length - 2 && flow > Flows[l + 1]) l++; t = (flow - Flows[l]) / (Flows[l + 1] - Flows[l]); }

        /// <summary>The four columns round a point. Columns past a cliff, seen from the nearest wet one, don't count.</summary>
        struct Near { public int C0, C1, C2, C3; public float W0, W1, W2, W3, Level, All; public bool Wet; public int C(int n) => n == 0 ? C0 : n == 1 ? C1 : n == 2 ? C2 : C3; public float W(int n) => n == 0 ? W0 : n == 1 ? W1 : n == 2 ? W2 : W3; public void Drop(int n) { if (n == 0) W0 = 0; else if (n == 1) W1 = 0; else if (n == 2) W2 = 0; else W3 = 0; } }
        Near Around(int l, float x, float z)
        {
            float u = Math.Clamp((x - X0) / Cell, 0, Nx - 1.001f), v = Math.Clamp((z - Z0) / Cell, 0, Nz - 1.001f); int i = (int)u, j = (int)v; u -= i; v -= j; int c = j * Nx + i;
            var n = new Near { C0 = c, C1 = c + 1, C2 = c + Nx, C3 = c + Nx + 1, W0 = (1 - u) * (1 - v), W1 = u * (1 - v), W2 = (1 - u) * v, W3 = u * v }; var s = Surface[l]; int best = -1; float most = -1;
            for (int k = 0; k < 4; k++) if (s[n.C(k)] != DryMark && n.W(k) > most) { most = n.W(k); best = k; }
            if (best < 0) return n; float to = s[n.C(best)], sum = 0, h = 0; for (int k = 0; k < 4; k++) { float a = s[n.C(k)]; if (a == DryMark) { n.All += n.W(k); n.Drop(k); continue; } if (Math.Abs(a - to) > Cliff * Heights) { n.Drop(k); continue; } sum += n.W(k); h += n.W(k) * a; }
            n.All += sum; n.Wet = sum > 0; n.Level = n.Wet ? h / (sum * Heights) : to / Heights; if (!n.Wet) { n.Wet = true; if (best == 0) n.W0 = 1e-3f; else if (best == 1) n.W1 = 1e-3f; else if (best == 2) n.W2 = 1e-3f; else n.W3 = 1e-3f; } return n;
        }

        /// <summary>Height of the river's surface at this flow, metres. False on dry ground. ground: height of the ground right there.</summary>
        public bool Level(float x, float z, float ground, float flow, out float level)
        {
            Between(flow, out int l, out float t); var a = Around(l, x, z); var b = Around(l + 1, x, z); level = Blend(a, b, t, ground); return level > ground + .005f;
        }
        static float Blend(in Near a, in Near b, float t, float ground)
        {
            if (!a.Wet && !b.Wet) return ground; float lo = a.Wet ? a.Level : Math.Min(ground, b.Level), hi = b.Wet ? b.Level : Math.Min(ground, a.Level); return lo + (hi - lo) * t;
        }

        /// <summary>
        /// Current at a point, m/s, its turbulent speed per direction, and the height of the surface above it. Above the surface it gives the surface's own current. Zero on dry ground.
        /// ground: height of the ground at this x and z, from the same Bathymetry everything else uses.
        /// </summary>
        public float3 At(float3 p, float ground, float flow, out float turbulence, out float level)
        {
            Between(flow, out int l, out float t); var a = Around(l, p.x, p.z); var b = Around(l + 1, p.x, p.z); level = Blend(a, b, t, ground); turbulence = 0; float deep = level - ground; if (deep <= .005f) return default;
            float up = Math.Clamp((p.y - ground) / deep, 0, 1), y = up * Layers - .5f, foot = 1; int j = 0;
            if (y <= 0) { y = 0; float first = .5f * deep / Layers, z = Math.Max(0, p.y - ground); foot = first <= 2 * Roughness ? 1 : z <= Roughness ? 0 : Math.Min(1, MathF.Log(z / Roughness) / MathF.Log(first / Roughness)); } // right on the bed: the log law
            else if (y >= Layers - 1) { j = Layers - 2; y = 1; } else { j = Math.Min(Layers - 2, (int)y); y -= j; }
            float e = 0, v = 0, n = 0, r = 0, sum = 0; Gather(a, Surface[l], Current[l], 1 - t, j, y, ref e, ref v, ref n, ref r, ref sum); Gather(b, Surface[l + 1], Current[l + 1], t, j, y, ref e, ref v, ref n, ref r, ref sum);
            if (sum <= 0) return default;
            // The ground is finer than the columns. Where it rises the same water has less room and runs faster, and next to a dry bank slower.
            float all = (a.Wet ? a.All : 1) * (1 - t) + (b.Wet ? b.All : 1) * t, room = all > .01f ? Math.Clamp(sum / (all * deep), .75f, 1.33f) : 1; sum = room / (sum * Units); turbulence = r * sum; sum *= foot; return new float3(e * sum, v * sum, n * sum);
        }
        void Gather(in Near a, short[] surface, short[] current, float share, int j, float y, ref float e, ref float v, ref float n, ref float r, ref float sum)
        {
            if (!a.Wet || share <= 0) return;
            for (int k = 0; k < 4; k++)
            {
                float w = a.W(k); if (w <= 0) continue; int c = a.C(k); w *= share * (surface[c] - Bed[c]) / Heights; if (w <= 0) continue; int o = (c * Layers + j) * 4; float lo = w * (1 - y), hi = w * y; sum += w;
                e += lo * current[o] + hi * current[o + 4]; v += lo * current[o + 1] + hi * current[o + 5]; n += lo * current[o + 2] + hi * current[o + 6]; r += lo * current[o + 3] + hi * current[o + 7];
            }
        }

        /// <summary>How much of the mean the layers give back when read as At reads them: the part the log law takes off at the bed. The tool uses it to make each column carry exactly its share.</summary>
        public static float Whole(float depth) { float first = .5f * depth / Layers; if (first <= 2 * Roughness) return 1; float k = first / Roughness, part = (k * MathF.Log(k) - k + 1) / (k * MathF.Log(k)); return 1 - .5f / Layers * (1 - part); }

        // ---- the falling water ----------------------------------------------------------------------------------------

        /// <summary>The strip of the falls that starts in column i.</summary>
        public Strip FallAt(int i, float flow)
        {
            Between(flow, out int l, out float t); float[] a = Falls[l], b = Falls[l + 1]; int o = i * StripParts; if (a[o + 3] <= 0) t = 1; else if (b[o + 3] <= 0) t = 0; float M(int n) => a[o + n] + (b[o + n] - a[o + n]) * t;
            var s = new Strip { Lip = M(0), Crest = M(1), Depth = M(2), Flow = M(3), Speed = M(4), Level = M(5), Landing = M(6) }; if (a[o + 3] <= 0) { Between(flow, out _, out float real); s.Flow = b[o + 3] * real; } return s;
        }

        /// <summary>The same strip in the form everybody else reads. All zero where no water goes over.</summary>
        public FallStrip StripAt(int i, float flow)
        {
            var s = FallAt(i, flow); if (s.Flow <= 0) return default; float x = X0 + i * Cell; return new FallStrip { Lip = new float3(x, s.Crest, s.Lip), Width = Cell, LipSpeed = new float2(0, -s.Speed), Depth = s.Depth, Flow = s.Flow, Landing = new float3(x, s.Level, s.Landing) };
        }

        /// <summary>
        /// Is this point inside the falling curtain? Gives the speed of the water there and its share of the space: 1 is solid water, less is water broken into strands and drops.
        /// The curtain follows a falling body from the lip, and spreads by a twentieth of the way it has fallen (estimate).
        /// </summary>
        public bool Falling(float3 p, float flow, out float3 speed, out float share)
        {
            speed = default; share = 0; float u = (p.x - X0) / Cell; int i = (int)MathF.Floor(u + .5f); if (i < 0 || i >= Nx) return false; var s = FallAt(i, flow); if (s.Flow <= 0) return false;
            float out_ = s.Lip - p.z; if (out_ < -.5f || p.y < s.Level || p.y > s.Crest + s.Depth + .5f) return false; const float g = SeaFormulas.Gravity; float time = Math.Max(0, out_) / s.Speed, middle = s.Crest + s.Depth * .5f - .5f * g * time * time, down = g * time, v = MathF.Sqrt(s.Speed * s.Speed + down * down);
            if (middle < s.Level - .5f) return false; float solid = s.Flow / (Cell * v), wide = solid + .05f * Math.Max(0, s.Crest - middle), off = Math.Abs(p.y - middle) * s.Speed / v; if (off > wide * .5f || out_ < 0 && p.y < s.Crest) return false;
            speed = new float3(0, -down, -s.Speed); share = Math.Min(1, solid / wide); return true;
        }

        // ---- the file -------------------------------------------------------------------------------------------------

        public static RiverField Load(byte[] file)
        {
            using var s = new MemoryStream(file); using var h = new BinaryReader(s); if (h.ReadUInt32() != Magic) throw new InvalidDataException("not a Leviathan river file"); using var r = new BinaryReader(new DeflateStream(s, CompressionMode.Decompress));
            float x = r.ReadSingle(), z = r.ReadSingle(), cell = r.ReadSingle(); int nx = r.ReadInt32(), nz = r.ReadInt32(), n = r.ReadInt32(); if (nx < 2 || nz < 2 || n < 2 || n > 16 || (long)nx * nz > 1 << 22) throw new InvalidDataException("river file has impossible sizes"); var flows = new float[n]; for (int l = 0; l < n; l++) flows[l] = r.ReadSingle();
            var bed = Read(r, nx * nz, 1); var surface = new short[n][]; var current = new short[n][]; var falls = new float[n][]; for (int l = 0; l < n; l++) { surface[l] = Read(r, nx * nz, 1); current[l] = Read(r, nx * nz * Layers, 4); falls[l] = new float[nx * StripParts]; for (int i = 0; i < falls[l].Length; i++) falls[l][i] = r.ReadSingle(); }
            return new RiverField(x, z, cell, nx, nz, flows, bed, surface, current, falls);
        }
        public void Save(string path)
        {
            using var f = File.Create(path); using (var h = new BinaryWriter(f, System.Text.Encoding.UTF8, true)) h.Write(Magic); using var w = new BinaryWriter(new DeflateStream(f, CompressionLevel.Optimal));
            w.Write(X0); w.Write(Z0); w.Write(Cell); w.Write(Nx); w.Write(Nz); w.Write(Flows.Length); foreach (float q in Flows) w.Write(q); Write(w, Bed, 1); for (int l = 0; l < Flows.Length; l++) { Write(w, Surface[l], 1); Write(w, Current[l], 4); foreach (float v in Falls[l]) w.Write(v); }
        }
        // Each quantity by itself, as the change from the value before, low bytes and high bytes apart, as in FlowField.
        static void Write(BinaryWriter w, short[] a, int parts)
        {
            int n = a.Length / parts; var b = new byte[a.Length * 2]; int o = 0; for (int c = 0; c < parts; c++) { short last = 0; for (int i = 0; i < n; i++) { short d = (short)(a[i * parts + c] - last); last = a[i * parts + c]; ushort g = (ushort)((d << 1) ^ (d >> 15)); b[o + i] = (byte)g; b[o + n + i] = (byte)(g >> 8); } o += 2 * n; } w.Write(b);
        }
        static short[] Read(BinaryReader r, int n, int parts)
        {
            var b = r.ReadBytes(n * parts * 2); if (b.Length != n * parts * 2) throw new InvalidDataException("river file is cut short"); var a = new short[n * parts]; int o = 0; for (int c = 0; c < parts; c++) { short last = 0; for (int i = 0; i < n; i++) { int g = b[o + i] | b[o + n + i] << 8; last += (short)((g >> 1) ^ -(g & 1)); a[i * parts + c] = last; } o += 2 * n; } return a;
        }
    }
}
