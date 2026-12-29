using System.Collections;
using Leviathan.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Leviathan.Client
{
    /// <summary>-motiontest: drops a rig on the reef and fights a fluke, and measures what is really drawn on every frame. Smooth motion has few sudden steps.</summary>
    public sealed class MotionTest : MonoBehaviour
    {
        /// <summary>Counts how often a drawn value jerks: a change of speed far beyond its usual one, or a reversal, from one frame to the next.</summary>
        sealed class Watch
        {
            Vector3 p, v; int n; float sum, worst, flips; double time; readonly float small; public Watch(float smallest) { small = smallest; }
            public void See(Vector3 x, float dt) { if (n > 1) { Vector3 w = (x - p) / dt; if (n > 2) { float jerk = (w - v).magnitude; sum += jerk; worst = Mathf.Max(worst, jerk); if (Vector3.Dot(w, v) < 0 && w.magnitude > small && v.magnitude > small) flips++; } v = w; } p = x; n++; time += dt; }
            public string Say(string unit) => $"reversals {flips / System.Math.Max(.1, time):0.0} per s, usual step in speed {sum / Mathf.Max(1, n):0.00} {unit}, worst {worst:0.00} {unit}, {n / System.Math.Max(.1, time):0} frames per s";
        }
        App app; public void Begin(App a) { app = a; StartCoroutine(Run()); }
        IEnumerator Run()
        {
            yield return new WaitUntil(() => app.Net != null); InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; Application.runInBackground = true; foreach (var d in InputSystem.devices.ToArray()) InputSystem.DisableDevice(d); var ms = InputSystem.AddDevice<Mouse>("TestMouse"); ms.MakeCurrent(); InputSystem.AddDevice<Keyboard>("TestKeyboard").MakeCurrent(); void Hold(bool on) { var st = new MouseState(); if (on) st = st.WithButton(MouseButton.Left); InputSystem.QueueStateEvent(ms, st); }
            yield return new WaitUntil(() => app.Net.Ready && !app.Loading && app.Rig != null); yield return new WaitForSecondsRealtime(4); Debug.Log($"[LVN] motion: rod {app.Net.Profile.Gear.RodDef.Name}, reel {app.Net.Profile.Gear.ReelDef.Name}, lure {app.Net.Profile.Gear.LureDef.Name}, {app.Net.Profile.Gear.WeightDef.Name}");
            Hold(true); yield return new WaitForSecondsRealtime(.4f); Hold(false); yield return new WaitUntil(() => app.Net.Self.LureWet); yield return new WaitForSecondsRealtime(.7f);
            var drop = new Watch(.05f); var rig = app.Player.Rod; float t = 0; while (!app.Net.Self.OnBottom && t < 25) { yield return null; drop.See(rig.LureT.position, Time.deltaTime); t += Time.deltaTime; } Debug.Log($"[LVN] motion, dropping rig: {t:0} s to {app.Net.Self.LineDepth * 3.281f:0} ft, {drop.Say("m/s")}"); var drag = new Watch(.05f); for (t = 0; t < 8;) { yield return null; drag.See(rig.LureT.position, Time.deltaTime); t += Time.deltaTime; } Debug.Log($"[LVN] motion, rig on the bottom: {drag.Say("m/s")}");
            uint me = app.Net.Id; app.Server.Run(w => { if (!w.Players.TryGetValue(me, out var p)) return; var e = p.Session.Eco; var f = e.Spawn(Species.Get(SpeciesId.SummerFlounder), new FishGenome { Growth = 1, Boldness = 1, Metabolism = 1, Vigour = 1 }, 2.4f); f.Pos = p.Session.LurePos + Vector3.up * .4f; p.Session.ForceHook(f, Vector3.Distance(p.Session.RodTip, f.Pos)); });
            yield return new WaitUntil(() => app.Net.Self.State == AnglerState.Fighting && app.Fish.ContainsKey(app.Net.Self.Fish)); uint id = app.Net.Self.Fish; var pos = new Watch(.08f); var head = new Watch(20f); Watch tail = new(1.2f); float yaw = 0, last = float.NaN; Hold(true); int k = 0; for (t = 0; t < 25 && app.Net.Self.State == AnglerState.Fighting && app.Fish.TryGetValue(id, out var v); k++) { yield return null; float dt = Time.deltaTime; t += dt; pos.See(v.transform.position, dt); float y = v.transform.eulerAngles.y; if (!float.IsNaN(last)) yaw += Mathf.DeltaAngle(last, y); last = y; head.See(new Vector3(yaw, 0, 0), dt); tail.See(new Vector3(Mathf.Sin(v.Phase), 0, 0), dt); if (k % 200 == 150) Hold(false); else if (k % 200 == 0) Hold(true); }
            Debug.Log($"[LVN] motion, hooked fluke place: {pos.Say("m/s")}"); Debug.Log($"[LVN] motion, hooked fluke heading: {head.Say("deg/s")}"); Debug.Log($"[LVN] motion, hooked fluke tail: {tail.Say("per s")}"); Debug.Log("[LVN] motion test done"); Application.Quit();
        }
    }
}
