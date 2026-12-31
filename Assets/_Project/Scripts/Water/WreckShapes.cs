using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Leviathan.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Water
{
    /// <summary>
    /// Everything sunk on the reef as walls, roofs, doorways and windows, with the measures of Tools/blender/reef.py and sunken.py, standing where SceneForge puts the models.
    /// The flow tool, sight and scent all use this one shape, so a current runs through the same doorway that a fish can look through.
    /// </summary>
    public sealed class WreckShapes
    {
        /// <summary>A box or a lying cylinder in the wreck's own space: floor at y = 0, long side along z.</summary>
        public readonly struct Part
        {
            public readonly Vector3 Centre, Half; public readonly bool Round; // Round: a cylinder along z with radius Half.x
            public Part(Vector3 centre, Vector3 half, bool round = false) { Centre = centre; Half = half; Round = round; }
        }

        public sealed class Wreck
        {
            public Vector3 Position; public Quaternion Rotation, Inverse; public int Kind; public Part[] Parts; public Part Hull; public Vector3 Half; public float Height, Radius;
            // Hull: the smallest box round all parts. Nothing in the wreck is closer than that, so most questions stop there.
            /// <summary>From the world into the wreck's own space.</summary>
            public Vector3 Local(Vector3 p) => Inverse * (p - Position);
        }

        /// <summary>In the order of Sunken.All: the ten in the middle of the reef first.</summary>
        public readonly Wreck[] All;
        static readonly Part[][] Kinds = AllParts();
        static Part[][] AllParts()
        {
            var a = new Part[Sunken.First + Sunken.Names.Length][]; a[0] = LocoParts(); a[1] = a[2] = a[3] = CarParts();
            for (int k = Sunken.First; k < a.Length; k++) { var b = Sunken.Shape(k); a[k] = new Part[b.Length / 6]; for (int i = 0; i < a[k].Length; i++) a[k][i] = new Part(new Vector3(b[6 * i], b[6 * i + 1], b[6 * i + 2]), new Vector3(b[6 * i + 3], b[6 * i + 4], b[6 * i + 5]) / 2); }
            return a;
        }

        public WreckShapes(Bathymetry bed)
        {
            var list = new List<Wreck>();
            foreach (var t in Sunken.All)
            {
                Sunken.Rest(t, bed.HeightAt, out var at, out var turn); var w = new Wreck { Position = at, Rotation = turn, Kind = t.Kind, Parts = Kinds[t.Kind] };
                w.Inverse = Quaternion.Inverse(w.Rotation);
                foreach (var p in w.Parts)
                {
                    w.Half = Vector3.Max(w.Half, new Vector3(Mathf.Abs(p.Centre.x) + p.Half.x, 0, Mathf.Abs(p.Centre.z) + p.Half.z));
                    w.Height = Mathf.Max(w.Height, p.Centre.y + p.Half.y);
                }
                Vector3 lo = Vector3.one * 1e9f, hi = -lo; foreach (var p in w.Parts) { lo = Vector3.Min(lo, p.Centre - new Vector3(p.Half.x, p.Round ? p.Half.x : p.Half.y, p.Half.z)); hi = Vector3.Max(hi, p.Centre + new Vector3(p.Half.x, p.Round ? p.Half.x : p.Half.y, p.Half.z)); }
                w.Hull = new Part((lo + hi) / 2, (hi - lo) / 2); w.Half.y = w.Height / 2; w.Radius = w.Half.magnitude; list.Add(w);
            }
            All = list.ToArray();
        }

        static Part[] CarParts()
        {
            const float L = 15.6f, W = 2.66f, H = 2.75f, T = .055f, Door = 1.28f;
            var a = new List<Part>(); void Box(float x0, float x1, float y0, float y1, float z0, float z1) { if (x1 - x0 > .01f && y1 - y0 > .01f && z1 - z0 > .01f) a.Add(new Part(new Vector3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new Vector3((x1 - x0) / 2, (y1 - y0) / 2, (z1 - z0) / 2))); }
            Box(-W / 2, W / 2, -.10f, 0, -L / 2, L / 2); Box(-W / 2, W / 2, H - .16f, H, -L / 2, L / 2); // floor and roof
            var open = new List<(float a, float b)>(); float[] doors = { -5.6f, 0, 5.6f };
            foreach (var (from, to) in new[] { (-7.35f, -6.45f), (-4.75f, -.85f), (.85f, 4.75f), (6.45f, 7.35f) })
            {
                int n = Mathf.Max(1, Mathf.RoundToInt((to - from) / .98f)); float w = Mathf.Min(.74f, (to - from) / n - .2f);
                for (int i = 0; i < n; i++) { float c = from + (to - from) * (i + .5f) / n; open.Add((c - w / 2, c + w / 2)); }
            }
            foreach (float d in doors) open.Add((d - Door / 2, d + Door / 2)); open.Sort((p, q) => p.a.CompareTo(q.a));
            foreach (float side in new[] { -W / 2, W / 2 })
            {
                float z = -L / 2; foreach (float d in doors) { Panels(z, d - Door / 2); z = d + Door / 2; } Panels(z, L / 2);
                void Panels(float z0, float z1) { Box(side - T / 2, side + T / 2, 0, .95f, z0, z1); Box(side - T / 2, side + T / 2, H - .895f, H - .345f, z0, z1); }
                z = -L / 2; foreach (var (from, to) in open) { Box(side - T / 2, side + T / 2, .92f, 1.92f, z, from); z = to; } Box(side - T / 2, side + T / 2, .92f, 1.92f, z, L / 2);
            }
            foreach (float end in new[] { -L / 2, L / 2 })
            {
                foreach (var (x0, x1) in new[] { (-W / 2, -.42f), (.42f, W / 2) }) { Box(x0, x1, 0, .98f, end - T / 2, end + T / 2); Box(x0, x1, H - .93f, H - .31f, end - T / 2, end + T / 2); Box(x0, x0 + .13f, .945f, 1.895f, end - T / 2, end + T / 2); Box(x1 - .13f, x1, .945f, 1.895f, end - T / 2, end + T / 2); }
                Box(-.42f, .42f, H - .61f, H - .31f, end - T / 2, end + T / 2);
            }
            return a.ToArray();
        }

        static Part[] LocoParts()
        {
            var a = new List<Part>(); void Box(float x, float y, float z, float w, float h, float l) => a.Add(new Part(new Vector3(x, y, z), new Vector3(w / 2, h / 2, l / 2)));
            a.Add(new Part(new Vector3(0, 2.45f, 1.3f), new Vector3(.81f, .81f, 3.4f), true)); // boiler and smokebox
            Box(0, 3.53f, 3.9f, .5f, .7f, .5f); Box(0, 3.42f, 1.9f, .7f, .5f, .7f); Box(0, 3.4f, .1f, .6f, .45f, .6f); // chimney and domes
            foreach (int s in new[] { -1, 1 })
            {
                Box(s * .52f, 1.12f, .2f, .16f, .42f, 9.6f); foreach (float z in new[] { -2.5f, -.75f, 1f }) Wheel(s * .78f, .84f, z, .84f); foreach (float z in new[] { 3.5f, 4.75f }) Wheel(s * .76f, .42f, z, .42f);
                Box(s * .98f, .78f, 4.15f, .58f, .58f, 1.2f); Box(s * 1.38f, 2.05f, -3.2f, .05f, .95f, 2f); Box(s * 1.38f, 3.55f, -3.2f, .05f, .4f, 2f); foreach (float z in new[] { -4.12f, -3.2f, -2.28f }) Box(s * 1.38f, 2.95f, z, .06f, .9f, .16f);
            }
            void Wheel(float x, float y, float z, float r) { Box(x, y, z, .15f, 2 * r, .83f * r); Box(x, y, z, .15f, .83f * r, 2 * r); Box(x, y, z, .15f, 1.42f * r, 1.42f * r); } // an octagon, near enough to a disc
            Box(0, 2.05f, -2.2f, 2.8f, 1f, .05f); Box(0, 1.52f, -3.2f, 2.75f, .1f, 2.4f); Box(0, 3.95f, -3.2f, 3.1f, .2f, 2.5f); Box(0, 1.02f, 5.35f, 2.6f, .32f, .22f); Box(0, .55f, 5.85f, 1.5f, .8f, .7f); // cab, roof, buffer beam, cowcatcher
            return a.ToArray();
        }

        static float Distance(in Part p, Vector3 q)
        {
            q -= p.Centre;
            if (p.Round) { float r = Mathf.Sqrt(q.x * q.x + q.y * q.y) - p.Half.x, l = Mathf.Abs(q.z) - p.Half.z; return Mathf.Min(0, Mathf.Max(r, l)) + Mathf.Sqrt(Mathf.Max(0, r) * Mathf.Max(0, r) + Mathf.Max(0, l) * Mathf.Max(0, l)); }
            float x = Mathf.Abs(q.x) - p.Half.x, y = Mathf.Abs(q.y) - p.Half.y, z = Mathf.Abs(q.z) - p.Half.z, ox = Mathf.Max(0, x), oy = Mathf.Max(0, y), oz = Mathf.Max(0, z);
            return Mathf.Min(0, Mathf.Max(x, Mathf.Max(y, z))) + Mathf.Sqrt(ox * ox + oy * oy + oz * oz);
        }

        const float Reach = 10f; // up to this distance only the neighbours are asked, see Sunken.Near

        /// <summary>Metres to the nearest steel, below zero inside it. Gives up beyond "far" and returns that. Open doorways count as open.</summary>
        public float Distance(Vector3 p, float far = 1000f)
        {
            float best = far; int[] near = far <= Reach ? Sunken.Near(p.x, p.z) : null; int count = near?.Length ?? All.Length;
            for (int k = 0; k < count; k++)
            {
                var w = All[near != null ? near[k] : k];
                Vector3 d = p - w.Position; float reach = w.Radius + w.Half.y + best; if (d.x * d.x + d.z * d.z > reach * reach) continue;
                Vector3 q = w.Inverse * d; if (Distance(w.Hull, q) >= best) continue; foreach (var part in w.Parts) best = Mathf.Min(best, Distance(part, q));
            }
            return best;
        }

        /// <summary>Metres to the nearest steel, up to 10, and the way out of it.</summary>
        public SolidSample Sample(float3 pos)
        {
            const float Far = Reach; var p = new Vector3(pos.x, pos.y, pos.z); float best = Far; Vector3 n = Vector3.up;
            foreach (int k in Sunken.Near(p.x, p.z))
            {
                var w = All[k]; Vector3 d = p - w.Position; float reach = w.Radius + w.Half.y + best; if (d.sqrMagnitude > reach * reach) continue;
                Vector3 q = w.Inverse * d; if (Distance(w.Hull, q) >= best) continue; int hit = -1; for (int i = 0; i < w.Parts.Length; i++) { float x = Distance(w.Parts[i], q); if (x < best) { best = x; hit = i; } }
                if (hit >= 0) n = w.Rotation * Normal(w.Parts[hit], q);
            }
            return new SolidSample { Distance = best, Normal = new float3(n.x, n.y, n.z), Substrate = best < Far ? SubstrateId.ArtificialReef : SubstrateId.None };
        }

        static Vector3 Normal(in Part p, Vector3 q)
        {
            const float e = .002f; float d = Distance(p, q); var n = new Vector3(Distance(p, q + new Vector3(e, 0, 0)) - d, Distance(p, q + new Vector3(0, e, 0)) - d, Distance(p, q + new Vector3(0, 0, e)) - d).normalized; return n == Vector3.zero ? Vector3.up : n;
        }

        /// <summary>True when this spot of the map lies under or inside a wreck.</summary>
        public bool Covers(float x, float z)
        {
            foreach (int k in Sunken.Near(x, z))
            {
                var w = All[k]; float dx = x - w.Position.x, dz = z - w.Position.z; if (dx * dx + dz * dz > w.Radius * w.Radius) continue;
                Vector3 q = w.Local(new Vector3(x, w.Position.y + w.Half.y, z)); if (Mathf.Abs(q.x) <= w.Half.x && Mathf.Abs(q.z) <= w.Half.z) return true;
            }
            return false;
        }

        /// <summary>Does steel stand between the two points? The first and last 5 cm don't count, because a fish and a bait may both lie against something.</summary>
        public const float Skin = .05f;
        public bool Blocks(Vector3 a, Vector3 b, float skinMetres = Skin)
        {
            float across = Mathf.Sqrt((b.x - a.x) * (b.x - a.x) + (b.z - a.z) * (b.z - a.z)); int legs = Mathf.Max(1, Mathf.CeilToInt(across / (2 * Reach))); // each leg asks the neighbours of its middle
            for (int leg = 0; leg < legs; leg++) foreach (int k in Sunken.Near(a.x + (b.x - a.x) * (leg + .5f) / legs, a.z + (b.z - a.z) * (leg + .5f) / legs))
            {
                var w = All[k]; Vector3 mid = w.Position + w.Rotation * new Vector3(0, w.Half.y, 0), ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(mid - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                if ((a + ab * t - mid).sqrMagnitude > w.Radius * w.Radius) continue;
                Vector3 p = w.Local(a), d = w.Local(b) - p; float skin = skinMetres / Mathf.Max(2.01f * skinMetres + 1e-6f, d.magnitude);
                foreach (var part in w.Parts) if (Hit(part, p, d, skin, 1 - skin)) return true;
            }
            return false;
        }

        static bool Hit(in Part part, Vector3 p, Vector3 d, float t0, float t1)
        {
            p -= part.Centre; if (!Slab(p.z, d.z, part.Half.z, ref t0, ref t1)) return false;
            if (!part.Round) return Slab(p.x, d.x, part.Half.x, ref t0, ref t1) && Slab(p.y, d.y, part.Half.y, ref t0, ref t1);
            float a = d.x * d.x + d.y * d.y, b = p.x * d.x + p.y * d.y, c = p.x * p.x + p.y * p.y - part.Half.x * part.Half.x; if (a < 1e-9f) return c < 0;
            float q = b * b - a * c; if (q < 0) return false; q = Mathf.Sqrt(q); return Mathf.Max(t0, (-b - q) / a) <= Mathf.Min(t1, (-b + q) / a);
        }
        static bool Slab(float p, float d, float half, ref float t0, ref float t1)
        {
            if (Mathf.Abs(d) < 1e-9f) return Mathf.Abs(p) <= half;
            float a = (-half - p) / d, b = (half - p) / d; if (a > b) (a, b) = (b, a);
            t0 = Mathf.Max(t0, a); t1 = Mathf.Min(t1, b); return t0 <= t1;
        }

        public int WriteProxies(Span<AcousticSceneProxy> into)
        {
            int n = Math.Min(into.Length, All.Length);
            for (int i = 0; i < n; i++)
            {
                var w = All[i]; var r = w.Rotation;
                into[i] = new AcousticSceneProxy { Position = new float3(w.Position.x, w.Position.y, w.Position.z), Rotation = new quaternion { value = new float4(r.x, r.y, r.z, r.w) }, Scale = new float3(1, 1, 1), MeshId = (uint)(ProxyShape.Locomotive + w.Kind), ImpedanceMRayl = Sunken.Sound(w.Kind), Roughness = .5f };
            }
            return n;
        }
    }
}
