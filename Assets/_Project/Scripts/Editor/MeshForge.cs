using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Leviathan.EditorTools
{
    /// <summary>Turns the .lvm files of the Blender forge into Unity meshes and prefabs. Submesh names are material names.</summary>
    public static class MeshForge
    {
        public const string Raw = "GeneratedRaw/meshes", Dir = "Assets/_Project/Generated/Meshes", Prefabs = "Assets/_Project/Generated/Prefabs";

        public sealed class Data { public Mesh Mesh; public string[] Materials; public string[] Bones; public int[] Parents; public Vector3[] BonePos; }

        public static Data Read(string path)
        {
            using var r = new BinaryReader(File.OpenRead(path)); if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "LVM2") throw new InvalidDataException(path); int nv = r.ReadInt32(), ns = r.ReadInt32(), nb = r.ReadInt32();
            T[] Arr<T>(int count, int size) where T : struct { var b = r.ReadBytes(count * size); return System.Runtime.InteropServices.MemoryMarshal.Cast<byte, T>(b).ToArray(); }
            string Str() => Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32())); var d = new Data { Materials = new string[ns] }; var m = new Mesh { name = Path.GetFileNameWithoutExtension(path), indexFormat = nv > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(Arr<Vector3>(nv, 12)); m.SetNormals(Arr<Vector3>(nv, 12)); m.SetUVs(0, Arr<Vector2>(nv, 8)); m.subMeshCount = ns; for (int i = 0; i < ns; i++) { d.Materials[i] = Str(); int c = r.ReadInt32(); m.SetIndices(Arr<int>(c, 4), MeshTopology.Triangles, i, false); }
            if (nb > 0)
            {
                d.Bones = new string[nb]; d.Parents = new int[nb]; d.BonePos = new Vector3[nb]; for (int i = 0; i < nb; i++) { d.Bones[i] = Str(); d.Parents[i] = r.ReadInt32(); d.BonePos[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); }
                var w = Arr<Vector4>(nv, 16); var bi = Arr<int>(nv * 4, 4); var bw = new BoneWeight[nv]; for (int i = 0; i < nv; i++) bw[i] = new BoneWeight { weight0 = w[i].x, weight1 = w[i].y, weight2 = w[i].z, weight3 = w[i].w, boneIndex0 = bi[i * 4], boneIndex1 = bi[i * 4 + 1], boneIndex2 = bi[i * 4 + 2], boneIndex3 = bi[i * 4 + 3] }; m.boneWeights = bw; m.bindposes = d.BonePos.Select(p => Matrix4x4.Translate(-p)).ToArray();
            }
            m.RecalculateBounds(); m.RecalculateTangents(); d.Mesh = m; return d;
        }

        /// <summary>
        /// Big static models get extra index lists for distance. The full model is untouched and used up close; the renderer picks
        /// a simpler one only when the difference is around a pixel. Landscape tiles are left alone so their edges cannot open up.
        /// </summary>
        static void DistanceDetail(Data d, string path)
        {
            if (d.Bones != null || path.Contains("/terrain/")) return; long tris = 0; for (int i = 0; i < d.Mesh.subMeshCount; i++) tris += d.Mesh.GetIndexCount(i) / 3; if (tris > 15000) MeshLodUtility.GenerateMeshLods(d.Mesh);
        }
        static void SaveMesh(Data d, string path) { DistanceDetail(d, path); Directory.CreateDirectory(Path.GetDirectoryName(path)); if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path); d.Mesh.UploadMeshData(false); AssetDatabase.CreateAsset(d.Mesh, path); }

        public static GameObject Make(Data d, string name, bool skinned, Transform[] shared = null)
        {
            var go = new GameObject(name); var mats = d.Materials.Select(MaterialForge.Get).ToArray();
            if (!skinned) { go.AddComponent<MeshFilter>().sharedMesh = d.Mesh; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = mats; return go; }
            var bones = shared ?? new Transform[d.Bones.Length]; if (shared == null) for (int i = 0; i < bones.Length; i++) { bones[i] = new GameObject(d.Bones[i]).transform; bones[i].SetParent(d.Parents[i] < 0 ? go.transform : bones[d.Parents[i]], false); bones[i].localPosition = d.Parents[i] < 0 ? d.BonePos[i] : d.BonePos[i] - d.BonePos[d.Parents[i]]; }
            var body = new GameObject("Body"); body.transform.SetParent(go.transform, false); var sm = body.AddComponent<SkinnedMeshRenderer>(); sm.sharedMesh = d.Mesh; sm.bones = bones; sm.rootBone = bones[0]; sm.sharedMaterials = mats; sm.quality = SkinQuality.Bone4; var b = d.Mesh.bounds; b.center -= d.BonePos[0]; b.Expand(b.size.magnitude * 0.35f); sm.localBounds = b; return go;
        }

        public static void Build()
        {
            Directory.CreateDirectory(Prefabs); var files = Directory.GetFiles(Raw, "*.lvm", SearchOption.AllDirectories).Select(f => f.Replace('\\', '/')).OrderBy(f => f).ToArray(); var groups = files.GroupBy(f => { int i = f.IndexOf("_LOD"); return i < 0 ? f[..^4] : f[..i]; }); int n = 0;
            // The scene takes every tile it finds, so tiles of an older cut of the ground have to go.
            foreach (var old in new[] { "near", "far", "coast", "deep" }.SelectMany(t => Directory.GetFiles(Prefabs, $"jersey_{t}_*.prefab")).Select(Path.GetFileNameWithoutExtension).Where(o => !files.Any(f => f.Contains($"/terrain/{o}_LOD") || f.EndsWith($"/terrain/{o}.lvm"))).ToArray()) { AssetDatabase.DeleteAsset($"{Prefabs}/{old}.prefab"); foreach (var f in Directory.GetFiles($"{Dir}/terrain", old + "*.asset")) AssetDatabase.DeleteAsset(f.Replace('\\', '/')); }
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var g in groups)
                {
                    string rel = g.Key[(Raw.Length + 1)..], name = Path.GetFileName(rel); string stamp = $"Library/LvnForge/mesh_{rel.Replace('/', '_')}.txt"; string key = string.Join("|", g.Select(f => new FileInfo(f).Length + ":" + File.GetLastWriteTimeUtc(f).Ticks)) + "|v6"; string prefab = $"{Prefabs}/{name}.prefab"; if (File.Exists(stamp) && File.ReadAllText(stamp) == key && File.Exists(prefab)) continue; n++;
                    var lods = g.OrderBy(f => f).ToArray(); var root = new GameObject(name); var parts = new List<GameObject>(); Transform[] skeleton = null; // all detail levels hang on one skeleton
                    foreach (var f in lods) { var d = Read(f); SaveMesh(d, $"{Dir}/{f[(Raw.Length + 1)..^4]}.asset"); var go = Make(d, Path.GetFileNameWithoutExtension(f), d.Bones != null, skeleton); if (d.Bones != null) skeleton ??= go.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh != null ? go.GetComponentInChildren<SkinnedMeshRenderer>().bones : null; go.transform.SetParent(root.transform, false); parts.Add(go); }
                    if (parts.Count > 1) { var lg = root.AddComponent<LODGroup>(); bool fish = rel.StartsWith("fish"), sand = rel.StartsWith("terrain/jersey_near_"); float[] cut = rel.StartsWith("terrain/jersey_coast_") ? new[] { .35f, .10f, 0 } : rel.StartsWith("terrain/jersey_deep_") ? new[] { .5f, .30f, .15f } : rel == "reef/Lighthouse" ? new[] { .25f, 0 } : rel.StartsWith("reef/Jetty") ? new[] { .30f, .004f } : sand ? parts.Count > 3 ? new[] { .95f, .55f, .28f, 0 } : new[] { .75f, .35f, 0 } : fish ? new[] { .12f, .004f } : rel.StartsWith("people") ? new[] { .95f, .26f, .003f } : rel.StartsWith("nature/Grass") || rel.StartsWith("nature/Pebble") ? new[] { .12f, .002f } : new[] { .55f, .12f, .006f }; lg.SetLODs(parts.Select((p, i) => new LOD(cut[Mathf.Min(i, cut.Length - 1)], p.GetComponentsInChildren<Renderer>())).ToArray()); lg.RecalculateBounds(); }
                    PrefabUtility.SaveAsPrefabAsset(root, prefab); UnityEngine.Object.DestroyImmediate(root); File.WriteAllText(stamp, key);
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.SaveAssets(); Debug.Log($"[LVN] meshes: {n} prefabs made from {files.Length} files");
        }
        public static GameObject Prefab(string name) { var p = AssetDatabase.LoadAssetAtPath<GameObject>($"{Prefabs}/{name}.prefab"); if (p == null) throw new Exception("prefab is missing: " + name); return p; }
    }
}
