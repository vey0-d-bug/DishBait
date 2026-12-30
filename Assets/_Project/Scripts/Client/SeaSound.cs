using System.Collections.Generic;
using Leviathan.Core;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>
    /// The sound of boats: outboard, bow wave and the blows of the sea on the hull. All of it follows how the boat really moves. The five nearest boats are heard; the engine stands at the transom, so it turns with the boat. The player's own boat has simulated engines, see OutboardEngines; the others have recorded ones.
    /// </summary>
    public sealed class SeaSound
    {
        const int Most = 5; const float Reach = 260; static readonly Vector3 Transom = new(0, .5f, -3.7f); static readonly string[] Layers = { "EngineIdle", "EngineMid", "EngineHigh" };
        /// <summary>Where the sea strikes: bow, and both sides amidships, in the boat's space.</summary>
        static readonly Vector3[] Strikes = { new(0, 0, 3.0f), new(-1.1f, 0, .2f), new(1.1f, 0, .2f) };

        sealed class Voice
        {
            public BoatView Boat; public GameObject Object; public readonly AudioSource[] Engine = new AudioSource[3]; public AudioSource Bow; public AudioLowPassFilter Water, BowWater; public readonly EngineVoice Revs = new(); public readonly HullBlows Blows = new(3);
        }
        readonly AudioDirector director; readonly GameAssets g; readonly List<Voice> voices = new(); readonly List<(float D, BoatView B)> near = new();
        readonly OutboardEngines live; /** Speed of the player's own engines and what they cost, for logs. */ public OutboardEngines.Report Engines => live != null ? live.Now : default;
        public SeaSound(AudioDirector d, GameAssets a) { director = d; g = a; live = OutboardEngines.Create(); }

        Voice Make(BoatView b)
        {
            var v = new Voice { Boat = b, Object = new GameObject("Boat sound") }; Object.DontDestroyOnLoad(v.Object); var stern = Child(v.Object, "Engine", Transom); for (int i = 0; i < 3; i++) v.Engine[i] = Loop(stern, Layers[i], 4, 320); v.Water = Filter(stern); var bow = Child(v.Object, "Bow", new Vector3(0, .1f, 2.6f)); v.Bow = Loop(bow, "BowRush", 4, 120); v.BowWater = Filter(bow); return v;
        }
        static GameObject Child(GameObject o, string n, Vector3 at) { var c = new GameObject(n); c.transform.SetParent(o.transform, false); c.transform.localPosition = at; return c; }
        static AudioLowPassFilter Filter(GameObject o) { var f = o.AddComponent<AudioLowPassFilter>(); f.cutoffFrequency = 22000; return f; }
        AudioSource Loop(GameObject o, string n, float close, float far) { var s = o.AddComponent<AudioSource>(); s.playOnAwake = false; s.clip = g.Clip(n); s.loop = true; s.volume = 0; AudioDirector.Place3D(s, close, far); s.time = Random.value * s.clip.length * .9f; return s; }

        /// <summary>A source that plays nothing costs nothing: it only runs while it can be heard.</summary>
        static void Level(AudioSource s, float volume, float pitch = 1) { s.volume = volume; s.pitch = pitch; if (volume > .002f) { if (!s.isPlaying) s.Play(); } else if (s.isPlaying) s.Pause(); }

        public void Tick(App app, float under, bool away, float dt)
        {
            Vector3 ear = app.Cam.transform.position; near.Clear(); if (!away) foreach (var b in app.Boats.Values) if (b != null) { float d = (b.transform.position - ear).magnitude; if (d < Reach) near.Add((d, b)); } near.Sort((a, b) => a.D.CompareTo(b.D)); if (near.Count > Most) near.RemoveRange(Most, near.Count - Most);
            for (int i = voices.Count - 1; i >= 0; i--) { var v = voices[i]; if (v.Boat != null && near.Exists(n => n.B == v.Boat)) continue; Object.Destroy(v.Object); voices.RemoveAt(i); }
            var own = app.Player.Boat; bool told = false; foreach (var (d, b) in near)
            {
                var v = voices.Find(x => x.Boat == b); if (v == null) voices.Add(v = Make(b)); var t = b.transform; v.Object.transform.SetPositionAndRotation(t.position, t.rotation); bool mine = b == own; float way = b.Speed;
                v.Revs.Step(dt, mine && b.Anchor == AnchorState.Up ? app.Player.Controls.Throttle : 0, way, !mine); float dull = Mathf.Lerp(22000, 500, Mathf.Sqrt(under)); v.Water.cutoffFrequency = v.BowWater.cutoffFrequency = dull;
                float loud = AudioDirector.Fx * (1 - .45f * under) * (mine ? .55f : .75f); bool simulated = mine && !AudioDirector.Muted && live != null && live.Ready && app.Rig != null; if (simulated) { told = true; live.Tick(t, v.Revs.Runs, b.Anchor == AnchorState.Up ? app.Player.Controls.Throttle : 0, way, app.Cam.transform, AudioDirector.Fx * .6f * (1 - .45f * under), dull, app.Rig.Height); }
                for (int k = 0; k < 3; k++) { var (volume, pitch) = v.Revs.Layer(k); Level(v.Engine[k], simulated ? 0 : volume * loud, pitch); } Level(v.Bow, Mathf.Clamp01(Mathf.InverseLerp(.6f, 8, way)) * .9f * AudioDirector.Nature * (1 - .5f * under), Mathf.Lerp(.85f, 1.15f, way / 10));
                if (d > 60 || app.Rig == null) continue; v.Blows.Wait(dt); for (int k = 0; k < Strikes.Length; k++)
                {
                    Vector3 at = t.TransformPoint(Strikes[k]); float hit = v.Blows.Step(k, dt, at.y - app.Rig.Height(at.x, at.z)); if (hit <= 0) continue; at.y = app.Rig.Height(at.x, at.z); if (hit > .55f && k == 0) director.Put("BigSplash", at, hit * .7f * AudioDirector.Nature, 1.15f); director.Put("HullSlap", at, (.06f + .6f * hit) * AudioDirector.Nature, 1.08f - .22f * hit);
                }
            }
            if (!told && live != null) live.Tick(null, false, 0, 0, app.Cam.transform, 0, 20000, null);
        }
    }
}
