using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Leviathan.EditorTools
{
    /// <summary>One synthesized 4K texture set. Tile is the size in metres that one repeat covers.</summary>
    public sealed class TexSet
    {
        public string Name; public int Kind, Seed; public Vector4 A, B, C, D, P, Q; public float Tile = 1, NormalGain = 1; public bool Wrap = true, Alpha, Extra; public string Raw;
    }

    /// <summary>Runs TextureForge.compute and stores Albedo, Normal, MaskMap and, where a material needs them, Coat and Thickness as 4K PNG files.</summary>
    public static class TextureForge
    {
        public const int Size = 4096; public const string Dir = "Assets/_Project/Generated/Textures";
        static Vector4 C(float r, float g, float b) => new(r, g, b, 1);
        static Vector4 V(float x, float y = 0, float z = 0, float w = 0) => new(x, y, z, w);
        public static readonly Dictionary<string, TexSet> Sets = new();
        static void Add(string n, int kind, float tile, Vector4 a, Vector4 b, Vector4 c, Vector4 d, Vector4 p, Vector4 q, float gain = 1, bool wrap = true, bool alpha = false, bool extra = false) => Sets.Add(n, new TexSet { Name = n, Kind = kind, Seed = Sets.Count * 13 + 5, Tile = tile, A = a, B = b, C = c, D = d, P = p, Q = q, NormalGain = gain, Wrap = wrap, Alpha = alpha, Extra = extra });

        /// <summary>A set the Blender side has already painted: Tools/blender writes GeneratedRaw/{folder}/T_{name}_{map}.png, and it comes in as it is.</summary>
        static void Raw(string n, string folder, float tile) => Sets.Add(n, new TexSet { Name = n, Tile = tile, Raw = folder });

        static TextureForge()
        {
            Vector4 z = Vector4.zero, moss = C(.17f, .24f, .06f);
            Add("DockWood", 0, 1, C(.23f, .165f, .11f), C(.43f, .34f, .25f), C(.47f, .43f, .37f), moss, V(26, 1, .65f, .25f), V(.22f, .42f, .25f, .3f));
            Add("DeckWood", 0, 1, C(.17f, .105f, .062f), C(.33f, .215f, .13f), C(.33f, .27f, .21f), moss, V(24, .9f, .4f, .06f), V(.3f, .55f, 1f, .3f), extra: true);
            Add("BeamWood", 0, 1, C(.20f, .13f, .08f), C(.38f, .27f, .17f), C(.38f, .33f, .27f), moss, V(20, 1, .35f, .15f), V(.2f, .4f, .1f, .5f));
            Add("PostWood", 0, .8f, C(.19f, .145f, .10f), C(.38f, .31f, .235f), C(.42f, .39f, .34f), moss, V(16, 1, .7f, .6f), V(.2f, .4f, .2f, 0));
            Add("CedarLog", 0, 1, C(.25f, .125f, .055f), C(.46f, .26f, .125f), C(.33f, .21f, .12f), moss, V(9, 1, .3f, 0), V(.28f, .5f, 0, 0));
            Add("CabinLog", 0, 1, C(.22f, .115f, .052f), C(.44f, .265f, .135f), C(.34f, .22f, .13f), moss, V(8, 1, .22f, 0), V(.28f, .48f, 0, 0));
            Add("TableWood", 0, 1, C(.24f, .145f, .08f), C(.46f, .31f, .19f), C(.42f, .32f, .23f), moss, V(24, .8f, .3f, 0), V(.32f, .56f, 0, .2f));
            Add("CedarPlank", 0, 1, C(.28f, .15f, .07f), C(.50f, .30f, .16f), C(.38f, .27f, .17f), moss, V(22, .7f, .2f, 0), V(.28f, .46f, 0, .4f));
            Add("PaleWood", 0, 1, C(.42f, .29f, .16f), C(.66f, .50f, .32f), C(.5f, .43f, .33f), moss, V(20, .6f, .25f, 0), V(.25f, .45f, .1f, .5f));
            Add("Varnish", 0, 1, C(.26f, .10f, .035f), C(.48f, .22f, .085f), C(.4f, .2f, .1f), moss, V(20, .2f, .05f, 0), V(.78f, .92f, 0, 0));
            Add("Shingle", 0, 1, C(.20f, .17f, .145f), C(.40f, .35f, .30f), C(.30f, .29f, .27f), moss, V(30, .9f, .7f, .35f), V(.2f, .45f, .25f, .2f));
            Add("Driftwood", 0, .7f, C(.24f, .185f, .13f), C(.50f, .43f, .34f), C(.55f, .50f, .43f), C(.12f, .15f, .05f), V(15, 1, .7f, .15f), V(.18f, .36f, .1f, 0), 1.3f);
            Add("DriftwoodMossy", 0, .9f, C(.13f, .095f, .065f), C(.31f, .24f, .165f), C(.33f, .29f, .22f), C(.15f, .21f, .05f), V(13, 1, .4f, .8f), V(.25f, .45f, .2f, 0), 1.3f);
            Add("Bark", 1, 1.6f, C(.15f, .105f, .08f), C(.40f, .31f, .245f), C(.47f, .31f, .22f), C(.31f, .33f, .25f), z, z, 1.3f);
            Add("Granite", 2, 2.2f, C(.25f, .255f, .265f), C(.50f, .50f, .505f), C(.42f, .39f, .34f), moss, V(.8f, .55f, .55f, .12f), z);
            Add("GraniteMossy", 2, 1.4f, C(.21f, .20f, .18f), C(.44f, .41f, .36f), C(.38f, .30f, .21f), moss, V(.7f, .35f, .7f, .45f), V(.15f));
            Add("FjordRock", 2, 3f, C(.16f, .165f, .17f), C(.35f, .355f, .35f), C(.31f, .28f, .23f), C(.20f, .26f, .10f), V(.35f, .8f, .25f, .25f), V(.38f), extra: true);
            Add("FieldStone", 2, .9f, C(.24f, .22f, .195f), C(.46f, .42f, .37f), C(.42f, .32f, .22f), moss, V(.6f, .35f, .35f, .06f), z);
            Add("Pebbles", 3, 1.5f, z, z, z, z, z, z, 1.2f);
            Add("ForestFloor", 4, 2f, C(.17f, .125f, .085f), C(.33f, .25f, .175f), C(.23f, .30f, .10f), C(.40f, .24f, .10f), z, z);
            Add("FjordTurf", 4, 2f, C(.07f, .055f, .035f), C(.14f, .12f, .07f), C(.10f, .165f, .04f), C(.27f, .24f, .10f), z, z);
            Add("Snow", 5, 6f, z, z, z, z, z, z);
            Add("Silt", 6, 2.4f, C(.20f, .17f, .115f), C(.36f, .32f, .225f), C(.15f, .165f, .07f), z, z, z);
            Add("Brushed", 7, .12f, C(.60f, .60f, .61f), C(.42f, .41f, .40f), z, z, V(1, .5f, .2f, .6f), V(.72f, 1));
            Add("Polished", 7, .3f, C(.72f, .72f, .73f), C(.58f, .57f, .56f), z, z, V(.1f, .3f, 0, 1), V(.93f, 1));
            Add("Machined", 7, .10f, C(.42f, .425f, .44f), C(.62f, .62f, .63f), z, z, V(.4f, .35f, .25f, .7f), V(.72f, .95f));
            Add("Brass", 7, .25f, C(.70f, .55f, .33f), C(.45f, .34f, .19f), z, z, V(.5f, .35f, .25f, 1), V(.76f, 1));
            Add("CastIron", 7, .4f, C(.055f, .053f, .05f), C(.16f, .085f, .045f), z, z, V(0, .7f, 1, .3f), V(.48f, .75f));
            Add("Paint", 8, .5f, C(.92f, .92f, .92f), C(.35f, .29f, .22f), z, z, V(1, 1, .55f, 0), V(.68f, .2f, 0, .3f));
            Add("Gelcoat", 8, 1.2f, C(.94f, .94f, .93f), C(.52f, .48f, .40f), z, z, V(1, .7f, .4f, 0), V(.84f, .9f, 0, 0), extra: true);
            Add("GelcoatWet", 8, .8f, C(.92f, .92f, .92f), C(.5f, .46f, .39f), z, z, V(1, .5f, .3f, 0), V(.88f, 1, .55f, 0), extra: true);
            Add("Flake", 8, .6f, C(.03f, .055f, .14f), C(.03f, .055f, .14f), z, z, V(.6f, .2f, 0, 1), V(.92f, 1, .2f, 0), extra: true);
            Add("Plastic", 8, .2f, C(.92f, .92f, .92f), C(.6f, .56f, .5f), z, z, V(1, 1, .3f, 0), V(.52f, 0, 0, 1));
            Add("Rubber", 8, .15f, C(.92f, .92f, .92f), C(1f, .95f, .85f), z, z, V(1, .4f, .35f, 0), V(.36f, 0, 0, 1));
            Add("Vinyl", 10, .35f, C(.82f, .82f, .82f), C(.95f, .95f, .95f), C(.6f, .56f, .5f), z, V(.2f), V(.52f));
            Add("Nonskid", 27, 1f, C(.42f, .405f, .375f), C(.56f, .54f, .50f), z, z, V(1), z, extra: true);
            Add("Oilskin", 8, .55f, C(.94f, .94f, .94f), C(.55f, .47f, .36f), z, z, V(1, .3f, .35f, 0), V(.66f, .5f, .6f, .5f), extra: true);
            Add("Cotton", 9, .10f, C(.72f, .72f, .72f), C(1, 1, 1), C(.62f, .58f, .5f), z, V(270, .5f, .08f, 0), V(.16f, 0, 1));
            Add("WetCloth", 9, .10f, C(.70f, .70f, .70f), C(1, 1, 1), C(.60f, .57f, .5f), z, V(270, .5f, .25f, 0), V(.24f, 1, 1), extra: true);
            Add("Canvas", 9, .14f, C(.75f, .75f, .72f), C(1, 1, 1), C(.6f, .56f, .48f), z, V(170, .4f, .5f, 0), V(.14f, 0, 0));
            Add("Ripstop", 9, .12f, C(.76f, .76f, .76f), C(1, 1, 1), C(.66f, .62f, .55f), z, V(300, .7f, .25f, 1), V(.34f, .3f, 0));
            Add("Neoprene", 9, .06f, C(.7f, .7f, .7f), C(1, 1, 1), C(.6f, .6f, .6f), z, V(150, .2f, .1f, 0), V(.3f, .5f, 0));
            Add("LeatherTan", 10, .25f, C(.20f, .085f, .035f), C(.36f, .175f, .075f), C(.42f, .23f, .11f), z, V(.55f), V(.46f));
            Add("LeatherGrey", 10, .16f, C(.65f, .65f, .65f), C(1, 1, 1), C(.75f, .7f, .62f), z, V(.6f), V(.3f));
            Add("Cork", 11, .05f, C(.46f, .29f, .15f), C(.73f, .53f, .33f), C(.15f, .085f, .045f), z, z, z);
            Add("Carbon", 12, .04f, z, z, z, z, V(12, .25f), z, extra: true);
            Add("CarbonBlank", 12, .05f, z, z, z, z, V(24, .5f), z, extra: true);
            Add("BraidGreen", 13, .01f, C(.10f, .145f, .075f), C(.24f, .31f, .16f), z, z, V(32, 40), V(.42f));
            Add("BraidOlive", 13, .01f, C(.16f, .15f, .06f), C(.33f, .30f, .13f), z, z, V(32, 40), V(.42f));
            Add("ClearLine", 13, .01f, C(.55f, .60f, .60f), C(.82f, .85f, .84f), z, z, V(36, 0), V(.92f, 1));
            Add("Wrap", 13, .01f, C(.015f, .02f, .045f), C(.05f, .08f, .19f), z, z, V(36, 30), V(.86f, 1), extra: true);
            Add("Rope", 13, .08f, C(.34f, .27f, .17f), C(.60f, .50f, .35f), z, z, V(6, 10), V(.2f));
            Add("Skin", 14, .11f, C(.66f, .46f, .365f), C(.82f, .635f, .535f), C(.76f, .48f, .41f), z, z, V(.44f), extra: true);
            Add("SkinWet", 14, .11f, C(.65f, .45f, .355f), C(.81f, .62f, .52f), C(.76f, .47f, .40f), z, z, V(.5f, 1), extra: true);
            Add("Needles", 15, 1, C(.115f, .17f, .07f), C(.27f, .345f, .125f), C(.30f, .20f, .12f), z, z, z, 1, false, true, true);
            Add("Grass", 16, 1, C(.055f, .095f, .018f), C(.20f, .27f, .065f), C(.42f, .37f, .17f), z, V(5, .5f), V(.38f), 1, false, false, true);
            Add("Reed", 16, 1, C(.085f, .125f, .028f), C(.205f, .285f, .06f), C(.46f, .40f, .19f), z, V(9, .35f), V(.46f), 1, false, false, true);
            Add("Fern", 16, 1, C(.045f, .10f, .02f), C(.12f, .215f, .045f), C(.28f, .26f, .09f), z, V(4, .3f), V(.4f), 1, false, false, true);
            Add("Weed", 16, 1, C(.04f, .075f, .018f), C(.15f, .215f, .045f), C(.25f, .23f, .07f), z, V(3, .5f), V(.6f), 1, false, false, true);
            Add("Lily", 17, 1, C(.075f, .15f, .035f), C(.215f, .32f, .085f), C(.34f, .25f, .07f), z, z, z, .35f, false, false, true);
            // P: species, gill position, scale size
            Add("FishTrout", 18, 1, C(.19f, .21f, .085f), C(.56f, .54f, .43f), C(.86f, .84f, .78f), C(.74f, .23f, .30f), V(0, .205f, .0068f), z, 1, false, false, true);
            Add("FishGrayling", 18, 1, C(.17f, .19f, .20f), C(.50f, .52f, .52f), C(.80f, .80f, .75f), C(.46f, .40f, .54f), V(1, .18f, .0105f), z, 1, false, false, true);
            Add("FishChinook", 18, 1, C(.115f, .155f, .145f), C(.64f, .66f, .67f), C(.90f, .89f, .87f), C(.30f, .44f, .60f), V(2, .235f, .0072f), z, 1, false, false, true);
            Add("FishChar", 18, 1, C(.115f, .135f, .075f), C(.30f, .31f, .22f), C(.80f, .70f, .52f), C(.68f, .62f, .42f), V(3, .205f, .0052f), z, 1, false, false, true);
            Add("FishCod", 18, 1, C(.23f, .19f, .095f), C(.46f, .40f, .25f), C(.84f, .81f, .72f), C(.17f, .125f, .06f), V(4, .25f, .0052f), z, 1, false, false, true);
            Add("FishHalibut", 18, 1, C(.09f, .08f, .05f), C(.235f, .20f, .125f), C(.8f, .8f, .76f), C(.37f, .34f, .25f), V(5, .19f, .0046f), z, 1, false, false, true);
            Add("FishLeviathan", 18, 1, C(.035f, .05f, .055f), C(.115f, .145f, .145f), C(.30f, .31f, .28f), C(.22f, .20f, .15f), V(6, .25f, .015f), z, 1, false, false, true);
            Add("FishFlounder", 18, 1, C(.24f, .185f, .11f), C(.45f, .37f, .24f), C(.85f, .84f, .80f), C(.13f, .095f, .055f), V(5, .205f, .0050f), z, 1, false, false, true);
            Add("FishSeaBass", 18, 1, C(.055f, .065f, .08f), C(.17f, .19f, .215f), C(.42f, .43f, .43f), C(.045f, .05f, .06f), V(4, .27f, .0125f), z, 1, false, false, true);
            Add("ReefSteel", 2, 1.6f, C(.16f, .105f, .07f), C(.33f, .235f, .165f), C(.40f, .20f, .085f), C(.17f, .21f, .115f), V(.55f, .35f, .85f, .75f), z, 1.2f);
            Add("Sand", 6, 1.6f, C(.52f, .44f, .32f), C(.74f, .66f, .52f), C(.60f, .53f, .41f), z, z, z);
            Add("EyeFish", 19, .012f, C(.32f, .20f, .045f), C(.80f, .62f, .24f), C(.06f, .055f, .045f), C(.95f, .78f, .35f), V(.44f, 1, .55f), z, .3f, false);
            Add("EyeHuman", 19, .015f, C(.16f, .20f, .19f), C(.42f, .46f, .40f), C(.80f, .74f, .69f), C(.36f, .24f, .12f), V(.26f, 0, 0), z, .15f, false);
            Add("EyeLeviathan", 19, .012f, C(.05f, .30f, .24f), C(.25f, .85f, .60f), C(.01f, .02f, .02f), C(.8f, 1f, .7f), V(.30f, 1, .2f), z, .3f, false);
            Add("EyeLure", 19, .006f, C(.80f, .70f, .18f), C(.95f, .88f, .45f), C(.05f, .05f, .05f), C(1f, .95f, .6f), V(.42f, 0, .6f), z, .2f, false);
            Vector4 bars = V(1, 0, 1);
            Add("LurePerch", 21, .07f, C(.17f, .20f, .04f), C(.62f, .60f, .17f), C(.85f, .27f, .06f), C(.05f, .07f, .025f), bars, z, 1, false, false, true);
            Add("LureFireTiger", 21, .06f, C(.10f, .42f, .08f), C(.80f, .84f, .10f), C(.95f, .33f, .04f), C(.03f, .07f, .03f), bars, z, 1, false, false, true);
            Add("LureShadBlue", 21, .08f, C(.04f, .13f, .30f), C(.68f, .72f, .74f), C(.90f, .90f, .88f), C(.1f, .15f, .2f), V(0, .5f, 1), z, 1, false, false, true);
            Add("LureTrout", 21, .08f, C(.24f, .23f, .10f), C(.66f, .60f, .42f), C(.90f, .84f, .72f), C(.7f, .2f, .25f), V(0, 1, .9f), z, 1, false, false, true);
            Add("LureShadGhost", 21, .12f, C(.30f, .36f, .32f), C(.68f, .70f, .66f), C(.88f, .88f, .84f), z, V(0, .3f, .8f), z, 1, false, false, true);
            Add("LureShadGreen", 21, .10f, C(.20f, .32f, .05f), C(.52f, .58f, .16f), C(.80f, .80f, .55f), z, V(0, .7f, .6f), z, 1, false, false, true);
            Add("Window", 22, 1, z, z, z, z, z, z, 1, false);
            Add("Screen", 23, .27f, z, z, z, z, z, z, 1, false);
            Add("Lcd", 24, .03f, z, z, z, z, z, z, 1, false);
            Add("Paper", 25, .1f, C(.62f, .53f, .38f), C(.82f, .74f, .58f), z, z, V(60), z);
            Add("Carpet", 26, .5f, C(.16f, .165f, .175f), z, z, z, z, z);
            // The Jersey sea floor, 8K each (seasand.py): fine sand, coarse sand with pea gravel, broken shell, silt. SeaLife and SeaLife2 hold the shells and animals on it (shells.py). New ones go last: the seed of a set is its place in this list.
            Raw("SeaSand", "seabed", 3.2f); Raw("SeaCoarse", "seabed", 3.6f); Raw("SeaShell", "seabed", 3.2f); Raw("SeaSilt", "seabed", 4f); Raw("SeaLife", "seabed", 1); Raw("SeaLife2", "seabed", 1);
        }

        public static string Path(string set, string map) => $"{Dir}/T_{set}_{map}.png";
        public static Texture2D Get(string set, string map) => AssetDatabase.LoadAssetAtPath<Texture2D>(Path(set, map));

        public static void Build(bool force)
        {
            Directory.CreateDirectory(Dir); var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/_Project/Shaders/Forge/TextureForge.compute"); if (cs == null) throw new Exception("TextureForge.compute is missing or does not compile");
            string shaderText = File.ReadAllText("Assets/_Project/Shaders/Forge/TextureForge.compute"); int k0 = cs.FindKernel("CSColor"), k1 = cs.FindKernel("CSNormal"), k2 = cs.FindKernel("CSOcclusion"); foreach (int k in new[] { k0, k1, k2 }) if (!cs.IsSupported(k)) throw new Exception("TextureForge.compute has a kernel that does not compile"); int made = 0;
            RenderTexture Rt(GraphicsFormat f) { var r = new RenderTexture(Size, Size, 0, f) { enableRandomWrite = true }; r.Create(); return r; }
            RenderTexture col = Rt(GraphicsFormat.R8G8B8A8_UNorm), mask = Rt(GraphicsFormat.R8G8B8A8_UNorm), ext = Rt(GraphicsFormat.R8G8B8A8_UNorm), nrm = Rt(GraphicsFormat.R16G16B16A16_UNorm), h = Rt(GraphicsFormat.R32_SFloat); var jobs = new List<System.Threading.Tasks.Task>(); var read8 = new Texture2D(Size, Size, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.None); var read16 = new Texture2D(Size, Size, GraphicsFormat.R16G16B16A16_UNorm, TextureCreationFlags.None);
            foreach (var s in Sets.Values)
            {
                if (s.Raw != null) { if (Bring(s, force)) made++; continue; }
                string key = Hash128.Compute(shaderText + JsonUtility.ToJson(new Box(s))).ToString(), stamp = $"Library/LvnForge/{s.Name}.txt"; if (!force && File.Exists(stamp) && File.ReadAllText(stamp) == key && File.Exists(Path(s.Name, "Albedo"))) continue; made++;
                cs.SetInt("_Size", Size); cs.SetInt("_Kind", s.Kind); cs.SetInt("_Seed", s.Seed); cs.SetInt("_Wrap", s.Wrap ? 1 : 0); cs.SetFloat("_Bump", s.Tile / s.NormalGain); cs.SetVector("_A", s.A); cs.SetVector("_B", s.B); cs.SetVector("_C", s.C); cs.SetVector("_D", s.D); cs.SetVector("_P", s.P); cs.SetVector("_Q", s.Q);
                cs.SetTexture(k0, "_Color", col); cs.SetTexture(k0, "_Mask", mask); cs.SetTexture(k0, "_Extra", ext); cs.SetTexture(k0, "_Height", h); cs.SetTexture(k1, "_HeightIn", h); cs.SetTexture(k1, "_NormalOut", nrm); cs.SetTexture(k2, "_HeightIn", h); cs.SetTexture(k2, "_Mask", mask);
                // Narrow bands keep each dispatch short, so the driver never resets the GPU.
                foreach (int k in new[] { k0, k1, k2 }) for (int y = 0; y < Size; y += 256) { cs.SetInt("_YStart", y); cs.Dispatch(k, Size / 8, 32, 1); GL.Flush(); }
                void Save(RenderTexture rt, string map, Func<Color32, Color32> pick, bool alpha)
                {
                    if (jobs.Count >= 2) { System.Threading.Tasks.Task.WaitAll(jobs.ToArray()); jobs.Clear(); GC.Collect(); }
                    // Read through two textures that are kept for the whole run. Async readback buffers are only freed between frames, and there are none here.
                    var tx = map == "Normal" ? read16 : read8; var old = RenderTexture.active; RenderTexture.active = rt; tx.ReadPixels(new Rect(0, 0, Size, Size), 0, 0, false); RenderTexture.active = old; string p = Path(s.Name, map);
                    if (map == "Normal") { var d = tx.GetPixelData<ushort>(0).ToArray(); var o = new byte[Size * Size * 3]; System.Threading.Tasks.Parallel.For(0, Size, y => { for (int i = y * Size; i < (y + 1) * Size; i++) { o[i * 3] = (byte)((d[i * 4] + 128) / 257); o[i * 3 + 1] = (byte)((d[i * 4 + 1] + 128) / 257); o[i * 3 + 2] = (byte)((d[i * 4 + 2] + 128) / 257); } }); jobs.Add(System.Threading.Tasks.Task.Run(() => File.WriteAllBytes(p, ImageConversion.EncodeArrayToPNG(o, GraphicsFormat.R8G8B8_UNorm, Size, Size)))); return; }
                    var a = tx.GetPixelData<Color32>(0).ToArray(); if (pick != null) System.Threading.Tasks.Parallel.For(0, Size, y => { for (int i = y * Size; i < (y + 1) * Size; i++) a[i] = pick(a[i]); });
                    if (map == "Albedo") System.Threading.Tasks.Parallel.For(0, Size, y => { for (int i = y * Size; i < (y + 1) * Size; i++) if (!alpha) a[i].a = 255; });
                    jobs.Add(System.Threading.Tasks.Task.Run(() => File.WriteAllBytes(p, ImageConversion.EncodeArrayToPNG(a, GraphicsFormat.R8G8B8A8_UNorm, Size, Size))));
                }
                Save(col, "Albedo", null, s.Alpha); Save(nrm, "Normal", null, false); Save(mask, "MaskMap", null, true); if (s.Extra) { Save(ext, "Coat", c => new Color32(c.r, c.r, c.r, 255), false); Save(ext, "Thickness", c => new Color32(c.g, c.g, c.g, 255), false); if (s.Kind is 18 or 21) { Save(ext, "IridescenceMask", c => new Color32(c.b, c.b, c.b, 255), false); Save(ext, "IridescenceThickness", c => new Color32(c.a, c.a, c.a, 255), false); } }
                System.Threading.Tasks.Task.WaitAll(jobs.ToArray()); jobs.Clear(); GC.Collect(); // a set holds about 0.6 GB while it is written
                Directory.CreateDirectory("Library/LvnForge"); File.WriteAllText(stamp, key);
            }
            System.Threading.Tasks.Task.WaitAll(jobs.ToArray()); foreach (var r in new[] { col, mask, ext, nrm, h }) r.Release(); UnityEngine.Object.DestroyImmediate(read8); UnityEngine.Object.DestroyImmediate(read16); Debug.Log($"[LVN] textures: {made} of {Sets.Count} sets made at {Size}x{Size}");
        }
        static bool Bring(TexSet s, bool force)
        {
            var files = Directory.Exists("GeneratedRaw/" + s.Raw) ? Directory.GetFiles("GeneratedRaw/" + s.Raw, $"T_{s.Name}_*.png") : Array.Empty<string>(); if (files.Length < 3) throw new Exception($"GeneratedRaw/{s.Raw} has no pictures for {s.Name}. Run Tools/blender/build.py with the parts seasand and shells."); bool any = false;
            foreach (var f in files) { string o = $"{Dir}/{System.IO.Path.GetFileName(f)}"; if (!force && File.Exists(o) && File.GetLastWriteTimeUtc(o) >= File.GetLastWriteTimeUtc(f) && new FileInfo(o).Length == new FileInfo(f).Length) continue; File.Copy(f, o, true); File.SetLastWriteTimeUtc(o, DateTime.UtcNow); any = true; }
            return any;
        }
        [Serializable] sealed class Box { public string n; public int k, s; public Vector4 a, b, c, d, p, q; public float t, g; public bool w, al, e; public Box(TexSet x) { n = x.Name; k = x.Kind; s = x.Seed; a = x.A; b = x.B; c = x.C; d = x.D; p = x.P; q = x.Q; t = x.Tile; g = x.NormalGain; w = x.Wrap; al = x.Alpha; e = x.Extra; } }
    }

    /// <summary>Import settings for everything under Generated/Textures.</summary>
    sealed class ForgeImporter : AssetPostprocessor
    {
        public override uint GetVersion() => 2;
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/_Project/Generated/")) return; var t = (TextureImporter)assetImporter; t.maxTextureSize = 8192; t.mipmapEnabled = true; t.anisoLevel = 12; t.streamingMipmaps = false; /* a coarse mip of a weave turns into a false pattern */ t.textureCompression = TextureImporterCompression.CompressedHQ; t.filterMode = FilterMode.Trilinear; t.compressionQuality = 30;
            string n = Path.GetFileNameWithoutExtension(assetPath); bool splat = assetPath.Contains("/Splat/"); t.sRGBTexture = n.EndsWith("_Albedo") || n.EndsWith("_BaseColor");
            if (n.EndsWith("_Normal") || n.EndsWith("_CoatNormal")) { t.textureType = TextureImporterType.NormalMap; t.sRGBTexture = false; }
            if (splat) { t.wrapMode = TextureWrapMode.Clamp; t.sRGBTexture = false; t.alphaSource = TextureImporterAlphaSource.FromInput; }
            if (n.StartsWith("NetCard") && n.EndsWith("_BaseColor")) { t.mipMapsPreserveCoverage = true; t.alphaTestReferenceValue = 0.4f; t.alphaIsTransparency = true; } // twine keeps its width far away
            if (n == "T_Needles_Albedo") { t.mipMapsPreserveCoverage = true; t.alphaTestReferenceValue = 0.42f; t.alphaIsTransparency = true; }
            if (n.EndsWith("_Height")) { t.alphaSource = TextureImporterAlphaSource.None; var ps = t.GetPlatformTextureSettings("Standalone"); ps.overridden = true; ps.maxTextureSize = 8192; ps.format = TextureImporterFormat.BC4; t.SetPlatformTextureSettings(ps); } // which ground sticks out of the other where two meet
            if (n.EndsWith("_Coat") || n.EndsWith("_Thickness") && !n.StartsWith("SeaBass") /* a very fine range, which coarser packing would turn into steps */ || n.StartsWith("T_") && n.Contains("_Iridescence")) { t.alphaSource = TextureImporterAlphaSource.None; var ps = t.GetDefaultPlatformTextureSettings(); ps.format = TextureImporterFormat.Automatic; ps.textureCompression = TextureImporterCompression.Compressed; t.SetPlatformTextureSettings(ps); }
        }
    }
}
