using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Electronics
{
    /// <summary>
    /// The shapes sound can hit, by AcousticSceneProxy.MeshId. 0 is an ellipsoid and 1 a box, both with Scale as their full size in metres. From 16 up
    /// they are real meshes, registered once, and Scale stretches the mesh. A mesh is sorted into a tree of boxes on a background thread, and shows up on sonar when that is done.
    /// </summary>
    public sealed class AcousticShapes : IDisposable
    {
        public const uint Ellipsoid = 0, Box = 1, FirstMesh = 16;

        [StructLayout(LayoutKind.Sequential)] public struct Node { public float3 Low; public uint First; public float3 High; public uint Count; }
        [StructLayout(LayoutKind.Sequential)] public struct Triangle { public float3 A, AB, AC; }
        /// <summary>Where one mesh lies in the shared buffers.</summary>
        public struct Shape { public uint Root; public float3 Centre, Half; }

        readonly List<(uint Id, Task<(Node[] N, Triangle[] T)> Job)> waiting = new List<(uint, Task<(Node[], Triangle[])>)>();
        readonly Dictionary<uint, Shape> shapes = new Dictionary<uint, Shape>(); readonly HashSet<uint> known = new HashSet<uint>();
        readonly List<Node> nodes = new List<Node>(); readonly List<Triangle> triangles = new List<Triangle>();
        public GraphicsBuffer Nodes { get; private set; } public GraphicsBuffer Triangles { get; private set; }
        public int TriangleCount => triangles.Count; public bool Ready => waiting.Count == 0;

        /// <summary>Points in metres, three indices to a triangle. Leave out growth and other soft small parts: they cost time and hardly echo. The arrays must not change afterwards.</summary>
        public void Register(uint id, float3[] points, int[] indices)
        {
            if (id < FirstMesh) throw new ArgumentException($"mesh ids start at {FirstMesh}"); if (!known.Add(id)) throw new ArgumentException($"mesh id {id} is taken");
            if (indices.Length == 0 || indices.Length % 3 != 0) throw new ArgumentException("three indices to a triangle, and at least one triangle");
            waiting.Add((id, Task.Run(() => Build(points, indices))));
        }

        public bool TryGet(uint id, out Shape shape) => shapes.TryGetValue(id, out shape);

        /// <summary>Takes in finished meshes. Called before every ping.</summary>
        public void Refresh()
        {
            bool grew = Nodes == null;
            for (int i = waiting.Count - 1; i >= 0; i--)
            {
                var (id, job) = waiting[i]; if (!job.IsCompleted) continue; waiting.RemoveAt(i); if (job.IsFaulted) { Debug.LogError($"[LVN] sonar: shape {id} is unusable: {job.Exception.GetBaseException().Message}"); continue; }
                var (n, t) = job.Result; uint root = (uint)nodes.Count, first = (uint)triangles.Count; float3 lo = n[0].Low, hi = n[0].High;
                for (int k = 0; k < n.Length; k++) { var q = n[k]; q.First += q.Count > 0 ? first : root; nodes.Add(q); }
                triangles.AddRange(t); shapes[id] = new Shape { Root = root, Centre = new float3((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, (lo.z + hi.z) / 2), Half = new float3((hi.x - lo.x) / 2, (hi.y - lo.y) / 2, (hi.z - lo.z) / 2) }; grew = true;
            }
            if (!grew) return;
            Nodes?.Release(); Triangles?.Release();
            Nodes = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Math.Max(1, nodes.Count), 32); Triangles = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Math.Max(1, triangles.Count), 36);
            if (nodes.Count > 0) { Nodes.SetData(nodes.ToArray()); Triangles.SetData(triangles.ToArray()); }
        }

        public void Dispose() { Nodes?.Release(); Triangles?.Release(); Nodes = Triangles = null; }

        /// <summary>Deepest a tree may get. The shader keeps a list of this length.</summary>
        public const int MaxDepth = 40;

        /// <summary>Splits the triangles in two again and again where that saves the most work for a ray. Two children always lie next to each other.</summary>
        public static (Node[] Nodes, Triangle[] Triangles) Build(float3[] p, int[] idx)
        {
            int n = idx.Length / 3; var order = new int[n]; var mid = new float3[n]; var low = new float3[n]; var high = new float3[n];
            for (int i = 0; i < n; i++) { float3 a = p[idx[i * 3]], b = p[idx[i * 3 + 1]], c = p[idx[i * 3 + 2]]; low[i] = Min(a, Min(b, c)); high[i] = Max(a, Max(b, c)); mid[i] = new float3((low[i].x + high[i].x) / 2, (low[i].y + high[i].y) / 2, (low[i].z + high[i].z) / 2); order[i] = i; }
            var nodes = new List<Node> { default }; var todo = new Stack<(int Node, int From, int Count, int Depth)>(); todo.Push((0, 0, n, 0)); const int Bins = 12; var count = new int[Bins]; var bl = new float3[Bins]; var bh = new float3[Bins]; var right = new float[Bins];
            float3 none = new float3(float.MaxValue, float.MaxValue, float.MaxValue), nohi = new float3(float.MinValue, float.MinValue, float.MinValue);
            while (todo.Count > 0)
            {
                var (at, from, c, depth) = todo.Pop(); float3 lo = none, hi = nohi, ml = none, mh = nohi;
                for (int i = from; i < from + c; i++) { int t = order[i]; lo = Min(lo, low[t]); hi = Max(hi, high[t]); ml = Min(ml, mid[t]); mh = Max(mh, mid[t]); }
                int bestAxis = -1, bestCut = 0; float best = c * Area(lo, hi);
                if (c > 2 && depth < MaxDepth - 1) for (int axis = 0; axis < 3; axis++)
                {
                    float a = Get(ml, axis), w = Get(mh, axis) - a; if (w < 1e-6f) continue; for (int b = 0; b < Bins; b++) { count[b] = 0; bl[b] = none; bh[b] = nohi; }
                    for (int i = from; i < from + c; i++) { int t = order[i], b = Math.Min(Bins - 1, (int)((Get(mid[t], axis) - a) / w * Bins)); count[b]++; bl[b] = Min(bl[b], low[t]); bh[b] = Max(bh[b], high[t]); }
                    float3 l = none, h = nohi; int k = 0; for (int b = Bins - 1; b > 0; b--) { l = Min(l, bl[b]); h = Max(h, bh[b]); k += count[b]; right[b] = k > 0 ? k * Area(l, h) : 0; }
                    l = none; h = nohi; k = 0; for (int b = 0; b < Bins - 1; b++) { l = Min(l, bl[b]); h = Max(h, bh[b]); k += count[b]; if (k == 0 || k == c) continue; float cost = k * Area(l, h) + right[b + 1] + Area(lo, hi); if (cost < best) { best = cost; bestAxis = axis; bestCut = b; } }
                }
                if (bestAxis < 0) { nodes[at] = new Node { Low = lo, High = hi, First = (uint)from, Count = (uint)c }; continue; }
                float start = Get(ml, bestAxis), width = Get(mh, bestAxis) - start; int x = from, y = from + c - 1;
                while (x <= y) { if (Math.Min(Bins - 1, (int)((Get(mid[order[x]], bestAxis) - start) / width * Bins)) <= bestCut) x++; else { int s = order[x]; order[x] = order[y]; order[y] = s; y--; } }
                int child = nodes.Count; nodes.Add(default); nodes.Add(default); nodes[at] = new Node { Low = lo, High = hi, First = (uint)child, Count = 0 }; todo.Push((child, from, x - from, depth + 1)); todo.Push((child + 1, x, from + c - x, depth + 1));
            }
            var tris = new Triangle[n]; for (int i = 0; i < n; i++) { int t = order[i] * 3; float3 a = p[idx[t]], b = p[idx[t + 1]], c = p[idx[t + 2]]; tris[i] = new Triangle { A = a, AB = new float3(b.x - a.x, b.y - a.y, b.z - a.z), AC = new float3(c.x - a.x, c.y - a.y, c.z - a.z) }; }
            return (nodes.ToArray(), tris);
        }
        static float3 Min(float3 a, float3 b) => new float3(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Min(a.z, b.z));
        static float3 Max(float3 a, float3 b) => new float3(Math.Max(a.x, b.x), Math.Max(a.y, b.y), Math.Max(a.z, b.z));
        static float Get(float3 a, int i) => i == 0 ? a.x : i == 1 ? a.y : a.z;
        static float Area(float3 l, float3 h) { float x = h.x - l.x, y = h.y - l.y, z = h.z - l.z; return x * y + y * z + z * x; }
    }
}
