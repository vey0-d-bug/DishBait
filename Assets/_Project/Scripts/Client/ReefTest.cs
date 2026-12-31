using System.Collections;
using System.Collections.Generic;
using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.FishSim;
using Leviathan.Landing;
using Leviathan.Tackle;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Leviathan.Client
{
    /// <summary>-reeftest: one trip with the new fishing of the Jersey reef, played with real key presses: drop, bite, fight, net, catch. It checks each step, takes pictures and measures what the parts cost.</summary>
    public sealed class ReefTest : MonoBehaviour
    {
        App app; string dir; Keyboard kb; Mouse ms; int passed, failed; readonly HashSet<Key> down = new(); bool left, right; PlayerRig P => app.Player; ReefPlay R => app.Reef; TackleSim Rod => R.Rod;
        public void Begin(App a, string shots) { app = a; dir = shots; StartCoroutine(Run()); }
        void Check(string what, bool ok) { if (ok) passed++; else failed++; Debug.Log($"[LVN] reef {(ok ? "PASS" : "FAIL")}: {what}"); }
        void Hold(Key k, bool on) { if (on ? !down.Add(k) : !down.Remove(k)) return; var s = new KeyboardState(); foreach (var d in down) s.Set(d, true); InputSystem.QueueStateEvent(kb, s); }
        IEnumerator Tap(Key k) { Hold(k, true); yield return new WaitForSecondsRealtime(.07f); Hold(k, false); yield return null; yield return null; }
        void Hands(bool l, bool r, Vector2 move = default) { if (l == left && r == right && move == default) return; left = l; right = r; var s = new MouseState { delta = move }; if (l) s = s.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left); if (r) s = s.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right); InputSystem.QueueStateEvent(ms, s); }
        IEnumerator Picture(string n) { yield return new WaitForEndOfFrame(); var old = RenderTexture.active; RenderTexture.active = app.Final; var t = new Texture2D(app.Final.width, app.Final.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); t.Apply(); RenderTexture.active = old; System.IO.Directory.CreateDirectory(dir); System.IO.File.WriteAllBytes($"{dir}/{n}.png", t.EncodeToPNG()); Destroy(t); }
        static IEnumerator Until(System.Func<bool> f, float sec) { float end = Time.unscaledTime + sec; while (!f() && Time.unscaledTime < end) yield return null; }
        float frame; IEnumerator Frames(string what, float sec) { yield return new WaitForSecondsRealtime(1.5f); int n = 0; float t = 0, slowest = 0; while (t < sec) { yield return null; t += Time.unscaledDeltaTime; n++; slowest = Mathf.Max(slowest, Time.unscaledDeltaTime); } frame = t * 1000 / n; Debug.Log($"[LVN] reef frames, {what}: {frame:0.0} ms, {n / t:0} fps, slowest {slowest * 1000:0} ms, graphics card {app.GpuMs:0.0} ms"); }

        /// <summary>-armlook name: photographs the player's arms in every position.</summary>
        IEnumerator Arms(string n)
        {
            app.HudOn = false; P.Yaw = P.Heading = P.Boat.transform.eulerAngles.y + 90; P.Pitch = 8;
            yield return new WaitForSecondsRealtime(1.2f); yield return Picture(n + "_1rest"); Hands(false, true); yield return new WaitForSecondsRealtime(1.4f); yield return Picture(n + "_2raised"); Hands(false, false); Hold(Key.LeftCtrl, true); yield return new WaitForSecondsRealtime(1.4f); yield return Picture(n + "_3lowered"); Hold(Key.LeftCtrl, false); P.Pitch = 38; yield return new WaitForSecondsRealtime(1.2f); yield return Picture(n + "_4down"); P.Pitch = 24;
            Hands(true, false); yield return new WaitForSecondsRealtime(.06f); Hands(false, false); yield return Picture(n + "_4lever"); yield return new WaitForSecondsRealtime(1); yield return Picture(n + "_4drop"); yield return new WaitForSecondsRealtime(2); Hands(true, false); yield return new WaitForSecondsRealtime(.35f); yield return Picture(n + "_5reel"); Hands(false, false); yield return Tap(Key.R); yield return new WaitForSecondsRealtime(.2f); yield return Picture(n + "_5star"); Hands(true, false); yield return Until(() => Rod.State == RigState.AtRod, 6); Hands(false, false); Hold(Key.F, true); yield return new WaitForSecondsRealtime(2); yield return Picture(n + "_6net"); Hold(Key.F, false); yield return new WaitForSecondsRealtime(.4f);
            foreach (var (s, kg, name) in new[] { (SpeciesId.SummerFlounder, 1.9f, "_7flounder"), (SpeciesId.BlackSeaBass, 1.3f, "_8bass"), (SpeciesId.SmoothDogfish, 2.4f, "_9dogfish"), (SpeciesId.ClearnoseSkate, 1.5f, "_10skate"), (SpeciesId.Bluefish, 1.8f, "_11bluefish") }) { P.MakeReveal(s, kg); P.Pitch = s is SpeciesId.SummerFlounder or SpeciesId.BlackSeaBass ? 20 : 14; P.HoldReveal = true; yield return new WaitForSecondsRealtime(.8f); yield return Picture(n + name); P.HoldReveal = false; yield return new WaitForSecondsRealtime(.3f); }
            // What the arms cost: the same view with them and without.
            P.Pitch = 20; for (int k = 0; k < 2; k++) foreach (bool show in new[] { true, false }) { foreach (var r in P.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (m != null && (m.name.Contains("ArmSkin") || m.name.Contains("ArmCloth") || m.name.Contains("ArmNail"))) r.forceRenderingOff = !show; yield return Frames(show ? "with the arms" : "without the arms", 5); }
            Debug.Log("[LVN] reef test done: arms"); Application.Quit();
        }

        /// <summary>-fishlook: photographs flounder on the sand from close by, three moments each.</summary>
        Transform watched; Vector3 from; void LateUpdate() { if (watched != null) app.Cam.transform.SetPositionAndRotation(watched.position + from, Quaternion.LookRotation(-from)); }
        IEnumerator FishLook()
        {
            app.HudOn = false; Hands(true, false); yield return new WaitForSecondsRealtime(.2f); Hands(false, false); yield return Until(() => Rod.Bait.y < -12, 30); int n = 0; float end = Time.time + 90; var seen = new System.Collections.Generic.HashSet<FishView>();
            while (n < 5 && Time.time < end)
            {
                yield return new WaitForSecondsRealtime(1); foreach (var f in FindObjectsByType<FishView>(FindObjectsSortMode.None)) if (f.Species == SpeciesId.SummerFlounder && f.transform.position.y < -8 && seen.Add(f)) { watched = f.transform; break; }
                if (watched == null) continue; from = watched.rotation * new Vector3(.75f, 0, .35f) + Vector3.up * .55f; yield return new WaitForSecondsRealtime(1.2f); for (int k = 0; k < 3 && watched != null; k++) { yield return Picture($"flounder{n}_{k}"); yield return new WaitForSecondsRealtime(.35f); } if (n == 0 && watched != null) { float L = watched.localScale.x; var head = new GameObject("Flounder eyes").transform; head.SetParent(watched, false); head.localPosition = new Vector3(.028f, .028f, .398f); watched = head; from = head.rotation * new Vector3(.10f, .34f, .14f) * L; yield return new WaitForSecondsRealtime(.6f); yield return Picture("flounder_eyes"); } n++; watched = null;
            }
            foreach (var (s, kg) in new[] { (SpeciesId.SmoothDogfish, 2.4f), (SpeciesId.ClearnoseSkate, 1.5f), (SpeciesId.Bluefish, 1.8f), (SpeciesId.BlackSeaBass, .9f) })
            {   // one of each beside the bait, looked at from the side and from above
                float3 b = Rod.Bait; R.Sim.Fish.Add(FishSpecies.Get((ushort)s), kg, new float3(b.x + 2, b.y + (s == SpeciesId.Bluefish ? 2.5f : .3f), b.z), (uint)(300 + (int)s)); FishView v = null; float near = 1e9f; yield return new WaitForSecondsRealtime(1);
                foreach (var f in FindObjectsByType<FishView>(FindObjectsSortMode.None)) if (f.Species == s && (f.transform.position - (Vector3)b).sqrMagnitude < near) { near = (f.transform.position - (Vector3)b).sqrMagnitude; v = f; } if (v == null) { Debug.Log("[LVN] reef FAIL: no " + s + " to look at"); continue; }
                watched = v.transform; float L = v.transform.localScale.x; for (int k = 0; k < 6 && watched != null; k++) { from = watched.rotation * (k % 3 == 0 ? new Vector3(1.35f, .15f, .15f) : k % 3 == 1 ? new Vector3(.8f, .9f, .3f) : new Vector3(.45f, .12f, .95f)) * L; yield return new WaitForSecondsRealtime(.6f); if (watched != null) yield return Picture($"fish_{s}_{k}"); } watched = null;
            }
            // The new baits on their jighead, held over the sand beside the rig and seen from close by.
            foreach (var (soft, natural, colour, name) in new[] { (2, 0, 1, "mullet5"), (1, 0, 2, "mullet4"), (0, 1, 0, "squid"), (2, 1, 0, "mullet5_squid") })
            {
                Vector3 b = Rod.Bait; var o = new GameObject("Bait on show").transform; o.position = b + new Vector3(.6f, .35f, .6f); var jig = app.Assets.Spawn("LureJighead", o).transform; jig.SetPositionAndRotation(o.position, Quaternion.identity); Vector3 front = o.position + new Vector3(0, -.012f, -.012f), bend = o.position + new Vector3(0, -.012f, -.049f);
                if (soft > 0) BaitView.Spawn(app.Assets, TackleCatalog.SoftBaits[soft], TackleCatalog.BaitTints[colour], o).Pose(front, Vector3.back, Vector3.up, new Vector3(0, -.25f, -1).normalized, 1.2f, .5f); if (natural > 0) BaitView.Spawn(app.Assets, TackleCatalog.NaturalBaits[natural], null, o).Pose(bend, new Vector3(0, -.3f, -1).normalized, Vector3.up, new Vector3(0, -.3f, -1).normalized, .8f, .5f);
                watched = o; from = new Vector3(.24f, .10f, -.02f); yield return new WaitForSecondsRealtime(1.2f); yield return Picture("bait_" + name); watched = null; Destroy(o.gameObject);
            }
            Debug.Log($"[LVN] reef test done: {n} flounder"); Application.Quit();
        }

        /// <summary>-boatlook: photographs the player's boat from outside and from the wheel, there also straight through the windshield. All places in the boat's own measures.</summary>
        IEnumerator BoatLook()
        {
            app.HudOn = false; var boat = P.Boat.transform; var target = new GameObject("Boat picture target").transform; target.SetParent(boat, false);
            foreach (var (name, eye, at) in new[] { ("quarter", new Vector3(6.5f, 3.2f, -9.5f), new Vector3(0, .9f, -1)), ("side", new Vector3(11, 1.6f, 0), new Vector3(0, .9f, 0)), ("bow", new Vector3(3.6f, 1.0f, 8.0f), new Vector3(0, .5f, 3.4f)), ("stem", new Vector3(1.7f, .7f, 5.4f), new Vector3(0, .15f, 3.7f)), ("engines", new Vector3(2.0f, 1.8f, -8.0f), new Vector3(0, .5f, -5.6f)), ("deck", new Vector3(.2f, 2.5f, -4.4f), new Vector3(0, 1.3f, 0)), ("wheel", new Vector3(.17f, 2.28f, -1.05f), new Vector3(0, 1.35f, -.1f)), ("windshield", new Vector3(.0f, 2.05f, -.80f), new Vector3(0, 1.85f, 4)), ("far", new Vector3(30, 5, -30), new Vector3(0, .8f, 0)), ("along", new Vector3(2.1f, 1.1f, -7.2f), new Vector3(1.2f, .8f, 0)), ("along_far", new Vector3(9, 2.2f, -34), new Vector3(1.2f, .8f, 0)) })
            {
                if (name == "along") { app.Net.Director(0, 17.2f); yield return new WaitForSecondsRealtime(4); } // low sun, about nine degrees up, shows lines and seams in the hull
                target.localPosition = at; for (float t = 0; t < 1.4f; t += Time.deltaTime) { from = boat.TransformVector(eye - at); watched = target; yield return null; } from = boat.TransformVector(eye - at); yield return Picture("boat_" + name);
            }
            watched = null; Debug.Log("[LVN] reef test done: the boat"); Application.Quit();
        }
        /// <summary>A quick series of pictures. They are kept in memory and saved at the end: saving each at once would hold up the very movement that is being filmed.</summary>
        IEnumerator Film(string n, int count, float every)
        {
            var kept = new List<Texture2D>(); for (int i = 0; i < count; i++)
            {
                float next = Time.time + every; yield return new WaitForEndOfFrame(); var old = RenderTexture.active; var small = RenderTexture.GetTemporary(1280, 720, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); Graphics.Blit(app.Final, small); RenderTexture.active = small;
                var t = new Texture2D(1280, 720, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); RenderTexture.active = old; RenderTexture.ReleaseTemporary(small); kept.Add(t); while (Time.time < next) yield return null;
            }
            System.IO.Directory.CreateDirectory(dir); for (int i = 0; i < kept.Count; i++) { System.IO.File.WriteAllBytes($"{dir}/{n}_{i:00}.png", kept[i].EncodeToPNG()); Destroy(kept[i]); yield return null; }
        }
        /// <summary>-swimlook: films flounder that cross the sand, one that crawls, and one that is startled by a bang beside it.</summary>
        IEnumerator SwimLook()
        {
            app.HudOn = false; Hands(true, false); Hands(false, false); yield return new WaitForSecondsRealtime(3); Hands(true, false); Hands(false, false); yield return Until(() => Rod.OnBottom, 40); int k = 0; Vector3 bait = Rod.Bait; FishAgentState Find(uint id) { for (int i = 0; i < k; i++) if (agents[i].FishId == id) return agents[i]; return default; }
            for (int i = 0; i < 5; i++) R.Sim.Fish.Add(FishSpecies.SummerFlounder, 1 + .3f * i, new float3(bait.x + 3 * Mathf.Cos(i * 1.26f), bait.y, bait.z + 3 * Mathf.Sin(i * 1.26f)), (uint)(7000 + i));
            FishView Near(System.Func<FishAgentState, float> score, out FishAgentState who)
            {
                k = R.Sim.Fish.CopyAgents(agents); float best = 0; who = default; FishView v = null; foreach (var f in FindObjectsByType<FishView>(FindObjectsSortMode.None)) if (f.Species == SpeciesId.SummerFlounder && f.transform.position.y < -8) for (int i = 0; i < k; i++) if (((Vector3)agents[i].Position - f.transform.position).sqrMagnitude < .04f) { float s = score(agents[i]); if (s > best) { best = s; who = agents[i]; v = f; } } return v;
            }
            for (int take = 0; take < 2; take++)
            {   // the fastest one, then one that only just moves
                float low = take == 0 ? .25f : .03f, high = take == 0 ? 9 : .2f, end = Time.time + 45; FishView v = null; FishAgentState a = default; while (v == null && Time.time < end) { v = Near(x => { float s = math.length(x.Velocity); return s > low && s < high ? s : 0; }, out a); yield return null; }
                if (v == null) { Debug.Log($"[LVN] reef: no flounder at {low} to {high} m/s to film"); continue; } watched = v.transform; from = watched.right * .75f + Vector3.up * .5f; Debug.Log($"[LVN] reef: filming flounder {a.FishId}, {a.Activity}, {math.length(a.Velocity):0.00} m/s"); yield return Film(take == 0 ? "swim" : "crawl", 16, .1f); watched = null;
            }
            {
                FishView v = null; FishAgentState a = default; float end = Time.time + 30; while (v == null && Time.time < end) { v = Near(x => math.length(x.Velocity) < .02f ? 1 : 0, out a); yield return null; }
                if (v != null)
                {
                    watched = null; Vector3 at = v.transform.position; var eye = new GameObject("Bang camera").transform; eye.position = at; watched = eye; from = v.transform.right * .9f + Vector3.up * .55f; yield return new WaitForSecondsRealtime(.6f); uint id = a.FishId;
                    ((IElectronicsContext)R.Sim).Sounds.Post(new AcousticImpulseEvent { Time = R.Sim.Time, Origin = a.Position + new float3(1.5f, .5f, 0), FreqHzBand = new float2(30, 400), SplDb = 185, DurationSeconds = .1f }); float t0 = Time.time, fast = 0, low = 9; StartCoroutine(Film("startle", 18, .05f));
                    while (Time.time - t0 < 1.4f) { k = R.Sim.Fish.CopyAgents(agents); fast = Mathf.Max(fast, math.length(Find(id).Velocity)); if (v != null) low = Mathf.Min(low, v.transform.position.y - R.Sim.Sea.Bed.SandAt(v.transform.position.x, v.transform.position.z)); yield return null; }
                    Check($"a bang startles flounder {id}: up to {fast:0.0} m/s, middle never less than {low * 100:0} cm above the sand", fast > .5f && low > -.03f); yield return new WaitForSecondsRealtime(3); watched = null;
                }
            }
            Debug.Log("[LVN] reef test done: swimming"); Application.Quit();
        }

        // One line per bite: who, how long it held the bait, what the line did at the strike, and why it ended.
        long read; readonly FishDiagnosticTrace[] said = new FishDiagnosticTrace[256]; readonly Dictionary<uint, (TraceReason why, double at)> why = new(); uint biter; float since, struckAt, pull, most, held; bool watch, listen; int bite; string kind = "";
        void Update()
        {
            if (!listen || R == null) return; int n; while ((n = ((IFeedbackContext)R.Sim).Trace.Read(ref read, said, out _)) > 0) for (int i = 0; i < n; i++) if (said[i].Reason is not (TraceReason.Detected or TraceReason.BelowThreshold)) why[said[i].FishId] = (said[i].Reason, said[i].Time); if (!watch) return;
            var f = Rod.Fight; bool on = f.Fish.Contact is HookContact.Mouthed or HookContact.Hooked; uint id = on ? f.Fish.FishId : 0; if (biter != 0 && id != biter) End(f.Fish.Contact.ToString());
            if (on && biter == 0) { biter = id; bite++; since = Time.time; struckAt = -1; pull = most = held = 0; kind = "?"; int k = R.Sim.Fish.CopyAgents(agents); for (int i = 0; i < k; i++) if (agents[i].FishId == id) kind = $"{(SpeciesId)agents[i].Species} {agents[i].LengthM * 100:0} cm"; }
            if (biter == 0) return; if (right && struckAt < 0) { struckAt = Time.time; pull = f.Tackle.LineTensionN; } if (struckAt >= 0) most = Mathf.Max(most, f.Tackle.LineTensionN); held = Mathf.Max(held, f.Fish.HookHoldIntegrity); if (f.Fish.Contact == HookContact.Hooked) End("Hooked");
        }
        readonly FishAgentState[] agents = new FishAgentState[2048];
        void End(string how)
        {
            string last = why.TryGetValue(biter, out var w) ? w.why.ToString() : "nothing said"; Debug.Log($"[LVN] reef bite {bite}: fish {biter}, {kind}, {how} after {Time.time - since:0.00} s, struck {(struckAt < 0 ? "never" : $"after {struckAt - since:0.00} s at {pull:0.0} N, most {most:0.0} N")}, hold {held:0.00}, line out {Rod.LineOut:0.0} m, bait at {Rod.Bait.y:0.0} m, last said {last}"); biter = 0; if (how == "Hooked") watch = false;
        }

        IEnumerator Run()
        {
            yield return new WaitUntil(() => app.Net != null); InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; Application.runInBackground = true; foreach (var d in InputSystem.devices.ToArray()) InputSystem.DisableDevice(d); ms = InputSystem.AddDevice<Mouse>("TestMouse"); ms.MakeCurrent(); kb = InputSystem.AddDevice<Keyboard>("TestKeyboard"); kb.MakeCurrent();
            int errors = 0; string first = null; Application.logMessageReceived += (t, _, k) => { if (k is LogType.Exception or LogType.Error or LogType.Assert) { errors++; first ??= t; } }; yield return new WaitUntil(() => app.Net.Ready); if (app.Net.World.Sector != SectorId.JerseyReef) app.Net.Travel(SectorId.JerseyReef); yield return Until(() => app.Net.World.Sector == SectorId.JerseyReef && !app.Loading && app.Rig != null, 60); yield return new WaitForSecondsRealtime(6);
            bool on = R is { On: true }; if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-oldreef") >= 0) { yield return Frames("older fishing, on deck", 12); Debug.Log("[LVN] reef test done: only the frame rate"); Application.Quit(); yield break; }
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-reefperf") >= 0) { yield return new WaitForSecondsRealtime(45); yield return Frames("everybody fishing", 65); Debug.Log("[LVN] reef test done: only the costs"); Application.Quit(); yield break; }
            { var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, "-armlook"); if (i >= 0) { yield return Arms(a[i + 1]); yield break; } }
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-fishlook") >= 0) { yield return FishLook(); yield break; }
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-boatlook") >= 0) { yield return BoatLook(); yield break; }
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-swimlook") >= 0) { yield return SwimLook(); yield break; }
            Check("the new fishing runs", on); if (!on) { Debug.Log($"[LVN] reef test done: {passed} passed, {failed} failed, {errors} errors, {first}"); Application.Quit(); yield break; }
            void Face(float deck) { P.Yaw = P.Heading = P.Boat.transform.eulerAngles.y + deck; } Face(90); P.Pitch = 8; yield return new WaitForSecondsRealtime(1); for (int i = 0; i < 6; i++) { Face(i % 2 == 0 ? -60 : 90); yield return new WaitForSecondsRealtime(.45f); } Check("a quick turn does not fling the rig off", !Rod.SinkerGone && Rod.State == RigState.AtRod); yield return new WaitForSecondsRealtime(1); yield return Picture("reef_rest"); Hands(false, true); yield return new WaitForSecondsRealtime(1); yield return Picture("reef_raised"); float high = P.RodTurn.eulerAngles.x; Hands(false, false); Hold(Key.LeftCtrl, true); yield return new WaitForSecondsRealtime(1); yield return Picture("reef_lowered"); Hold(Key.LeftCtrl, false); float low = P.RodTurn.eulerAngles.x; P.Pitch = 34; yield return new WaitForSecondsRealtime(.6f); yield return Picture("reef_lookdown"); P.Pitch = 8; Check($"the rod goes from {360 - low:0} to {360 - high:0} degrees", 360 - high > 70 && 360 - low < 20);
            yield return Frames("on deck, rig at the rod", 8);
            // Down to the bottom, with a click that begins and ends within one frame, as when the PC stalls.
            Hands(true, false); Hands(false, false); float t0 = Time.time; yield return new WaitForSecondsRealtime(3); Hands(true, false); Hands(false, false); /* slows the drop once, or the spool can tangle */ yield return Until(() => Rod.OnBottom, 40); Check($"the rig is on the bottom at {-Rod.Sinker.y * 3.281f:0} ft after {Time.time - t0:0} s", Rod.OnBottom); yield return new WaitForSecondsRealtime(2); yield return Picture("reef_bottom");
            var sea = R.Sim.Sea; float seen = 0; for (int i = 0; i < 60; i++) { yield return null; Vector3 p = P.Boat.transform.position; seen = Mathf.Max(seen, Mathf.Abs(sea.Sample(p.x + 3, p.z, R.Sim.Time + R.Sim.Behind).Height - app.Rig.Height(p.x + 3, p.z))); } Check($"line and net meet the drawn water within {seen * 100:0.0} cm", seen < .12f);
            yield return Frames("rig on the bottom, sonar on", 8); float with = frame; if (R.Sim.Screen != null) { foreach (var v in new[] { SonarView.Chirp2D, SonarView.DownScan }) R.Sim.Screen.SetView(v, false); yield return Frames("the same without sonar", 8); Debug.Log($"[LVN] reef: the sonar costs {with - frame:0.00} ms a frame"); foreach (var v in new[] { SonarView.Chirp2D, SonarView.DownScan }) R.Sim.Screen.SetView(v, true); }
            // Wind the rig up off the bottom, then let it down again with a short tap, as when the boat drifts over deeper water.
            Hands(true, false); yield return new WaitForSecondsRealtime(1.2f); Hands(false, false); yield return new WaitForSecondsRealtime(.6f); bool off = !Rod.OnBottom; float up = -Rod.Sinker.y; Hands(true, false); yield return new WaitForSecondsRealtime(.08f); Hands(false, false); float letAt = Time.time; yield return Until(() => Rod.OnBottom, 15); Check($"a short tap lets the rig down again, from {up * 3.281f:0} ft to the bottom in {Time.time - letAt:0.0} s", off && Rod.OnBottom);
            yield return Tap(Key.C); yield return new WaitForSecondsRealtime(1.5f); Check("the big Lure Cam opens", P.LureCam); yield return Picture("reef_lurecam"); bool small = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-smallcam") >= 0; if (small) yield return Tap(Key.C); // -smallcam fishes with the corner picture instead
            // A few hungry flounder beside the bait, so that the test doesn't have to wait for luck. Whether one bites is still its own decision.
            Vector3 bait = Rod.Bait; for (int i = 0; i < 6; i++) { float a = i * 1.05f; R.Sim.Fish.Add(FishSpecies.SummerFlounder, 1.2f + .2f * i, new float3(bait.x + 1.6f * Mathf.Cos(a), bait.y, bait.z + 1.6f * Mathf.Sin(a)), (uint)(77 + i)); }
            bool hooked = false; float began = 0, nettime = 0, cost0 = 0, tookOn = 0, tookIn = 0, line = 0; int bites = 0, more = 0, costN = 0, dips = 0; HookedView f = default; bool On() => R.Sim.Fish.TryGetCatch(app.Net.Id, out f) && f.Contact == HookContact.Hooked; listen = true;
            for (int go = 1; go <= 4; go++)
            {
            // A fish may get off, or bite the leader through. Then a person ties on a new rig and goes on fishing, and so does this.
            if (go > 1) { Hold(Key.F, false); Hold(Key.LeftCtrl, false); Hands(false, false); Hold(Key.Q, true); yield return new WaitForSecondsRealtime(1.2f); Hold(Key.Q, false); yield return Until(() => Rod.State == RigState.AtRod, 20); yield return new WaitForSecondsRealtime(1); Hands(true, false); yield return new WaitForSecondsRealtime(.2f); Hands(false, false); yield return new WaitForSecondsRealtime(3); Hands(true, false); yield return new WaitForSecondsRealtime(.08f); Hands(false, false); /* slows the drop once, or the spool can tangle */ yield return Until(() => Rod.OnBottom, 40); if (!P.LureCam && !small) yield return Tap(Key.C); bait = Rod.Bait; for (int i = 0; i < 4; i++) R.Sim.Fish.Add(FishSpecies.SummerFlounder, 1.3f + .3f * i, new float3(bait.x + (i % 2 * 2 - 1) * 1.8f, bait.y, bait.z + (i / 2 * 2 - 1) * 1.8f), (uint)(5000 + go * 10 + i)); }
            hooked = false; began = Time.time; watch = true; more = 0; while (!hooked && Time.time - began < 420)
            {
                yield return Until(() => Rod.Fight.Fish.Contact is HookContact.Mouthed or HookContact.Hooked, 25); if (Rod.State != RigState.Out) break; if (Rod.Fight.Fish.Contact is not (HookContact.Mouthed or HookContact.Hooked)) { if (Time.time - began > 90 * (more + 1)) { more++; bait = Rod.Bait; for (int i = 0; i < 4; i++) R.Sim.Fish.Add(FishSpecies.SummerFlounder, 1.3f + .3f * i, new float3(bait.x + (i % 2 * 2 - 1) * 1.8f, bait.y, bait.z + (i / 2 * 2 - 1) * 1.8f), (uint)(900 + more * 10 + i)); } Hands(false, true); yield return new WaitForSecondsRealtime(.35f); Hands(false, false); continue; }
                bites++; yield return new WaitForSecondsRealtime(.3f); if (bites == 1) yield return Picture("reef_bite"); yield return new WaitForSecondsRealtime(.8f); Hands(true, true); yield return Until(() => Rod.Fight.Fish.Contact == HookContact.Hooked, 2.5f); hooked = Rod.Fight.Fish.Contact == HookContact.Hooked; Hands(false, false); if (!hooked && Rod.State == RigState.Out) { bool hung = !Rod.OnBottom; float missedAt = Time.time; yield return Until(() => Rod.OnBottom, 15); if (hung) Check($"after a missed strike the rig is back on the bottom by itself in {Time.time - missedAt:0.0} s", Rod.OnBottom); }
            }
            watch = false; tookOn = Time.time - began; if (P.LureCam) yield return Tap(Key.C);
            // The fight: wind while the pull allows it, and lead the head to the surface.
            began = Time.time; bool pictured = false; uint who = On() ? f.FishId : 0;
            while (hooked && On() && R.Caught == null && Time.time - began < 240 && !(Rod.LineOut < 3.6 && f.Mouth.y > -.9f)) { Vector3 to = (Vector3)f.Mouth - P.Pos; P.Yaw = P.Heading = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg; Hands(Rod.TensionN < 24, Rod.LineOut < 4 && f.Mouth.y < -.6f); if (!pictured && Time.time - began > 5) { pictured = true; yield return Picture("reef_fight"); } yield return null; }
            tookIn = Time.time - began; line = (float)Rod.LineOut; if (!(hooked && On())) { Debug.Log($"[LVN] reef: try {go}, lost {(hooked ? $"fish {who} after {tookIn:0} s, rig {Rod.State}, last said {(why.TryGetValue(who, out var l) ? l.why.ToString() : "nothing")}" : "patience")}"); continue; }
            // The net, as a hand with a mouse would move it.
            float lifting = 0; nettime = Time.time; bool netpic = false, bagpic = false, holding = false;
            while (hooked && On() && R.Caught == null && Time.time - nettime < 150)
            {
                var face = Quaternion.Euler(0, P.Heading, 0); var wish = R.NetWish; Vector3 to = (Vector3)(f.Middle + f.Velocity * .25f) - P.Pos; float side = Vector3.Dot(to, face * Vector3.right), ahead = Vector3.Dot(to, face * Vector3.forward); bool near = ahead is > .2f and < 2.9f && Mathf.Abs(side) < 1.8f && f.Middle.y > -1.4f; if (!holding && near && !f.Running) dips++; holding = near && (!f.Running || holding) || f.Hold.Any; Hold(Key.F, holding);
                bool have = R.Sim.Net.TryGetNet(app.Net.Id, out var n), over = have && math.length((f.Middle - n.Hoop).xz) < .2f && Mathf.Min(f.Mouth.y, f.Middle.y) > n.Hoop.y; if (over) lifting = .8f; lifting -= Time.deltaTime; if (!holding) P.Yaw = P.Heading = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                bool wind = !holding && Rod.TensionN < 25 && (f.Mouth.y < -.7f || Rod.LineOut > 2.2); Hands(holding ? lifting > 0 || f.Hold.Any : wind, f.Mouth.y < -.25f, holding ? Vector2.ClampMagnitude(new Vector2(side - wish.Side, ahead - wish.Out) / NetHands.MetresPerPixel * .3f, 40) : default); Hold(Key.LeftCtrl, f.Mouth.y > .05f); if (holding) { cost0 += Time.unscaledDeltaTime; costN++; }
                if (!netpic && have && Time.time - nettime > 1.5f) { netpic = true; yield return Picture("reef_net"); } if (!bagpic && f.Hold.Any) { bagpic = true; yield return Picture("reef_bag"); } yield return null;
            }
            if (R.Caught != null) break; Debug.Log($"[LVN] reef: try {go}, the net came up empty, last said {(why.TryGetValue(who, out var m) ? m.why.ToString() : "nothing")}");
            }
            Check($"a fish is on after {tookOn:0} s and {bites} bites in all", hooked); Check($"the fish is beside the boat after {tookIn:0} s, {line:0.0} m of line", tookIn > 0 && line < 3.7f);
            Debug.Log($"[LVN] reef: the net went out {dips} times, fish at {f.Middle}, contact {f.Contact}");
            Debug.Log($"[LVN] reef frames, net in hand: {cost0 * 1000 / Mathf.Max(1, costN):0.0} ms"); Check($"the fish is in the boat after {Time.time - nettime:0} s with the net", R.Caught != null); Hold(Key.F, false); Hold(Key.LeftCtrl, false); Hands(false, false);
            if (R.Caught != null) { int log = app.Net.Profile.Logbook.Count; yield return new WaitForSecondsRealtime(2.5f); Check("the catch screen is up", app.Net.Self.State == AnglerState.TrophyReveal && P.Reveal != null); yield return Picture("reef_catch"); var fish = R.Caught.Value; bool legal = app.MayKeep(fish.Species, fish.Kg) == CatchVerdict.Keep; yield return Tap(Key.K); if (!legal) { yield return new WaitForSecondsRealtime(.5f); Check("a fish outside the limits can't be kept", app.Net.Self.State == AnglerState.TrophyReveal && R.Caught != null); yield return Tap(Key.L); } yield return Until(() => app.Net.Profile.Logbook.Count > log, 6); Check("the catch is in the logbook", app.Net.Profile.Logbook.Count > log); yield return new WaitForSecondsRealtime(1); Check("the rod is ready again", app.Net.Self.State == AnglerState.Idle && Rod.State == RigState.AtRod); }
            yield return Tap(Key.Y); yield return new WaitForSecondsRealtime(1); yield return Picture("reef_replay"); yield return Tap(Key.Y); if (Rod.State != RigState.AtRod) { Hold(Key.Q, true); yield return new WaitForSecondsRealtime(1.2f); Hold(Key.Q, false); }
            yield return Frames("on deck again", 8); yield return new WaitForSecondsRealtime(32); Check($"no errors in the log ({errors}{(first != null ? ": " + first : "")})", errors == 0); Debug.Log($"[LVN] reef test done: {passed} passed, {failed} failed"); Application.Quit();
        }
    }
}
