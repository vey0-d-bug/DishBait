using System.Collections.Generic;
using Leviathan.Core;
using Leviathan.Net;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>Mixes the synthesized loops from world state. Under water every air sound fades and passes a low-pass filter.</summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        /// <summary>The game starts silent every time, until its mix is right. The Esc menu turns the sound on for this session, and so does -sound.</summary>
        public static bool Muted { get; private set; } = true;
        public static void SetMuted(bool m) { Hush.Closed = Muted = m; AudioListener.volume = m ? 0 : Volume("vol.master"); }
        public static float Volume(string k) => PlayerPrefs.GetFloat(k, k == "vol.master" ? .55f : .8f);
        public static void SetVolume(string k, float v) { PlayerPrefs.SetFloat(k, v); if (k == "vol.master") AudioListener.volume = Muted ? 0 : v; else if (k == "vol.nature") nature = v; else fx = v; }
        static float nature = .8f, fx = .8f; public static float Nature => nature; public static float Effects => fx; /// <summary>The water of the reef from files. It does nothing without them.</summary>
        public WaterSounds Water { get; private set; }
        readonly Dictionary<string, AudioSource> loops = new(); GameAssets g; AudioSource one, clicks, turn; AudioLowPassFilter lp; float under; readonly List<(float t, string n, float v)> later = new();
        public void Init(GameAssets a) { g = a; AudioListener.volume = Muted ? 0 : Volume("vol.master"); nature = Volume("vol.nature"); fx = Volume("vol.fx"); one = gameObject.AddComponent<AudioSource>(); lp = gameObject.AddComponent<AudioLowPassFilter>(); lp.cutoffFrequency = 22000; foreach (var n in new[] { "PineWind", "StormWind", "ShoreLap", "RiverRun", "SeaSwell", "RainFiberglass", "RainWater", "BoatIdle", "LodgeRoom", "DragClicks", "ReelTurn" }) { var s = gameObject.AddComponent<AudioSource>(); s.clip = g.Clip(n); s.loop = true; s.volume = 0; s.Play(); loops[n] = s; } var h = new GameObject("Hydrophone").AddComponent<AudioSource>(); h.transform.SetParent(transform, false); h.clip = g.Clip("Hydrophone"); h.loop = true; h.volume = 0; h.Play(); loops["Hydrophone"] = h; Water = new WaterSounds(a, gameObject); clicks = loops["DragClicks"]; turn = loops["ReelTurn"]; }
        public void Ui(string n, float v = .5f) => one.PlayOneShot(g.Clip(n), v * fx);
        /// <summary>The same for a sound that a copy of the project may not have.</summary>
        public void Maybe(string n, float v = .5f) { if (g.TryClip(n, out var c)) one.PlayOneShot(c, v * fx); }
        public void At(string n, Vector3 p, float v = 1) => AudioSource.PlayClipAtPoint(g.Clip(n), p, v * fx * (1 - .7f * under));
        /// <summary>Thunder arrives after the flash, at the speed of sound.</summary>
        public void Thunder(float distance) => later.Add((Time.time + distance / 343f, "Thunder" + (distance < 1100 ? 0 : distance < 1600 ? 1 : 2), Mathf.Clamp(1300f / distance, .35f, 1)));
        void Set(string n, float v, float dt) { var s = loops[n]; s.volume = Mathf.MoveTowards(s.volume, v * nature, dt * .8f); }
        public void Tick(in WorldState w, in SelfState s, bool underwater, bool indoors, bool reeling, float dt)
        {
            under = Mathf.MoveTowards(under, underwater ? 1 : 0, dt * 4); lp.cutoffFrequency = Mathf.Lerp(22000, 420, Mathf.Sqrt(under)); float air = (1 - .75f * under) * (indoors ? .25f : 1), wind = Mathf.InverseLerp(0, 14, w.Weather.WindSpeed), storm = Mathf.InverseLerp(10, 22, w.Weather.WindSpeed); bool files = Water.Here, sea = SectorInfo.IsSea(w.Sector), river = w.Sector == SectorId.ChinookRun;
            Set("PineWind", sea ? 0 : (.16f + .5f * wind) * air, dt); Set("StormWind", storm * .75f * air, dt); Set("ShoreLap", sea || river ? 0 : .38f * air, dt); Set("RiverRun", river ? .6f * air : 0, dt); Set("SeaSwell", sea ? ((files ? 0 : .3f) + .45f * storm) * air : 0, dt); Set("RainFiberglass", sea ? w.Weather.Rain * .55f * air : 0, dt); Set("RainWater", files ? 0 : w.Weather.Rain * .5f * air, dt); Set("BoatIdle", sea ? .22f * air : 0, dt); Set("LodgeRoom", w.Sector == SectorId.TimberlineMarina || indoors ? .3f : 0, dt); Set("Hydrophone", files ? 0 : under * .10f, dt * 3);
            // Drag scream: click rate follows line speed, pitch and loudness follow tension.
            float t = s.BreakN > 0 ? s.TensionN / s.BreakN : 0; clicks.volume = Mathf.MoveTowards(clicks.volume, s.DragSlip > .05f ? (.10f + t * .28f) * fx : 0, dt * 9); clicks.pitch = Mathf.Clamp(.35f + s.DragSlip * .55f + t * .8f, .3f, 3f); turn.volume = Mathf.MoveTowards(turn.volume, reeling && s.DragSlip < .05f ? .16f * fx : 0, dt * 5); turn.pitch = Mathf.Lerp(1.15f, .75f, t);
            for (int i = later.Count - 1; i >= 0; i--) if (Time.time >= later[i].t) { one.PlayOneShot(g.Clip(later[i].n), later[i].v); later.RemoveAt(i); }
        }
    }
}
