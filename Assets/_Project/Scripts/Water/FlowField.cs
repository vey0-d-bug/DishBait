using System;
using System.IO;
using System.IO.Compression;
using Leviathan.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Water
{
    /// <summary>
    /// The current at full spring flood and full spring ebb, worked out ahead of time by Tools/water. A flat map covers the whole place, and a box of 1 m by 1 m by half a metre covers the reef
    /// with the slack water, eddies and jets round and through every wreck. Both states only have to be scaled: water this fast and wide swirls the same way at any speed.
    /// </summary>
    public sealed class FlowField
    {
        const uint Magic = 0x3146564Cu, MagicOff = 0x3246564Cu; // "LVF1", and "LVF2" whose map has a centre of its own
        /// <summary>Stored whole numbers are this many to 1 m/s.</summary>
        public const float Units = 8000f;

        public readonly float MapSize; public readonly int MapN; public readonly float2 MapMid; // corners, like Bathymetry
        public readonly float3 Origin, Size; public readonly int Nx, Ny, Nz;  // lowest corner of the box; values sit in the middle of each cell, as a 3D texture has them
        /// <summary>Depth-averaged current on the flat map: east, north. Row by row, going north.</summary>
        public readonly short[] MapFlood, MapEbb;
        /// <summary>East, up, north and turbulent speed per direction. x runs fastest, then y, then z.</summary>
        public readonly short[] BoxFlood, BoxEbb;

        public FlowField(float mapSize, int mapN, short[] mapFlood, short[] mapEbb, float3 origin, float3 size, int nx, int ny, int nz, short[] boxFlood, short[] boxEbb, float2 mapMid = default)
        {
            if (mapFlood.Length != mapN * mapN * 2 || mapEbb.Length != mapFlood.Length || boxFlood.Length != nx * ny * nz * 4 || boxEbb.Length != boxFlood.Length) throw new ArgumentException("flow data doesn't match its size");
            MapSize = mapSize; MapN = mapN; MapMid = mapMid; MapFlood = mapFlood; MapEbb = mapEbb; Origin = origin; Size = size; Nx = nx; Ny = ny; Nz = nz; BoxFlood = boxFlood; BoxEbb = boxEbb;
        }

        /// <summary>
        /// Current at a point at full spring flood, or at full spring ebb, m/s, and its turbulent speed per direction. WaterFormulas.Current scales it to this moment.
        /// </summary>
        public float3 At(float3 p, float bedHeight, bool flood, out float turbulence)
        {
            const float k = 1 / Units; float x = (p.x - Origin.x) / Size.x * Nx - .5f, y = (p.y - Origin.y) / Size.y * Ny - .5f, z = (p.z - Origin.z) / Size.z * Nz - .5f;
            if (x >= 0 && z >= 0 && x <= Nx - 1 && z <= Nz - 1)
            {
                y = Math.Clamp(y, 0, Ny - 1); int i = Math.Min(Nx - 2, (int)x), j = Math.Min(Ny - 2, (int)y), l = Math.Min(Nz - 2, (int)z); x -= i; y -= j; z -= l;
                var b = flood ? BoxFlood : BoxEbb; int o = ((l * Ny + j) * Nx + i) * 4, up = Nx * 4, north = Nx * Ny * 4; Span<float> s = stackalloc float[4];
                float w00 = (1 - y) * (1 - z), w10 = y * (1 - z), w01 = (1 - y) * z, w11 = y * z;
                for (int c = 0; c < 4; c++) { int q = o + c; s[c] = ((b[q] * (1 - x) + b[q + 4] * x) * w00 + (b[q + up] * (1 - x) + b[q + up + 4] * x) * w10 + (b[q + north] * (1 - x) + b[q + north + 4] * x) * w01 + (b[q + north + up] * (1 - x) + b[q + north + up + 4] * x) * w11) * k; }
                turbulence = s[3]; return new float3(s[0], s[1], s[2]);
            }
            float2 m = Map(p.x, p.z, flood); float depth = Math.Max(0, -bedHeight), above = Math.Max(0, p.y - bedHeight), f = SeaFormulas.Profile(above, depth);
            turbulence = SeaFormulas.OpenTurbulence(above, depth) * MathF.Sqrt(m.x * m.x + m.y * m.y); return new float3(m.x * f, 0, m.y * f);
        }

        /// <summary>Depth-averaged current, east and north.</summary>
        public float2 Map(float x, float z, bool flood)
        {
            float u = Math.Clamp(((x - MapMid.x) / MapSize + .5f) * (MapN - 1), 0, MapN - 1.001f), v = Math.Clamp(((z - MapMid.y) / MapSize + .5f) * (MapN - 1), 0, MapN - 1.001f); int i = (int)u, j = (int)v; u -= i; v -= j;
            var a = flood ? MapFlood : MapEbb; int o = (j * MapN + i) * 2, r = MapN * 2; const float k = 1 / Units;
            float F(int c) => ((a[o + c] * (1 - u) + a[o + 2 + c] * u) * (1 - v) + (a[o + r + c] * (1 - u) + a[o + r + 2 + c] * u) * v) * k; return new float2(F(0), F(1));
        }

        public static FlowField Load(byte[] file)
        {
            using var s = new MemoryStream(file); using var h = new BinaryReader(s); uint magic = h.ReadUInt32(); if (magic != Magic && magic != MagicOff) throw new InvalidDataException("not a Leviathan flow file");
            using var r = new BinaryReader(new DeflateStream(s, CompressionMode.Decompress));
            float size = r.ReadSingle(); int n = r.ReadInt32(); var mid = magic == MagicOff ? new float2(r.ReadSingle(), r.ReadSingle()) : default; var o = new float3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); var e = new float3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); int x = r.ReadInt32(), y = r.ReadInt32(), z = r.ReadInt32();
            return new FlowField(size, n, Read(r, n * n, 2), Read(r, n * n, 2), o, e, x, y, z, Read(r, x * y * z, 4), Read(r, x * y * z, 4), mid);
        }
        public void Save(string path)
        {
            using var f = File.Create(path); using (var h = new BinaryWriter(f, System.Text.Encoding.UTF8, true)) h.Write(MagicOff); using var w = new BinaryWriter(new DeflateStream(f, System.IO.Compression.CompressionLevel.Optimal));
            w.Write(MapSize); w.Write(MapN); w.Write(MapMid.x); w.Write(MapMid.y); w.Write(Origin.x); w.Write(Origin.y); w.Write(Origin.z); w.Write(Size.x); w.Write(Size.y); w.Write(Size.z); w.Write(Nx); w.Write(Ny); w.Write(Nz); Write(w, MapFlood, 2); Write(w, MapEbb, 2); Write(w, BoxFlood, 4); Write(w, BoxEbb, 4);
        }

        // Each quantity by itself, as the change from the value before, low bytes and high bytes apart. That packs to about a third.
        static void Write(BinaryWriter w, short[] a, int parts)
        {
            int n = a.Length / parts; var b = new byte[a.Length * 2]; int o = 0;
            for (int c = 0; c < parts; c++) { short last = 0; for (int i = 0; i < n; i++) { short d = (short)(a[i * parts + c] - last); last = a[i * parts + c]; ushort g = (ushort)((d << 1) ^ (d >> 15)); b[o + i] = (byte)g; b[o + n + i] = (byte)(g >> 8); } o += 2 * n; }
            w.Write(b);
        }
        static short[] Read(BinaryReader r, int n, int parts)
        {
            var b = r.ReadBytes(n * parts * 2); if (b.Length != n * parts * 2) throw new InvalidDataException("flow file is cut short"); var a = new short[n * parts]; int o = 0;
            for (int c = 0; c < parts; c++) { short last = 0; for (int i = 0; i < n; i++) { int g = b[o + i] | b[o + n + i] << 8; last += (short)((g >> 1) ^ -(g & 1)); a[i * parts + c] = last; } o += 2 * n; }
            return a;
        }
    }

    /// <summary>What the bottom is made of, on the same grid corners as the depth map. Tools/water/bottom.py makes it from the same patterns that paint the visible sand.</summary>
    public sealed class BottomMap
    {
        const uint Magic = 0x3142564Cu, MagicTwo = 0x3242564Cu; // "LVB1", and "LVB2" with a second, wider and coarser map
        public readonly int N; public readonly float Size; public readonly float2 Mid; public readonly byte[] Id;
        /// <summary>The coast, for places outside this square.</summary>
        public readonly BottomMap Coast;
        public BottomMap(int n, float size, byte[] id, float2 mid = default, BottomMap coast = null) { if (id.Length != n * n) throw new ArgumentException("bottom map doesn't match its size"); N = n; Size = size; Id = id; Mid = mid; Coast = coast; }
        public Contracts.SubstrateId At(float x, float z) { if (Coast != null && (Math.Abs(x - Mid.x) > Size * .5f || Math.Abs(z - Mid.y) > Size * .5f)) return Coast.At(x, z); int i = Math.Clamp((int)MathF.Round(((x - Mid.x) / Size + .5f) * (N - 1)), 0, N - 1), j = Math.Clamp((int)MathF.Round(((z - Mid.y) / Size + .5f) * (N - 1)), 0, N - 1); return (Contracts.SubstrateId)Id[j * N + i]; }
        public static BottomMap Load(byte[] file)
        {
            using var s = new MemoryStream(file); using var r = new BinaryReader(s); uint magic = r.ReadUInt32(); if (magic != Magic && magic != MagicTwo) throw new InvalidDataException("not a Leviathan bottom map"); bool two = magic == MagicTwo; int n = r.ReadInt32(), m = 0; float size = r.ReadSingle(), wide = 0; float2 mid = default; if (two) { m = r.ReadInt32(); wide = r.ReadSingle(); mid = new float2(r.ReadSingle(), r.ReadSingle()); }
            using var d = new BinaryReader(new DeflateStream(s, CompressionMode.Decompress)); var id = d.ReadBytes(n * n); return new BottomMap(n, size, id, default, two ? new BottomMap(m, wide, d.ReadBytes(m * m), mid) : null);
        }
    }
}
