using System.Collections;
using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.Net;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Leviathan.Client
{
    /// <summary>
    /// The lure under water, small in a corner, while the player keeps the rod and the normal view. It has a camera of its own that draws after the main
    /// one and is the last entry in the list of views (ViewKind.Inset), so it can bring underwater light and fog with it without touching the big picture. Costs frame time: It is refreshed 30 times a second at most; -pipevery 1 draws it
    /// every frame, 2 every other one; -pipfull gives it the ray tracing of the main view.
    /// </summary>
    public sealed class LurePicture : MonoBehaviour
    {
        /// <summary>Its own volumes live on this layer, which the main camera ignores.</summary>
        public const int Layer = 30; const string Setting = "lure.corner";
        /// <summary>Left, bottom, width and height as shares of the picture. Matches the frame that the HUD draws.</summary>
        public static readonly Vector4 Place = new(1390f / 1920, 570f / 1080, 480f / 1920, 270f / 1080);
        public static bool Wanted { get => PlayerPrefs.GetInt(Setting, 1) == 1; set => PlayerPrefs.SetInt(Setting, value ? 1 : 0); }
        App app; Camera cam; RenderTexture rt; readonly LureCamera view = new(); bool shown; float strength; int every, tick; double next; public RenderTexture Picture => rt; public bool Shown => shown && drawn && strength > .01f; public float Strength => strength; bool drawn;
        public int Every { get => every; /** Frames between two pictures, or 0 for 30 pictures a second. */ set => every = Mathf.Max(0, value); }

        public void Init(App a, int height)
        {
            app = a; cam = new GameObject("Lure camera").AddComponent<Camera>(); cam.transform.SetParent(transform, false); cam.enabled = false; cam.nearClipPlane = .03f; cam.farClipPlane = 120; cam.fieldOfView = 48; var d = cam.gameObject.AddComponent<HDAdditionalCameraData>(); d.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing; d.allowDynamicResolution = false; d.volumeLayerMask = ~0;
            string[] args = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(args, "-pipevery"); if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int n)) Every = n;
            if (System.Array.IndexOf(args, "-pipfull") < 0)
            {   // At a quarter of the width these cannot be told apart from the full effects.
                d.customRenderingSettings = true; foreach (var f in new[] { FrameSettingsField.RayTracing, FrameSettingsField.SSGI, FrameSettingsField.SSR, FrameSettingsField.VolumetricClouds, FrameSettingsField.MotionBlur, FrameSettingsField.DepthOfField, FrameSettingsField.ShadowMaps, FrameSettingsField.SSAO, FrameSettingsField.ContactShadows }) { d.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true; d.renderingPathCustomFrameSettings.SetEnabled(f, false); }
            }
            var v = new GameObject("Lure picture volume") { layer = Layer }.AddComponent<Volume>(); v.transform.SetParent(transform, false); v.isGlobal = true; v.priority = 50; var p = v.sharedProfile = ScriptableObject.CreateInstance<VolumeProfile>(); var fog = p.Add<Fog>(); Set(fog.depthExtent, 16); Set(fog.anisotropy, .35f); var ex = p.Add<Exposure>(); compensation = ex.compensation; compensation.overrideState = true; Set(ex.limitMin, 0); /* how far one sees stays the water's own business: no override for that here */ Size(height); StartCoroutine(Draw());
        }
        FloatParameter compensation; static void Set(FloatParameter q, float x) { q.overrideState = true; q.value = x; }
        /// <summary>288 lines, or fewer when a fifth of the picture has fewer.</summary>
        public void Size(int height) { if (cam == null) return; int h = Mathf.Clamp(height / 5, 90, 288); if (rt != null && rt.height == h) return; if (rt != null) rt.Release(); rt = new RenderTexture(h * 16 / 9, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Lure picture" }; rt.Create(); cam.targetTexture = rt; drawn = false; }

        /// <summary>Called once a frame after the player has moved.</summary>
        public void Tick(float dt)
        {
            var net = app.Net; var s = net.Self; bool line = s.State is AnglerState.LureInWater or AnglerState.BiteAlert or AnglerState.HookSet or AnglerState.Fighting, on = Wanted && line && s.LureWet && app.Shots == null && app.HudOn && !app.Player.LureCam && !app.InBench && app.Rig != null && app.Rig.Outdoor && app.Rig.Water != null; if (on && !shown) { view.Begin(app.Player.Yaw + 90); view.Distance = .9f; drawn = false; }
            shown = on; strength = Mathf.MoveTowards(strength, on && drawn ? 1 : 0, dt * 4); if (!on) return;
            // A fish that comes close is taken into the picture: the camera swings to the side, so that lure and fish face each other in it.
            Vector3 lure = s.Lure; float near = 7; Vector3 fish = default; bool any = false; foreach (var t in net.Fish.Values) { if (s.State == AnglerState.Fighting && t.B.Id != s.Fish) continue; float d = Vector3.Distance(t.B.Pos, lure); if (app.Reef != null && app.Reef.Replaces(t.B)) continue; if (d < near) { near = d; fish = t.B.Pos; any = true; } } if (app.Reef is { On: true } reef) { reefFish.Clear(); reef.Near(lure, near, reefFish); foreach (var (id, at) in reefFish) { if (s.State == AnglerState.Fighting && id != s.Fish) continue; float d = Vector3.Distance(at, lure); if (d < near) { near = d; fish = at; any = true; } } }
            if (any && near > .3f) { Vector3 to = fish - lure; float side = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg + 90, a = Mathf.DeltaAngle(view.Yaw, side), b = Mathf.DeltaAngle(view.Yaw, side + 180), go = Mathf.Abs(a) < Mathf.Abs(b) ? a : b; view.Yaw += go * (1 - Mathf.Exp(-dt * 1.4f)); }
            bool rig = s.State == AnglerState.LureInWater && net.Profile.Gear.Lure == 8; bool sand = app.Reef is { On: true }; /* there the bait lies on the bottom beside its sinker, not above it */ view.Raise = sand ? .09f : rig ? .42f : .03f; view.Distance = Mathf.Lerp(view.Distance, s.State == AnglerState.Fighting ? 1.35f : any && near < 2.2f ? (sand ? .75f : 1.1f) + near * .35f : sand ? .62f : rig ? 1.0f : .7f, 1 - Mathf.Exp(-dt * 2)); view.Pitch = !s.OnBottom ? 6 : sand ? 24 : 10;
            var sector = net.World.Sector; var bed = app.Bed(sector); view.Tick(dt, lure, bed != null ? bed.HeightAt : null, app.Rig.Height(lure.x, lure.z), sector == SectorId.JerseyReef ? p => Wrecks.Distance(sector, bed, p) < .2f : null); cam.transform.SetPositionAndRotation(view.Eye, view.Look); Views.SetInset(cam);
        }

        readonly System.Collections.Generic.List<(uint Id, Vector3 At)> reefFish = new();

        IEnumerator Draw()
        {
            var end = new WaitForEndOfFrame(); while (true)
            {
                yield return end; if (!shown || app.Rig == null || (every > 0 ? tick++ % every != 0 : Time.unscaledTimeAsDouble < next)) continue; next = System.Math.Max(next + 1 / 30.0, Time.unscaledTimeAsDouble + .012); compensation.value = app.Rig.DiveExposure - .45f; app.Rig.BeginExtraDive(view.Eye, view.Look * Vector3.forward); cam.Render(); app.Rig.EndExtraDive(); drawn = true;
            }
        }
        void OnDestroy() { if (rt != null) rt.Release(); }
    }
}
