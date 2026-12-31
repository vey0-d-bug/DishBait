using System;
using System.IO;
using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>
    /// Square heightfield, centred on the origin unless it says otherwise. Water level is y = 0. The same file drives the rendered terrain,
    /// the sonar, the fish and the server, so depth is one shared truth.
    /// The Jersey reef has three of them inside each other: the sand round the wrecks at 10 cm, the reef at 1.5 m, and the coast from the reef to Barnegat Inlet at 4 m.
    /// </summary>
    public sealed class Bathymetry
    {
        const uint Magic = 0x3148564Cu, MagicOff = 0x3248564Cu; // "LVH1", and "LVH2" with a centre of its own
        public readonly int Resolution;
        public readonly float Size, MidX, MidZ;
        readonly float[] h;

        public Bathymetry(int resolution, float size, float[] heights, float midX = 0, float midZ = 0)
        {
            if (heights.Length != resolution * resolution) throw new ArgumentException("height count does not match the resolution");
            Resolution = resolution; Size = size; h = heights; MidX = midX; MidZ = midZ;
        }

        public static Bathymetry FromFunction(int resolution, float size, Func<float, float, float> f)
        {
            var a = new float[resolution * resolution];
            for (int j = 0; j < resolution; j++)
                for (int i = 0; i < resolution; i++)
                    a[j * resolution + i] = f((i / (resolution - 1f) - 0.5f) * size, (j / (resolution - 1f) - 0.5f) * size);
            return new Bathymetry(resolution, size, a);
        }

        /// <summary>
        /// The same ground in the detail that is drawn close up, ripples and pits included, for the part of a place that has it: the 200 m round the Jersey wrecks.
        /// Whatever touches the bottom asks SandAt, so that a sinker or a fish lies on the sand you see and not a hand above or under it.
        /// </summary>
        public Bathymetry Sand;
        public float SandAt(float x, float z)
        {
            var s = Sand; if (s == null) return HeightAt(x, z); float reach = s.Size * 0.5f - 0.2f;
            return Mathf.Abs(x) < reach && Mathf.Abs(z) < reach ? s.HeightAt(x, z) : HeightAt(x, z);
        }

        /// <summary>The wide, coarser ground round this one, for a place that reaches further than its own square. HeightAt goes over to it by itself; the two agree where they meet.</summary>
        public Bathymetry Coast;
        Bathymetry Widest => Coast ?? this;
        /// <summary>True for a point of the map, at least "rim" metres from its edge.</summary>
        public bool Contains(float x, float z, float rim = 0) { var w = Widest; float r = w.Size * .5f - rim; return Mathf.Abs(x - w.MidX) < r && Mathf.Abs(z - w.MidZ) < r; }
        /// <summary>Moves a point back onto the map, at least "rim" metres from its edge.</summary>
        public void KeepIn(ref Vector3 p, float rim) { var w = Widest; float r = w.Size * .5f - rim; p.x = Mathf.Clamp(p.x, w.MidX - r, w.MidX + r); p.z = Mathf.Clamp(p.z, w.MidZ - r, w.MidZ + r); }

        /// <summary>Loads a heightfield, and with jersey.lvh also jersey_sand.lvh and jersey_coast.lvh when they lie beside it.</summary>
        public static Bathymetry Load(string path)
        {
            Bathymetry b; using (var s = File.OpenRead(path)) b = Load(s);
            Bathymetry Beside(string part) { string f = Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + part + ".lvh"); if (!File.Exists(f)) return null; using var s = File.OpenRead(f); return Load(s); }
            b.Sand = Beside("_sand"); b.Coast = Beside("_coast");
            return b;
        }

        public static Bathymetry Load(Stream s)
        {
            using var r = new BinaryReader(s);
            uint magic = r.ReadUInt32(); if (magic != Magic && magic != MagicOff) throw new InvalidDataException("not a Leviathan heightfield");
            int n = r.ReadInt32(); float size = r.ReadSingle(), midX = magic == MagicOff ? r.ReadSingle() : 0, midZ = magic == MagicOff ? r.ReadSingle() : 0;
            var bytes = r.ReadBytes(n * n * 4);
            if (bytes.Length != n * n * 4) throw new InvalidDataException("heightfield is cut short");
            var a = new float[n * n];
            Buffer.BlockCopy(bytes, 0, a, 0, bytes.Length);
            return new Bathymetry(n, size, a, midX, midZ);
        }

        public float HeightAt(float x, float z)
        {
            if (Coast != null && (Mathf.Abs(x - MidX) > Size * .5f || Mathf.Abs(z - MidZ) > Size * .5f)) return Coast.HeightAt(x, z);
            float u = Mathf.Clamp(((x - MidX) / Size + 0.5f) * (Resolution - 1), 0, Resolution - 1.001f);
            float v = Mathf.Clamp(((z - MidZ) / Size + 0.5f) * (Resolution - 1), 0, Resolution - 1.001f);
            int i = (int)u, j = (int)v; float fu = u - i, fv = v - j; int k = j * Resolution + i;
            return Mathf.Lerp(Mathf.Lerp(h[k], h[k + 1], fu), Mathf.Lerp(h[k + Resolution], h[k + Resolution + 1], fu), fv);
        }

        /// <summary>Water depth in metres, 0 on land.</summary>
        public float DepthAt(float x, float z) => Mathf.Max(0f, -HeightAt(x, z));
        public bool IsWater(float x, float z, float minDepth = 0.3f) => -HeightAt(x, z) >= minDepth;

        public Vector3 NormalAt(float x, float z)
        {
            float e = Size / Resolution;
            return new Vector3(HeightAt(x - e, z) - HeightAt(x + e, z), 2 * e, HeightAt(x, z - e) - HeightAt(x, z + e)).normalized;
        }

        /// <summary>Random water point deep enough for a fish, searched around a centre.</summary>
        public bool TryFindWater(Rng rng, Vector2 centre, float radius, float minDepth, out Vector2 p)
        {
            for (int k = 0; k < 64; k++)
            {
                float a = rng.Range(0, Mathf.PI * 2), r = radius * Mathf.Sqrt(rng.Value);
                p = centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                if (Contains(p.x, p.y, Size * 0.01f) && IsWater(p.x, p.y, minDepth)) return true;
            }
            p = centre; return false;
        }
    }
}
