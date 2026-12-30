using System;
using System.IO;
using System.Linq;
using System.Text;
using Leviathan.Client;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Leviathan.EditorTools
{
    /// <summary>Builds the player's own arms from GeneratedRaw/items/PlayerArms, the files that Tools/arms writes: hands, nails and sleeves with bones and shapes, and their maps in 4K.</summary>
    public static class ArmForge
    {
        const string Raw = "GeneratedRaw/items/PlayerArms", Dir = "Assets/_Project/Generated/Items/PlayerArms";
        static readonly string[] HandShapes = { "Bar", "Knob", "Belly", "Tail", "Flat", "Jaw", "Spool" }; // in the order that ArmRig counts them

        static Mesh Read(string name, out float3[] lies)
        {
            using var r = new BinaryReader(File.OpenRead($"{Raw}/{name}.arm")); if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "ARM2") throw new InvalidDataException($"{name}.arm is not a file of Tools/arms/export.py"); int nv = r.ReadInt32(), nt = r.ReadInt32(), ns = r.ReadInt32();
            T[] Arr<T>(int count, int size) where T : struct { var b = r.ReadBytes(count * size); if (b.Length != count * size) throw new EndOfStreamException(name); return System.Runtime.InteropServices.MemoryMarshal.Cast<byte, T>(b).ToArray(); }
            var m = new Mesh { name = name, indexFormat = nv > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; m.SetVertices(Arr<Vector3>(nv, 12)); m.SetNormals(Arr<Vector3>(nv, 12)); m.SetUVs(0, Arr<Vector2>(nv, 8)); var bi = Arr<int>(nv * 4, 4); var w = Arr<Vector4>(nv, 16); m.SetIndices(Arr<int>(nt * 3, 4), MeshTopology.Triangles, 0);
            m.boneWeights = w.Select((x, i) => new BoneWeight { weight0 = x.x, weight1 = x.y, weight2 = x.z, weight3 = x.w, boneIndex0 = bi[i * 4], boneIndex1 = bi[i * 4 + 1], boneIndex2 = bi[i * 4 + 2], boneIndex3 = bi[i * 4 + 3] }).ToArray(); m.bindposes = Enumerable.Repeat(Matrix4x4.identity, ArmSolver.Bones).ToArray(); // a bone says how a point of the resting arm moves
            m.RecalculateTangents(); lies = new float3[ns]; for (int s = 0; s < ns; s++) { string shape = Encoding.ASCII.GetString(r.ReadBytes(r.ReadInt32())); lies[s] = new float3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); m.AddBlendShapeFrame(shape, 100, Arr<Vector3>(nv, 12), Arr<Vector3>(nv, 12), null); }
            m.RecalculateBounds(); string p = $"{Dir}/{name}.asset"; var had = AssetDatabase.LoadAssetAtPath<Mesh>(p); if (had != null) AssetDatabase.DeleteAsset(p); AssetDatabase.CreateAsset(m, p); return m;
        }

        /// <summary>Files from before the hand knew these two grips: the nearest shape does.</summary>
        static int Older(string shape, Mesh hand) { Debug.LogWarning($"[LVN] arms: the hand has no shape {shape}, so the files in {Raw} are older than this code"); return hand.GetBlendShapeIndex(shape == "Jaw" ? "Knob" : "Bar"); }

        static Material Mat(string name, bool flesh)
        {
            string p = $"{Dir}/M_{name}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(p); if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, p); }
            Texture2D T(string k) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{name}_{k}.png") ?? throw new Exception($"no {name}_{k}.png in {Dir}"); m.SetTexture("_BaseColorMap", T("BaseColor")); m.SetTexture("_NormalMap", T("Normal")); m.SetTexture("_MaskMap", T("Mask")); m.SetColor("_BaseColor", Color.white); m.SetFloat("_NormalScale", 1); m.SetFloat("_Metallic", 1); m.SetFloat("_MetallicRemapMax", 1); m.SetFloat("_SmoothnessRemapMin", 0); m.SetFloat("_SmoothnessRemapMax", 1);
            if (flesh) { m.SetMaterialType(MaterialId.LitSSS); HDMaterial.SetDiffusionProfile(m, MaterialForge.Profile("Skin")); m.SetFloat("_SubsurfaceMask", name == "ArmNail" ? .5f : 1); m.SetFloat("_TransmissionEnable", 0); if (name == "ArmNail") m.SetFloat("_CoatMask", .35f); }
            HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m); return m;
        }

        public static void Build()
        {
            if (!Directory.Exists(Raw)) throw new DirectoryNotFoundException($"{Raw} is missing. The player's arms are made by Tools/arms/build.sh and are too big for the repository.");
            Directory.CreateDirectory(Dir); foreach (var f in Directory.GetFiles(Raw, "*.png")) { string to = $"{Dir}/{Path.GetFileName(f)}"; if (!File.Exists(to) || File.GetLastWriteTimeUtc(to) < File.GetLastWriteTimeUtc(f)) File.Copy(f, to, true); } AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); /* ForgeImporter sets them up */ var skin = Mat("ArmSkin", true); var nail = Mat("ArmNail", true); var cloth = Mat("ArmCloth", false);
            foreach (string side in new[] { "L", "R" })
            {
                var root = new GameObject("PlayerArm" + side); var model = root.AddComponent<ArmModel>(); model.Bones = new Transform[ArmSolver.Bones]; for (int i = 0; i < model.Bones.Length; i++) { model.Bones[i] = new GameObject("Bone" + i).transform; model.Bones[i].SetParent(root.transform, false); }
                SkinnedMeshRenderer Part(string name, Material m, int bone, out float3[] lies) { var o = new GameObject(name); o.transform.SetParent(root.transform, false); var r = o.AddComponent<SkinnedMeshRenderer>(); r.sharedMesh = Read(name + side, out lies); r.bones = model.Bones; r.rootBone = model.Bones[bone]; r.sharedMaterial = m; r.quality = SkinQuality.Bone4; r.updateWhenOffscreen = true; r.skinnedMotionVectors = true; return r; }
                model.Hand = Part("Hand", skin, ArmSolver.Hand, out _); model.Nails = Part("Nails", nail, ArmSolver.Hand, out _); model.Sleeve = Part("Sleeve", cloth, ArmSolver.Ulna, out model.SleeveLies); model.HandShapes = HandShapes.Select(n => { int i = model.Hand.sharedMesh.GetBlendShapeIndex(n); return i >= 0 ? i : n is "Jaw" or "Spool" ? Older(n, model.Hand.sharedMesh) : throw new Exception("the hand has no shape " + n); }).ToArray();
                PrefabUtility.SaveAsPrefabAsset(root, $"{Dir}/PlayerArm{side}.prefab"); UnityEngine.Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets(); Debug.Log("[LVN] arms: two hands and two sleeves");
        }
    }
}
