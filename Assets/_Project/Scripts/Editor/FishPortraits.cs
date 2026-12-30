using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Leviathan.EditorTools
{
    /// <summary>Photographs the fish prefabs inside the editor, without the game and without a window: Logs/portraits. For judging skins. The light is a plain clear day, not the light of the reef.</summary>
    public static class FishPortraits
    {
        [MenuItem("Leviathan/Fish portraits")]
        public static void Shoot()
        {
            const int W = 1920, H = 1080; string dir = "Logs/portraits"; Directory.CreateDirectory(dir); EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var vol = new GameObject("Volume").AddComponent<Volume>(); vol.isGlobal = true; var p = vol.sharedProfile = ScriptableObject.CreateInstance<VolumeProfile>(); var ex = p.Add<Exposure>(true); ex.mode.value = ExposureMode.Fixed; ex.fixedExposure.value = 13.2f; var env = p.Add<VisualEnvironment>(true); env.skyType.value = (int)SkyType.Gradient; env.skyAmbientMode.value = SkyAmbientMode.Dynamic;
            var sky = p.Add<GradientSky>(true); sky.top.value = new Color(.30f, .48f, .80f); sky.middle.value = new Color(.72f, .80f, .88f); sky.bottom.value = new Color(.20f, .20f, .18f); sky.skyIntensityMode.value = SkyIntensityMode.Lux; sky.desiredLuxValue.value = 16000; var tone = p.Add<Tonemapping>(true); tone.mode.value = TonemappingMode.ACES;
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.gameObject.AddComponent<HDAdditionalLightData>(); sun.lightUnit = LightUnit.Lux; sun.intensity = 70000; sun.shadows = LightShadows.Soft; sun.transform.rotation = Quaternion.Euler(48, -35, 0);
            var cam = new GameObject("Camera").AddComponent<Camera>(); var data = cam.gameObject.AddComponent<HDAdditionalCameraData>(); data.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing; cam.nearClipPlane = .01f; cam.fieldOfView = 24; var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); cam.targetTexture = rt; int made = 0;
            foreach (var name in new[] { "Trout", "Flounder", "Dogfish", "Skate", "Bluefish", "SeaBass" })
            {
                var pre = ItemForge.Prefabs.FirstOrDefault(x => x.name == "New" + name); if (pre == null) { Debug.Log("[LVN] portraits: no new " + name); continue; } var fish = (GameObject)PrefabUtility.InstantiatePrefab(pre); foreach (var g in fish.GetComponentsInChildren<LODGroup>()) g.ForceLOD(0); bool flat = name is "Flounder" or "Skate";
                // Whole fish, head, a patch of skin, and that patch against the light. Fish are one metre long and look along +z.
                var views = new (string what, Vector3 at, Vector3 from)[] { ("whole", new(0, 0, -.05f), flat ? new(.9f, 1.9f, .5f) : new(2.3f, .5f, .5f)), ("head", new(0, .01f, flat ? .16f : .30f), flat ? new(.22f, .55f, .28f) : new(.62f, .14f, .30f)), ("skin", new(0, .02f, .05f), flat ? new(.05f, .22f, .06f) : new(.22f, .06f, .04f)), ("shine", new(0, .02f, .05f), flat ? new(-.24f, .12f, .20f) : new(.17f, .17f, -.12f)) };
                if (name == "Flounder") views = views.Append(("eyes", new(.028f, .028f, .398f), new(.05f, .17f, .07f))).ToArray();
                foreach (var (what, at, from) in views)
                {
                    cam.transform.SetPositionAndRotation(at + from, Quaternion.LookRotation(-from)); for (int i = 0; i < 12; i++) cam.Render(); var old = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(W, H, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, W, H), 0, 0); t.Apply(); RenderTexture.active = old; File.WriteAllBytes($"{dir}/{name}_{what}.png", t.EncodeToPNG()); Object.DestroyImmediate(t); made++;
                }
                Debug.Log($"[LVN] portraits: {name}, " + string.Join(", ", fish.GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials).Distinct().Select(m => m.name.Replace("M_New", "") + " " + m.shader.name.Split('/')[^1]))); Object.DestroyImmediate(fish);
            }
            // The baits, about a hand long. They start at the origin and run towards minus z. Soft plastic is nearly white here: the game tints it.
            foreach (var name in new[] { "BaitMullet5", "BaitMullet4", "BaitSquidStrip", "LureJighead", "BaitGrub6", "BaitJerkShad5", "BaitJerkShad4", "LureBucktail" })
            {
                var pre = ItemForge.Prefabs.FirstOrDefault(x => x.name == "New" + name); if (pre == null) { Debug.LogError("[LVN] portraits: no " + name); continue; } var bait = (GameObject)PrefabUtility.InstantiatePrefab(pre); foreach (var g in bait.GetComponentsInChildren<LODGroup>()) g.ForceLOD(0); var at = new Vector3(0, 0, name.StartsWith("Lure") ? -.02f : -.055f); var from = new Vector3(.27f, .15f, .10f) * (name.StartsWith("Lure") ? .7f : 1);
                cam.transform.SetPositionAndRotation(at + from, Quaternion.LookRotation(-from)); for (int i = 0; i < 12; i++) cam.Render(); var old = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(W, H, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, W, H), 0, 0); t.Apply(); RenderTexture.active = old; File.WriteAllBytes($"{dir}/{name}.png", t.EncodeToPNG()); Object.DestroyImmediate(t); Object.DestroyImmediate(bait); made++;
            }
            GraphicsSettings.lightsUseLinearIntensity = GraphicsSettings.lightsUseColorTemperature = false; // making a light switched these on in the project settings. HDRP sets them itself when the game runs
            cam.targetTexture = null; rt.Release(); Debug.Log($"[LVN] portraits: {made} pictures in {dir}");
        }
    }
}
