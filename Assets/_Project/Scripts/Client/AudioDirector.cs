using System.Collections.Generic;
using Leviathan.Core;
using Leviathan.Feel;
using Leviathan.Net;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>
    /// Plays the recorded sounds of the world. Beds of wind, water and rain follow the weather; boats, birds, steps and splashes stand where they are in the world.
    /// Rod, reel and line of the Jersey reef are not here: the simulation plays them itself, sample by sample, see SoundSynth.
    /// </summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        /// <summary>The game starts silent every time, until its mix is right. The Esc menu turns the sound on for this session, and so does -sound.</summary>
        public static bool Muted { get; private set; } = true;
        public static void SetMuted(bool m) { Muted = m; AudioListener.volume = m ? 0 : Volume("vol.master"); }
        public static float Volume(string k) => PlayerPrefs.GetFloat(k, .8f);
        public static void SetVolume(string k, float v) { PlayerPrefs.SetFloat(k, v); if (k == "vol.master") AudioListener.volume = Muted ? 0 : v; else if (k == "vol.nature") nature = v; else fx = v; }
        static float nature = .8f, fx = .8f;
        /// <summary>Volume sliders of the player, for sounds that other parts play.</summary>
        public static float Nature => nature; public static float Fx => fx;

        const float SpeedOfSound = 343; const int Pool = 24;
        static readonly string[] Air = { "PineWind", "StormWind", "SeaWind", "ShoreLap", "RiverRun", "FarSurf", "SeaSwell", "HullLap", "RainFiberglass", "RainWater", "LodgeRoom", "NightInsects", "DragRun", "ReelTurn", "LineStrain" };

        /// <summary>One sound at one place, with its own filter for when the ears are under water.</summary>
        sealed class Spot { public AudioSource Source; public AudioLowPassFilter Water; public float Until; }
        struct Later { public float At, Volume; public string Name; public Vector3 Place; public bool Here; }

        readonly Dictionary<string, AudioSource> loops = new(); readonly Dictionary<string, TakePicker> pickers = new(); readonly Spot[] spots = new Spot[Pool]; readonly List<Later> later = new();
        readonly BirdCalls birds = new(20261230); readonly Footfalls feet = new(); GameAssets g; AudioSource one, wet; AudioLowPassFilter filter; SeaSound sea; float under, fight; bool wasUnder, known; ushort? lastBoat;

        public void Init(GameAssets a)
        {
            g = a; AudioListener.volume = Muted ? 0 : Volume("vol.master"); nature = Volume("vol.nature"); fx = Volume("vol.fx");
            one = Flat(gameObject); filter = gameObject.AddComponent<AudioLowPassFilter>(); filter.cutoffFrequency = 22000; foreach (var n in Air) loops[n] = Loop(gameObject, n);
            // The sounds of the water itself don't pass the filter that dulls the air.
            var deep = new GameObject("Under water"); deep.transform.SetParent(transform, false); loops["Hydrophone"] = Loop(deep, "Hydrophone"); wet = Flat(deep);
            for (int i = 0; i < Pool; i++) { var o = new GameObject("Spot"); o.transform.SetParent(transform, false); var s = o.AddComponent<AudioSource>(); s.playOnAwake = false; Place3D(s, 3, 220); var w = o.AddComponent<AudioLowPassFilter>(); w.cutoffFrequency = 700; w.enabled = false; spots[i] = new Spot { Source = s, Water = w }; }
            sea = new SeaSound(this, g);
        }
        static AudioSource Flat(GameObject o) { var s = o.AddComponent<AudioSource>(); s.playOnAwake = false; s.spatialBlend = 0; return s; }
        AudioSource Loop(GameObject o, string n) { var s = Flat(o); s.clip = g.Clip(n); s.loop = true; s.volume = 0; s.time = Random.value * s.clip.length * .9f; s.Play(); return s; }
        public static void Place3D(AudioSource s, float near, float far) { s.spatialBlend = 1; s.dopplerLevel = 0; s.rolloffMode = AudioRolloffMode.Logarithmic; s.minDistance = near; s.maxDistance = far; s.spread = 25; }

        // ---- single sounds -------------------------------------------------------------------------------------------------

        TakePicker Picker(string n) { if (!pickers.TryGetValue(n, out var p)) pickers[n] = p = new TakePicker(n.Length * 7919 + n[0]); return p; }
        AudioClip Next(string n, out float pitch) { var all = g.Sounds(n); var p = Picker(n); pitch = p.Pitch(.05f); return all[p.Next(all.Length)]; }

        /// <summary>A sound in the player's own hands or on the screen.</summary>
        public void Ui(string n, float v = .5f) => one.PlayOneShot(Next(n, out _), v * fx);
        /// <summary>A sound in the world. One of its recordings is picked. From far away it comes later, as sound does.</summary>
        public void At(string n, Vector3 p, float v = 1) => Put(n, p, v * fx, 1);
        internal void Put(string n, Vector3 p, float v, float pitch)
        {
            if (Muted || v < .004f) return; Spot free = spots[0]; foreach (var s in spots) { if (s.Until < Time.time) { free = s; break; } if (s.Until < free.Until) free = s; } var clip = Next(n, out float near); Vector3 ear = Ears; float wait = Vector3.Distance(p, ear) / SpeedOfSound; if (wait < .03f) wait = 0;
            var a = free.Source; a.Stop(); a.transform.position = p; a.clip = clip; a.pitch = near * pitch; a.volume = Mathf.Clamp01(v * (1 - .65f * under)); free.Water.enabled = under > .5f; free.Until = Time.time + wait + clip.length / a.pitch; if (wait > 0) a.PlayDelayed(wait); else a.Play();
        }
        static Vector3 Ears { get { var c = Camera.main; return c != null ? c.transform.position : Vector3.zero; } }

        /// <summary>Thunder arrives after the flash, at the speed of sound.</summary>
        public void Thunder(float distance) => later.Add(new Later { At = Time.time + distance / SpeedOfSound, Name = "Thunder" + (distance < 1100 ? 0 : distance < 1600 ? 1 : 2), Volume = Mathf.Clamp(1300f / distance, .35f, 1) });
        /// <summary>The fish comes aboard: it beats on the deck a few times, weaker each time.</summary>
        public void Landed(Vector3 deck) { float t = Time.time + .5f; for (int i = 0; i < 5; i++) { later.Add(new Later { At = t, Name = "FishFlop", Volume = .9f - .13f * i, Place = deck, Here = true }); t += Random.Range(.45f, .8f) + i * .18f; } }

        // ---- beds ----------------------------------------------------------------------------------------------------------

        void Set(string n, float v, float dt, float speed = .6f) { var s = loops[n]; s.volume = Mathf.MoveTowards(s.volume, Mathf.Clamp01(v * nature), dt * speed); }

        public void Tick(in WorldState w, in SelfState s, bool underwater, bool indoors, bool reeling, float dt)
        {
            under = Mathf.MoveTowards(under, underwater ? 1 : 0, dt * 5); filter.cutoffFrequency = Mathf.Lerp(22000, 420, Mathf.Sqrt(under)); if (known && underwater != wasUnder) wet.PlayOneShot(underwater ? Next("Submerge", out _) : Next("Drain", out _), .7f * nature); wasUnder = underwater; known = true;
            // A fight pushes the background back a little, as attention does.
            fight = Mathf.MoveTowards(fight, s.State == AnglerState.Fighting ? 1 : 0, dt * .5f); float air = (1 - .8f * under) * (indoors ? .22f : 1) * (1 - .25f * fight), blow = Mathf.InverseLerp(0, 14, w.Weather.WindSpeed), storm = Mathf.InverseLerp(10, 22, w.Weather.WindSpeed), hour = (float)(w.ClockSeconds % WorldClock.SecondsPerDay / 3600.0), night = Mathf.Clamp01(Mathf.Max(5.5f - hour, hour - 20));
            bool open = SectorInfo.IsSea(w.Sector), river = w.Sector == SectorId.ChinookRun, reef = w.Sector == SectorId.JerseyReef;
            Set("PineWind", open ? 0 : (.12f + .6f * blow) * air, dt); Set("SeaWind", open ? (.12f + .75f * blow) * air : 0, dt); Set("StormWind", storm * air, dt); Set("ShoreLap", open || river ? 0 : .55f * air, dt); Set("RiverRun", river ? .85f * air : 0, dt);
            Set("SeaSwell", open ? (.08f + .85f * storm) * air : 0, dt); Set("FarSurf", reef ? .10f * (1 - storm) * air : 0, dt); Set("RainFiberglass", open ? w.Weather.Rain * .75f * air : 0, dt); Set("RainWater", w.Weather.Rain * .75f * air, dt); Set("NightInsects", open || river ? 0 : night * .22f * (1 - w.Weather.Rain) * air, dt); Set("LodgeRoom", indoors ? .55f : 0, dt); Set("Hydrophone", under * .75f, dt, 3);
            // Rod and reel of the older fishing. On the reef the simulation plays its own, and hands in no slip and no reeling here.
            float t = s.BreakN > 0 ? s.TensionN / s.BreakN : 0; bool runs = s.DragSlip > .05f; Hand("DragRun", runs ? (.35f + .5f * t) * fx : 0, runs ? Mathf.Clamp(.45f + s.DragSlip * .4f + t * .25f, .45f, 1.7f) : 0, dt, 9); Hand("ReelTurn", reeling && !runs ? .55f * fx : 0, Mathf.Lerp(1.12f, .72f, t), dt, 6); Hand("LineStrain", t > .72f ? (t - .72f) * 1.6f * fx : 0, .8f + .4f * t, dt, 2);
            for (int i = later.Count - 1; i >= 0; i--) if (Time.time >= later[i].At) { var l = later[i]; later.RemoveAt(i); if (l.Here) At(l.Name, l.Place, l.Volume); else one.PlayOneShot(g.Clip(l.Name), l.Volume * nature); }
        }
        void Hand(string n, float v, float pitch, float dt, float speed) { var s = loops[n]; s.volume = Mathf.MoveTowards(s.volume, v, dt * speed); if (pitch > 0) s.pitch = Mathf.Lerp(s.pitch, pitch, 1 - Mathf.Exp(-dt * 14)); }

        // ---- what stands in the world ---------------------------------------------------------------------------------------

        /// <summary>Once a frame, after boats and player have moved: engines, hulls, birds and the player's steps.</summary>
        public void World(App app, in WorldState w, bool underwater, bool indoors, float dt)
        {
            var p = app.Player; bool away = indoors || app.Rig == null || app.Loading; sea.Tick(app, under, away, dt); Set("HullLap", !away && p.Boat != null ? (.42f + .25f * Mathf.InverseLerp(2, 12, w.Weather.WindSpeed)) * (1 - .55f * under) * (1 - .25f * fight) * (1 - Mathf.InverseLerp(1, 5, p.Boat.Speed)) : 0, dt); if (away) { feet.Clear(); return; }
            bool shore = SectorInfo.IsSea(w.Sector), dock = w.Sector == SectorId.TimberlineMarina; float hour = (float)(w.ClockSeconds % WorldClock.SecondsPerDay / 3600.0), active = (shore ? 1 : dock ? .5f : 0) * BirdCalls.Active(hour, w.Weather.WindSpeed, w.Weather.Rain);
            if (birds.Step(dt, active, out bool tern, out float east, out float up, out float north) && !underwater) { Vector3 ear = app.Cam.transform.position; Put(tern && shore ? "Tern" : "Gull", new Vector3(ear.x + east, ear.y + up, ear.z + north), .75f * nature * (shore ? 5 : 3), 1); }
            ushort? boat = p.Boat != null ? p.Boat.Id : null; if (boat != lastBoat) { lastBoat = boat; feet.Clear(); } if (p.Body.Swimming || !p.Body.Grounded || p.LureCam) { feet.Clear(); return; }
            Vector3 at = boat != null ? p.DeckSpot : p.Pos; float hit = feet.Step(dt, at.x, at.z); if (hit > 0) Put(boat != null || dock ? "Step" : "StepSand", p.Pos, hit * .30f * fx, 1);
        }

        // ---- for the simulation ----------------------------------------------------------------------------------------------

        /// <summary>The recordings that the reef's simulation plays by itself, as plain samples. Null when a clip can't be read; then the simulation makes its own sounds.</summary>
        public static Takes TakesOf(GameAssets a)
        {
            var t = new Takes(); foreach (var (take, name) in new[] { (Take.DragClick, "DragClick"), (Take.Splash, "Splash"), (Take.BigSplash, "BigSplash"), (Take.FishSplash, "FishSplash"), (Take.FishFlop, "FishFlop"), (Take.Drain, "Drain"), (Take.HullKnock, "HullKnock"), (Take.Step, "Step"), (Take.Plop, "Plop") })
            {
                var from = a.Sounds(name); var into = new float[from.Length][]; for (int i = 0; i < from.Length; i++) if ((into[i] = Samples(from[i])) == null) return null; t.Set(take, into);
            }
            var reel = Samples(a.Clip("ReelTurn")); if (reel == null) return null; t.SetReel(reel); return t;
        }
        static float[] Samples(AudioClip c)
        {
            if (c.loadState != AudioDataLoadState.Loaded) c.LoadAudioData(); var x = new float[c.samples * c.channels]; if (c.channels != 1 || c.frequency != 48000 || !c.GetData(x, 0)) { Debug.LogWarning($"[LVN] sound: {c.name} can't be read ({c.frequency} Hz, {c.channels} channels, {c.loadState})"); return null; } return x;
        }
    }
}
