using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Feel
{
    public enum WaterCue : byte { None, SinkerIn, FishOut, FishBack, Thrash, NetOut, Flop, Release, Dive, Surface, LineSnap, Rope }

    /// <summary>One moment that has a sound of its own. Strength 0..1 picks between a light and a strong take and sets the loudness.</summary>
    public struct WaterMoment { public WaterCue Kind; public float3 At; public float Strength; }

    /// <summary>How loud each lasting water sound is, 0..1, before the player's volume.</summary>
    public struct WaterLevels { public float Open, Drift, Wake, RainLight, RainMid, RainHeavy, Beach, Breakers, Below; }

    /// <summary>
    /// Decides which water sounds play and how loud. It knows nothing of files or of Unity, so it can be tested without either. WaterSounds in the client plays what it says.
    /// </summary>
    public static class WaterMix
    {
        /// <summary>Another step takes over at these speeds through the water, m/s: below the first the hull only laps, from the second the wake is all there is.</summary>
        public const float Drifting = .8f, Underway = 4;
        /// <summary>Surf on a beach is heard this far, and breakers from farther out. Metres.</summary>
        public const float BeachReach = 120, BreakerReach = 450;

        public static float Smooth(float from, float to, float x) { float t = Math.Clamp((x - from) / (to - from), 0, 1); return t * t * (3 - 2 * t); }

        /// <summary>boatSpeed is negative when the player isn't on a boat. shore is the distance to dry land, infinite when there is none near. storm and rain are 0..1.</summary>
        public static WaterLevels Levels(float boatSpeed, float rain, float storm, float shore, bool under, bool indoors)
        {
            WaterLevels l = default; if (under) { l.Below = indoors ? 0 : 1; return l; } float air = indoors ? .25f : 1, wake = boatSpeed < 0 ? 0 : Smooth(Drifting, Underway, boatSpeed);
            l.Open = .9f * (1 - .5f * storm) * (1 - .5f * wake) * air; if (boatSpeed >= 0) { l.Drift = .55f * (float)Math.Sqrt(1 - wake) * air; l.Wake = (float)Math.Sqrt(wake) * air; }
            if (rain > .02f) { float all = (.35f + .55f * Math.Min(1, rain)) * Math.Min(1, (rain - .02f) / .1f) * air, mid = Smooth(.15f, .45f, rain), heavy = Smooth(.5f, .85f, rain); l.RainLight = all * (float)Math.Sqrt(1 - mid); l.RainMid = all * (float)Math.Sqrt(mid * (1 - heavy)); l.RainHeavy = all * (float)Math.Sqrt(heavy); }
            float near = 1 - Smooth(12, BeachReach, shore), far = 1 - Smooth(60, BreakerReach, shore), sea = .7f + .3f * storm; l.Beach = .8f * near * sea * air; l.Breakers = .7f * far * (1 - .6f * near) * sea * air; return l;
        }

        /// <summary>Distance to the nearest dry land in metres, up to the reach of the breakers, or infinite. height is the ground above mean sea level.</summary>
        public static float Shore(Func<float, float, float> height, float x, float z, float sea)
        {
            for (float r = 5; r <= BreakerReach; r *= 1.35f) for (int i = 0; i < 24; i++) { double a = i * Math.PI / 12 + r; if (height(x + r * (float)Math.Cos(a), z + r * (float)Math.Sin(a)) > sea) return r; } return float.PositiveInfinity;
        }

        /// <summary>A sinker's splash as the rod posts it: about 150 dB when it is lowered in, 170 when it is dropped from the tip.</summary>
        public static float SinkerStrength(float splDb) => Math.Clamp((splDb - 148) / 22, .1f, 1);
        /// <summary>Half a kilo is light, five kilos are as strong as it gets.</summary>
        public static float WeightStrength(float kg) => Math.Clamp((float)Math.Sqrt(Math.Max(0, kg) / 5), .15f, 1);
        /// <summary>Even a light one is well heard: 0.45 to 1.</summary>
        public static float Loud(float strength) => .45f + .55f * Math.Clamp(strength, 0, 1);
    }

    /// <summary>Picks one of several takes, ordered from light to strong. Never the same one twice in a row.</summary>
    public sealed class TakePicker
    {
        readonly System.Random random; readonly Dictionary<WaterCue, int> last = new(); public TakePicker(int seed) { random = new System.Random(seed); }
        public float Next(float from, float to) => from + (to - from) * (float)random.NextDouble();
        public int Pick(WaterCue kind, int takes, float strength)
        {
            if (takes < 2) return 0; int was = last.TryGetValue(kind, out int w) ? w : -1, middle = (int)Math.Round(Math.Clamp(strength, 0, 1) * (takes - 1)), low = Math.Max(0, middle - 1), high = Math.Min(takes - 1, middle + 1), n = high - low + 1; bool skip = was >= low && was <= high;
            int k = low + random.Next(skip ? n - 1 : n); if (skip && k >= was) k++; last[kind] = k; return k;
        }
    }

    /// <summary>
    /// Watches fish near the surface and says when one breaks it, falls back or thrashes there. Only fish on a line are watched. One in a net is lifted out by hand, which isn't a leap.
    /// </summary>
    public sealed class SurfaceWatch
    {
        sealed class Track { public bool Out, Seen; public float Since, Rest; }
        readonly Dictionary<uint, Track> tracks = new(); readonly List<uint> gone = new(); readonly TakePicker random; public SurfaceWatch(TakePicker r) { random = r; }
        /// <summary>Below this depth nothing is seen or heard of a fish at the surface.</summary>
        public const float Near = .45f; const float Quiet = .25f;
        public int Watched => tracks.Count; public void Clear() => tracks.Clear();
        public void Begin() { foreach (var t in tracks.Values) t.Seen = false; }
        /// <summary>Call it for every hooked fish near the surface, between Begin and End. surface is the height of the water over it.</summary>
        public WaterMoment Step(in FishAgentState f, float surface, float dt)
        {
            float y = f.Position.y - surface, half = .12f * f.LengthM, speed = (float)Math.Sqrt(f.Velocity.x * f.Velocity.x + f.Velocity.y * f.Velocity.y + f.Velocity.z * f.Velocity.z), size = Math.Clamp(f.LengthM / .8f, .2f, 1); var none = default(WaterMoment);
            if (!tracks.TryGetValue(f.FishId, out var t)) { if (y < -Near) return none; tracks[f.FishId] = t = new Track { Out = y > half, Since = 9 }; t.Seen = true; return none; }
            t.Seen = true; t.Since += dt; t.Rest -= dt; var at = new float3(f.Position.x, surface, f.Position.z); WaterMoment Say(WaterCue k, float s) => new() { Kind = k, At = at, Strength = Math.Clamp(s, 0, 1) };
            // Out and in have a gap between them, so a fish that lies in the surface doesn't rattle.
            if (!t.Out && y > half) { t.Out = true; if (t.Since < Quiet) return none; t.Since = 0; t.Rest = .35f; return Say(WaterCue.FishOut, size * (.4f + .25f * speed)); }
            if (t.Out && y < -half) { t.Out = false; if (t.Since < Quiet) return none; t.Since = 0; t.Rest = .3f; return Say(WaterCue.FishBack, size * (.4f + .25f * speed)); }
            if (y > -Near && speed > .7f && t.Rest <= 0) { t.Rest = random.Next(.45f, 1.1f); return Say(WaterCue.Thrash, size * (.3f + .3f * speed)); }
            return none;
        }
        public void End() { gone.Clear(); foreach (var (id, t) in tracks) if (!t.Seen) gone.Add(id); foreach (uint id in gone) tracks.Remove(id); }
    }
}
