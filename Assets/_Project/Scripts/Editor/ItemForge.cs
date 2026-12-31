using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Leviathan.EditorTools
{
    /// <summary>
    /// Brings in the Blender items of GeneratedRaw/items: FBX parts with _LOD0.._LOD2 in their names, and BaseColor, Normal and Mask maps per material.
    /// Each becomes a prefab called New + the name the game spawns, so old and new can be shown side by side.
    /// </summary>
    public static class ItemForge
    {
        const string Raw = "GeneratedRaw/items"; public const string Dir = "Assets/_Project/Generated/Items"; static readonly Dictionary<string, Material> mats = new();

        static readonly (string item, string prefab, string[] parts, bool keepPlace)[] Make =
        {
            ("SpinningReel", "SpinBody", new[] { "SpinBody" }, false), ("SpinningReel", "SpinRotor", new[] { "SpinRotor" }, false), ("SpinningReel", "SpinSpool", new[] { "SpinSpool" }, false), ("SpinningReel", "SpinHandle", new[] { "SpinHandle" }, false), ("SpinningReel", "SpinLineBraid", new[] { "SpinLine" }, false), ("SpinningReel", "SpinLineClear", new[] { "SpinLine" }, false),
            ("RodHandleAndGuides", "HandleSpin", new[] { "RodHandle" }, false), ("RodHandleAndGuides", "Guide0", new[] { "Guide0" }, false), ("RodHandleAndGuides", "Guide1", new[] { "Guide1" }, false), ("RodHandleAndGuides", "Guide2", new[] { "Guide2" }, false), ("RodHandleAndGuides", "Guide3", new[] { "Guide3" }, false), ("RodHandleAndGuides", "Guide4", new[] { "Guide4" }, false), ("RodHandleAndGuides", "Guide5", new[] { "Guide5" }, false), ("RodHandleAndGuides", "TipTop", new[] { "TipTop" }, false),
            ("DriftReel", "DriftBody", new[] { "DriftBody" }, false), ("DriftReel", "DriftSpool", new[] { "DriftSpool" }, false), ("DriftReel", "DriftLine", new[] { "DriftLine" }, false), ("DriftReel", "DriftStar", new[] { "DriftStar" }, false), ("DriftReel", "DriftHandle", new[] { "DriftHandle" }, false), ("DriftReel", "DriftLever", new[] { "DriftLever" }, false),
            ("DriftRod", "DriftRodHandle", new[] { "DriftRodHandle" }, false), ("DriftRod", "DriftGuide0", new[] { "DriftGuide0" }, false), ("DriftRod", "DriftGuide1", new[] { "DriftGuide1" }, false), ("DriftRod", "DriftGuide2", new[] { "DriftGuide2" }, false), ("DriftRod", "DriftGuide3", new[] { "DriftGuide3" }, false), ("DriftRod", "DriftGuide4", new[] { "DriftGuide4" }, false), ("DriftRod", "DriftGuide5", new[] { "DriftGuide5" }, false), ("DriftRod", "DriftGuide6", new[] { "DriftGuide6" }, false), ("DriftRod", "DriftGuide7", new[] { "DriftGuide7" }, false), ("DriftRod", "DriftGuide8", new[] { "DriftGuide8" }, false), ("DriftRod", "DriftGuide9", new[] { "DriftGuide9" }, false), ("DriftRod", "DriftTipTop", new[] { "DriftTipTop" }, false),
            ("LurePerchCrank", "LureCrank", new[] { "LureBody", "HookFront", "HookRear" }, true), ("SinkerRigHighLow", "LureHiLo", new[] { "RigLine", "Hook0", "Hook1", "Bait0", "Bait1", "Sinker" }, true),
        };

        /// <summary>Jig heads at 3 oz with the line's eye at the origin, and baits that lie from the origin towards minus Z and bend along Bend0, Bend1 and so on. Each is a folder with its own FBX and maps. Without the folder the shop doesn't offer the bait.</summary>
        static readonly (string name, float metres, bool bones)[] DriftBaits = { ("LureBucktail", 0, false), ("LureJighead", 0, false), ("BaitMullet4", .1016f, true), ("BaitMullet5", .127f, true), ("BaitJerkShad4", .1016f, true), ("BaitJerkShad5", .127f, true), ("BaitGrub6", .1524f, true), ("BaitSquidStrip", .10f, true), ("BaitSpearing", .10f, true), ("BaitKillie", .089f, true) };

        static Material Mat(string item, string name)
        {
            if (mats.TryGetValue(name, out var had)) return had; string p = $"{Dir}/M_New{name}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(p); if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, p); }
            Texture2D T(string k) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{item}/{name}_{k}.png"); bool lid = name.EndsWith("Eyelid"), clear = name.EndsWith("Cornea") || name is "LureLip" or "RigLine" or "BoatGlass", fish = item is "RainbowTrout" or "SummerFlounder" or "SmoothDogfish" or "ClearnoseSkate" or "Bluefish" or "BlackSeaBass"; float wet = item switch { "SmoothDogfish" => .16f, "ClearnoseSkate" => .32f, "Bluefish" => .30f, "BlackSeaBass" => .35f, _ => .75f };
            if (T("BaseColor") == null) throw new Exception($"no texture for {name} in {item}"); m.SetTexture("_BaseColorMap", T("BaseColor")); m.SetTexture("_NormalMap", T("Normal")); m.SetTexture("_MaskMap", T("Mask")); m.SetFloat("_NormalScale", 1); m.SetFloat("_Metallic", 1); m.SetFloat("_MetallicRemapMax", 1); m.SetFloat("_SmoothnessRemapMin", 0); m.SetFloat("_SmoothnessRemapMax", 1); m.SetColor("_BaseColor", Color.white);
            if (clear) { HDMaterial.SetSurfaceType(m, true); m.SetColor("_BaseColor", name == "BoatGlass" ? Color.white /* its picture says how see-through each part is: the windshield about half, the lamp lenses more */ : new Color(1, 1, 1, name.EndsWith("Cornea") ? .03f : .38f)); if (name == "BoatGlass") { m.SetTexture("_MaskMap", null); m.SetFloat("_Metallic", 0); m.SetFloat("_Smoothness", .95f); m.SetFloat("_DoubleSidedEnable", 1); m.SetFloat("_TransparentWritingMotionVec", 1); } m.SetFloat("_EnableBlendModePreserveSpecularLighting", 1); }
            if (fish && name.EndsWith("Cornea")) return mats[name] = Cornea(m);
            if (fish && name.EndsWith("Fins") && T("Clear") != null) return mats[name] = ClearFins(m, T("Clear"), T("Thickness"));
            if (fish && (T("CoatNormal") != null || lid && EyeForge.OwnEyes(item))) return mats[name] = WetSkin(m, item, lid && !EyeForge.OwnEyes(item) /* finished lids need no darkening towards the eye */, T("CoatNormal"), T("Thickness"));
            if (m.shader.name != "HDRP/Lit") m.shader = Shader.Find("HDRP/Lit"); if (lid) { HDMaterial.SetSurfaceType(m, false); EyeForge.LidMaterial(m, Dir); } if (fish && !clear) m.SetFloat("_CoatMask", name.EndsWith("Body") || lid ? wet : name.EndsWith("Eye") || name.EndsWith("Eye2") ? EyeForge.OwnEyes(item) ? 0 /* the dome in front of it has the one highlight */ : 1f : .5f); if (name.EndsWith("Fins") || name == "RigBait") m.SetFloat("_DoubleSidedEnable", 1);
            if (name.StartsWith("NetCard")) { HDMaterial.SetAlphaClipping(m, true); HDMaterial.SetAlphaCutoff(m, .4f); m.SetFloat("_DoubleSidedEnable", 1); } // the mesh of the farthest detail level is a picture of twine
            m.enableInstancing = true; HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m); return mats[name] = m;
        }
        /// <summary>
        /// Fish with the second skin: scales below, and a film of slime on top that has wrinkles of its own. Plain Lit gives its coat no normal map, so this is StackLit, made by Tools/shadergraph/fishskin.py.
        /// The lids get the same material, or they would shine differently from the head around them.
        /// </summary>
        static Material WetSkin(Material m, string item, bool lid, Texture2D film, Texture2D thin)
        {
            // How much of the film one sees, how smooth it is and how deep its wrinkles are, as the skins were tuned. The last number is the shimmer of silver scales: at 1 a trout looks like an oil slick.
            var (share, smooth, depth, shimmer) = item switch { "RainbowTrout" => (.30f, .90f, 1f, .16f), "SummerFlounder" => (.55f, .87f, .8f, 0f), "SmoothDogfish" => (.16f, .80f, 1f, 0f), "ClearnoseSkate" => (.32f, .85f, .8f, 0f), "Bluefish" => (.30f, .90f, 1f, .10f), "BlackSeaBass" => (1f, .88f, 1f, .22f), _ => (.30f, .88f, 1f, 0f) };
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Project/Shaders/FishSkin.shadergraph"); if (shader == null) throw new Exception("FishSkin.shadergraph did not import"); Texture c = m.GetTexture("_BaseColorMap"), n = m.GetTexture("_NormalMap"), k = m.GetTexture("_MaskMap");
            m.shader = shader; foreach (var p in new[] { "_BaseColor", "_ThinFilm", "_ToothScale", "_CoatByScale", "_ThinFilmRim", "_CoatFromMask" }) if (!m.HasProperty(p)) throw new Exception("FishSkin.shadergraph has no " + p); // without _BaseColor a flounder could no longer take on the shade of the sand
            m.SetColor("_BaseColor", Color.white); m.SetTexture("_BaseColorMap", c); m.SetTexture("_NormalMap", n); m.SetTexture("_MaskMap", k); m.SetTexture("_CoatNormalMap", film); m.SetFloat("_NormalScale", 1); m.SetFloat("_CoatNormalScale", depth); m.SetFloat("_CoatMask", share); m.SetFloat("_CoatSmoothness", smooth); m.SetFloat("_CoatIor", 1.34f); m.SetFloat("_LidFade", lid ? 1 : 0);
            m.SetTexture("_ThinFilmMap", thin); m.SetFloat("_ThinFilm", thin != null ? shimmer : 0);
            // The film breaks up over the scales, and the shimmer shows only at the rim. Only on the sea bass until its look is approved. The two bounds are where its skin picture has its gaps and its scales (5% and 95% of it).
            bool broken = item == "BlackSeaBass"; m.SetFloat("_CoatByScale", broken ? 1 : 0); var (gap, mid) = item == "Bluefish" ? (.52f, .84f) : (.55f, .77f); m.SetFloat("_ScaleGap", gap); m.SetFloat("_ScaleMiddle", mid); m.SetFloat("_ThinFilmRim", broken ? 1 : 0); m.SetFloat("_CoatFromMask", broken ? 1 : 0); // its mask holds strength and smoothness of the film
            Texture2D Tooth(string x) => item == "SmoothDogfish" && !lid ? AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{item}/DogfishDenticles_{x}.png") : null; m.SetTexture("_ToothNormalMap", Tooth("Normal")); m.SetTexture("_ToothMaskMap", Tooth("Mask")); m.SetFloat("_ToothScale", Tooth("Normal") != null ? 1 : 0);
            m.enableInstancing = true; HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m); return m;
        }
        /// <summary>The clear dome over an eye. It mirrors like water on skin, index 1.39, and never more than 5.5%: at its steep rim it would otherwise show the surroundings as a bright crescent. Made by Tools/shadergraph/fishskin.py cornea.</summary>
        static Material Cornea(Material m)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Project/Shaders/FishCornea.shadergraph"); if (shader == null) throw new Exception("FishCornea.shadergraph did not import"); Texture c = m.GetTexture("_BaseColorMap"), n = m.GetTexture("_NormalMap"), k = m.GetTexture("_MaskMap"); m.shader = shader;
            foreach (var p in new[] { "_BaseColor", "_MirrorIor", "_MirrorMost" }) if (!m.HasProperty(p)) throw new Exception("FishCornea.shadergraph has no " + p); HDMaterial.SetSurfaceType(m, true); m.SetFloat("_EnableBlendModePreserveSpecularLighting", 1);
            m.SetTexture("_BaseColorMap", c); m.SetTexture("_NormalMap", n); m.SetTexture("_MaskMap", k); m.SetColor("_BaseColor", new Color(1, 1, 1, .03f)); m.SetFloat("_NormalScale", 1); m.SetFloat("_MirrorIor", 1.39f); m.SetFloat("_MirrorMost", .055f); m.SetFloat("_LidFade", 0); m.SetFloat("_ToothScale", 0); m.enableInstancing = true; HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m); return m;
        }
        /// <summary>Fins that let light through between their rays. The picture says where: white is see-through. Made by Tools/shadergraph/fishskin.py fins.</summary>
        static Material ClearFins(Material m, Texture2D clear, Texture2D thick)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Project/Shaders/FishFins.shadergraph"); if (shader == null) throw new Exception("FishFins.shadergraph did not import"); Texture c = m.GetTexture("_BaseColorMap"), n = m.GetTexture("_NormalMap"), k = m.GetTexture("_MaskMap"); m.shader = shader;
            foreach (var p in new[] { "_BaseColor", "_ClearMap", "_ClearShare", "_FinGlow", "_DiffusionProfileHash" }) if (!m.HasProperty(p)) throw new Exception("FishFins.shadergraph has no " + p);
            m.SetColor("_BaseColor", Color.white); m.SetTexture("_BaseColorMap", c); m.SetTexture("_NormalMap", n); m.SetTexture("_MaskMap", k); m.SetTexture("_ClearMap", clear); m.SetFloat("_ClearShare", .85f); m.SetTexture("_CoatNormalMap", null); m.SetFloat("_NormalScale", 1); m.SetFloat("_CoatNormalScale", 0); m.SetFloat("_CoatMask", .30f); m.SetFloat("_CoatSmoothness", .60f); m.SetFloat("_CoatIor", 1.34f); m.SetFloat("_LidFade", 0); m.SetFloat("_ThinFilm", 0); m.SetFloat("_ToothScale", 0);
            // Light from behind shines through, only where a fin comes with a picture of its thickness.
            HDMaterial.SetDiffusionProfile(m, MaterialForge.Profile("Fin")); m.SetTexture("_FinThicknessMap", thick); m.SetFloat("_FinGlow", thick != null ? 1 : 0);
            m.SetFloat("_DoubleSidedEnable", 1); m.SetFloat("_AlphaCutoffEnable", 1); m.enableInstancing = true; HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m); return m;
        }
        /// <summary>A recolored copy. Made once and then updated in place: deleting and remaking it would leave every earlier user without a material.</summary>
        static Material Tint(string from, string name, Color c) { if (mats.TryGetValue(name, out var had)) return had; string p = $"{Dir}/M_{name}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(p); if (m == null) { m = new Material(mats[from]); AssetDatabase.CreateAsset(m, p); } else m.CopyPropertiesFromMaterial(mats[from]); m.SetColor("_BaseColor", c); HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m); return mats[name] = m; }

        /// <summary>
        /// Writes on the flounder's body and fin materials how light their upper side is painted (tag LvnPaint, average linear colour over the skin itself, not over the unused parts of the picture).
        /// The game divides by it when a flounder takes on the shade of the ground. The upper side is the dark one of the body.
        /// </summary>
        static void UpperPaint(string item, GameObject root)
        {
            var sm = root.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(r => r.name.EndsWith("_LOD0") && r.sharedMaterials.Any(m => m.name.EndsWith("Body"))); if (sm == null) { Debug.LogWarning("[LVN] no closest level of " + item + " found, its fins keep the body's measure"); return; } var mesh = sm.sharedMesh; var v = mesh.vertices; var uv = mesh.uv; int axis = -1; bool up = true;
            foreach (int part in Enumerable.Range(0, sm.sharedMaterials.Length).Where(i => sm.sharedMaterials[i].name.EndsWith("Body") || sm.sharedMaterials[i].name.EndsWith("Fins")).OrderBy(i => sm.sharedMaterials[i].name.EndsWith("Body") ? 0 : 1))
            {
                var m = sm.sharedMaterials[part]; var tris = mesh.GetTriangles(part); var pic = new Texture2D(2, 2); if (!pic.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(m.GetTexture("_BaseColorMap"))))) throw new Exception("can't read the picture of " + m.name);
                if (axis < 0) { Vector3 wide = Vector3.zero; for (int i = 0; i < tris.Length; i += 3) { var a = Vector3.Cross(v[tris[i + 1]] - v[tris[i]], v[tris[i + 2]] - v[tris[i]]); wide += new Vector3(Mathf.Abs(a.x), Mathf.Abs(a.y), Mathf.Abs(a.z)); } axis = wide.x > wide.y && wide.x > wide.z ? 0 : wide.y > wide.z ? 1 : 2; }
                Vector4 plus = Vector4.zero, minus = Vector4.zero; for (int i = 0; i < tris.Length; i += 3)
                {
                    float a = Vector3.Cross(v[tris[i + 1]] - v[tris[i]], v[tris[i + 2]] - v[tris[i]])[axis]; var at = (uv[tris[i]] + uv[tris[i + 1]] + uv[tris[i + 2]]) / 3; var c = pic.GetPixelBilinear(at.x, at.y).linear; var add = new Vector4(c.r, c.g, c.b, 1) * Mathf.Abs(a); if (a > 0) plus += add; else minus += add;
                }
                UnityEngine.Object.DestroyImmediate(pic); plus /= Mathf.Max(plus.w, 1e-20f); minus /= Mathf.Max(minus.w, 1e-20f); if (m.name.EndsWith("Body")) up = plus.y < minus.y; var mean = up ? plus : minus;
                m.SetOverrideTag("LvnPaint", string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0000} {1:0.0000} {2:0.0000}", mean.x, mean.y, mean.z)); EditorUtility.SetDirty(m); Debug.Log($"[LVN] {m.name}: upper side painted {mean.x:0.000} {mean.y:0.000} {mean.z:0.000}, other side {(up ? minus : plus).y:0.000} green");
            }
        }

        /// <summary>A copy of the net's frame whose handle can slide out and in. It runs along -z from the hoop.</summary>
        static Mesh Sliding(SkinnedMeshRenderer s, string path)
        {
            var m = UnityEngine.Object.Instantiate(s.sharedMesh); var v = m.vertices; var w = m.boneWeights; var bind = m.bindposes; var bones = s.bones; if (v.Length == 0 || w.Length != v.Length) throw new Exception($"{s.name} can't be read"); var to = bones.Select((b, i) => b.localToWorldMatrix * bind[i]).ToArray(); var back = to.Select(x => x.inverse).ToArray(); int moved = 0;
            void Shape(string name, float by) { var d = new Vector3[v.Length]; for (int i = 0; i < v.Length; i++) { int b = w[i].boneIndex0; if (-to[b].MultiplyPoint3x4(v[i]).z < Leviathan.Landing.LandingNetModel.SlidesFrom) continue; d[i] = back[b].MultiplyVector(Vector3.back * by); moved++; } m.AddBlendShapeFrame(name, 100, d, null, null); }
            Shape(Leviathan.Landing.LandingNetModel.LongShape, Leviathan.Landing.LandingNetModel.Longer); Shape(Leviathan.Landing.LandingNetModel.ShortShape, -Leviathan.Landing.LandingNetModel.Shorter); if (moved == 0) throw new Exception($"{s.name}: no handle found behind the hoop"); if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(m, path); return m;
        }

        /// <summary>The landing net: one skeleton for hoop and bag, three detail levels, and every material dry and wet. Its bones have to sit where BagCloth puts the knots.</summary>
        static void LandingNet(GameObject fbx, Action<GameObject, Func<Renderer, int>, float[]> levels, Func<Renderer, int> lod)
        {
            const string item = "LandingNet"; var root = new GameObject("New" + item); var body = (GameObject)PrefabUtility.InstantiatePrefab(fbx); PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction); if (body.TryGetComponent<Animator>(out var an)) UnityEngine.Object.DestroyImmediate(an); foreach (var own in body.GetComponentsInChildren<LODGroup>()) UnityEngine.Object.DestroyImmediate(own); body.transform.SetParent(root.transform, false);
            var skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(); foreach (var sm in skins) { sm.sharedMaterials = sm.sharedMaterials.Select(m => Mat(item, m.name)).ToArray(); sm.quality = SkinQuality.Bone4; sm.updateWhenOffscreen = true; }
            var all = root.GetComponentsInChildren<Transform>().GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First()); Transform Bone(string n) => all.TryGetValue(n, out var t) ? t : throw new Exception($"{item} has no bone {n}");
            var model = root.AddComponent<Leviathan.Landing.LandingNetModel>(); model.Root = Bone("Root"); model.RootRest = model.Root.rotation; const int rows = Leviathan.Landing.BagCloth.Rows, columns = Leviathan.Landing.BagCloth.Columns; model.Bones = new Transform[(rows - 1) * columns]; model.Rest = new Quaternion[model.Bones.Length];
            for (int r = 1; r < rows; r++) for (int c = 0; c < columns; c++)
            {
                int i = (r - 1) * columns + c; var b = Bone(Leviathan.Landing.LandingNetModel.BoneName(r, c)); Vector3 rest = Leviathan.Landing.BagCloth.Rest(r, c); if (Vector3.Distance(b.position, rest) > .005f) throw new Exception($"{item}: {b.name} is at {b.position}, not at {rest}. The axes or the size of the FBX are off."); model.Bones[i] = b; model.Rest[i] = b.rotation;
            }
            model.Frames = skins.Where(s => s.name.StartsWith("NetFrame")).ToArray(); if (model.Frames.Length == 0) throw new Exception($"{item} has no NetFrame"); foreach (var f in model.Frames) f.sharedMesh = Sliding(f, $"{Dir}/{item}/{f.name}_sliding.asset");
            model.Materials = skins.SelectMany(s => s.sharedMaterials).Distinct().Select(d => new Leviathan.Landing.LandingNetModel.Pair { Dry = d, Wet = Mat(item, d.name["M_New".Length..] + "Wet") }).ToArray();
            levels(root, lod, new[] { .22f, .05f, .003f }); PrefabUtility.SaveAsPrefabAsset(root, $"{Dir}/New{item}.prefab"); UnityEngine.Object.DestroyImmediate(root);
        }

        /// <summary>One part of a boat's file with all its detail levels, under an object at its pivot. place is where the part's own origin goes. Null keeps it where the file has it.</summary>
        static Transform BoatPart(GameObject fbx, string item, string name, string call, Transform under, Vector3? place)
        {
            var parts = fbx.GetComponentsInChildren<MeshFilter>(true).GroupBy(f => f.name[..Mathf.Max(0, f.name.IndexOf("_LOD"))]).ToDictionary(g => g.Key, g => g.ToArray());
            if (!parts.TryGetValue(name, out var from)) throw new Exception($"{item} has no part {name}, only {string.Join(", ", parts.Keys)}"); var hold = new GameObject(call).transform; hold.SetParent(under, false); hold.localPosition = place ?? from[0].transform.position;
            foreach (var f in from) { var o = new GameObject(f.name); o.transform.SetParent(hold, false); o.transform.localRotation = f.transform.rotation; o.transform.localScale = f.transform.lossyScale; o.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh; var r = o.AddComponent<MeshRenderer>(); r.sharedMaterials = f.GetComponent<MeshRenderer>().sharedMaterials.Select(m => Mat(item, m.name)).ToArray(); if (r.sharedMaterials.All(m => m.name.EndsWith("Glass"))) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
            return hold;
        }
        /// <summary>Where the outboards of the center console hang: the pivot of the starboard engine, and that of its propeller.</summary>
        static readonly Vector3 EngineAt = new(.45f, .470f, -5.500f), PropAt = new(.45f, -.529f, -6.048f);
        /// <summary>
        /// The other pair of outboards, one engine with its propeller. BoatDrive.Fit hangs it on the boat twice. It has no detail switch of its own, because it joins that of the boat.
        /// Its folder is Outboard2, with Outboard2.fbx and the three maps of BoatEngine2. Without the folder the boat menu says that the pair isn't in this build.
        /// </summary>
        static void Outboard2(GameObject fbx)
        {
            const string item = "Outboard2"; var root = new GameObject("New" + item); foreach (var (name, want) in new[] { ("BoatEngine", EngineAt), ("BoatProp", PropAt) }) for (int i = 0; i < 3; i++) { var f = fbx.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(x => x.name == $"{name}_LOD{i}") ?? throw new Exception($"{item} has no {name}_LOD{i}"); if (Vector3.Distance(f.transform.position, want) > .005f) throw new Exception($"{item}: the pivot of {f.name} is at {f.transform.position}, not at {want}. The axes or the size of the FBX are off."); }
            BoatPart(fbx, item, "BoatEngine", "Engine", root.transform, Vector3.zero); BoatPart(fbx, item, "BoatProp", "Prop", root.transform, PropAt - EngineAt); PrefabUtility.SaveAsPrefabAsset(root, $"{Dir}/New{item}.prefab"); UnityEngine.Object.DestroyImmediate(root);
        }

        /// <summary>The new center console: hull, deck, helm and top as delivered, and the engine and its propeller twice. Places are those of its report. Props hang on their engine, so they tilt with it. Null without the files.</summary>
        public static GameObject Boat => AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "/NewCenterConsole.prefab");
        static void CenterConsole(GameObject fbx, Action<GameObject, Func<Renderer, int>, float[]> levels, Func<Renderer, int> lod)
        {
            const string item = "CenterConsole"; var root = new GameObject("New" + item); Transform Part(string name, string call, Transform under, Vector3? place) => BoatPart(fbx, item, name, call, under, place);
            foreach (var n in new[] { "BoatHull", "BoatDeck", "BoatHelm", "BoatTop", "BoatWheel" }) Part(n, n, root.transform, null);
            Vector3 engine = EngineAt, prop = PropAt; foreach (int s in new[] { -1, 1 }) { var at = new Vector3(engine.x * s, engine.y, engine.z); var e = Part("BoatEngine", s < 0 ? "Engine0" : "Engine1", root.transform, at); Part("BoatProp", s < 0 ? "Prop0" : "Prop1", e, new Vector3(prop.x * s, prop.y, prop.z) - at); }
            levels(root, lod, new[] { .30f, .07f, .002f }); var all = root.GetComponentsInChildren<Renderer>(); var box = all[0].bounds; foreach (var r in all) box.Encapsulate(r.bounds); if (box.size.z < 9 || box.size.z > 13 || box.size.x < 2.4f || box.size.x > 3.6f) throw new Exception($"{item} is {box.size} m. The axes or the size of the FBX are off.");
            PrefabUtility.SaveAsPrefabAsset(root, $"{Dir}/New{item}.prefab"); UnityEngine.Object.DestroyImmediate(root); Debug.Log($"[LVN] items: the new boat, {box.size.x:0.00} x {box.size.y:0.00} x {box.size.z:0.00} m, from z {box.min.z:0.00} to {box.max.z:0.00}");
        }

        public static GameObject[] Prefabs => Directory.Exists(Dir) ? AssetDatabase.FindAssets("t:Prefab", new[] { Dir }).Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g))).ToArray() : Array.Empty<GameObject>();
        public static Material Copper => AssetDatabase.LoadAssetAtPath<Material>(Dir + "/M_NewReelCopper.mat");

        public static void Build()
        {
            if (!Directory.Exists(Raw)) { Debug.Log("[LVN] items: none, the built-in models are used"); return; } mats.Clear(); int copied = 0; void Copy() { foreach (var f in Directory.GetFiles(Raw, "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".fbx") || f.EndsWith(".png"))) { string to = Dir + f.Replace('\\', '/')[Raw.Length..]; Directory.CreateDirectory(Path.GetDirectoryName(to)); if (File.Exists(to) && File.GetLastWriteTimeUtc(to) >= File.GetLastWriteTimeUtc(f)) continue; File.Copy(f, to, true); copied++; } AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); }
            EyeForge.Maps("RainbowTrout", "Trout"); EyeForge.Maps("SummerFlounder", "Flounder"); EyeForge.Maps("Bluefish", "Bluefish"); Copy(); foreach (var (item, fish) in new[] { ("RainbowTrout", "Trout"), ("SummerFlounder", "Flounder"), ("Bluefish", "Bluefish"), ("BlackSeaBass", "SeaBass") }) if (EyeForge.Has(item)) { Eyes2(item); if (!EyeForge.OwnEyes(item)) EyeForge.LidMaps(item, fish); } Copy();
            GameObject Eyes2(string item) { string p = $"{Dir}/{item}/{item}_eyes3.fbx"; if (AssetImporter.GetAtPath(p) is ModelImporter mi && !mi.isReadable) { mi.isReadable = true; mi.importBlendShapes = true; mi.SaveAndReimport(); } return AssetDatabase.LoadAssetAtPath<GameObject>(p) ?? throw new Exception("no FBX with the new eyes for " + item); }
            GameObject Fbx(string item) => AssetDatabase.LoadAssetAtPath<GameObject>($"{Dir}/{item}/{item}.fbx") ?? throw new Exception("no FBX for " + item);
            void Paint(string item, Renderer r) => r.sharedMaterials = r.sharedMaterials.Select(m => Mat(item, m.name)).ToArray();
            void Levels(GameObject root, Func<Renderer, int> level, float[] cut) { var by = root.GetComponentsInChildren<Renderer>().GroupBy(level).OrderBy(x => x.Key).ToArray(); var lg = root.AddComponent<LODGroup>(); lg.SetLODs(by.Select((x, i) => new LOD(i == by.Length - 1 ? cut[^1] : cut[i], x.ToArray())).ToArray()); lg.RecalculateBounds(); }
            static int Lod(Renderer r) => r.name.Contains("_LOD") ? r.name[^1] - '0' : 0; /* eyeballs and lids belong to the closest level */ (string item, string name)[] swimmers = new[] { ("RainbowTrout", "Trout"), ("SummerFlounder", "Flounder"), ("SmoothDogfish", "Dogfish"), ("ClearnoseSkate", "Skate"), ("Bluefish", "Bluefish"), ("BlackSeaBass", "SeaBass") }.Where(x => x.Item1 is "RainbowTrout" or "SummerFlounder" || Directory.Exists($"{Raw}/{x.Item1}")).ToArray(); int made = 0;
            foreach (var (item, prefab, parts, keep) in Make)
            {
                if (!Directory.Exists($"{Raw}/{item}")) continue;
                var root = new GameObject("New" + prefab); foreach (var part in parts)
                {
                    var hold = parts.Length > 1 ? new GameObject(part).transform : root.transform; if (hold != root.transform) hold.SetParent(root.transform, false); bool placed = false;
                    foreach (var mf in Fbx(item).GetComponentsInChildren<MeshFilter>()) { int cutAt = mf.name.IndexOf("_LOD"); if (cutAt < 0 || mf.name[..cutAt] != part) continue; if (keep && !placed) { hold.localPosition = mf.transform.position; placed = true; } var o = new GameObject(mf.name); o.transform.SetParent(hold, false); o.transform.localRotation = mf.transform.rotation; o.transform.localScale = mf.transform.lossyScale; o.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh; var r = o.AddComponent<MeshRenderer>(); r.sharedMaterials = mf.GetComponent<MeshRenderer>().sharedMaterials; Paint(item, r); if (prefab == "SpinLineClear") r.sharedMaterial = Tint("ReelLine", "NewReelLineClear", new Color(1.5f, 1.6f, 1.6f)); }
                    if (hold.childCount == 0) throw new Exception($"{item} has no part {part}");
                }
                Levels(root, Lod, new[] { .10f, .0015f }); PrefabUtility.SaveAsPrefabAsset(root, $"{Dir}/New{prefab}.prefab"); UnityEngine.Object.DestroyImmediate(root); made++;
            }
            foreach (var (item, name) in swimmers)
            {
                var root = new GameObject("New" + name); GameObject Bare(GameObject from) { var g = (GameObject)PrefabUtility.InstantiatePrefab(from); PrefabUtility.UnpackPrefabInstance(g, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction); if (g.TryGetComponent<Animator>(out var an)) UnityEngine.Object.DestroyImmediate(an); foreach (var own in g.GetComponentsInChildren<LODGroup>()) UnityEngine.Object.DestroyImmediate(own); /* Unity adds one by itself for names ending in _LOD0 */ return g; }
                var body = Bare(EyeForge.Has(item) ? Eyes2(item) : Fbx(item)); body.transform.SetParent(root.transform, false); if (EyeForge.Has(item) && !EyeForge.OwnEyes(item)) { var old = Bare(Fbx(item)); EyeForge.SamePlace(body, old); UnityEngine.Object.DestroyImmediate(old); }
                float span = root.GetComponentsInChildren<SkinnedMeshRenderer>().Where(x => x.name.EndsWith("_LOD0")).Max(x => Mathf.Max(x.sharedMesh.bounds.size.x, Mathf.Max(x.sharedMesh.bounds.size.y, x.sharedMesh.bounds.size.z))); foreach (var sm in root.GetComponentsInChildren<SkinnedMeshRenderer>()) { Paint(item, sm); if (sm.name.Contains("lid") && EyeForge.Has(item) && !EyeForge.OwnEyes(item)) EyeForge.Lid(sm, item, Dir, span); sm.quality = SkinQuality.Bone4; var b = sm.localBounds; b.Expand(b.size.magnitude * .3f); sm.localBounds = b; } var names = root.GetComponentsInChildren<SkinnedMeshRenderer>().OrderByDescending(r => r.bones.Length).First().bones.Select(b => b.name).ToHashSet(); foreach (var n in new[] { "Root", "Spine0", "Spine7", "Jaw", "GillL", "GillR", "EyeL", "EyeR" }) if (!names.Contains(n)) throw new Exception($"{item} has no bone {n}"); if (item == "ClearnoseSkate") foreach (var n in new[] { "WingL0", "WingL1", "WingL2", "WingR0", "WingR1", "WingR2" }) if (!names.Contains(n)) throw new Exception($"{item} has no bone {n}"); if (item == "SummerFlounder") UpperPaint(item, root);
                Levels(root, Lod, new[] { .14f, .05f, .003f }); PrefabUtility.SaveAsPrefabAsset(root, $"{Dir}/New{name}.prefab"); UnityEngine.Object.DestroyImmediate(root); made++;
            }
            foreach (var (name, metres, bones) in DriftBaits)
            {
                if (!Directory.Exists($"{Raw}/{name}")) continue; var root = new GameObject("New" + name); var body = (GameObject)PrefabUtility.InstantiatePrefab(Fbx(name)); PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction); if (body.TryGetComponent<Animator>(out var an)) UnityEngine.Object.DestroyImmediate(an); foreach (var own in body.GetComponentsInChildren<LODGroup>()) UnityEngine.Object.DestroyImmediate(own); body.transform.SetParent(root.transform, false);
                var all = root.GetComponentsInChildren<Renderer>(); var box = all[0].bounds; foreach (var r in all) { box.Encapsulate(r.bounds); Paint(name, r); if (r is SkinnedMeshRenderer sm) { sm.quality = SkinQuality.Bone4; sm.updateWhenOffscreen = true; } }
                if (bones && (Mathf.Abs(box.size.z - metres) > metres * .08f || Mathf.Abs(box.max.z) > metres * .05f)) throw new Exception($"{name} runs from {box.max.z} to {box.min.z} m along Z. It should start at 0 and end at -{metres}: the axes or the size of the FBX are off."); if (!bones && box.size.magnitude > .25f) throw new Exception($"{name} is {box.size} m, too big for a 3 oz jig");
                int chain = 0; while (root.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Bend" + chain)) chain++; if (bones && chain < 6) throw new Exception($"{name} has {chain} bones named Bend0, Bend1 and so on, and needs 6 or more");
                Levels(root, Lod, new[] { .10f, .02f, .0015f }); PrefabUtility.SaveAsPrefabAsset(root, $"{Dir}/New{name}.prefab"); UnityEngine.Object.DestroyImmediate(root); made++;
            }
            if (Directory.Exists($"{Raw}/LandingNet")) { if (AssetImporter.GetAtPath($"{Dir}/LandingNet/LandingNet.fbx") is ModelImporter mi && !mi.isReadable) { mi.isReadable = true; mi.SaveAndReimport(); } LandingNet(Fbx("LandingNet"), Levels, Lod); made++; }
            if (Directory.Exists($"{Raw}/CenterConsole")) { CenterConsole(Fbx("CenterConsole"), Levels, Lod); made++; } if (Directory.Exists($"{Raw}/CenterConsole") && Directory.Exists($"{Raw}/Outboard2")) { Outboard2(Fbx("Outboard2")); made++; }
            Tint("ReelBody", "NewReelCopper", new Color(1.0f, .52f, .30f)); AssetDatabase.SaveAssets(); Debug.Log($"[LVN] items: {made} prefabs, {mats.Count} materials, {copied} files copied");
        }
    }
}
