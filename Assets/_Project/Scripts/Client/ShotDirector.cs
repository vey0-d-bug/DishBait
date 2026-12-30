using System.Collections.Generic;
using System.IO;
using Leviathan.Core;
using Leviathan.Net;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Leviathan.Client
{
    /// <summary>
    /// Renders the eight audit views from the running game: -shots all, or a list such as 1,3,7. World, anglers, boats and HUD
    /// are live. Views 2, 3, 7 and 8 also place a lure or fish so that the moment is the same in every run.
    /// </summary>
    public sealed class ShotDirector : MonoBehaviour
    {
        sealed class Shot { public string Name; public SectorId Sector; public int Weather; public float Hour, Fov = 50, Settle = 7; public Vector3 Pos, Look; public bool OnlyAsked, Hud, Bench, Fp, Bobber, Hold, Fight; public System.Action<ShotDirector> Setup, Each; public float Dof; }
        App app; readonly Queue<Shot> queue = new(); Shot cur; float t; string dir; bool asked, ready, capture; int frames; public bool OwnsCamera => cur != null && !cur.Bench && !(cur.Hold && cur.Fp); /* first person on a moving boat: the player's own eyes */ public bool ForceBobber => cur is { Bobber: true }; public bool HoldWeather => cur is { Hold: true }; Vector3 bobber; FishView fish; Transform lure; readonly List<GameObject> temp = new(); int hits; float fpsSum; int fpsN;

        Shot[] All() => new[]
        {
            new Shot { Name = "01_alpine_lake_hero", Sector = SectorId.AlpineLake, Weather = 0, Hour = 7.7f, Pos = new(-1.9f, 3.0f, -.6f), Look = new(.4f, 1.2f, 16f), Fov = 50, Settle = 10 },
            new Shot { Name = "02_first_person_casting", Sector = SectorId.AlpineLake, Weather = 1, Hour = 8.6f, Fp = true, Bobber = true, Pos = new(9.6f, 1.62f, -5.2f), Look = new(17f, -.75f, 4f), Fov = 58, Settle = 9, Setup = s => { s.bobber = new Vector3(12.55f, 0, -2.35f); s.app.Player.Rod.LineWidthScale = 1.8f; s.app.Net.SetGear(new Loadout(1, 0, 1, 0)); }, Each = s => { if (s.hits++ % 26 == 0) s.app.Ripples?.Splash(s.bobber, .07f, .03f, .10f); } },
            new Shot { Name = "03_underwater_fish_bite", Sector = SectorId.AlpineLake, Weather = 1, Hour = 10.5f, Fov = 62, Settle = 9, Setup = s => s.Underwater(), Each = s => s.UnderwaterEach() },
            new Shot { Name = "04_mmo_hub_dock", Sector = SectorId.TimberlineMarina, Weather = 2, Hour = 18.45f, Pos = new(3.4f, 4.9f, 4.6f), Look = new(-.2f, 3.1f, 20f), Fov = 53, Settle = 10 },
            new Shot { Name = "05_tackle_gear_workbench", Sector = SectorId.AlpineLake, Weather = 1, Hour = 10f, Bench = true, Settle = 9 },
            new Shot { Name = "06_stormy_deep_sea", Sector = SectorId.NordicFjord, Weather = 5, Hour = 17.2f, Fov = 60, Settle = 12, Hold = true, Setup = s => { s.app.Player.ThirdPerson = true; s.Hook(SpeciesId.GiantFjordCod, 34, Loadout.Offshore, new Vector3(15f, -16f, 13f)); }, Each = s => s.Storm() },
            new Shot { Name = "07_trophy_catch_showcase", Sector = SectorId.ChinookRun, Weather = 0, Hour = 7.9f, Pos = new(-1.2f, 1.35f, -3.5f), Look = new(-.1f, .72f, 1.5f), Fov = 38, Settle = 9, Dof = 1.02f, Setup = s => { var r = s.app.Player.MakeReveal(SpeciesId.ChinookSalmon, 11.5f); r.gameObject.name = "ShotReveal"; }, Each = s => s.Trophy() },
            new Shot { Name = "08_fishing_mmo_hud", Sector = SectorId.AlpineLake, Weather = 1, Hour = 7.7f, Fp = true, Hud = true, Bobber = true, Fight = true, Pos = new(-6.7f, 2.25f, 47.7f), Look = new(1.5f, 1.05f, 62f), Fov = 60, Settle = 9, Setup = s => s.Hook(SpeciesId.ChinookSalmon, 9f, new Loadout(1, 0, 1, 0), new Vector3(4.5f, -1.2f, 13f)), Each = s => { var q = s.app.Net.Self.Lure; s.bobber = new Vector3(q.x, 0, q.z); if (s.hits++ % 20 == 0) s.app.Ripples?.Splash(s.bobber, .10f, .035f, .10f); } },
            new Shot { Name = "09_jersey_shore_reef", Sector = SectorId.JerseyReef, Weather = 1, Hour = 9.2f, Fov = 58, Settle = 10, Hold = true, Setup = s => { s.app.Player.ThirdPerson = true; s.Hook(SpeciesId.SummerFlounder, 4.6f, Loadout.FlukeDrift, new Vector3(7f, -11f, 4f)); }, Each = s => s.Deck(new Vector3(-1.05f, 2.75f, -5.4f), new Vector3(.9f, 1.75f, 2.6f), 62) },
            new Shot { Name = "10_subway_car_reef", Sector = SectorId.JerseyReef, Weather = 1, Hour = 11.5f, Fov = 68, Settle = 9, Setup = s => s.Reef(), Each = s => s.ReefEach() },
            new Shot { Name = "11_jersey_drift_outfit", Sector = SectorId.JerseyReef, Weather = 1, Hour = 9.4f, Fov = 60, Settle = 9, Hold = true, Fp = true, Hud = true, Setup = s => s.Hook(SpeciesId.SummerFlounder, 2.4f, Loadout.FlukeDrift, new Vector3(4.5f, -12f, 1f)), Each = s => { if (s.app.Boats.TryGetValue(0, out var b)) s.app.Player.Yaw = b.transform.eulerAngles.y + 78; s.app.Player.Pitch = 9; } },
            new Shot { Name = "12_fish_eyes_near", OnlyAsked = true, Sector = SectorId.AlpineLake, Weather = 1, Hour = 10.5f, Fov = 30, Settle = 5, Setup = s => s.Eyes(), Each = s => s.EyesEach(false) },
            new Shot { Name = "13_fish_eyes_switch", OnlyAsked = true, Sector = SectorId.AlpineLake, Weather = 1, Hour = 10.5f, Fov = 62, Settle = 5, Setup = s => s.Eyes(), Each = s => s.EyesEach(true) },
        };

        public void Begin(App a, string which, string outDir) { app = a; dir = Path.GetFullPath(outDir); Directory.CreateDirectory(dir); var all = All(); foreach (var s in all) if (which is "" or "all" && !s.OnlyAsked || System.Array.IndexOf(which.Split(','), int.Parse(s.Name[..2]).ToString()) >= 0) queue.Enqueue(s); QualitySettings.lodBias = 3; Application.targetFrameRate = -1; }

        public void Tick()
        {
            if (app.Net == null || !app.Net.Ready) return; if (cur == null) { if (queue.Count == 0) { Debug.Log("[LVN] shots done"); Application.Quit(); enabled = false; return; } cur = queue.Dequeue(); t = 0; asked = ready = capture = false; hits = 0; app.Player.InputOff = true; }
            if (!asked) { asked = true; if (app.Net.World.Sector != cur.Sector) app.Net.Travel(cur.Sector); return; } if (app.Net.World.Sector != cur.Sector || app.Rig == null || app.Loading || app.Fade <= .01f && !ready && t == 0 && app.Rig.Sector != cur.Sector) return;
            if (!ready) { ready = true; app.Net.Director(cur.Weather, cur.Hour); app.HudOn = cur.Hud; app.Player.FpBlend = cur.Fp ? 1 : 0; app.Player.ThirdPerson = false; app.Player.LureCam = false; app.Cam.fieldOfView = cur.Fov; cur.Setup?.Invoke(this); if (cur.Dof > 0) app.Player.Dof(true, cur.Dof); if (cur.Bench) app.OpenBench(); t = 0; fpsSum = 0; fpsN = 0; }
            t += Time.deltaTime; if (cur.Bench) app.Hud.Show(false); else cur.Each?.Invoke(this); if (t > cur.Settle * .6f) { fpsSum += Time.unscaledDeltaTime; fpsN++; } if (t > cur.Settle && !capture && ++frames > 3) { frames = 0; capture = true; }
        }

        public void OverrideWorld(ref WorldState w) { if (cur == null || !ready) return; var target = WeatherState.Of((WeatherPreset)cur.Weather); w.Weather = target; w.ClockSeconds = System.Math.Floor(w.ClockSeconds / 86400) * 86400 + cur.Hour * 3600 + 120; }
        public void PlaceCamera(Camera c) { if (cur == null || cur.Hold || cur.Bench) return; c.transform.SetPositionAndRotation(cur.Pos, Quaternion.LookRotation(cur.Look - cur.Pos)); c.fieldOfView = cur.Fov; }
        public void DriveInput(ref bool cast, ref Vector3 aim, ref float lift) { var q = app.Net.Self; bool f = q.State == AnglerState.Fighting; cast = f && q.TensionN < q.BreakN * .62f; lift = f ? .8f : .45f; if (f) { Vector3 d = q.Lure - app.Player.Pos; d.y = 0; aim = d.normalized; } }
        public void LineEnd(ref Vector3 end, ref bool wet) { if (cur is { Bobber: true }) { end = bobber; wet = true; } }
        public Vector3 RippleCentre(Vector3 c) => cur == null ? c : cur.Bobber ? Vector3.Lerp(bobber, cur.Pos, .35f) : cur.Hold ? c : cur.Pos + (cur.Look - cur.Pos).normalized * 9;
        GameObject Temp(GameObject g) { temp.Add(g); return g; }

        /// <summary>Puts a real fish of the server's ecosystem on the player's line, relative to where the player faces.</summary>
        void Hook(SpeciesId id, float kg, Loadout gear, Vector3 at)
        {
            uint me = app.Net.Id; app.Server?.Run(w =>
            {
                if (!w.Players.TryGetValue(me, out var p)) return; foreach (var i in new[] { (0, (int)gear.Rod), (1, (int)gear.Reel), (2, (int)gear.Line), (3, (int)gear.Lure) }) if (!p.Profile.Owned(i.Item1).Contains(i.Item2)) p.Profile.Owned(i.Item1).Add(i.Item2); w.SetGear(p, gear); w.Step(1 / 60f); var e = p.Session.Eco; var f = e.Spawn(Species.Get(id), new FishGenome { Growth = 1, Boldness = 1, Metabolism = 1, Vigour = 1 }, kg); float yaw = p.BoatId >= 0 ? w.Sectors[(int)p.Sector].Boat(p.BoatId).Body.Rot.eulerAngles.y : 30; f.Pos = p.Pos + Quaternion.Euler(0, yaw, 0) * at; f.Pos.y = at.y; p.Session.ForceHook(f, Vector3.Distance(p.Session.RodTip, f.Pos) - .2f);
            });
        }

        void Underwater()
        {
            WorldLayout.UnderwaterStage(app.Bed(SectorId.AlpineLake), out var sc, out var sf); cur.Pos = sc + Vector3.down * Mathf.Min(.95f, app.Bed(SectorId.AlpineLake).DepthAt(sc.x, sc.z) - .55f); cur.Look = cur.Pos + sf * 3 + Vector3.up * .55f; lure = Temp(app.Assets.Spawn("LureCrank")).transform; fish = FishView.Create(app.Assets, SpeciesId.RainbowTrout, 3.4f, null); Temp(fish.gameObject); var ln = Temp(new GameObject("Line")); ln.AddComponent<MeshFilter>().sharedMesh = (tube = new LiveTube(24, 6, .01f)).Mesh; ln.AddComponent<MeshRenderer>().sharedMaterial = app.Assets.Mat("FxLineClear");
        }
        readonly List<FishView> pairs = new();
        /// <summary>Trout and flounder, each once with the eyes of the near model and once with those of the middle one.</summary>
        void Eyes()
        {
            Underwater(); fish.gameObject.SetActive(false); lure.gameObject.SetActive(false); pairs.Clear(); cur.Look = cur.Pos + (cur.Look - cur.Pos).normalized * 3; for (int i = 0; i < 4; i++) { var f = FishView.Create(app.Assets, i < 2 ? SpeciesId.RainbowTrout : SpeciesId.SummerFlounder, i < 2 ? 3.4f : 2.6f, null); Temp(f.gameObject); pairs.Add(f); foreach (var g in f.GetComponentsInChildren<LODGroup>()) g.ForceLOD(i % 2); }
        }
        /// <summary>Near: only the near models, filling the picture. Otherwise all four where the game changes from one to the other.</summary>
        void EyesEach(bool far)
        {
            Vector3 c = cur.Pos, f = (cur.Look - cur.Pos).normalized, r = Vector3.Cross(Vector3.up, f), u = Vector3.Cross(f, r); for (int i = 0; i < 4; i++)
            {
                var v = pairs[i]; bool flat = i >= 2; v.gameObject.SetActive(far || i % 2 == 0); float L = v.transform.localScale.x; Vector3 at = far ? c + f * (L / (.14f / QualitySettings.lodBias) / (2 * Mathf.Tan(31 * Mathf.Deg2Rad))) + r * ((i % 2 * 2 - 1) * L * .8f) + u * (flat ? -L * 1.15f : -L * .2f) : c + f * 1.05f + r * (L * .42f + (flat ? .02f : 0)) + u * (flat ? -.17f : .13f);
                v.transform.SetPositionAndRotation(at, flat ? Quaternion.LookRotation(-r - f * .15f, u * .55f - f) : Quaternion.LookRotation(-r - f * .12f)); v.Speed = .1f; v.Phase = 0; v.Sense = new FishSense { Mode = FishMode.Stalk, Stamina = 1, Light = 1, HasTarget = true, Target = c };
            }
        }
        LiveTube tube; readonly Vector3[] pts = new Vector3[24];
        void UnderwaterEach()
        {
            Vector3 c = cur.Pos, f = (cur.Look - cur.Pos).normalized, r = Vector3.Cross(Vector3.up, f); float w = Time.time; Vector3 lp = c + f * .78f - r * .20f + Vector3.up * (.115f + .006f * Mathf.Sin(w * 2)); lure.position = lp; lure.localScale = Vector3.one * 1.5f; lure.rotation = Quaternion.LookRotation(-r * 1f + f * .12f + Vector3.down * .04f) * Quaternion.Euler(0, Mathf.Sin(w * 31) * 7, Mathf.Sin(w * 31 + 1) * 11); float L = fish.transform.localScale.x; fish.transform.position = c + f * 1.02f + r * (.36f + .012f * Mathf.Sin(w * 1.3f)) + Vector3.down * .015f; fish.transform.rotation = Quaternion.LookRotation(-r - f * .12f + Vector3.up * .10f); fish.Phase = w * 6.5f; fish.Speed = .32f; fish.Sense = new FishSense { Mode = FishMode.Strike, Stamina = 1, Light = 1, HasTarget = true, Target = lp }; Vector3 a = lure.TransformPoint(new Vector3(0, 0, .044f)), b = a - r * 1.6f + Vector3.up * .55f - f * .1f; for (int i = 0; i < 24; i++) pts[i] = Vector3.Lerp(a, b, i / 23f) + Vector3.down * .02f * Mathf.Sin(i / 23f * Mathf.PI); tube.Set(Matrix4x4.identity, pts, _ => .00042f); if (hits++ % 3 == 0) app.Fx.Bubble(lure.TransformPoint(new Vector3(0, .004f, -.045f)) + r * Random.Range(0, .14f), 2, .02f);
        }

        /// <summary>Camera on the player's boat, in boat space.</summary>
        void Deck(Vector3 from, Vector3 to, float turn) { if (!app.Boats.TryGetValue(0, out var b)) return; var bt = b.transform; Vector3 up = Vector3.Slerp(Vector3.up, bt.up, .55f), p = bt.TransformPoint(from); app.Cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(bt.TransformPoint(to) - p, up)); app.Cam.fieldOfView = cur.Fov; app.Player.Yaw = bt.eulerAngles.y + turn; }

        void Reef()
        {
            var bed = app.Bed(SectorId.JerseyReef); float y = -bed.DepthAt(-3, -3); cur.Pos = new Vector3(-6.5f, y + 1.55f, -2.5f); cur.Look = new Vector3(1.5f, y + 2.0f, 11f); fish = FishView.Create(app.Assets, SpeciesId.SummerFlounder, 5.2f, null); Temp(fish.gameObject); lure = Temp(app.Assets.Spawn("LureJig")).transform; var ln = Temp(new GameObject("Line")); ln.AddComponent<MeshFilter>().sharedMesh = (tube = new LiveTube(24, 6, .01f)).Mesh; ln.AddComponent<MeshRenderer>().sharedMaterial = app.Assets.Mat("FxLineClear"); foreach (var o in school) if (o != null) Destroy(o.gameObject); school.Clear(); var r = new Rng(4); for (int i = 0; i < 14; i++) { var q = FishView.Create(app.Assets, SpeciesId.BlackSeaBass, r.Range(.5f, 2.2f), null); Temp(q.gameObject); q.transform.position = new Vector3(r.Range(-5, 6), y + r.Range(1.4f, 5.2f), r.Range(3.5f, 11)); q.transform.rotation = Quaternion.Euler(r.Range(-8, 8), r.Range(200, 330), 0); q.Speed = .25f; school.Add(q); }
        }
        readonly List<FishView> school = new();
        void ReefEach()
        {
            float w = Time.time; Vector3 c = cur.Pos, f = (cur.Look - cur.Pos).normalized, r = Vector3.Cross(Vector3.up, f); fish.transform.position = c + f * 1.75f + r * .55f + Vector3.down * (.62f + .02f * Mathf.Sin(w)); fish.transform.rotation = Quaternion.LookRotation(-r * .9f - f * .45f + Vector3.up * .22f); fish.Phase = w * 5; fish.Speed = .3f; fish.Sense = new FishSense { Mode = FishMode.Stalk, Stamina = 1, Light = .5f, HasTarget = true, Target = lure.position }; lure.position = c + f * 1.45f - r * .28f + Vector3.down * (.30f + .05f * Mathf.Sin(w * 2)); lure.localScale = Vector3.one * 1.6f; lure.rotation = Quaternion.LookRotation(Vector3.up * .5f - r); Vector3 a = lure.position, b = a + Vector3.up * 9 - r * 1.2f; for (int i = 0; i < 24; i++) pts[i] = Vector3.Lerp(a, b, i / 23f); tube.Set(Matrix4x4.identity, pts, _ => .0005f); int k = 0; foreach (var q in school) { q.Phase = w * 6 + k++; q.transform.position += q.transform.forward * Time.deltaTime * .05f; }
        }

        void Storm()
        {
            if (!app.Boats.TryGetValue(0, out var b)) return; var bt = b.transform; Vector3 up = Vector3.Slerp(Vector3.up, bt.up, .55f); Vector3 p = bt.TransformPoint(new Vector3(-.55f, 2.95f, -5.2f)); Vector3 l = bt.TransformPoint(new Vector3(.95f, 1.75f, 2.2f)); app.Cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(l - p, up)); app.Cam.fieldOfView = cur.Fov; Vector3 fl = bt.forward; fl.y = 0; float left = cur.Settle - t; if (left < .16f && hits < 1000000) { hits = 1000000; app.Fx.Bolt(p + Quaternion.Euler(0, 15, 0) * fl.normalized * 620, 77); app.Rig.Lightning(Quaternion.Euler(0, 24, 0) * fl.normalized * 1500, .45f); }
            if (hits == 1000000) { app.Fx.HoldBolt(.03f); app.Rig.HoldFlash(.05f); } app.Player.Yaw = bt.eulerAngles.y + 62;
        }
        void Trophy()
        {
            var r = app.Player.Reveal; if (r == null) return; Vector3 f = (cur.Look - cur.Pos).normalized; Quaternion q = Quaternion.LookRotation(f); r.SetPositionAndRotation(cur.Pos + q * new Vector3(.02f, -.02f, 1.02f), q * Quaternion.Euler(0, 6, 3.5f)); var h = app.Player.Held; h.Phase = 1.2f; h.Speed = 0; h.Limp = .35f; if (hits++ % 3 == 0) { float z = Random.Range(-.40f, .42f); app.Fx.Drip(h.transform.TransformPoint(new Vector3(0, z < -.2f ? -.06f : -.115f, z))); }
        }

        public void AfterRender(RenderTexture final)
        {
            if (!capture || cur == null) return; capture = false; string p = Path.Combine(dir, cur.Name + ".png"); int w = final.width, h = final.height; var rq = AsyncGPUReadback.Request(final, 0, GraphicsFormat.R8G8B8A8_SRGB); rq.WaitForCompletion(); var src = rq.GetData<byte>().ToArray(); File.WriteAllBytes(p, ImageConversion.EncodeArrayToPNG(src, GraphicsFormat.R8G8B8A8_SRGB, (uint)w, (uint)h)); Debug.Log($"[LVN] {cur.Name} {w}x{h}, {(fpsSum > 0 ? fpsN / fpsSum : 0):0.0} fps while settled (main {app.CpuMs:0.0} ms, render {app.RenderMs:0.0} ms, gpu {app.GpuMs:0.0} ms)"); File.AppendAllText(Path.Combine(dir, "shots_fps.txt"), $"{cur.Name} {w}x{h} {(fpsSum > 0 ? fpsN / fpsSum : 0):0.0} fps\n"); foreach (var g in temp) Destroy(g); temp.Clear(); if (app.Player.Reveal != null) Destroy(app.Player.Reveal.gameObject); if (cur.Bench) { app.CloseBench(); app.Hud.Show(true); } if (cur.Dof > 0) app.Player.Dof(false, 1); cur = null;
        }
    }
}
