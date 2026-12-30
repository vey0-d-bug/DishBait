using System;
using System.IO;
using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>
    /// Square heightfield centred on the origin. Water level is y = 0. The same file drives the rendered terrain,
    /// the sonar, the fish and the server, so depth is one shared truth.
    /// </summary>
    public sealed class Bathymetry
    {
        const uint Magic = 0x3148564Cu; // "LVH1"
        public readonly int Resolution;
        public readonly float Size;
        readonly float[] h;

        public Bathymetry(int resolution, float size, float[] heights)
        {
            if (heights.Length != resolution * resolution) throw new ArgumentException("height count does not match the resolution");
            Resolution = resolution; Size = size; h = heights;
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

        /// <summary>Loads a heightfield, and with jersey.lvh also jersey_sand.lvh when it lies beside it.</summary>
        public static Bathymetry Load(string path)
        {
            Bathymetry b; using (var s = File.OpenRead(path)) b = Load(s);
            string fine = Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + "_sand.lvh");
            if (File.Exists(fine)) using (var s = File.OpenRead(fine)) b.Sand = Load(s);
            return b;
        }

        public static Bathymetry Load(Stream s)
        {
            using var r = new BinaryReader(s);
            if (r.ReadUInt32() != Magic) throw new InvalidDataException("not a Leviathan heightfield");
            int n = r.ReadInt32(); float size = r.ReadSingle();
            var bytes = r.ReadBytes(n * n * 4);
            if (bytes.Length != n * n * 4) throw new InvalidDataException("heightfield is cut short");
            var a = new float[n * n];
            Buffer.BlockCopy(bytes, 0, a, 0, bytes.Length);
            return new Bathymetry(n, size, a);
        }

        public float HeightAt(float x, float z)
        {
            float u = Mathf.Clamp((x / Size + 0.5f) * (Resolution - 1), 0, Resolution - 1.001f);
            float v = Mathf.Clamp((z / Size + 0.5f) * (Resolution - 1), 0, Resolution - 1.001f);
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
                if (Mathf.Abs(p.x) < Size * 0.49f && Mathf.Abs(p.y) < Size * 0.49f && IsWater(p.x, p.y, minDepth)) return true;
            }
            p = centre; return false;
        }
    }
}
