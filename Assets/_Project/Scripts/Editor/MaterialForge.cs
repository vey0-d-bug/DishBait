using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Leviathan.EditorTools
{
    /// <summary>Builds HDRP materials from the texture sets. A material name in a mesh file resolves here.</summary>
    public static class MaterialForge
    {
        public const string Dir = "Assets/_Project/Generated/Materials";
        sealed class Def { public string Set; public Color Tint = Color.white; public bool Tri = true; public float Tile = -1, Coat = -1, Metal = -1; public Vector2? Smooth; public float Normal = 1; public Color Emission = Color.black; public string EmissionSet; public MaterialId Type = MaterialId.LitStandard; public string Profile; public bool TwoSided, Cut, Transparent, Refract, Iri, CoatMap, Thick; public float Alpha = 1, IriMask = 1; }
        static readonly Dictionary<string, Def> defs = new(); static readonly Dictionary<string, Material> cache = new();
        static Color H(float r, float g, float b) => new(r, g, b, 1); // sRGB
        static void Uv(string n, string set, float tile = 1, Color? tint = null, Vector2? sm = null, float coat = -1, float normal = 1, bool coatMap = false) => defs[n] = new Def { Set = set, Tri = false, Tile = tile, Tint = tint ?? Color.white, Smooth = sm, Coat = coat, Normal = normal, CoatMap = coatMap };
        static void Tri(string n, string set, Color? tint = null, Vector2? sm = null, float coat = -1, float metal = -1, float normal = 1, bool coatMap = false) => defs[n] = new Def { Set = set, Tint = tint ?? Color.white, Smooth = sm, Coat = coat, Metal = metal, Normal = normal, CoatMap = coatMap };
        static void Glow(string n, Color c, float nits) => defs[n] = new Def { Set = "Plastic", Tint = Color.Lerp(c, Color.white, .5f), Emission = c.linear * nits };

        static MaterialForge()
        {
            Uv("DockPlank", "DockWood"); Uv("DeckPlank", "DeckWood", 1, null, null, -1, 1, true); Uv("DeckRail", "DockWood", 1, H(.86f, .80f, .73f)); Uv("DockBeam", "BeamWood"); Uv("DockPost", "PostWood", .8f); Uv("HewnBeam", "BeamWood", 1, H(1f, .90f, .80f)); Uv("CedarLog", "CedarLog"); Uv("CabinLog", "CabinLog"); Uv("DarkCedar", "BeamWood", 1, H(.80f, .66f, .55f)); Uv("CedarPlank", "CedarPlank"); Uv("CratePine", "PaleWood"); Uv("WetTable", "DeckWood", 1, H(1f, .95f, .9f), null, -1, 1, true); Uv("TableWood", "TableWood"); Uv("WindowFrame", "CabinLog", 1, H(1.0f, .92f, .82f)); Uv("BenchWood", "PaleWood", 1, H(.88f, .78f, .66f)); Uv("VarnishedWood", "Varnish", 1, null, null, .9f); Uv("Shingle", "Shingle"); Uv("Driftwood", "Driftwood", .7f); Uv("DriftwoodMossy", "DriftwoodMossy", .9f); Uv("Bark", "Bark", 1.6f);
            Tri("Granite", "Granite"); Tri("GraniteMossy", "GraniteMossy"); Tri("PebbleStone", "Granite", H(.95f, .88f, .80f), new Vector2(.35f, .75f)); Tri("FieldStone", "FieldStone"); Tri("Mortar", "FieldStone", H(.95f, .93f, .9f)); Tri("Terracotta", "FieldStone", H(1f, .62f, .45f));
            Tri("Steel", "Brushed"); Tri("SteelBrushed", "Brushed", H(.85f, .86f, .88f)); Tri("StainlessSteel", "Polished"); Tri("Chrome", "Polished", H(1, 1, 1)); Tri("HookSteel", "Polished", H(.60f, .60f, .62f)); Tri("BladeSilver", "Polished", H(1, .99f, .95f)); Tri("CastIron", "CastIron"); Tri("BrassWorn", "Brass"); Tri("BoatReelGold", "Machined", H(1.0f, .78f, .36f)); Tri("ReelBody", "Machined", H(.92f, .93f, .95f)); Tri("ReelAccent", "Machined", H(1, 1, 1), new Vector2(.7f, .95f)); Tri("ReelDark", "Machined", H(.26f, .27f, .29f)); Tri("ReelMatte", "Plastic", H(.075f, .075f, .08f), new Vector2(.42f, .62f), .15f); Tri("JigHead", "Paint", H(.16f, .38f, .13f), null, 1);
            foreach (var (n, c) in new[] { ("PaintRed", H(.60f, .10f, .07f)), ("PaintTeal", H(.10f, .36f, .37f)), ("PaintCream", H(.82f, .76f, .62f)), ("PaintYellow", H(.82f, .60f, .10f)), ("PaintNavy", H(.08f, .12f, .24f)), ("EnamelGreen", H(.09f, .22f, .15f)), ("BuoyOrange", H(.85f, .27f, .05f)), ("BucketWhite", H(.86f, .86f, .83f)), ("BobberRed", H(.80f, .05f, .04f)), ("BobberWhite", H(.93f, .92f, .88f)), ("LureRed", H(.72f, .06f, .05f)), ("LureGreen", H(.18f, .52f, .12f)), ("LureBlue", H(.08f, .26f, .62f)) }) Tri(n, "Paint", c, n.StartsWith("Bobber") || n.StartsWith("Lure") ? new Vector2(.78f, .95f) : null, n.StartsWith("Bobber") || n.StartsWith("Lure") ? 1 : -1);
            Tri("LureGold", "Polished", H(1f, .74f, .28f)); Tri("LureSilver", "Polished"); Tri("SpoonBlue", "Polished", H(.45f, .66f, 1f)); Tri("LeadSinker", "CastIron", H(1f, 1f, 1f), new Vector2(.35f, .55f)); Tri("GaugeFace", "Paint", H(.9f, .9f, .86f)); Tri("CeramicRing", "Plastic", H(.16f, .20f, .30f), new Vector2(.85f, .96f), 1); Tri("LampInner", "Paint", H(1f, .93f, .8f));
            Tri("GelcoatGrey", "GelcoatWet", H(.46f, .455f, .44f), null, -1, -1, 1, true); Tri("GelcoatDeck", "GelcoatWet", H(.60f, .58f, .54f), null, -1, -1, 1, true); Tri("GelcoatWhite", "GelcoatWet", H(.88f, .88f, .87f), null, -1, -1, 1, true); Tri("GelcoatNavy", "GelcoatWet", H(.07f, .10f, .17f), null, -1, -1, 1, true); Tri("GelcoatNavyFlake", "Flake", null, null, -1, -1, 1, true); Tri("OutboardNavy", "GelcoatWet", H(.07f, .10f, .17f), null, -1, -1, 1, true); Tri("OutboardBlack", "Gelcoat", H(.045f, .047f, .05f), null, 1); Tri("OutboardGrey", "Gelcoat", H(.28f, .29f, .31f), null, .5f); Tri("DeckNonskid", "Nonskid", null, null, -1, -1, 1, true); Tri("AluPainted", "Paint", H(.42f, .45f, .43f)); Tri("VinylGrey", "Vinyl", H(.40f, .40f, .40f)); Tri("CarpetGrey", "Carpet");
            Tri("BlackRubber", "Rubber", H(.045f, .045f, .047f)); Tri("EvaFoam", "Rubber", H(.07f, .07f, .072f), new Vector2(.15f, .4f)); Tri("BootRubber", "Rubber", H(.17f, .17f, .10f), new Vector2(.35f, .75f)); Tri("BootBrown", "Rubber", H(.21f, .155f, .11f)); Tri("GripGrey", "Rubber", H(.15f, .16f, .17f)); Tri("BoxPlastic", "Plastic", H(.115f, .12f, .11f)); Tri("CoolerGreen", "Plastic", H(.20f, .27f, .18f)); Tri("FishTooth", "Plastic", H(.88f, .82f, .68f), new Vector2(.6f, .8f)); Tri("BucktailWhite", "Cotton", H(.92f, .90f, .85f)); Tri("BucktailGreen", "Cotton", H(.35f, .55f, .15f)); Tri("FlyDubbing", "Cotton", H(.42f, .32f, .18f)); Tri("FlyHackle", "Cotton", H(.40f, .28f, .15f)); Tri("FlyWing", "Cotton", H(.80f, .78f, .70f));
            Tri("OilskinYellow", "Oilskin", H(.97f, .72f, .045f), null, -1, -1, 1, true); Tri("LifeVest", "Canvas", H(.84f, .27f, .06f)); Tri("GloveNeoprene", "Neoprene", H(.10f, .11f, .12f)); Tri("GloveFabric", "WetCloth", H(.265f, .275f, .215f)); Tri("GloveLeather", "LeatherGrey", H(.185f, .175f, .15f)); Tri("JacketOlive", "WetCloth", H(.265f, .27f, .205f), null, -1, -1, 1, true); Tri("JacketCloth", "Ripstop", H(.30f, .32f, .25f)); Tri("VestCloth", "Cotton", H(.50f, .44f, .30f)); Tri("TrouserCloth", "Cotton", H(.36f, .33f, .26f)); Tri("CapCloth", "Cotton", H(.24f, .28f, .23f)); Tri("PackCloth", "Canvas", H(.24f, .30f, .18f)); Tri("WaderCloth", "Canvas", H(.42f, .38f, .29f)); Tri("Hair", "Cotton", H(.17f, .11f, .07f)); Uv("AwningCanvas", "Canvas", .3f, H(.80f, .76f, .66f)); Uv("AwningSign", "Canvas", .3f, H(.86f, .82f, .72f)); Tri("SignText", "Paint", H(.10f, .09f, .08f));
            Uv("SeaLife", "SeaLife"); Uv("SeaLife2", "SeaLife2"); Uv("Cork", "Cork"); Uv("CarbonWeave", "Carbon", 1, null, null, -1, 1, true); Uv("CarbonRod", "CarbonBlank", 1, null, null, 1); Uv("ThreadWrap", "Wrap", 1, null, null, 1); Uv("LineBraid", "BraidGreen"); Uv("LineOlive", "BraidOlive"); Uv("LineClear", "ClearLine", 1, null, null, 1); Uv("Rope", "Rope"); Tri("Leather", "LeatherTan"); Tri("LeatherDark", "LeatherTan", H(.62f, .55f, .5f)); Uv("PaperEdge", "Paper", .1f);
            foreach (var n in new[] { "LurePerch", "LureFireTiger", "LureShadBlue" }) defs[n] = new Def { Set = n, Tri = false, Tile = 1, Coat = 1, Iri = true, IriMask = .5f }; defs["LureTroutPaint"] = new Def { Set = "LureTrout", Tri = false, Tile = 1, Coat = 1, Iri = true, IriMask = .5f }; defs["ShadPaint"] = new Def { Set = "LureShadGhost", Tri = false, Tile = 1, Coat = .5f, Iri = true, IriMask = .4f }; defs["ShadGreen"] = new Def { Set = "LureShadGreen", Tri = false, Tile = 1, Coat = .5f }; defs["RigSquid"] = new Def { Set = "LureShadGhost", Tri = false, Tile = 1, Coat = .8f, Tint = H(1f, .45f, .5f) }; defs["LureEye"] = new Def { Set = "EyeLure", Tri = false, Tile = 1, Coat = 1 };
            foreach (var n in new[] { "Trout", "Grayling", "Chinook", "Char", "Cod", "Halibut", "Leviathan", "Flounder", "SeaBass" })
            {
                defs["Fish" + n] = new Def { Set = "Fish" + n, Tri = false, Tile = 1, Iri = true, IriMask = n is "Trout" or "Chinook" or "Grayling" ? .75f : .4f, CoatMap = true };
                defs["Fish" + n + "Fin"] = new Def { Set = "Fish" + n, Tri = false, Tile = 1, Type = MaterialId.LitTranslucent, Profile = "Fin", TwoSided = true, Thick = true };
            }
            defs["FishHalibutBlind"] = new Def { Set = "Skin", Tint = H(1, 1, .97f), Coat = .6f, Smooth = new Vector2(.6f, .85f) }; defs["FishMouth"] = new Def { Set = "SkinWet", Tint = H(.95f, .80f, .74f), Type = MaterialId.LitSSS, Profile = "Skin", Coat = .7f, Smooth = new Vector2(.6f, .92f) }; defs["FishEye"] = new Def { Set = "EyeFish", Tri = false, Tile = 1, Coat = 1 }; defs["FishCornea"] = new Def { Set = "EyeFish" }; defs["FishEyeLev"] = new Def { Set = "EyeLeviathan", Tri = false, Tile = 1, Coat = 1, EmissionSet = "EyeLeviathan", Emission = new Color(.1f, .8f, .55f) * 60 };
            defs["Skin"] = new Def { Set = "SkinWet", Type = MaterialId.LitSSS, Profile = "Skin", CoatMap = true, Thick = true }; defs["SkinFace"] = new Def { Set = "Skin", Type = MaterialId.LitSSS, Profile = "Skin", Thick = true }; defs["Nail"] = new Def { Set = "Skin", Tint = H(1f, .95f, .93f), Type = MaterialId.LitSSS, Profile = "Skin", Smooth = new Vector2(.68f, .85f), Coat = .5f, Normal = .25f }; defs["HumanEye"] = new Def { Set = "EyeHuman", Tri = false, Tile = 1, Coat = 1 }; defs["Lips"] = new Def { Set = "Skin", Tint = H(.92f, .66f, .62f), Type = MaterialId.LitSSS, Profile = "Skin", Smooth = new Vector2(.45f, .68f), Thick = true }; Tri("ReflectiveTape", "Plastic", H(.80f, .82f, .80f), new Vector2(.6f, .8f), -1, .6f);
            Tri("ReefSteel", "ReefSteel", H(2.1f, 2.1f, 2.0f)); Tri("ReefIron", "ReefSteel", H(1.9f, 1.8f, 1.75f)); Tri("Mussel", "Rubber", H(.075f, .08f, .13f), new Vector2(.5f, .8f)); Tri("Anemone", "Skin", H(.98f, .86f, .72f), new Vector2(.4f, .7f)); Tri("Sponge", "Carpet", H(1f, .62f, .30f)); Tri("LightRed", "Paint", H(.60f, .11f, .09f)); Tri("LightWhite", "Paint", H(.90f, .89f, .85f)); Tri("ReefConcrete", "FieldStone", H(.62f, .62f, .56f)); Tri("BuoyGreen", "Paint", H(.06f, .36f, .17f)); Tri("SidingBlue", "Paint", H(.38f, .50f, .58f)); Tri("SidingWhite", "Paint", H(.87f, .86f, .82f)); Tri("SidingGrey", "Paint", H(.52f, .52f, .50f)); Tri("SidingYellow", "Paint", H(.80f, .69f, .44f)); Tri("WindowDark", "Paint", H(.05f, .07f, .09f), new Vector2(.9f, .97f), 1);
            defs["Needles"] = new Def { Set = "Needles", Smooth = new Vector2(0, .26f), Tri = false, Tile = 1, Type = MaterialId.LitTranslucent, Profile = "Leaf", TwoSided = true, Cut = true, Thick = true };
            defs["ShrubLeaf"] = new Def { Set = "Needles", Tint = H(1f, 1f, .72f), Smooth = new Vector2(0, .26f), Tri = false, Tile = 1, Type = MaterialId.LitTranslucent, Profile = "Leaf", TwoSided = true, Cut = true, Thick = true };
            foreach (var (n, s) in new[] { ("Grass", "Grass"), ("Reed", "Reed"), ("ReedStem", "Reed"), ("Fern", "Fern"), ("WaterWeed", "Weed"), ("LilyPad", "Lily") }) defs[n] = new Def { Set = s, Tri = false, Tile = 1, Smooth = n == "LilyPad" ? null : new Vector2(.05f, .5f), Type = MaterialId.LitTranslucent, Profile = "Leaf", TwoSided = true, Thick = true, CoatMap = n == "LilyPad" }; Tri("Cattail", "Carpet", H(1f, .55f, .30f));
            defs["Windscreen"] = new Def { Set = "Plastic", Transparent = true, Alpha = .10f, Tint = H(.55f, .65f, .66f), Smooth = new Vector2(.95f, .97f), TwoSided = true, Normal = .1f }; defs["LampGlass"] = new Def { Set = "Plastic", Transparent = true, Alpha = .18f, Tint = H(1f, .9f, .75f), Smooth = new Vector2(.93f, .97f), TwoSided = true, Normal = .1f }; defs["ClearPlastic"] = new Def { Set = "Plastic", Transparent = true, Alpha = .20f, Tint = H(.86f, .9f, .9f), Smooth = new Vector2(.85f, .93f), TwoSided = true, Normal = .2f }; defs["TrayPlastic"] = new Def { Set = "Plastic", Transparent = true, Alpha = .32f, Tint = H(.88f, .90f, .90f), Smooth = new Vector2(.7f, .85f), TwoSided = true, Normal = .3f }; defs["LipPlastic"] = new Def { Set = "Plastic", Transparent = true, Alpha = .22f, Tint = H(.85f, .92f, .92f), Smooth = new Vector2(.94f, .98f), TwoSided = true, Normal = .1f };
            Glow("BulbGlow", H(1f, .70f, .36f), 5200); Glow("LampBulb", H(1f, .80f, .52f), 5200); Glow("FloodGlow", H(1f, .84f, .60f), 26000); Glow("MastGlow", H(1f, .95f, .85f), 9000); Glow("NavRed", H(1f, .05f, .03f), 2600); Glow("NavGreen", H(.03f, 1f, .32f), 2200); Glow("GlowGreen", H(.2f, 1f, .5f), 40);
            defs["WindowWarm"] = new Def { Set = "Window", Tri = false, Tile = 1, Smooth = new Vector2(.95f, .97f), EmissionSet = "Window", Emission = new Color(1f, .78f, .52f) * 150 }; defs["ScreenGlow"] = new Def { Set = "Screen", Tri = false, Tile = -2, EmissionSet = "Screen", Emission = Color.white * 220, Smooth = new Vector2(.93f, .96f) }; defs["ScaleLcd"] = new Def { Set = "Lcd", Tri = false, Tile = -2, Smooth = new Vector2(.88f, .92f) };
        }

        public static DiffusionProfileSettings Profile(string n) => AssetDatabase.LoadAssetAtPath<DiffusionProfileSettings>($"Assets/_Project/Generated/Settings/{n}.asset");
        public static Material Get(string name)
        {
            if (cache.TryGetValue(name, out var m) && m != null) return m; m = AssetDatabase.LoadAssetAtPath<Material>($"{Dir}/M_{name}.mat"); if (m == null) throw new Exception("no material called " + name); cache[name] = m; return m;
        }
        static Material Slot(string name, Shader sh) { Directory.CreateDirectory(Dir); string p = $"{Dir}/M_{name}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(p); if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, p); } else { m.shader = sh; } cache[name] = m; return m; }

        public static void Build()
        {
            cache.Clear(); var lit = Shader.Find("HDRP/Lit"); foreach (var (n, d) in defs) Fill(Slot(n, lit), d); foreach (var s in new[] { "alpine", "marina", "fjord", "river", "jersey" }) foreach (var t in new[] { "near", "mid", "far" }) Terrain(s, t); Terrain("jersey", "coast");
            AssetDatabase.SaveAssets(); Debug.Log($"[LVN] materials: {defs.Count + 16}");
        }

        static void Fill(Material m, Def d)
        {
            Texture2D T(string map) { var t = TextureForge.Get(d.Set, map); if (t == null) throw new Exception($"texture {d.Set}_{map} is missing"); return t; }
            var set = TextureForge.Sets[d.Set]; m.SetTexture("_BaseColorMap", T("Albedo")); m.SetTexture("_NormalMap", T("Normal")); m.SetTexture("_MaskMap", T("MaskMap")); m.SetFloat("_NormalScale", d.Normal); m.SetColor("_BaseColor", new Color(d.Tint.r, d.Tint.g, d.Tint.b, d.Transparent ? d.Alpha : 1));
            if (d.Tri) { m.SetFloat("_UVBase", 5); m.SetFloat("_TexWorldScale", 1f / set.Tile); m.SetFloat("_ObjectSpaceUVMapping", 1); m.SetTextureScale("_BaseColorMap", Vector2.one / set.Tile); /* object-space triplanar ignores _TexWorldScale, only the texture scale counts */ } else { m.SetFloat("_UVBase", 0); float k = d.Tile > 0 ? 1f / d.Tile : 1; m.SetTextureScale("_BaseColorMap", Vector2.one * k); }
            if (d.Smooth is { } s) { m.SetFloat("_SmoothnessRemapMin", s.x); m.SetFloat("_SmoothnessRemapMax", s.y); } if (d.Metal >= 0) m.SetFloat("_MetallicRemapMax", d.Metal);
            if (d.CoatMap) { m.SetTexture("_CoatMaskMap", T("Coat")); m.SetFloat("_CoatMask", 1); } else m.SetFloat("_CoatMask", Mathf.Max(0, d.Coat));
            m.SetFloat("_DoubleSidedEnable", d.TwoSided ? 1 : 0); m.SetFloat("_DoubleSidedNormalMode", d.Cut ? 2 : 1); m.SetFloat("_SupportDecals", 1); m.enableInstancing = true;
            if (d.Iri) { m.SetMaterialType(MaterialId.LitIridescence); m.SetTexture("_IridescenceMaskMap", T("IridescenceMask")); m.SetTexture("_IridescenceThicknessMap", T("IridescenceThickness")); m.SetFloat("_IridescenceMask", d.IriMask); m.SetVector("_IridescenceThicknessRemap", new Vector4(.18f, .62f, 0, 0)); }
            else if (d.Type != MaterialId.LitStandard) { m.SetMaterialType(d.Type); HDMaterial.SetDiffusionProfile(m, Profile(d.Profile)); m.SetFloat("_TransmissionEnable", d.Profile == "Skin" ? 0 : 1); m.SetFloat("_TransmissionMask", 1); m.SetFloat("_SubsurfaceMask", 1); if (d.Thick) { m.SetTexture("_ThicknessMap", T("Thickness")); m.SetVector("_ThicknessRemap", new Vector4(0, 1, 0, 0)); } else m.SetFloat("_Thickness", .7f); }
            if (d.Cut) { HDMaterial.SetAlphaClipping(m, true); HDMaterial.SetAlphaCutoff(m, .42f); m.SetFloat("_UseShadowThreshold", 1); m.SetFloat("_AlphaCutoffShadow", .5f); }
            if (d.Transparent) { HDMaterial.SetSurfaceType(m, true); m.SetFloat("_EnableBlendModePreserveSpecularLighting", 1); m.SetFloat("_TransparentWritingMotionVec", 1); }
            if (d.Emission.maxColorComponent > 0) { HDMaterial.SetUseEmissiveIntensity(m, false); HDMaterial.SetEmissiveColor(m, d.Emission); if (d.EmissionSet != null) { m.SetTexture("_EmissiveColorMap", TextureForge.Get(d.EmissionSet, "Albedo")); m.SetFloat("_UVEmissive", 0); m.SetTextureScale("_EmissiveColorMap", Vector2.one); } }
            HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m);
        }

        /// <summary>
        /// The Jersey sea floor: four kinds of bottom at their real size, near and further out alike. Where two meet, their heights decide: shell and gravel stick out of the sand, sand fills the gaps between them.
        /// The numbers are the same as in the test pictures (docs/SEAFLOOR.md).
        /// </summary>
        static void SeaFloor(string ring)
        {
            var m = Slot("Terrain_jersey_" + ring, Shader.Find("HDRP/LayeredLit")); m.name = "M_Terrain_jersey_" + ring; string mask = $"Assets/_Project/Generated/Splat/jersey_{ring}.png"; var mt = AssetDatabase.LoadAssetAtPath<Texture2D>(mask); if (mt == null) throw new Exception("missing " + mask);
            m.SetTexture("_LayerMaskMap", mt); m.SetFloat("_LayerCount", 4); m.SetFloat("_UVBlendMask", 0); m.SetFloat("_UseHeightBasedBlend", 1); m.SetFloat("_HeightTransition", .12f); string[] sets = { "SeaSand", "SeaCoarse", "SeaShell", "SeaSilt" };
            for (int i = 0; i < 4; i++)
            {
                Texture2D T(string map) { var t = TextureForge.Get(sets[i], map); if (t == null) throw new Exception($"texture {sets[i]}_{map} is missing"); return t; }
                m.SetTexture("_BaseColorMap" + i, T("Albedo")); m.SetTexture("_NormalMap" + i, T("Normal")); m.SetTexture("_MaskMap" + i, T("MaskMap")); m.SetTexture("_HeightMap" + i, T("Height")); m.SetFloat("_HeightAmplitude" + i, 1); m.SetFloat("_HeightCenter" + i, 0);
                m.SetFloat("_NormalScale" + i, 1); m.SetFloat("_UVBase" + i, 4); m.SetFloat("_TexWorldScale" + i, 1f / TextureForge.Sets[sets[i]].Tile); m.SetColor("_BaseColor" + i, Color.white); m.SetFloat("_SmoothnessRemapMin" + i, 0); m.SetFloat("_SmoothnessRemapMax" + i, 1);
            }
            m.enableInstancing = true; HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m);
        }

        /// <summary>The real coast: beach and sea floor, the green of dunes and marsh, the gravel yards of the shore towns, and the mud of the bay. See Tools/blender/coast.py for what lies where.</summary>
        static void Coast(string ring)
        {
            var m = Slot("Terrain_jersey_" + ring, Shader.Find("HDRP/LayeredLit")); m.name = "M_Terrain_jersey_" + ring; string mask = $"Assets/_Project/Generated/Splat/jersey_{ring}.png"; var mt = AssetDatabase.LoadAssetAtPath<Texture2D>(mask); if (mt == null) throw new Exception("missing " + mask);
            m.SetTexture("_LayerMaskMap", mt); m.SetFloat("_LayerCount", 4); m.SetFloat("_UVBlendMask", 0); string[] sets = { "SeaSand", "FjordTurf", "Pebbles", "SeaSilt" }; float far = ring == "far" ? 8 : 1; float[] k = { 2 * far, 5 * far, 2.5f * far, 2 * far };
            for (int i = 0; i < 4; i++)
            {
                Texture2D T(string map) { var t = TextureForge.Get(sets[i], map); if (t == null) throw new Exception($"texture {sets[i]}_{map} is missing"); return t; }
                m.SetTexture("_BaseColorMap" + i, T("Albedo")); m.SetTexture("_NormalMap" + i, T("Normal")); m.SetTexture("_MaskMap" + i, T("MaskMap")); m.SetFloat("_NormalScale" + i, 1); m.SetFloat("_UVBase" + i, 4); m.SetFloat("_TexWorldScale" + i, 1f / (TextureForge.Sets[sets[i]].Tile * k[i]));
                m.SetColor("_BaseColor" + i, i == 1 ? new Color(.92f, .96f, .74f) : i == 2 ? new Color(1f, .97f, .90f) : Color.white); m.SetFloat("_SmoothnessRemapMin" + i, 0); m.SetFloat("_SmoothnessRemapMax" + i, i == 1 ? .4f : .8f);
            }
            m.enableInstancing = true; HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m);
        }

        static void Terrain(string sector, string ring)
        {
            if (sector == "jersey") { if (ring is "near" or "mid") SeaFloor(ring); else Coast(ring); return; }
            var m = Slot($"Terrain_{sector}_{ring}", Shader.Find("HDRP/LayeredLit")); m.name = $"M_Terrain_{sector}_{ring}"; string mask = $"Assets/_Project/Generated/Splat/{sector}_{ring}.png"; var mt = AssetDatabase.LoadAssetAtPath<Texture2D>(mask); if (mt == null) throw new Exception("missing " + mask);
            m.SetTexture("_LayerMaskMap", mt); m.SetFloat("_LayerCount", 4); m.SetFloat("_UVBlendMask", 0); string[] sets = { sector == "fjord" ? "FjordTurf" : "ForestFloor", sector == "fjord" || sector == "alpine" && ring == "far" ? "FjordRock" : "Granite", "Pebbles", sector == "alpine" && ring == "far" ? "Snow" : "Silt" }; float[] k = ring == "near" ? new[] { 1f, 1f, 1f, 1f } : ring == "mid" ? new[] { 4f, 6.5f, 3f, 4f } : new[] { 34f, 52f, 20f, 22f };
            for (int i = 0; i < 4; i++)
            {
                var set = TextureForge.Sets[sets[i]]; m.SetTexture("_BaseColorMap" + i, TextureForge.Get(sets[i], "Albedo")); m.SetTexture("_NormalMap" + i, TextureForge.Get(sets[i], "Normal")); m.SetTexture("_MaskMap" + i, TextureForge.Get(sets[i], "MaskMap")); m.SetFloat("_NormalScale" + i, ring == "far" ? (i == 3 ? .45f : 1.1f) : 1f); m.SetFloat("_UVBase" + i, i == 1 || ring != "near" ? 5 : 4); m.SetFloat("_TexWorldScale" + i, 1f / (set.Tile * k[i])); m.SetColor("_BaseColor" + i, i == 0 && ring == "far" ? new Color(.62f, .74f, .52f) : i == 1 && ring == "far" && sector == "alpine" ? new Color(.88f, .92f, 1f) : Color.white); m.SetFloat("_SmoothnessRemapMax" + i, i == 2 ? 1f : sector == "fjord" && i == 1 ? .5f : .9f);
            }
            m.enableInstancing = true; HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m);
        }

        /// <summary>Converts the raw layer weights to the order LayeredLit blends in: blue over green over red over the base.</summary>
        public static void BuildSplats()
        {
            const string dir = "Assets/_Project/Generated/Splat"; Directory.CreateDirectory(dir);
            foreach (var f in Directory.GetFiles("GeneratedRaw/splat", "*.rgba"))
            {
                var p = Path.GetFileNameWithoutExtension(f).Split('_'); int n = int.Parse(p[2]); string o = $"{dir}/{p[0]}_{p[1]}.png"; if (File.Exists(o) && File.GetLastWriteTimeUtc(o) > File.GetLastWriteTimeUtc(f)) continue; var b = File.ReadAllBytes(f);
                System.Threading.Tasks.Parallel.For(0, n, y => { for (int i = y * n * 4; i < (y + 1) * n * 4; i += 4) { float r1 = b[i + 1] / 255f, r2 = b[i + 2] / 255f, r3 = b[i + 3] / 255f, l3 = 1 - r3, l2 = l3 - r2; b[i] = (byte)(Mathf.Clamp01(l2 > .002f ? r1 / l2 : 0) * 255); b[i + 1] = (byte)(Mathf.Clamp01(l3 > .002f ? r2 / l3 : 0) * 255); b[i + 2] = (byte)(r3 * 255); b[i + 3] = 255; } });
                File.WriteAllBytes(o, ImageConversion.EncodeArrayToPNG(b, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, (uint)n, (uint)n));
            }
        }
    }
}
