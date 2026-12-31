using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Leviathan.Client
{
    /// <summary>-memlist: writes into the log what the game keeps on the graphics card, the biggest things first. Sizes are worked out from the size and format of each picture, because a finished build doesn't tell.</summary>
    public sealed class MemoryList : MonoBehaviour
    {
        App app; public static void Begin(App a) => a.gameObject.AddComponent<MemoryList>().app = a;
        IEnumerator Start() { yield return new WaitUntil(() => app.Net != null && app.Net.Ready && !app.Loading && app.Rig != null); foreach (float wait in new[] { 5f, 20f, 60f }) { yield return new WaitForSecondsRealtime(wait); Write(); } }
        static float MB(long b) => b / 1048576f;
        static long Of(Texture t)
        {
            int depth = t switch { Texture3D v => v.depth, Texture2DArray a => a.depth, CubemapArray c => c.cubemapCount * 6, Cubemap => 6, RenderTexture r => r.dimension == TextureDimension.Cube ? 6 : Mathf.Max(1, r.volumeDepth), _ => 1 };
            long one = t.graphicsFormat == GraphicsFormat.None ? 0 : t is Texture3D or RenderTexture { dimension: TextureDimension.Tex3D } ? GraphicsFormatUtility.ComputeMipChainSize(t.width, t.height, depth, t.graphicsFormat, t.mipmapCount) : (long)GraphicsFormatUtility.ComputeMipChainSize(t.width, t.height, t.graphicsFormat, t.mipmapCount) * depth;
            if (t is RenderTexture rt) { if (!rt.IsCreated()) return 0; one *= Mathf.Max(1, rt.antiAliasing); if (rt.depthStencilFormat != GraphicsFormat.None) one += (long)rt.width * rt.height * depth * (rt.depthStencilFormat == GraphicsFormat.D16_UNorm ? 2 : rt.depthStencilFormat == GraphicsFormat.D32_SFloat ? 4 : 5); } return one;
        }
        static long Of(Mesh m) { long b = 0; for (int s = 0; s < m.vertexBufferCount; s++) b += (long)m.GetVertexBufferStride(s) * m.vertexCount; for (int i = 0; i < m.subMeshCount; i++) b += (long)m.GetIndexCount(i) * (m.indexFormat == IndexFormat.UInt32 ? 4 : 2); return b; }
        void Write()
        {
            var s = new StringBuilder($"[LVN] memory at {Time.realtimeSinceStartup:0} s\n"); void Group(string name, IEnumerable<(string Name, long Size)> all, int top) { var l = all.Where(x => x.Size > 0).OrderByDescending(x => x.Size).ToList(); s.Append($"[LVN] memory: {name}, {l.Count} pieces, {MB(l.Sum(x => x.Size)):0} MB\n"); foreach (var x in l.Take(top)) s.Append($"[LVN] memory:   {MB(x.Size):0.0} MB  {x.Name}\n"); }
            var textures = Resources.FindObjectsOfTypeAll<Texture>(); string Say(Texture t) => $"{t.name}, {t.width} x {t.height}{(t is RenderTexture { volumeDepth: > 1 } r ? " x " + r.volumeDepth : t is Texture3D v ? " x " + v.depth : "")}, {t.graphicsFormat}, {t.mipmapCount} levels";
            Group("pictures", textures.Where(t => t is not RenderTexture).Select(t => (Say(t), Of(t))), 40); Group("render targets", textures.OfType<RenderTexture>().Select(t => (Say(t), Of(t))), 40); Group("meshes", Resources.FindObjectsOfTypeAll<Mesh>().Select(m => ($"{m.name}, {m.vertexCount} points", Of(m))), 15);
            s.Append($"[LVN] memory: Unity counts {MB((long)Texture.totalTextureMemory):0} MB of pictures\n[LVN] memory: ray tracing structure {Structure()}\n"); foreach (string c in new[] { "Gfx Used Memory", "Gfx Reserved Memory", "Texture Memory", "Mesh Memory", "Render Textures Bytes", "Used Buffers Bytes", "Total Used Memory", "Total Reserved Memory", "System Used Memory", "GC Reserved Memory", "Audio Used Memory" }) foreach (var kind in new[] { ProfilerCategory.Memory, ProfilerCategory.Render }) { using var r = ProfilerRecorder.StartNew(kind, c); if (r.Valid && r.CurrentValue != 0) s.Append($"[LVN] memory: Unity's counter \"{c}\" {MB(r.CurrentValue):0} MB\n"); }
            Debug.Log(s.ToString()); Whose();
        }
        /// <summary>For every picture and model: is it on something that stands in this place right now, and if not, which prefabs brought it along. Goes into Logs/memlist.csv beside the log.</summary>
        void Whose()
        {
            var here = new HashSet<UnityEngine.Object>(); var by = new Dictionary<UnityEngine.Object, HashSet<string>>(); void Take(Renderer r, Action<UnityEngine.Object> add) { foreach (var m in r.sharedMaterials) if (m != null) foreach (int id in m.GetTexturePropertyNameIDs()) { var t = m.GetTexture(id); if (t != null) add(t); } var mesh = r is SkinnedMeshRenderer k ? k.sharedMesh : r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null; if (mesh != null) add(mesh); }
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Take(r, o => here.Add(o)); foreach (var g in app.Assets.Prefabs) if (g != null) foreach (var r in g.GetComponentsInChildren<Renderer>(true)) Take(r, o => { if (!by.TryGetValue(o, out var l)) by[o] = l = new HashSet<string>(); l.Add(g.name); });
            var s = new StringBuilder("MB;kind;name;here now;prefabs\n"); foreach (var t in Resources.FindObjectsOfTypeAll<Texture>()) if (t is not RenderTexture) Line(t, "picture", Of(t)); foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>()) Line(m, "model", Of(m)); void Line(UnityEngine.Object o, string kind, long size) => s.Append($"{MB(size).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)};{kind};{o.name};{(here.Contains(o) ? 1 : 0)};{(by.TryGetValue(o, out var l) ? string.Join(" ", l.OrderBy(x => x)) : "")}\n");
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "-logFile"); string log = at >= 0 && at + 1 < args.Length ? args[at + 1] : null; if (log != null) System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(log)), "memlist.csv"), s.ToString());
        }
        string Structure()
        {
            try
            {
                const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; var hd = RenderPipelineManager.currentPipeline; var seen = new HashSet<RayTracingAccelerationStructure>(); void Dig(object o, int deep) { if (o == null || deep > 3) return; if (o is RayTracingAccelerationStructure a) { seen.Add(a); return; } if (o is IDictionary d) { foreach (var v in d.Values) Dig(v, deep + 1); return; } foreach (var f in o.GetType().GetFields(Any)) if (typeof(RayTracingAccelerationStructure).IsAssignableFrom(f.FieldType) || f.FieldType.Name.Contains("RTAS") || typeof(IDictionary).IsAssignableFrom(f.FieldType) && f.FieldType.ToString().Contains("RTAS")) Dig(f.GetValue(o), deep + 1); }
                Dig(hd, 0); return seen.Count == 0 ? "not found" : string.Join(", ", seen.Select(a => $"{MB((long)a.GetSize()):0} MB for {a.GetInstanceCount()} things"));
            }
            catch (Exception e) { return "not readable: " + e.Message; }
        }
    }
}
