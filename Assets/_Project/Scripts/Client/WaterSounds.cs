using System.Collections.Generic;
using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.Feel;
using Leviathan.Net;
using Leviathan.Reef;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>
    /// The recorded-style water of the Jersey reef: sea, hull, rain, surf and the splashes. The files are private and never in the repository, see docs/WATERSOUNDS.md.
    /// Without them Here is false, nothing in this class plays, and the synthesized sounds go on as before.
    /// </summary>
    public sealed class WaterSounds
    {
        /// <summary>Files are named Water_ + name for loops, Water_ + cue + _a, _b, ... for single sounds, light ones first.</summary>
        public const string Prefix = "Water_"; const int MostVoices = 24;
        static readonly string[] Loops = { "Open", "Drift", "Wake", "RainLight", "RainMid", "RainHeavy", "Beach", "Breakers", "Below" };
        readonly Dictionary<string, AudioSource> loops = new(); readonly Dictionary<WaterCue, AudioClip[]> takes = new(); readonly List<AudioSource> voices = new(); readonly List<(float At, WaterMoment What)> later = new();
        readonly Transform root; readonly TakePicker random = new(System.Environment.TickCount); readonly SurfaceWatch watch; readonly LandingNetState[] nets = new LandingNetState[64]; readonly HashSet<uint> inNet = new();
        float under, shore = float.PositiveInfinity, look, sinkerAt = -9, coverAt = -9; bool wasUnder, tied, here; BoatView boat; Vector3 sinker;

        /// <summary>All files are there.</summary>
        public bool Ready { get; }
        /// <summary>It plays right now: the files are there and the player is on the reef.</summary>
        public bool Here => Ready && here;

        public WaterSounds(GameAssets bank, GameObject director)
        {
            root = new GameObject("Water").transform; root.SetParent(director.transform, false); watch = new SurfaceWatch(random); var clips = new Dictionary<string, AudioClip>(); foreach (var c in bank.Clips) if (c != null && c.name.StartsWith(Prefix)) clips[c.name.Substring(Prefix.Length)] = c; if (clips.Count == 0) return;
            var missing = new List<string>(); foreach (string n in Loops) if (!clips.ContainsKey(n)) missing.Add(n);
            foreach (WaterCue k in System.Enum.GetValues(typeof(WaterCue))) { if (k == WaterCue.None) continue; var all = new List<AudioClip>(); for (char x = 'a'; clips.TryGetValue(k + "_" + x, out var c); x++) all.Add(c); if (all.Count == 0) missing.Add(k + "_a"); takes[k] = all.ToArray(); }
            if (missing.Count > 0) { Debug.LogWarning("[LVN] water sounds: left out, because these are missing: " + string.Join(", ", missing)); return; }
            // Sounds above the water sit on the director, whose filter dulls them for a diver. The one from below must not go through it.
            foreach (string n in Loops) { var s = (n == "Below" ? root.gameObject : director).AddComponent<AudioSource>(); s.clip = clips[n]; s.loop = true; s.volume = 0; s.playOnAwake = false; s.time = random.Next(0, .9f) * s.clip.length; s.Play(); loops[n] = s; }
            Ready = true;
        }

        // ---- moments ---------------------------------------------------------------------------------------------------------

        /// <summary>One sound at a place. Safe to call at any time: it does nothing without the files or away from the reef.</summary>
        public void Play(WaterCue kind, Vector3 at, float strength) => Play(new WaterMoment { Kind = kind, At = at, Strength = strength });
        void Play(in WaterMoment m)
        {
            if (!Here || !takes.TryGetValue(m.Kind, out var all)) return; var s = Voice(); if (s == null) return; bool own = m.Kind is WaterCue.Dive or WaterCue.Surface;
            s.clip = all[random.Pick(m.Kind, all.Length, m.Strength)]; s.transform.position = m.At; s.spatialBlend = own ? 0 : 1; s.pitch = random.Next(.96f, 1.04f); s.volume = WaterMix.Loud(m.Strength) * AudioDirector.Effects * (own ? 1 : 1 - .7f * under); s.Play();
        }
        /// <summary>A free voice, or a new one. A sound that is playing is never cut off for another: with every voice busy the new one stays out.</summary>
        AudioSource Voice()
        {
            foreach (var v in voices) if (!v.isPlaying) return v; if (voices.Count >= MostVoices) return null; var s = new GameObject("Water voice").AddComponent<AudioSource>(); s.transform.SetParent(root, false); s.playOnAwake = false; s.dopplerLevel = 0; s.minDistance = 4; s.maxDistance = 120; voices.Add(s); return s;
        }
        /// <summary>A fish comes down on the deck: a few flops that get weaker and farther apart. at is where the angler stands.</summary>
        public void Landed(Vector3 at, float kg)
        {
            if (!Here) return; float t = Time.time + .15f, s = WaterMix.WeightStrength(kg); int n = 4 + (int)random.Next(0, 3); for (int i = 0; i < n; i++) { later.Add((t, new WaterMoment { Kind = WaterCue.Flop, At = at + new Vector3(random.Next(-.3f, .3f), .1f, random.Next(-.3f, .3f)), Strength = s * (1 - .12f * i) })); t += random.Next(.14f, .4f) * (1 + .3f * i); }
        }
        /// <summary>Where an angler of this PC stands: the player or an AI angler.</summary>
        static Vector3 Deck(App app, uint id) { if (id == app.Net.Id || !app.Net.Players.TryGetValue(id, out var t)) return app.Player.Pos; return t.B.Boat >= 0 && app.Boats.TryGetValue((ushort)t.B.Boat, out var b) ? b.transform.TransformPoint(t.B.DeckPos) : t.B.Pos; }
        ReefSim known;
        /// <summary>A fish is let go at the surface.</summary>
        public void Released(Vector3 at, float kg) { at.y = 0; Play(WaterCue.Release, at, WaterMix.WeightStrength(kg)); }
        /// <summary>The line parts. False when the old sound has to do.</summary>
        public bool Snapped(Vector3 at) { if (!Here) return false; Play(WaterCue.LineSnap, at, .7f); return true; }

        // ---- every frame -----------------------------------------------------------------------------------------------------

        /// <summary>The lasting sounds, the camera going under, and the ropes. Call it before the rest of the mix, which leaves out what plays here.</summary>
        public void Tick(App app, in WorldState w, bool below, bool indoors, float dt)
        {
            if (!Ready) return; bool now = w.Sector == SectorId.JerseyReef; if (now != here) { here = now; later.Clear(); watch.Clear(); wasUnder = below; boat = null; shore = float.PositiveInfinity; look = 0; }
            under = Mathf.MoveTowards(under, below ? 1 : 0, dt * 4); if (here && !indoors && below != wasUnder && Time.time - coverAt > .4f) { coverAt = Time.time; wasUnder = below; Play(below ? WaterCue.Dive : WaterCue.Surface, app.Cam.transform.position, .6f); } if (indoors) wasUnder = below;
            var mine = app.Player.Boat; if (mine != null && mine == boat && mine.Tied && !tied) Play(WaterCue.Rope, mine.transform.position + Vector3.up, .5f); boat = mine; tied = mine != null && mine.Tied;
            if ((look -= dt) <= 0) { look = .5f; var p = app.Player.Pos; shore = here && app.Bed(w.Sector) is { } bed ? WaterMix.Shore(bed.HeightAt, p.x, p.z, .3f) : float.PositiveInfinity; }
            var l = here ? WaterMix.Levels(mine != null ? Mathf.Abs(mine.Speed) : -1, w.Weather.Rain, Mathf.InverseLerp(10, 22, w.Weather.WindSpeed), shore, below, indoors) : default;
            Set("Open", l.Open, dt); Set("Drift", l.Drift, dt); Set("Wake", l.Wake, dt); Set("RainLight", l.RainLight, dt); Set("RainMid", l.RainMid, dt); Set("RainHeavy", l.RainHeavy, dt); Set("Beach", l.Beach, dt); Set("Breakers", l.Breakers, dt); Set("Below", l.Below, dt * 2);
            for (int i = later.Count - 1; i >= 0; i--) if (Time.time >= later[i].At) { var m = later[i].What; later.RemoveAt(i); Play(m); }
        }
        void Set(string n, float v, float dt) { var s = loops[n]; s.volume = Mathf.MoveTowards(s.volume, v * AudioDirector.Nature, dt * .8f); }

        /// <summary>What the reef simulation knows: sinkers and nets of everybody, friends too, and fish at the surface. fish holds the first count places as they are drawn.</summary>
        public void Reef(App app, ReefSim sim, FishAgentState[] fish, int count, float dt)
        {
            if (sim != known) { known = sim; sim.Net.Landed += f => Landed(Deck(app, f.AnglerId), f.Kg); } var heard = sim.Feel.Sound.Recorded; heard.On = Here; while (heard.TryTake(out var m))
            {
                // A light rig bobs in the waves and enters them again and again. That is one splash, not five.
                if (m.Kind == WaterCue.SinkerIn) { if (Time.time - sinkerAt < .25f && ((Vector3)m.At - sinker).sqrMagnitude < 4) continue; sinkerAt = Time.time; sinker = m.At; } Play(m);
            }
            if (!Here) return; inNet.Clear(); int n = ((IFeedbackContext)sim).Nets?.CopyNets(nets) ?? 0; for (int i = 0; i < n; i++) if (nets[i].InHand != 0) inNet.Add(nets[i].FishInside);
            watch.Begin(); for (int i = 0; i < count; i++)
            {
                ref var f = ref fish[i]; if (f.Activity != FishActivity.Hooked || f.Position.y < -2.5f || inNet.Contains(f.FishId)) continue; Play(watch.Step(f, sim.Sea.Sample(f.Position.x, f.Position.z, sim.Time).Height, dt));
            }
            watch.End();
        }
    }
}
