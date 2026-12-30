using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Leviathan.Client
{
    /// <summary>Draws one kind of plant or stone with GPU instancing, in cells that are culled by view and distance.</summary>
    public sealed class InstancedScatter : MonoBehaviour
    {
        public ScatterData Data; public Mesh[] Lods; public Material[] Materials; public float LodDistance, MaxDistance = 60, CellSize = 10; public bool Shadows = true; public Vector4 ClearBox;
        sealed class Cell { public Bounds B; public readonly List<Matrix4x4[]> Batches = new(); } readonly List<Cell> cells = new(); readonly Plane[] planes = new Plane[6], more = new Plane[6];

        void OnEnable()
        {
            cells.Clear(); if (Data == null) return; var map = new Dictionary<Vector2Int, List<Matrix4x4>>(); float r = Lods[0].bounds.size.magnitude;
            for (int i = 0; i < Data.Items.Length; i++) { Vector4 p = Data.Items[i]; if (ClearBox.z > 0 && new Vector2(p.x - ClearBox.x, p.z - ClearBox.y).magnitude < ClearBox.z) continue; var k = new Vector2Int(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.z / CellSize)); if (!map.TryGetValue(k, out var l)) map[k] = l = new List<Matrix4x4>(); l.Add(Matrix4x4.TRS(p, Data.Rotations[i], Vector3.one * p.w)); }
            foreach (var l in map.Values) { var c = new Cell { B = new Bounds(l[0].GetPosition(), Vector3.zero) }; foreach (var m in l) { float s = r * m.lossyScale.x; c.B.Encapsulate(new Bounds(m.GetPosition() + Vector3.up * s * .4f, Vector3.one * s * 1.3f)); } for (int i = 0; i < l.Count; i += 500) c.Batches.Add(l.GetRange(i, Mathf.Min(500, l.Count - i)).ToArray()); cells.Add(c); }
        }

        void LateUpdate()
        {
            if (!Views.TryCover(out var view)) return; Views.Sides(view, planes); Vector3 e = view.Position, e2 = default; bool two = Views.TryInset(out var small); if (two) { Views.Sides(small, more); e2 = small.Position; }
            foreach (var c in cells)
            {
                float d = Mathf.Sqrt(c.B.SqrDistance(e)); bool extra = false; if (two) { float d2 = Mathf.Sqrt(c.B.SqrDistance(e2)); extra = d2 < Mathf.Min(MaxDistance, 40) && GeometryUtility.TestPlanesAABB(more, c.B); if (extra) d = Mathf.Min(d, d2); } if (d > MaxDistance) continue; bool seen = extra || GeometryUtility.TestPlanesAABB(planes, c.B); bool cast = Shadows && d < (CellSize > 50 ? 160 : 26); if (!seen && !(cast && d < 40)) continue; var mesh = Lods[Lods.Length > 1 && d > LodDistance ? 1 : 0];
                foreach (var b in c.Batches) for (int s = 0; s < mesh.subMeshCount; s++) { if (mesh.subMeshCount > 1 && d > 420 && Materials[s].name == "M_Bark") continue; var rp = new RenderParams(Materials[s]) { worldBounds = c.B, shadowCastingMode = cast ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, layer = gameObject.layer }; Graphics.RenderMeshInstanced(rp, mesh, s, b); }
            }
        }
    }
}
