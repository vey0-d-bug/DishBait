using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Leviathan.Core;
using Leviathan.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace Leviathan.Client
{
    /// <summary>Entry point. Starts a server, a client, or both, and keeps the views in step with the replicated world.</summary>
    [DefaultExecutionOrder(-50)]
    public sealed partial class App : MonoBehaviour
    {
        public GameAssets Assets; public static App Instance { get; private set; } public TalkHost Talk { get; private set; } public LurePicture Corner { get; private set; }
        public NetClient Net { get; private set; } public NetServer Server { get; private set; } public Camera Cam { get; private set; } public HDAdditionalCameraData CamData { get; private set; } public Hud Hud { get; private set; } public AudioDirector Audio { get; private set; } public WeatherFx Fx { get; private set; } public RippleField Ripples { get; private set; } public SectorRig Rig => SectorRig.Active; public RenderTexture Final { get; private set; } RenderTexture scene, blurA, blurB; Material comp; public PlayerRig Player { get; private set; }
        public readonly Dictionary<uint, AvatarView> Avatars = new(); public readonly Dictionary<ushort, BoatView> Boats = new(); public readonly Dictionary<uint, FishView> Fish = new(); readonly Bathymetry[] beds = new Bathymetry[SectorInfo.Count]; readonly List<SonarEcho> echoes = new(); public ShotDirector Shots { get; private set; } public bool Loading => loading || warmup != null && warmup.Busy; RayWarmup warmup;
        public bool HudOn = true; public float Fade = 1; public float LensRain; bool told, loading; bool arrived, moving; int between; SectorId wanted; bool hasScene; Transform actors; string error; bool bench; GameObject sectorRoot; public bool InBench => bench; CabinRig cabin; float fpsT; int fpsN; public float Fps { get; private set; } readonly List<float> frameMs = new(); string logFps; public bool Dedicated { get; private set; } Vector3 sonarAt, sonarHead = Vector3.right; float sonarTimer; float remoteSplash;

        public BoatStereo Stereo { get; private set; }
        static string Arg(string k, string d = null) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, k); return i >= 0 && i + 1 < a.Length && !a[i + 1].StartsWith("-") ? a[i + 1] : i >= 0 && d == null ? "" : d; }
        static bool Has(string k) => Array.IndexOf(Environment.GetCommandLineArgs(), k) >= 0;
        static string WorldRoot => Application.streamingAssetsPath;
        public Bathymetry Bed(SectorId s) { int i = (int)s; if (beds[i] == null) { string p = Path.Combine(WorldRoot, "World", SectorInfo.HeightFiles[i]); if (File.Exists(p)) beds[i] = Bathymetry.Load(p); } return beds[i]; }

        void Awake()
        {
            if (Instance != null) { Destroy(gameObject); return; } Instance = this; foreach (string n in new[] { "LureJighead" }.Concat(TackleCatalog.SoftBaits.Concat(TackleCatalog.NaturalBaits).Select(b => b.Model))) if (n != null && Assets.Has(n)) TackleCatalog.Models.Add(n); DontDestroyOnLoad(gameObject); Application.runInBackground = true; int port = int.TryParse(Arg("-port"), out var pp) ? pp : Wire.DefaultPort; int bots = int.TryParse(Arg("-bots"), out var b) ? Mathf.Clamp(b, 0, 20) : 16; string save = Path.Combine(Application.persistentDataPath, "server");
            if (Has("-server")) { Dedicated = true; Application.targetFrameRate = 30; Server = new NetServer(MakeWorld(bots), port, !Has("-localonly")) { SaveDir = save, OpenDirector = !Has("-lockdirector") }; Server.Start(); Debug.Log($"[LVN] dedicated server on port {Server.Port}, {bots} AI anglers"); return; }
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; Audio = new GameObject("Audio").AddComponent<AudioDirector>(); DontDestroyOnLoad(Audio.gameObject); Audio.Init(Assets); BuildCamera(); actors = new GameObject("Actors").transform; DontDestroyOnLoad(actors.gameObject);
            Hud = new GameObject("HUD").AddComponent<Hud>(); DontDestroyOnLoad(Hud.gameObject); Hud.Init(this, Final.width, Final.height); Player = new GameObject("Player").AddComponent<PlayerRig>(); DontDestroyOnLoad(Player.gameObject); Player.Init(this); logFps = Arg("-fpslog", null); AudioDirector.SetMuted(!Has("-sound")); if (Has("-motiontest")) { menuTest = true; gameObject.AddComponent<MotionTest>().Begin(this); } if (Has("-memlist")) MemoryList.Begin(this); if (Has("-reeftest")) { menuTest = true; gameObject.AddComponent<ReefTest>().Begin(this, Arg("-out", "Screenshots")); } if (Has("-bodytest")) { menuTest = true; gameObject.AddComponent<BodyTest>().Begin(this, Arg("-out", "Screenshots")); } if (Has("-menutest") || Has("-talktest")) menuTest = true; if (Has("-menutest")) gameObject.AddComponent<MenuTest>().Begin(this, Arg("-out", "Screenshots")); if (Has("-gpulog")) gameObject.AddComponent<GpuLog>();
            Stereo = BoatStereo.Create(this); if (Has("-stereotest")) { menuTest = true; gameObject.AddComponent<StereoTest>().Begin(this); }
            string host = Arg("-client", null); if (host == null) { Server = new NetServer(MakeWorld(bots), 0) { SaveDir = save }; Server.Start(); host = "127.0.0.1"; port = Server.Port; } else if (host == "") host = "127.0.0.1";
            string shot = Arg("-shots", null); if (shot != null) { Shots = gameObject.AddComponent<ShotDirector>(); Shots.Begin(this, shot, Arg("-out", "Screenshots")); } string name = Arg("-name", "Angler"); Enum.TryParse<SectorId>(Arg("-sector", "AlpineLake"), true, out var s); if (Server != null) OpenRealm(name, s); else Follow(new NetClient(host, port, name, Token(name), s)); Talk = gameObject.AddComponent<TalkHost>(); Talk.Init(this); if (Has("-talktest")) { gameObject.AddComponent<TalkTest>().Begin(this, Arg("-out", "Screenshots")); } RenderPipelineManager.endContextRendering += Compose;
        }

        WorldServer MakeWorld(int bots) { var w = new WorldServer(id => Bed(id) ?? throw new FileNotFoundException("World data is missing. Run Tools/build_all first.", SectorInfo.HeightFiles[(int)id])); AnglerBot.AllOnTheReef = Has("-allreef"); if (bots > 0) AnglerBot.Populate(w, bots); return w; }
        static string Token(string name) { string p = Path.Combine(Application.persistentDataPath, "client", string.Concat(name.Split(Path.GetInvalidFileNameChars())) + ".id"); if (File.Exists(p)) return File.ReadAllText(p).Trim(); Directory.CreateDirectory(Path.GetDirectoryName(p)); string t = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"); File.WriteAllText(p, t); return t; }

        void BuildCamera()
        {
            int w = int.TryParse(Arg("-rw"), out var rw) ? rw : Mathf.Max(640, Screen.width), h = int.TryParse(Arg("-rh"), out var rh) ? rh : Mathf.Max(360, Screen.height); var go = new GameObject("Main Camera") { tag = "MainCamera" }; DontDestroyOnLoad(go); Cam = go.AddComponent<Camera>(); Cam.nearClipPlane = .035f; Cam.farClipPlane = 14000; Cam.fieldOfView = 58; go.AddComponent<AudioListener>(); go.AddComponent<Hush>(); CamData = go.AddComponent<HDAdditionalCameraData>(); CamData.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing; CamData.TAAQuality = HDAdditionalCameraData.TAAQualityLevel.High; CamData.taaSharpenStrength = .45f; CamData.allowDynamicResolution = !Has("-nodlss"); CamData.allowDeepLearningSuperSampling = true; CamData.volumeLayerMask = ~(1 << LurePicture.Layer); comp = new Material(Assets.Composite); Targets(w, h);
            Fx = new GameObject("WeatherFx").AddComponent<WeatherFx>(); DontDestroyOnLoad(Fx.gameObject); Fx.Init(Assets); Corner = new GameObject("Lure picture").AddComponent<LurePicture>(); DontDestroyOnLoad(Corner.gameObject); Corner.Init(this, h);
        }
        void Targets(int w, int h) { foreach (var r in new[] { scene, blurA, blurB, Final }) if (r != null) r.Release(); scene = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Scene" }; scene.Create(); Final = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Final" }; Final.Create(); blurA = new RenderTexture(w / 6, h / 6, 0, RenderTextureFormat.ARGBHalf); blurB = new RenderTexture(w / 6, h / 6, 0, RenderTextureFormat.ARGBHalf); blurA.Create(); blurB.Create(); Cam.targetTexture = scene; Corner?.Size(h); }

        void Compose(ScriptableRenderContext c, List<Camera> cams)
        {
            if (!cams.Contains(Cam)) return; comp.SetVector("_Dir", new Vector2(1, 0)); Graphics.Blit(scene, blurA, comp, 0); comp.SetVector("_Dir", new Vector2(0, 1)); Graphics.Blit(blurA, blurB, comp, 0); comp.SetVector("_Dir", new Vector2(1.6f, 0)); Graphics.Blit(blurB, blurA, comp, 0); comp.SetVector("_Dir", new Vector2(0, 1.6f)); Graphics.Blit(blurA, blurB, comp, 0);
            comp.SetTexture("_Hud", Hud.Target); comp.SetTexture("_Blur", blurB); comp.SetFloat("_HudOn", HudOn || Hud.ModalOpen ? 1 : 0); /* menus show even with the HUD switched off */ comp.SetFloat("_Rain", LensRain); comp.SetFloat("_T", Time.time); comp.SetFloat("_Fade", Fade); bool small = Corner != null && Corner.Shown && !Hud.ModalOpen; comp.SetFloat("_PipOn", small ? Corner.Strength : 0); if (small) { comp.SetTexture("_Pip", Corner.Picture); comp.SetVector("_PipRect", LurePicture.Place); } Graphics.Blit(scene, Final, comp, 1); RenderTexture.active = null; if (Shots != null) Shots.AfterRender(Final);
        }
        /// <summary>The lure a fish minds: the one in its mouth, or the nearest wet one while it is looking, following or striking.</summary>
        FishSense SenseOf(in FishState f, in WorldState w)
        {
            var s = new FishSense { Mode = f.Mode, Stamina = f.Stamina, Light = Mathf.Clamp01(Rig.SunElevation / 25f + .02f) * Mathf.Exp(f.Pos.y * (.05f + .5f * w.Turbidity)) }; if (f.Mode is FishMode.Cruise or FishMode.Rest) return s; float best = f.Mode is FishMode.Investigate or FishMode.Stalk or FishMode.Strike or FishMode.Hooked or FishMode.Feed ? 144f : 0;
            foreach (var a in Net.Players.Values) { var p = a.B; if (p.State is not (AnglerState.LureInWater or AnglerState.BiteAlert or AnglerState.HookSet or AnglerState.Fighting)) continue; float d = (p.Lure - f.Pos).sqrMagnitude; if (d < best) { best = d; s.Target = p.Lure; s.HasTarget = true; } }
            return s;
        }
        /// <summary>Measurement only: -rtoff scatter,land,props,trees,water,accel hides one kind of object so its cost can be read from the frame time.</summary>
        void HideForTiming(string off)
        {
            if (off.Contains("scatter")) foreach (var s in FindObjectsByType<InstancedScatter>(FindObjectsSortMode.None)) s.enabled = false; if (off.Contains("water")) foreach (var w in FindObjectsByType<WaterSurface>(FindObjectsSortMode.None)) w.enabled = false;
            if (off.Contains("skin") || off.Contains("bodies")) StartCoroutine(HideBodies(off.Contains("skin"))); if (off.Contains("dof") && Rig.Global.profile.TryGet(out DepthOfField df)) df.focusMode.value = DepthOfFieldMode.Off;
            foreach (var r in Rig.GetComponentsInChildren<MeshRenderer>(true)) { string p = ""; for (var t = r.transform; t != null; t = t.parent) p += "/" + t.name; bool land = p.Contains("Terrain"), tree = p.Contains("Forest") || p.Contains("/tree") || p.Contains("/rock"); if (land ? off.Contains("land") : tree ? off.Contains("trees") : off.Contains("props")) r.enabled = false; if (off.Contains("accel")) r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off; }
        }
        /// <summary>skin hides every moving body, bodies only takes them out of ray tracing.</summary>
        System.Collections.IEnumerator HideBodies(bool hide) { while (true) { foreach (var r in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)) { if (hide) r.enabled = false; else r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off; } yield return new WaitForSeconds(.5f); } }
        /// <summary>-rtoff gi,refl,ao,shadow turns single ray-traced effects off, to see what each one costs.</summary>
        void RtSwitches()
        {
            if (Has("-meshlod")) QualitySettings.meshLodThreshold = float.Parse(Arg("-meshlod", "1"), System.Globalization.CultureInfo.InvariantCulture);
            string off = Arg("-rtoff", ""); if (off == "" || Rig == null) return; HideForTiming(off); var v = Rig.Global.profile; if (off.Contains("refl") && v.TryGet(out ScreenSpaceReflection r)) r.tracing.value = RayCastingMode.RayMarching; if (off.Contains("gi") && v.TryGet(out GlobalIllumination g)) g.enable.value = false; if (off.Contains("ao") && v.TryGet(out ScreenSpaceAmbientOcclusion a)) a.rayTracing.value = false; if (off.Contains("shadow")) Rig.Sun.GetComponent<HDAdditionalLightData>().useRayTracedShadows = false; if (off.Contains("fog") && v.TryGet(out Fog f)) f.enableVolumetricFog.value = false; if (off.Contains("cloud") && v.TryGet(out VolumetricClouds c)) c.enable.value = false; if (off.Contains("lamps")) foreach (var l in SectorRig.NightLights) l.shadows = LightShadows.None;
        }
        /// <summary>A test or picture run: labeled on screen, and it never takes the mouse.</summary>
        public bool Testing => Shots != null || menuTest; bool menuTest;
        /// <summary>Where the picture sits in the window, in pixels from the top left. Bars fill the rest when the shapes differ. Clicks use the same rectangle.</summary>
        public Rect PictureRect { get { float k = Mathf.Min(Screen.width / (float)Final.width, Screen.height / (float)Final.height), w = Final.width * k, h = Final.height * k; return new Rect((Screen.width - w) * .5f, (Screen.height - h) * .5f, w, h); } }
        void OnGUI() { if (Event.current.type != EventType.Repaint || Final == null) return; GL.Clear(true, true, Color.black); GUI.DrawTexture(PictureRect, Final, ScaleMode.StretchToFill, false); if (Testing) { var st = new GUIStyle(GUI.skin.box) { fontSize = Mathf.Max(14, Screen.height / 16), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold }; st.normal.textColor = new Color(1f, .85f, .2f); GUI.Box(new Rect(0, 0, Screen.width, Screen.height * .16f), "AUTOMATIC TEST - closes by itself", st); } if (error != null) GUI.Label(new Rect(40, 40, 900, 60), error); }

        void OnSector(SectorId s) { foreach (var a in Avatars.Values) Destroy(a.gameObject); Avatars.Clear(); foreach (var b in Boats.Values) Destroy(b.gameObject); Boats.Clear(); foreach (var f in Fish.Values) Destroy(f.gameObject); Fish.Clear(); if (bench) CloseBench(); Player.ResetTo(s); if ((hasScene || moving) && wanted == s) return; wanted = s; loading = true; arrived = false; Fade = 0; if (!moving) StartCoroutine(Move()); }
        /// <summary>Changes the place behind the black screen. The old one goes first, with its models and pictures, and only then the new one comes: together they would not fit into the memory of the graphics card.</summary>
        System.Collections.IEnumerator Move()
        {
            moving = true; SectorId s; do
            {
                s = wanted; float began = Time.realtimeSinceStartup; if (hasScene) { hasScene = false; sectorRoot = null; var old = SceneManager.GetActiveScene(); SceneManager.SetActiveScene(SceneManager.CreateScene("Between places " + between++)); yield return SceneManager.UnloadSceneAsync(old); }
                PlaceModels.Engine = Net.Profile.Engine; Assets.Leave(s); yield return null; yield return Resources.UnloadUnusedAssets(); yield return Assets.Stock(s); if (s != wanted) continue;
                var load = SceneManager.LoadSceneAsync(SectorInfo.Scenes[(int)s], LoadSceneMode.Single); if (load == null) { error = $"Scene {SectorInfo.Scenes[(int)s]} is not in the build."; break; } yield return load; hasScene = true; Debug.Log($"[LVN] at {s} after {Time.realtimeSinceStartup - began:0.0} s");
            } while (s != wanted); moving = false; arrived = true;
        }

        readonly FrameTiming[] ft = new FrameTiming[1]; public float CpuMs, GpuMs, RenderMs;
        void Timing() { FrameTimingManager.CaptureFrameTimings(); if (FrameTimingManager.GetLatestTimings(1, ft) == 0) return; CpuMs = Mathf.Lerp(CpuMs, (float)ft[0].cpuMainThreadFrameTime, .05f); RenderMs = Mathf.Lerp(RenderMs, (float)ft[0].cpuRenderThreadFrameTime, .05f); GpuMs = Mathf.Lerp(GpuMs, (float)ft[0].gpuFrameTime, .05f); }

        void OnEvent(uint id, SessionEvent e)
        {
            if (!Net.Players.TryGetValue(id, out var t)) return; bool me = id == Net.Id; var p = t.B; float v = me ? 1 : .6f; Vector3 at = p.Lure;
            switch (e)
            {
                case SessionEvent.CastReleased: Audio.At("RodWhoosh", p.Pos + Vector3.up, v); if (me) Audio.Ui("LineOut", .5f); break;
                case SessionEvent.Splash: Audio.At("Plop" + UnityEngine.Random.Range(0, 3), at, v); Ripples?.Splash(at, .16f, .075f, .5f); Fx.Spray(at + Vector3.up * .03f, Vector3.up * 1.7f, 26, .05f, .45f); break;
                case SessionEvent.Bite: Audio.At("Plop1", at, v); Ripples?.Splash(at, .13f, -.05f, .3f); if (me) { Audio.Ui("BaitTick", .9f); Hud.Note("BITE! Strike with the right mouse button", 1.2f); } break;
                case SessionEvent.HookedUp: Audio.At("Splash1", at, v); Ripples?.Splash(at, .4f, .11f, 1); if (me) Hud.Note("Fish on!", 2); break;
                case SessionEvent.MissedStrike: if (me) Hud.Note("Missed it", 1.6f); break;
                case SessionEvent.HookThrown: if (me) Hud.Note("The fish threw the hook. Keep the line tight.", 3); break;
                case SessionEvent.LineSnapped: Audio.At("LineSnap", p.Pos + Vector3.up, v); if (me) Hud.Note("The line snapped. This fish will remember your lure.", 4); break;
                case SessionEvent.Landed: Audio.At("Splash2", at, v); Ripples?.Splash(at, .5f, .13f, 1); if (me) Audio.Ui("Trophy", .7f); break;
                case SessionEvent.Hung: if (me) { Audio.Ui("BaitTick", .6f); Hud.Note("Hung up on the wreck. Pump the rod with the right mouse button to shake it loose, or pull hard and risk the rig.", 5); } break;
                case SessionEvent.Jigged: if (me) Player.Flick(); break;
                case SessionEvent.Nibble: if (me) { Audio.Ui("BaitTick", .35f); Hud.Note("Tap, tap: something is mouthing the bait", 1.2f); } break;
                case SessionEvent.LineReset: if (me) Hud.Note("Line reset", 1.4f); break;
                case SessionEvent.Freed: if (me) Hud.Note("It came free.", 2); break;
                case SessionEvent.RigLost: Audio.At("LineSnap", p.Pos + Vector3.up, v); if (me) Hud.Note("The line parted and the wreck kept your rig.", 4); break;
                case SessionEvent.Snagged: if (me) Hud.Note("Snagged. The line is worn.", 2.5f); break;
            }
        }

        void Update()
        {
            if (Dedicated) return; TestWindow.Tick(); Timing(); float dt = Mathf.Min(Time.deltaTime, .1f); if (Shots != null) Shots.Tick(); if (Realm != null) Realm.Update(Time.deltaTime, !Loading && !bench && benchOp == null && !Hud.ModalOpen); else Net.Update(Time.deltaTime); if (Net.Error != null && error == null) { error = Net.Error; Debug.LogError("[LVN] " + error); } if (Shots == null && Screen.width >= 320 && (Screen.width != Final.width || Screen.height != Final.height) && Arg("-rw") is null or "") Targets(Screen.width, Screen.height);
            if (loading) { if (arrived && !moving && Rig != null) { arrived = false; loading = false; sectorRoot = Rig.gameObject; Ripples = null; if (Rig.Water != null) { Ripples = new GameObject("Ripples").AddComponent<RippleField>(); Ripples.transform.SetParent(Rig.transform, false); Ripples.Size = SectorInfo.IsSea(Rig.Sector) ? 60 : 30; Ripples.Init(Assets, Rig.Water); } WetSurfaces.Prepare(Rig.gameObject); RtSwitches(); warmup = RayWarmup.Begin(this); if (!told) { told = true; Debug.Log($"[LVN] {Final.width}x{Final.height}, DLSS available {HDDynamicResolutionPlatformCapabilities.DLSSDetected}, on {CamData.allowDynamicResolution}, volume {AudioListener.volume:0.00}"); } } else return; }
            if (!Net.Ready || !hasScene) return; Fade = Loading ? 0 : Mathf.MoveTowards(Fade, 1, dt * 1.2f); double rt = Net.RenderTime; var w = Net.World; Vector3 wind = w.Weather.WindVector; RodView.Tide = WorldClock.TideAt(w.Sector, w.ClockSeconds); var bed = Bed(w.Sector); Func<float, float, float> bedF = bed != null ? bed.HeightAt : null;
            if (Rig != null) { Shots?.OverrideWorld(ref w); Rig.Apply(w, rt, Cam.transform.position, dt); WetSurfaces.Set(Mathf.Max(w.Weather.Rain, w.Sector is SectorId.NordicFjord ? 1 : w.Sector == SectorId.TimberlineMarina ? .7f : 0)); }
            if (Rig != null) foreach (var (id, t) in Net.Boats) { if (!Boats.TryGetValue(id, out var v)) { var go = Assets.Spawn(id == 0 || id >= ServerBoat.FirstExtra ? "BoatPlayer" : id % 2 == 0 ? "Pilothouse" : "CenterConsoleRigged", actors); v = go.AddComponent<BoatView>(); v.Id = id; Boats[id] = v; } v.Engines(Assets, t.B.Engine); float k = t.Blend(rt); v.Tick(Vector3.LerpUnclamped(t.A.Pos, t.B.Pos, k), Quaternion.SlerpUnclamped(t.A.Rot, t.B.Rot, k), t.B.Speed, Rig, Fx, dt); v.ShowAnchor(Assets, t.B.Anchor, Vector3.LerpUnclamped(t.A.AnchorAt, t.B.AnchorAt, t.A.Anchor == AnchorState.Up ? 1 : k), bedF); }
            ReefPlay.Begin(this, ref reef); Player.Tick(dt, bed, bedF); if (reef is { On: true }) { reef.Tick(dt); if (Net.Players.TryGetValue(Net.Id, out var mine)) Player.DrawReefRod(dt, mine.B); } Corner.Tick(dt); if (Rig != null) { TickRopes(); TickAvatars(rt, wind, bedF, dt); TickFish(rt, dt); }
            if (Ripples != null) { Vector3 c = Player.LureCam || Net.Self.LureWet && Vector3.Distance(Net.Self.Lure, Player.Pos) < 26 ? Vector3.Lerp(Net.Self.Lure, Player.Pos, Player.LureCam ? 0 : .35f) : Player.Pos + Player.Flat * 6; if (Shots != null) c = Shots.RippleCentre(c); if (Net.Self.LureWet && Net.Self.LureSpeed > .15f && Net.Self.LineDepth < .7f) Ripples.Splash(Net.Self.Lure, .07f, .006f, .03f); Ripples.Tick(c, dt); }
            bool under = Rig != null && Rig.Underwater > .5f; Fx.Tick(w, Cam.transform.position, Cam.transform.forward, under, dt); LensRain = Mathf.MoveTowards(LensRain, under || bench ? 0 : w.Weather.Rain * (Cam.transform.forward.y > -.4f ? .85f : .4f), dt); { bool sim = reef is { On: true }; var heard = Net.Self; if (sim) heard.DragSlip = 0; Audio.Tick(w, heard, under, bench, Player.Reeling && !sim, dt); /* the simulation makes its own sound of drag and reel */ }
            Stereo.Tick(under, bench, dt);
            sonarTimer -= dt; if (sonarTimer < 0 && Server != null | Net.Fish.Count > 0) { sonarTimer = .1f; sonarAt = Net.Self.LureWet ? Net.Self.Lure : Player.Pos + Player.Flat * 14; sonarHead = Vector3.Cross(Vector3.up, Player.Flat); echoes.Clear(); foreach (var t in Net.Fish.Values) { var f = t.B; Vector3 d = f.Pos - sonarAt; float al = Vector3.Dot(d, sonarHead); if (Mathf.Abs(al) < 24 && Mathf.Abs(Vector3.Dot(d, Player.Flat)) < 14) { Vector3 v = t.B.Pos - t.A.Pos; echoes.Add(new SonarEcho { Along = al, Depth = -f.Pos.y, Length = Core.Species.Get(f.Species).LengthFor(f.Kg), Species = f.Species, FacingRight = Vector3.Dot(v, sonarHead) >= 0 }); } } }
            Hud.Tick(Net, Player.Pos, Cam.transform.eulerAngles.y, bed, echoes, sonarAt, sonarHead, dt); fpsN++; fpsT += Time.unscaledDeltaTime; if (logFps != null && hasScene && !loading) frameMs.Add(Time.unscaledDeltaTime * 1000); if (fpsT > .5f) { Fps = fpsN / fpsT; fpsN = 0; fpsT = 0; }
        }

        void TickAvatars(double rt, Vector3 wind, Func<float, float, float> bedF, float dt)
        {
            List<uint> dead = null; foreach (var id in Avatars.Keys) if (!Net.Players.ContainsKey(id)) (dead ??= new()).Add(id); if (dead != null) foreach (var id in dead) { Destroy(Avatars[id].gameObject); Avatars.Remove(id); }
            foreach (var (id, t) in Net.Players)
            {
                if (!Avatars.TryGetValue(id, out var a)) Avatars[id] = a = AvatarView.Create(Assets, actors, t.B.Palette, Net.World.Sector == SectorId.NordicFjord, id == Net.Id); bool me = id == Net.Id; a.gameObject.SetActive(!me || Player.ThirdPerson); if (me && !Player.ThirdPerson) continue; float k = t.Blend(rt); var p = t.B; Vector3 pos = Vector3.LerpUnclamped(t.A.Pos, p.Pos, k); Quaternion rot = Quaternion.Euler(0, Mathf.LerpAngle(t.A.Yaw, p.Yaw, k), 0); bool boat = p.Boat >= 0 && Boats.ContainsKey((ushort)p.Boat); if (boat) pos = Boats[(ushort)p.Boat].transform.TransformPoint(p.DeckPos);
                float sp = (float)((boat ? p.DeckPos - t.A.DeckPos : p.Pos - t.A.Pos).magnitude / Math.Max(.01, t.Tb - t.Ta)); a.HasRod = true; a.Pose = null; if (p.State == AnglerState.Idle && Net.World.Sector == SectorId.TimberlineMarina && !me) { if (Vector3.Distance(p.Pos, WorldLayout.WeighIn.Pos) < 1.7f) { a.HasRod = false; a.Pose = "work"; } else foreach (var s in WorldLayout.Social) if (Vector3.Distance(p.Pos, s.Pos) < .4f) { a.HasRod = false; a.Pose = "talk"; } }
                a.Tick(p, pos, rot, sp, Vector3.LerpUnclamped(t.A.Lure, p.Lure, k), wind, Cam.transform.position, Rig, boat, boat ? Boats[(ushort)p.Boat].transform.rotation * Quaternion.Euler(0, -Boats[(ushort)p.Boat].transform.eulerAngles.y, 0) : Quaternion.identity, dt, bedF);
            }
        }

        void TickFish(double rt, float dt)
        {
            List<uint> dead = null; foreach (var id in Fish.Keys) if (!Net.Fish.ContainsKey(id)) (dead ??= new()).Add(id); if (dead != null) foreach (var id in dead) { Destroy(Fish[id].gameObject); Fish.Remove(id); } remoteSplash -= dt;
            foreach (var (id, t) in Net.Fish)
            {
                if (reef != null && reef.Replaces(t.B)) { if (Fish.Remove(id, out var old)) Destroy(old.gameObject); continue; }
                if (!Fish.TryGetValue(id, out var v)) Fish[id] = v = FishView.Create(Assets, t.B.Species, t.B.Kg, actors); float k = t.Blend(rt); Vector3 p = Vector3.LerpUnclamped(t.A.Pos, t.B.Pos, k); v.transform.SetPositionAndRotation(p, Quaternion.Euler(Mathf.LerpAngle(t.A.Pitch, t.B.Pitch, k), Mathf.LerpAngle(t.A.Yaw, t.B.Yaw, k), 0)); float turn = Mathf.Repeat(t.B.TailPhase - t.A.TailPhase, 6.2831853f); if (turn > 5.5f) turn = 0; v.Phase = t.A.TailPhase + turn * k; bool hooked = t.B.Mode == FishMode.Hooked; float sp = (float)((t.B.Pos - t.A.Pos).magnitude / Math.Max(.01, t.Tb - t.Ta)); float ease = 1 - Mathf.Exp(-dt * 7), effort = hooked ? turn / (float)Math.Max(.01, t.Tb - t.Ta) / 19.5f : sp / 2.2f; v.Speed = Mathf.Lerp(v.Speed, effort, ease); v.Sense = SenseOf(t.B, Net.World); v.Sense.TurnAhead = Mathf.DeltaAngle(v.transform.eulerAngles.y, t.B.Yaw); v.Bend = Mathf.Lerp(v.Bend, Mathf.Clamp(Mathf.DeltaAngle(t.A.Yaw, t.B.Yaw) / (float)Math.Max(.01, t.Tb - t.Ta) * .1f, -14, 14), ease); bool held = t.B.Mode == FishMode.Hooked && Net.Self.Fish == id && Net.Self.State == AnglerState.TrophyReveal; v.gameObject.SetActive(!held);
                if (t.B.Mode == FishMode.Hooked && p.y > -.55f && sp > .7f && remoteSplash < 0 && Ripples != null) { remoteSplash = .09f; Ripples.Splash(p, .22f, .05f, .7f); Fx.Spray(new Vector3(p.x, .05f, p.z), Vector3.up * (1.2f + sp * .5f), 9, .12f, .7f); if (UnityEngine.Random.value < .12f) Audio.At("Splash" + UnityEngine.Random.Range(0, 3), p, .8f); }
            }
        }

        // ---- Workbench: a cabin scene loaded next to the sector, with the sector switched off while it is open.
        /// <summary>
        /// The bench is a scene of its own and takes a moment to load. bench is what the player wants, cabin is what is there, and Settle brings the
        /// two together after every key press and every finished load, so quick taps can never leave it half open.
        /// </summary>
        public void OpenBench() { if (bench || loading) return; bench = true; Fade = 0; SettleBench(); }
        public void CloseBench() { if (!bench) return; bench = false; Hud.ShowBench(false, default); Fade = 0; SettleBench(); }
        AsyncOperation benchOp;
        void SettleBench()
        {
            if (benchOp != null) return;
            if (bench && cabin == null) { benchOp = SceneManager.LoadSceneAsync("TackleCabin", LoadSceneMode.Additive); benchOp.completed += _ => { benchOp = null; cabin = CabinRig.Active; if (bench) ShowCabin(); SettleBench(); }; }
            else if (!bench && cabin != null) { cabin = null; if (sectorRoot != null) sectorRoot.SetActive(true); actors.gameObject.SetActive(true); Player.gameObject.SetActive(true); benchOp = SceneManager.UnloadSceneAsync("TackleCabin"); if (benchOp != null) benchOp.completed += _ => { benchOp = null; SettleBench(); }; }
        }
        void ShowCabin() { if (sectorRoot != null) sectorRoot.SetActive(false); actors.gameObject.SetActive(false); Player.gameObject.SetActive(false); cabin.Enter(this); Hud.ShowBench(true, Net.Profile.Gear); BenchChanged(); }
        public void BenchChanged() { if (cabin != null) cabin.Show(Hud.BenchChoice); }
        /// <summary>What New Jersey's limits say about a fish that this player holds. Always Keep away from the reef, or with the limits switched off.</summary>
        public CatchVerdict MayKeep(SpeciesId s, float kg) => Net.Profile.Judge(s, Core.Species.Get(s).LengthFor(kg), Net.World.Sector, Net.World.ClockSeconds);
        /// <summary>Keeps or releases the fish of the catch screen. False when it may not be kept: then it stays in hand, and the screen says why.</summary>
        public bool Resolve(bool keep)
        {
            FishState? held = reef?.Caught; if (held == null && Net.Fish.TryGetValue(Net.Self.Fish, out var t)) held = t.B; if (keep && held is { } f) { var v = MayKeep(f.Species, f.Kg); if (v != CatchVerdict.Keep) { Hud.Note(JerseyLimits.Why(v, f.Species, Core.Species.Get(f.Species).LengthFor(f.Kg)) + " Let it go with [L].", 4); return false; } }
            if (reef == null || !reef.Resolve(keep)) Net.Resolve(keep); return true;
        }
        ReefPlay reef; /// <summary>The new fishing of the Jersey reef, or null away from it.</summary>
        public ReefPlay Reef => reef;
        public void ToggleRt() { var v = Rig.Global.profile; bool on = false; if (v.TryGet(out ScreenSpaceReflection r)) { on = r.tracing.value == RayCastingMode.RayMarching; r.tracing.value = on ? RayCastingMode.RayTracing : RayCastingMode.RayMarching; } if (v.TryGet(out GlobalIllumination g)) g.tracing.value = on ? RayCastingMode.RayTracing : RayCastingMode.RayMarching; Hud.Note("Hardware ray tracing " + (on ? "on" : "off")); }
        public void ToggleDlss() { CamData.allowDynamicResolution = !CamData.allowDynamicResolution; Hud.Note("DLSS " + (CamData.allowDynamicResolution ? "on" : "off")); }
        public void Quit() => Application.Quit();
        void OnDestroy()
        {
            if (Instance != this) return; RenderPipelineManager.endContextRendering -= Compose; reef?.Dispose(); reef = null; if (Realm != null) Realm.Dispose(); else { Net?.Dispose(); Server?.Dispose(); }
            if (logFps != null && frameMs.Count > 60) { frameMs.RemoveRange(0, 30); frameMs.Sort(); float sum = 0; foreach (var f in frameMs) sum += f; File.AppendAllText(logFps, $"{wanted} {Final.width}x{Final.height} dlss={CamData.allowDynamicResolution} frames={frameMs.Count} avg={1000 * frameMs.Count / sum:0.0}fps median={1000 / frameMs[frameMs.Count / 2]:0.0}fps low1={1000 / frameMs[(int)(frameMs.Count * .99f)]:0.0}fps\n"); }
        }
    }

    /// <summary>Darkens and smooths wood, stone, gelcoat and oilskin as they get wet.</summary>
    public static class WetSurfaces
    {
        static readonly string[] Names = { "M_DockPlank", "M_DeckPlank", "M_DeckRail", "M_DockPost", "M_WetTable", "M_Granite", "M_GraniteMossy", "M_Shingle", "M_OilskinYellow", "M_DeckNonskid", "M_GelcoatGrey", "M_GelcoatDeck", "M_VinylGrey" }; static readonly List<(Material m, Color c, float lo, float hi)> live = new(); static float now = -1;
        public static void Prepare(GameObject root) { foreach (var x in live) if (x.m != null) UnityEngine.Object.Destroy(x.m); live.Clear(); now = -1; var map = new Dictionary<Material, Material>(); foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) { var s = r.sharedMaterials; bool ch = false; for (int i = 0; i < s.Length; i++) { if (s[i] == null || Array.IndexOf(Names, s[i].name) < 0) continue; if (!map.TryGetValue(s[i], out var c)) { map[s[i]] = c = new Material(s[i]); live.Add((c, c.GetColor("_BaseColor"), c.GetFloat("_SmoothnessRemapMin"), c.GetFloat("_SmoothnessRemapMax"))); } s[i] = c; ch = true; } if (ch) r.sharedMaterials = s; } }
        public static void Set(float wet) { if (Mathf.Abs(wet - now) < .02f) return; now = wet; foreach (var (m, c, lo, hi) in live) { m.SetColor("_BaseColor", new Color(c.r * Mathf.Lerp(1, .66f, wet), c.g * Mathf.Lerp(1, .66f, wet), c.b * Mathf.Lerp(1, .68f, wet), c.a)); m.SetFloat("_SmoothnessRemapMin", Mathf.Lerp(lo, Mathf.Max(lo, .34f), wet)); m.SetFloat("_SmoothnessRemapMax", Mathf.Lerp(hi, 1f, wet)); } }
    }
}
