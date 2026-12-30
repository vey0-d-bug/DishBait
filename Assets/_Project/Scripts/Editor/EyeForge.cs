using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Leviathan.EditorTools
{
    /// <summary>
    /// Second round of trout and flounder eyes: eyeballs of their own and skin that runs up onto them. They come as one FBX for the closest level of
    /// detail. This makes the maps HDRP wants from the delivered pictures, and puts the older middle and far levels on the new skeleton.
    /// </summary>
    public static class EyeForge
    {
        const string Raw = "GeneratedRaw/items"; /** Off until the new fish are turned to match the current ones: they were exported 90 degrees apart, and FishEyes.cs has to change with them. */ static readonly bool lineUp = false; public static bool Has(string item) => lineUp && File.Exists($"{Raw}/{item}/{item}_eyes2.fbx");
        static Texture2D Read(string p) { var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true); if (!t.LoadImage(File.ReadAllBytes(p))) throw new Exception("not a picture: " + p); return t; }
        static void Write(string p, int w, int h, Color32[] px) { var t = new Texture2D(w, h, TextureFormat.RGBA32, false, true); t.SetPixels32(px); File.WriteAllBytes(p, t.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(t); }
        static bool Stale(string made, params string[] from) => !File.Exists(made) || from.Any(f => File.GetLastWriteTimeUtc(f) > File.GetLastWriteTimeUtc(made));

        /// <summary>Metal, roughness and height become a mask map and a normal map. Runs before the pictures are copied into the project.</summary>
        public static void Maps(string item, string fish)
        {
            if (!Has(item)) return; string d = $"{Raw}/{item}/{fish}Eye2_"; if (!Stale(d + "Mask.png", d + "Metal.png", d + "Rough.png") && !Stale(d + "Normal.png", d + "Height.png")) return;
            Texture2D me = Read(d + "Metal.png"), ro = Read(d + "Rough.png"), he = Read(d + "Height.png"); int w = ro.width, h = ro.height; if (me.width != w || he.width != w || me.height != h || he.height != h) throw new Exception(fish + ": the eye pictures differ in size"); Color32[] m = me.GetPixels32(), r = ro.GetPixels32(); var hp = he.GetPixels(); var mask = new Color32[w * h]; var nor = new Color32[w * h];
            // The delivered bump is 0.2 mm x 0.35 on an eye whose texture covers about 5 cm of a metre-long fish.
            const float Slope = .0002f * .35f; float texel = .054f / w; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int i = y * w + x; mask[i] = new Color32(m[i].r, 255, 255, (byte)(255 - r[i].r)); float dx = hp[y * w + (x + 1) % w].r - hp[y * w + (x + w - 1) % w].r, dy = hp[Mathf.Min(h - 1, y + 1) * w + x].r - hp[Mathf.Max(0, y - 1) * w + x].r; var n = new Vector3(-dx * Slope / (2 * texel), -dy * Slope / (2 * texel), 1).normalized; nor[i] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1); }
            Write(d + "Mask.png", w, h, mask); Write(d + "Normal.png", w, h, nor); foreach (var t in new[] { me, ro, he }) UnityEngine.Object.DestroyImmediate(t);
        }

        /// <summary>The lids use the body's texture. Their vertex colour says how close the eye is, which HDRP's material does not read, so it is painted into a copy: darker at the eye, clear at the outer rim.</summary>
        public static void LidMaps(string item, string fish, GameObject fbx)
        {
            string d = $"{Raw}/{item}/{fish}", made = d + "Eyelid_BaseColor.png"; if (!Stale(made, d + "Body_BaseColor.png", $"{Raw}/{item}/{item}_eyes2.fbx")) return; var body = Read(d + "Body_BaseColor.png"); int w = body.width, h = body.height; var px = body.GetPixels32(); int painted = 0;
            foreach (var sm in fbx.GetComponentsInChildren<SkinnedMeshRenderer>().Where(s => s.name.Contains("lid")))
            {
                var mesh = sm.sharedMesh; Vector2[] uv = mesh.uv; Color[] col = mesh.colors; int[] tri = mesh.triangles; if (col.Length != uv.Length) throw new Exception($"{sm.name} has no fade colours");
                for (int k = 0; k < tri.Length; k += 3)
                {
                    int ia = tri[k], ib = tri[k + 1], ic = tri[k + 2]; Vector2 S(int i) => new(uv[i].x * w - .5f, uv[i].y * h - .5f); Vector2 a = S(ia), b = S(ib), c = S(ic); float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y); if (Mathf.Abs(area) < 1e-8f) continue;
                    int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))) - 1, x1 = Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))) + 1, y0 = Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))) - 1, y1 = Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))) + 1; if (x1 - x0 > w / 4 || y1 - y0 > h / 4) continue; // a triangle across a seam
                    float pad = 1.2f / Mathf.Max(1, Mathf.Sqrt(Mathf.Abs(area))); for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) { float u = ((b.x - x) * (c.y - y) - (c.x - x) * (b.y - y)) / area, v = ((c.x - x) * (a.y - y) - (a.x - x) * (c.y - y)) / area, q = 1 - u - v; if (u < -pad || v < -pad || q < -pad) continue; float fade = Mathf.Clamp01(col[ia].r * u + col[ib].r * v + col[ic].r * q), dark = Mathf.Lerp(.30f, 1, Mathf.SmoothStep(0, 1, fade / .55f)), clear = 1 - Mathf.SmoothStep(0, 1, (fade - .76f) / .24f); int i = ((y % h + h) % h) * w + (x % w + w) % w; Color32 o = body.GetPixel(x, y); px[i] = new Color32((byte)(o.r * dark), (byte)(o.g * dark), (byte)(o.b * dark), (byte)(255 * clear)); painted++; }
                }
            }
            if (painted == 0) throw new Exception(fish + ": the eyelids cover no texture"); Write(made, w, h, px); foreach (var k in new[] { "Mask", "Normal" }) File.Copy($"{d}Body_{k}.png", $"{d}Eyelid_{k}.png", true); UnityEngine.Object.DestroyImmediate(body); Debug.Log($"[LVN] {fish}: eyelid texture, {painted} pixels painted");
        }

        /// <summary>Moves a level of the older model onto the new skeleton. Bones that rest somewhere else now get a corrected bind pose, so the old mesh keeps its shape.</summary>
        public static void Adopt(SkinnedMeshRenderer old, GameObject root, Transform[] skeleton, string folder)
        {
            var by = skeleton.ToDictionary(b => b.name); var was = old.bones; var bind = old.sharedMesh.bindposes; var now = new Transform[was.Length]; float worst = 0; string who = null;
            for (int i = 0; i < was.Length; i++) { if (!by.TryGetValue(was[i].name, out now[i])) throw new Exception($"the new fish has no bone {was[i].name}"); float off = Vector3.Distance(now[i].position, was[i].position); if (off > worst) { worst = off; who = was[i].name; } bind[i] = now[i].worldToLocalMatrix * was[i].localToWorldMatrix * bind[i]; }
            if (worst > .03f) throw new Exception($"bone {who} moved {worst:0.000} body lengths: the two fish do not line up"); Debug.Log($"[LVN] {old.name}: put on the new skeleton, {who} differs most, {worst * 100:0.0}% of the body length");
            var mesh = UnityEngine.Object.Instantiate(old.sharedMesh); mesh.name = old.name; mesh.bindposes = bind; string p = $"{folder}/{old.name}_eyes2.asset"; AssetDatabase.DeleteAsset(p); AssetDatabase.CreateAsset(mesh, p); old.sharedMesh = mesh; old.bones = now; old.rootBone = by["Root"]; old.transform.SetParent(root.transform, true);
        }
    }
}
