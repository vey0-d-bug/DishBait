using System.Collections;
using System.Linq;
using Leviathan.Core;
using Leviathan.Talk;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Leviathan.Client
{
    /// <summary>-talktest: talks to people at the marina in the built game, and measures the frame time with the helper off, idle and answering.</summary>
    public sealed class TalkTest : MonoBehaviour
    {
        App app; string dir; Keyboard kb; int passed, failed; public void Begin(App a, string shots) { app = a; dir = shots; StartCoroutine(Run()); }
        void Check(string what, bool ok) { if (ok) passed++; else failed++; Debug.Log($"[LVN] talk {(ok ? "PASS" : "FAIL")}: {what}"); }
        IEnumerator Press(Key k) { InputSystem.QueueStateEvent(kb, new KeyboardState(k)); yield return null; yield return null; InputSystem.QueueStateEvent(kb, new KeyboardState()); yield return null; yield return null; }
        IEnumerator Frames(string what, float sec, System.Action each = null) { yield return new WaitForSecondsRealtime(.5f); int n = 0; float t = 0, worst = 0; while (t < sec) { each?.Invoke(); yield return null; float d = Time.unscaledDeltaTime; t += d; n++; worst = Mathf.Max(worst, d); } Debug.Log($"[LVN] talk frames, {what}: {t / n * 1000:0.0} ms, {n / t:0} fps, slowest {worst * 1000:0} ms"); }
        IEnumerator Picture(string n) { yield return new WaitForEndOfFrame(); var old = RenderTexture.active; RenderTexture.active = app.Final; var t = new Texture2D(app.Final.width, app.Final.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); t.Apply(); RenderTexture.active = old; System.IO.Directory.CreateDirectory(dir); System.IO.File.WriteAllBytes($"{dir}/{n}.png", t.EncodeToPNG()); Destroy(t); }

        IEnumerator Run()
        {
            yield return new WaitUntil(() => app.Net != null && app.Net.Ready && !app.Loading && app.Rig != null); foreach (var d in InputSystem.devices.ToArray()) InputSystem.DisableDevice(d); InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; Application.runInBackground = true; kb = InputSystem.AddDevice<Keyboard>("TestKeyboard"); kb.MakeCurrent(); InputSystem.AddDevice<Mouse>("TestMouse").MakeCurrent(); bool was = TalkHost.Live; TalkHost.Live = false; yield return new WaitForSecondsRealtime(5);
            Check("people are at the marina", Townsfolk.Instance != null && Townsfolk.Instance.People.Count == 17); var p = Townsfolk.Instance.People[0]; Vector3 at = p.Home + Quaternion.Euler(0, 200, 0) * Vector3.forward * 1.3f; uint me = app.Net.Id; app.Server.Run(w => { if (w.Players.TryGetValue(me, out var q)) q.Pos = at; }); yield return new WaitForSecondsRealtime(.5f); app.Player.Pos = at; app.Player.Mover.Reset(); app.Player.Yaw = app.Player.Heading = 20; app.Player.Pitch = 4; yield return new WaitForSecondsRealtime(.5f);
            yield return Frames("helper off", 6); yield return Press(Key.E); yield return new WaitForSecondsRealtime(1); Check($"E starts a talk, with a written line while the model is off: {app.Talk.Last.Text}", app.Hud.TalkOpen && !app.Talk.Last.Live && !string.IsNullOrEmpty(app.Talk.Last.Text)); yield return Press(Key.E); Check("E ends it", !app.Hud.TalkOpen);
            TalkHost.Live = true; bool card = TalkHost.OnCard;
            foreach (bool on in new[] { true, false })
            {
                string where = on ? "graphics card" : "processor"; TalkHost.OnCard = on; app.Talk.Restart(); float t = 0; yield return null; while (!app.Talk.Ready && t < 60) { yield return null; t += Time.unscaledDeltaTime; } Check($"the live model is ready on the {where} after {t:0.0} s ({app.Talk.Why})", app.Talk.Ready); yield return Frames($"helper idle on the {where}", 6);
                yield return Press(Key.E); yield return new WaitUntil(() => !app.Talk.Busy); Check("a talk opens with the live model", app.Hud.TalkOpen); if (on) { yield return new WaitForSecondsRealtime(.6f); yield return Picture("talk"); } var mix = new[] { Topic.Hello, Topic.Biting, Topic.Weather, Topic.Market }; int turn = 0; void Next() { if (!app.Talk.Busy) _ = app.Talk.Ask(mix[turn++ % 4]); } yield return Frames($"helper answering without a pause on the {where}", 10, Next); yield return new WaitUntil(() => !app.Talk.Busy);
                // Everybody, about everything: once with news, once without any.
                var trout = new CatchRecord { Angler = app.Net.Name, Species = SpeciesId.RainbowTrout, Kg = 2.1f, Kept = true, Sector = SectorId.AlpineLake }; var cod = new CatchRecord { Angler = "FINN_TIDE", Species = SpeciesId.GiantFjordCod, Kg = 14.2f, Sector = SectorId.NordicFjord }; var wanted = new Bounty { FishName = "Old Rusty", Species = SpeciesId.SummerFlounder, Kg = 6, Reward = 300, LostBy = "SKADI", Sector = SectorId.JerseyReef };
                foreach (bool news in new[] { true, false })
                {
                    app.Talk.Pretend = i => { i.Feed = news ? new[] { cod, trout } : System.Array.Empty<CatchRecord>(); i.Board = news ? new[] { cod } : System.Array.Empty<CatchRecord>(); i.Bounties = news ? new[] { wanted } : System.Array.Empty<Bounty>(); i.JustLost = news; return i; }; int live = 0, all = 0, none = 0; float wait = 0;
                    foreach (var who in Persona.All) { app.Talk.Become(who); foreach (Topic q in System.Enum.GetValues(typeof(Topic))) { float t0 = Time.realtimeSinceStartup; _ = app.Talk.Ask(q); yield return new WaitUntil(() => !app.Talk.Busy); wait += Time.realtimeSinceStartup - t0; all++; if (app.Talk.Last.Live) live++; else if (app.Talk.Last.Why == "nothing to say") none++; } } Debug.Log($"[LVN] talk: on the {where}, {(news ? "with news" : "without news")}: {live} of {all} answers live, {none} had nothing to report, {wait / all:0.00} s on average"); Check($"most questions get a live answer on the {where}, {(news ? "with" : "without")} news: {live} of {all - none}", live * 2 >= all - none); Check($"the helper kept answering on the {where}", app.Talk.Failures == 0);
                }
                app.Talk.Pretend = null; app.Talk.Close(); yield return null;
            }
            TalkHost.OnCard = card; app.Talk.Restart(); yield return Press(Key.E); yield return new WaitForSecondsRealtime(1); yield return Press(Key.Escape); Check("Esc ends the talk", !app.Hud.TalkOpen && !app.Hud.PauseOpen); TalkHost.Live = was; Debug.Log($"[LVN] talk test done: {passed} passed, {failed} failed"); if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-stay") >= 0) yield break; app.Quit();
        }
    }
}
