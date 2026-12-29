using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;

namespace Leviathan.Client
{
    /// <summary>-menutest: opens and closes every menu with real key and mouse events, writes PASS or FAIL lines to the log, then quits.</summary>
    public sealed class MenuTest : MonoBehaviour
    {
        App app; int failed, passed; Keyboard kb; Mouse ms; string dir;
        public void Begin(App a, string shots) { app = a; dir = shots; StartCoroutine(Run()); }
        void Check(string what, bool ok) { if (ok) passed++; else failed++; Debug.Log($"[LVN] menu {(ok ? "PASS" : "FAIL")}: {what}"); }
        static IEnumerator Wait(Func<bool> until, float sec = 8) { float end = Time.unscaledTime + sec; while (!until() && Time.unscaledTime < end) yield return null; }
        IEnumerator Press(Key k) { InputSystem.QueueStateEvent(kb, new KeyboardState(k)); yield return null; yield return null; InputSystem.QueueStateEvent(kb, new KeyboardState()); yield return null; yield return null; }
        IEnumerator Click(string text, int nth = 0)
        {
            var b = app.Hud.Root.Query<Button>().Where(x => x.text.StartsWith(text) && x.resolvedStyle.visibility == Visibility.Visible).ToList().ElementAtOrDefault(nth); if (b == null) { Check($"button '{text}' is on screen", false); yield break; }
            Vector2 c = b.worldBound.center, full = app.Hud.Root.worldBound.size, p; var pic = app.PictureRect; p = new(pic.x + c.x / full.x * pic.width, Screen.height - (pic.y + c.y / full.y * pic.height)); void Send(bool down) { var st = new MouseState { position = p }; if (down) st = st.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left); InputSystem.QueueStateEvent(ms, st); }
            Send(false); yield return null; yield return null; yield return null; Send(true); yield return null; yield return null; Send(false); yield return null; yield return null; yield return null;
        }
        IEnumerator Picture(string n) { yield return new WaitForEndOfFrame(); var old = RenderTexture.active; RenderTexture.active = app.Final; var t = new Texture2D(app.Final.width, app.Final.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); t.Apply(); RenderTexture.active = old; System.IO.Directory.CreateDirectory(dir); System.IO.File.WriteAllBytes($"{dir}/{n}.png", t.EncodeToPNG()); Destroy(t); }
        int errors; string firstError, lastError; void Listen(string text, string stack, LogType type) { if (type is LogType.Exception or LogType.Error) { errors++; firstError ??= text; lastError = text; } }
        bool Healthy => app.Rig != null && app.Rig.Outdoor && app.Rig.Sector == app.Net.World.Sector && UnityEngine.SceneManagement.SceneManager.sceneCount == 1;
        bool Bench => app.InBench && app.Hud.BenchOpen; bool Playing => !app.InBench && !app.Hud.ModalOpen;

        IEnumerator Run()
        {
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; Application.runInBackground = true; foreach (var d in InputSystem.devices.ToArray()) InputSystem.DisableDevice(d); /* the person's own keys and mouse stay out of it */ kb = InputSystem.AddDevice<Keyboard>("TestKeyboard"); ms = InputSystem.AddDevice<Mouse>("TestMouse"); kb.MakeCurrent(); ms.MakeCurrent();
            Application.logMessageReceived += Listen; yield return Wait(() => app.Net != null); yield return Wait(() => app.Net.Ready && !app.Loading && app.Rig != null, 90); yield return new WaitForSecondsRealtime(4);
            int told = 0; app.Hud.Root.RegisterCallback<PointerDownEvent>(e => { if (told++ < 6) Debug.Log($"[LVN] menu click landed at {e.position.x:0},{e.position.y:0} of {app.Hud.Root.worldBound.size} on {(e.target as VisualElement)?.GetType().Name} {(e.target as Button)?.text}"); }, TrickleDown.TrickleDown); Debug.Log($"[LVN] menu test: screen {Screen.width}x{Screen.height}, panel {app.Hud.Root.worldBound.size}, picture {app.Hud.Target.width}x{app.Hud.Target.height}");
            foreach (var how in new[] { "Tab", "Esc", "the Close button" })
            {
                yield return Press(Key.Tab); yield return Wait(() => Bench); Check("Tab opens the tackle bench", Bench); yield return new WaitForSecondsRealtime(1.5f); if (how == "Tab") yield return Picture("bench");
                if (how == "Tab") yield return Press(Key.Tab); else if (how == "Esc") yield return Press(Key.Escape); else yield return Click("Close"); yield return Wait(() => Playing, 3); yield return new WaitForSecondsRealtime(1.5f); Check($"{how} closes the tackle bench", Playing); Check($"after {how} the view is back on the water", app.Rig != null && app.Rig.Outdoor && UnityEngine.SceneManagement.SceneManager.sceneCount == 1); if (!Playing) app.CloseBench(); yield return new WaitForSecondsRealtime(1);
            }
            foreach (int gap in new[] { 0, 1, 2, 3, 4, 6, 8, 10, 12, 15, 18, 22, 27, 33, 40, 50, 65, 80 })
            {   // The second tap at every moment of the load, from the same instant to well after it.
                yield return Press(Key.Tab); for (int i = 0; i < gap; i++) yield return null; int seen = errors; yield return Press(Key.Tab); yield return new WaitForSecondsRealtime(1.6f); bool ok = Playing && Healthy && errors == seen; Check($"Tab, {gap} frames, Tab leaves the game running{(ok ? "" : $" (menu closed {Playing}, place {(app.Rig == null ? "none" : app.Rig.name + " outdoor " + app.Rig.Outdoor)}, scenes {UnityEngine.SceneManagement.SceneManager.sceneCount}, new errors {errors - seen}: {lastError})")}", ok); if (!ok) { app.CloseBench(); yield return new WaitForSecondsRealtime(2); }
            }
            for (int taps = 2; taps <= 4; taps++)
            {   // An impatient player taps again before the bench has loaded.
                for (int i = 0; i < taps; i++) yield return Press(Key.Tab); yield return new WaitForSecondsRealtime(4); bool odd = taps % 2 == 1; Check($"{taps} quick taps on Tab leave the bench {(odd ? "open" : "closed")}", odd ? Bench : Playing);
                if (!Playing) { yield return Press(Key.Tab); yield return new WaitForSecondsRealtime(2); Check($"after {taps} quick taps Tab still closes it", Playing); } if (!Playing) { yield return Click("Close"); yield return new WaitForSecondsRealtime(2); Check($"after {taps} quick taps the Close button works", Playing); } if (!Playing) { yield return Press(Key.Escape); yield return new WaitForSecondsRealtime(1); Check($"after {taps} quick taps Esc works", Playing); app.Hud.ShowPause(false); app.Hud.ShowBench(false, default); app.CloseBench(); yield return new WaitForSecondsRealtime(1); }
            }
            yield return Press(Key.Tab); yield return Wait(() => Bench); yield return new WaitForSecondsRealtime(1); var before = app.Hud.BenchChoice; yield return Click("›", 4); Check("an arrow changes the weight", app.Hud.BenchChoice.Weight != before.Weight); while (app.Hud.BenchChoice.Weight != 1) yield return Click("›", 4); var pick = app.Hud.BenchChoice; yield return Click("Rig up"); yield return Wait(() => Playing, 3); yield return new WaitForSecondsRealtime(1.5f); Check("Rig up and fish closes the bench", Playing); Check("the chosen weight is on the line", app.Net.Profile.Gear.Weight == pick.Weight); if (!Playing) app.CloseBench(); yield return new WaitForSecondsRealtime(1);
            foreach (var how in new[] { "M", "Esc", "the Close button" }) { yield return Press(Key.M); yield return new WaitForSecondsRealtime(.6f); Check("M opens the atlas", app.Hud.AtlasOpen); if (how == "M") { yield return Picture("atlas"); yield return Press(Key.M); } else if (how == "Esc") yield return Press(Key.Escape); else yield return Click("Close"); yield return new WaitForSecondsRealtime(.3f); Check($"{how} closes the atlas", Playing); app.Hud.ShowAtlas(false); }
            yield return Press(Key.H); yield return Press(Key.M); yield return new WaitForSecondsRealtime(.6f); Check("the atlas shows with the HUD switched off", !app.HudOn && app.Hud.AtlasOpen); yield return Picture("atlas_hud_off"); yield return Press(Key.M); yield return Press(Key.H);
            foreach (var how in new[] { "Esc", "Resume" }) { yield return Press(Key.Escape); yield return new WaitForSecondsRealtime(.6f); Check("Esc opens the pause menu", app.Hud.PauseOpen); if (how == "Esc") { yield return Picture("pause"); yield return Press(Key.Escape); } else { bool m = AudioDirector.Muted; yield return Click("Sound"); Check("the sound switch works", AudioDirector.Muted != m); yield return Click("Sound"); Check("the sound switch works back", AudioDirector.Muted == m); yield return Click("Resume"); } yield return new WaitForSecondsRealtime(.3f); Check($"{how} closes the pause menu", Playing); app.Hud.ShowPause(false); }
            yield return Press(Key.M); yield return new WaitForSecondsRealtime(.6f); yield return Click("Travel", 0); yield return Wait(() => app.Net.World.Sector == Core.SectorId.AlpineLake && !app.Loading, 40); Check("Travel goes to the alpine lake", app.Net.World.Sector == Core.SectorId.AlpineLake && Playing); yield return new WaitForSecondsRealtime(3);
            yield return Press(Key.Tab); yield return Wait(() => Bench); yield return new WaitForSecondsRealtime(1); yield return Press(Key.Escape); yield return new WaitForSecondsRealtime(1.5f); Check("the bench opens and closes at the lake too", Playing); Check($"no errors in the log ({errors}{(firstError != null ? ": " + firstError : "")})", errors == 0); Debug.Log($"[LVN] menu test: {passed} passed, {failed} failed"); Application.Quit(failed);
        }
    }
}
