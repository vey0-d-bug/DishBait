using System.Collections.Generic;
using Leviathan.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Leviathan.Client
{
    /// <summary>
    /// Draws one kind of plant, stone or shell with GPU instancing, in cells that are culled by view and distance.
    /// Small animals can walk: each goes round a circle of its own in bouts, with rests between them. Where it is follows from the clock alone, so every PC sees it at the same place.
    /// </summary>
    public sealed class InstancedScatter : MonoBehaviour
    {
        public ScatterData Data; public Mesh[] Lods; public Material[] Materials; [Tooltip("For the simpler mesh. Empty: the same as the full one's.")] public Material[] FarMaterials; public float LodDistance, MaxDistance = 60, CellSize = 10; public bool Shadows = true; public Vector4 ClearBox;
        [Tooltip("Speed while it walks, m/s. 0 lies still.")] public float Walk; [Tooltip("Widest circle it walks, metres.")] public float Reach = .5f; [Tooltip("One walk and the rest after it, seconds.")] public float Bout = 10; [Tooltip("Which way the model faces, degrees from +Z.")] public float Faces;
        /// <summary>The ground they walk on and the time. ReefPlay sets both. Without them everybody stays where it was put.</summary>
        public static Bathymetry Ground; public static double Clock;
        sealed class Cell { public Bounds B; public readonly List<Matrix4x4[]> Batches = new(); public readonly List<int> Who = new(); Vector3 mid, half; public void Done() { mid = B.center; half = B.extents; }
            /// <summary>Metres from a point to the box. The same as Bounds.SqrDistance, without a call into the engine: the Jersey floor alone asks 13,000 times a frame.</summary>
            public float Gap(Vector3 p) { float x = Mathf.Max(0, Mathf.Abs(p.x - mid.x) - half.x), y = Mathf.Max(0, Mathf.Abs(p.y - mid.y) - half.y), z = Mathf.Max(0, Mathf.Abs(p.z - mid.z) - half.z); return Mathf.Sqrt(x * x + y * y + z * z); } }
        readonly List<Cell> cells = new(); readonly Plane[] planes = new Plane[6], more = new Plane[6];

        void OnEnable()
        {
            cells.Clear(); if (Data == null) return; var map = new Dictionary<Vector2Int, List<Matrix4x4>>(); var who = new Dictionary<Vector2Int, List<int>>(); float r = Lods[0].bounds.size.magnitude;
            for (int i = 0; i < Data.Items.Length; i++) { Vector4 p = Data.Items[i]; if (ClearBox.z > 0 && new Vector2(p.x - ClearBox.x, p.z - ClearBox.y).magnitude < ClearBox.z) continue; var k = new Vector2Int(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.z / CellSize)); if (!map.TryGetValue(k, out var l)) { map[k] = l = new List<Matrix4x4>(); who[k] = new List<int>(); } l.Add(Matrix4x4.TRS(p, Data.Rotations[i], Vector3.one * p.w)); who[k].Add(i); }
            foreach (var (k, l) in map) { var c = new Cell { B = new Bounds(l[0].GetPosition(), Vector3.zero) }; c.Who.AddRange(who[k]); foreach (var m in l) { float s = r * m.lossyScale.x; c.B.Encapsulate(new Bounds(m.GetPosition() + Vector3.up * s * .4f, Vector3.one * s * 1.3f)); } for (int i = 0; i < l.Count; i += 500) c.Batches.Add(l.GetRange(i, Mathf.Min(500, l.Count - i)).ToArray()); if (Walk > 0) c.B.Expand(new Vector3(4 * Reach, .5f, 4 * Reach)); c.Done(); cells.Add(c); }
        }

        /// <summary>Where animal i is now. It starts from its own place in the list and comes back to it.</summary>
        Matrix4x4 Pose(int i)
        {
            Vector4 p = Data.Items[i]; uint h = (uint)(i + 1) * 2654435761u; float a = (h >> 6 & 255) / 255f, b = (h >> 14 & 255) / 255f, c = (h >> 22 & 255) / 255f, side = (h >> 31) == 0 ? 1 : -1, r = Mathf.Min(Reach * (.35f + .65f * a), Data.Room != null && i < Data.Room.Length ? Data.Room[i] * .5f : Reach);
            if (r < .05f) return Matrix4x4.TRS(p, Data.Rotations[i], Vector3.one * p.w); float span = Bout * (.7f + .6f * b); double t = Clock / span + c; double whole = System.Math.Floor(t); float going = Mathf.Clamp01((float)(t - whole) / .65f); // two thirds of the time on its way
            double gone = (whole + Mathf.SmoothStep(0, 1, going)) * Walk * span * .65f; float from = 6.2832f * a + 2 * b, way = from + side * (float)(gone / r % (2 * System.Math.PI)), x = p.x + r * (Mathf.Cos(way) - Mathf.Cos(from)), z = p.z + r * (Mathf.Sin(way) - Mathf.Sin(from));
            const float e = .06f; float y = Ground.SandAt(x, z); Vector3 up = new Vector3(Ground.SandAt(x - e, z) - Ground.SandAt(x + e, z), 2 * e, Ground.SandAt(x, z - e) - Ground.SandAt(x, z + e)).normalized, ahead = new Vector3(-Mathf.Sin(way) * side, 0, Mathf.Cos(way) * side); ahead -= up * Vector3.Dot(ahead, up);
            float size = Lods[0].bounds.size.x * p.w, rock = going is > .02f and < .98f ? Mathf.Sin((float)(gone % 1000) * 6.2832f / (.4f * size)) * Mathf.Min(2.5f, .16f / size) : 0; // it sways a little with every step
            return Matrix4x4.TRS(new Vector3(x, y + p.y - Ground.SandAt(p.x, p.z), z), Quaternion.LookRotation(ahead, up) * Quaternion.Euler(0, -Faces, rock), Vector3.one * p.w);
        }

        void LateUpdate()
        {
            if (!Views.TryCover(out var view)) return; Views.Sides(view, planes); Vector3 e = view.Position, e2 = default; bool two = Views.TryInset(out var small); if (two) { Views.Sides(small, more); e2 = small.Position; }
            foreach (var c in cells)
            {
                float d = c.Gap(e); bool extra = false; if (two) { float d2 = c.Gap(e2); extra = d2 < Mathf.Min(MaxDistance, 40) && GeometryUtility.TestPlanesAABB(more, c.B); if (extra) d = Mathf.Min(d, d2); } if (d > MaxDistance) continue; bool seen = extra || GeometryUtility.TestPlanesAABB(planes, c.B); bool cast = Shadows && d < (CellSize > 50 ? 160 : 26); if (!seen && !(cast && d < 40)) continue; int lod = Lods.Length > 1 && d > LodDistance ? 1 : 0; var mesh = Lods[lod]; var paint = lod == 1 && FarMaterials is { Length: > 0 } ? FarMaterials : Materials;
                if (Walk > 0 && Ground != null && d < 9) for (int q = 0; q < c.Who.Count; q++) c.Batches[q / 500][q % 500] = Pose(c.Who[q]);
                foreach (var b in c.Batches) for (int s = 0; s < mesh.subMeshCount; s++) { if (mesh.subMeshCount > 1 && d > 420 && paint[s].name == "M_Bark") continue; var rp = new RenderParams(paint[s]) { worldBounds = c.B, shadowCastingMode = cast ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, layer = gameObject.layer }; Graphics.RenderMeshInstanced(rp, mesh, s, b); }
            }
        }
    }
}
