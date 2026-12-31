using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Leviathan.EditorTools
{
    /// <summary>
    /// Second round of trout and flounder eyes: eyeballs of their own and skin that runs up onto them. They belong to the closest level of detail; the
    /// middle and far levels in the same file still have the first eyes. This makes the maps HDRP wants from the delivered pictures.
    /// </summary>
    public static class EyeForge
    {
        const string Raw = "GeneratedRaw/items"; public static bool Has(string item) => File.Exists($"{Raw}/{item}/{item}_eyes3.fbx");
        /// <summary>Fish that come with finished eyes: a set-back iris, a clear dome in front of it, and lids with pictures of their own. Nothing is made up for them here.</summary>
        public static bool OwnEyes(string item) => item == "BlackSeaBass" && File.Exists($"{Raw}/{item}/SeaBassEyelid_BaseColor.png");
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

        /// <summary>
        /// The lids are solid skin with the body's own pictures. Their vertex colour says how close the eye is. HDRP's material doesn't read that, so it becomes a
        /// second set of texture coordinates into a small ramp that darkens the skin towards the eye. Painting it into the skin's picture doesn't work: round the eye that picture is squeezed to nothing.
        /// </summary>
        public static void LidMaps(string item, string fish)
        {
            string d = $"{Raw}/{item}/{fish}"; if (Stale(d + "Eyelid_Mask.png", d + "Body_Mask.png")) { var m = Read(d + "Body_Mask.png"); var px = m.GetPixels32(); for (int k = 0; k < px.Length; k++) px[k].b = 255; /* blue switches the ramp on */ Write(d + "Eyelid_Mask.png", m.width, m.height, px); UnityEngine.Object.DestroyImmediate(m); }
            foreach (var k in new[] { "BaseColor", "Normal", "CoatNormal", "Thickness" }) if (File.Exists($"{d}Body_{k}.png")) File.Copy($"{d}Body_{k}.png", $"{d}Eyelid_{k}.png", true);
        }
        static Texture2D ramp;
        /// <summary>Darker at the eye, untouched from about half way out. HDRP squares the detail twice, which is undone here.</summary>
        static Texture2D Ramp(string dir)
        {
            if (ramp != null) return ramp; string p = dir + "/EyelidRamp.asset"; AssetDatabase.DeleteAsset(p); var t = new Texture2D(256, 4, TextureFormat.RGBA32, false, true) { name = "EyelidRamp", wrapMode = TextureWrapMode.Clamp }; for (int x = 0; x < 256; x++) { float fade = x / 255f, dark = Mathf.Lerp(.42f, 1, Mathf.SmoothStep(0, 1, fade / .55f)), s = Mathf.Sqrt(1 - Mathf.Sqrt(dark)); for (int y = 0; y < 4; y++) t.SetPixel(x, y, new Color(.5f - s * .5f, .5f, .5f, .5f)); } t.Apply(); AssetDatabase.CreateAsset(t, p); return ramp = t;
        }
        public static void LidMaterial(Material m, string dir)
        {
            m.SetTexture("_DetailMap", Ramp(dir)); m.SetFloat("_UVDetail", 1); m.SetColor("_UVDetailsMappingMask", new Color(0, 1, 0, 0)); m.SetFloat("_LinkDetailsWithBase", 0); m.SetFloat("_DetailAlbedoScale", 1); m.SetFloat("_DetailNormalScale", 0); m.SetFloat("_DetailSmoothnessScale", 0);
        }
        /// <summary>
        /// Close to the eye the skin climbs steeply, and the body's texture coordinates hardly move there: every spot would be drawn out into a ray. From the middle of the lid
        /// inwards the coordinates therefore run back out again at their normal pace, so the steep part shows the skin next to it, mirrored.
        /// </summary>
        static Vector2[] Unsqueezed(Mesh mesh, Vector3[] v, Color[] col)
        {
            const float Turn = .5f; const int Bins = 48; var uv = mesh.uv; var tri = mesh.triangles; int[] of = Enumerable.Range(0, v.Length).ToArray(); int Find(int a) { while (of[a] != a) a = of[a] = of[of[a]]; return a; }
            var same = new System.Collections.Generic.Dictionary<Vector3Int, int>(); float size = mesh.bounds.size.magnitude; for (int i = 0; i < v.Length; i++) { var key = Vector3Int.RoundToInt(v[i] / size * 200000); if (same.TryGetValue(key, out int o)) of[Find(i)] = Find(o); else same[key] = i; } for (int k = 0; k < tri.Length; k += 3) { of[Find(tri[k])] = Find(tri[k + 1]); of[Find(tri[k + 1])] = Find(tri[k + 2]); }
            foreach (var part in Enumerable.Range(0, v.Length).GroupBy(Find).Select(g => g.ToArray()).Where(g => g.Length > 50))
            {
                var inner = part.Where(i => col[i].r < .15f).ToArray(); if (inner.Length == 0) continue; Vector2 c = Vector2.zero; Vector3 at = Vector3.zero; foreach (int i in inner) { c += uv[i]; at += v[i]; } c /= inner.Length; at /= inner.Length;
                // How far the texture moves for each step along the skin, taken from the outer part, where it lies flat.
                double pace = 0, width = 0; int n = 0, m = 0; foreach (int i in part) { float f = col[i].r, d = Vector3.Distance(v[i], at); if (f > .55f && f < .95f) { pace += (uv[i] - c).magnitude / d; n++; } if (f > .9f) { width += d; m++; } } if (n == 0 || m == 0) continue; float eye = inner.Average(i => Vector3.Distance(v[i], at)), step = (float)(pace / n * Math.Max(1e-6, width / m - eye));
                var sum = new float[Bins]; var count = new float[Bins]; int Bin(Vector2 d) => (int)Mathf.Repeat(Mathf.Atan2(d.y, d.x) / (2 * Mathf.PI) * Bins, Bins) % Bins; foreach (int i in part) if (Mathf.Abs(col[i].r - Turn) < .08f) { int b = Bin(uv[i] - c); sum[b] += (uv[i] - c).magnitude; count[b]++; }
                float all = sum.Sum() / Mathf.Max(1, count.Sum()); float Edge(Vector2 d) { float t = Mathf.Repeat(Mathf.Atan2(d.y, d.x) / (2 * Mathf.PI) * Bins - .5f, Bins); int a = (int)t % Bins, b = (a + 1) % Bins; float A = count[a] > 0 ? sum[a] / count[a] : all, B = count[b] > 0 ? sum[b] / count[b] : all; return Mathf.Lerp(A, B, t - Mathf.Floor(t)); }
                foreach (int i in part) { float f = col[i].r; if (f >= Turn + .08f) continue; Vector2 d = uv[i] - c; float r = d.magnitude; if (r < 1e-7f) continue; float want = Edge(d) + step * Mathf.Max(0, Turn - f); uv[i] = c + d / r * Mathf.Lerp(want, r, Mathf.SmoothStep(0, 1, (f - Turn) / .08f)); }
            }
            return uv;
        }
        /// <summary>A copy of the lid with the fade as texture coordinates, and with its outer rim dipping under the body's skin, so that no edge shows.</summary>
        public static void Lid(SkinnedMeshRenderer sm, string item, string dir, float bodyLength)
        {
            var mesh = UnityEngine.Object.Instantiate(sm.sharedMesh); mesh.name = item + "_" + sm.name; var col = mesh.colors; if (col.Length != mesh.vertexCount) throw new Exception($"{sm.name} has no fade colours"); var v = mesh.vertices; var n = mesh.normals; var uv = new Vector2[v.Length]; int rim = 0;
            for (int k = 0; k < v.Length; k++) { float fade = Mathf.Clamp01(col[k].r), dip = Mathf.SmoothStep(0, 1, (fade - .70f) / .30f); uv[k] = new Vector2(fade, .5f); if (dip > 0) rim++; v[k] -= n[k] * (dip * .0022f * bodyLength); } if (rim == 0 || rim == v.Length) throw new Exception($"{sm.name}: the fade colours are not what was expected, {rim} of {v.Length} points in the rim");
            mesh.vertices = v; mesh.uv2 = uv; mesh.uv = Unsqueezed(mesh, v, col); mesh.RecalculateTangents(); string p = $"{dir}/{mesh.name}.asset"; AssetDatabase.DeleteAsset(p); AssetDatabase.CreateAsset(mesh, p); sm.sharedMesh = mesh;
        }

        /// <summary>Stops the build when the new fish doesn't stand exactly where the current one does. An export with other axes once turned it by a quarter.</summary>
        public static void SamePlace(GameObject now, GameObject was)
        {
            var by = now.GetComponentsInChildren<Transform>().GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First()); float worst = 0, turned = 0; string who = null; foreach (var b in was.GetComponentsInChildren<SkinnedMeshRenderer>().SelectMany(r => r.bones).Distinct()) { if (!by.TryGetValue(b.name, out var n)) throw new Exception($"{now.name} has no bone {b.name}"); float off = Vector3.Distance(n.position, b.position); if (off > worst) { worst = off; who = b.name; } turned = Mathf.Max(turned, Quaternion.Angle(n.rotation, b.rotation)); }
            if (worst > .02f || turned > 1f) throw new Exception($"{now.name}: bone {who} is {worst:0.000} body lengths away from its place, and a bone is turned by {turned:0} degrees"); Debug.Log($"[LVN] {now.name}: same skeleton as before, {who} differs most, {worst * 100:0.0}% of the body length");
        }
    }
}
