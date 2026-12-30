using System;

namespace Leviathan.Core
{
    /// <summary>Picks one of several recordings of the same thing, never the same one twice in a row.</summary>
    public sealed class TakePicker
    {
        readonly Random random; int last = -1; public TakePicker(int seed) { random = new Random(seed); }
        public int Next(int count) { if (count <= 1) return last = 0; int i = random.Next(last >= 0 && last < count ? count - 1 : count); if (last >= 0 && last < count && i >= last) i++; return last = i; }
        /// <summary>A little higher or lower each time, so that a repeated sound doesn't ring like a machine. 1 is as recorded.</summary>
        public float Pitch(float spread) => 1 + ((float)random.NextDouble() * 2 - 1) * spread;
        public float Range(float a, float b) => a + (b - a) * (float)random.NextDouble();
    }

    /// <summary>
    /// An outboard as the ear knows it: it starts when somebody asks for way, follows the throttle with the inertia of its propeller, idles for a while and is then switched off to fish.
    /// Three recordings share the range. Each keeps close to the pitch it was recorded at and hands over to the next, because one recording pulled far up sounds like a toy.
    /// </summary>
    public sealed class EngineVoice
    {
        /// <summary>Seconds of idling before the skipper switches it off.</summary>
        public const float IdlesFor = 8; const float Fast = 11;
        /// <summary>0 at idle, 1 at full revs.</summary>
        public float Revs { get; private set; } /** 0 off, 1 running. */ public float On { get; private set; } /** The engine has been wanted lately. */ public bool Runs => waits < IdlesFor;
        float waits = IdlesFor;
        /// <summary>throttle: -1..1. speed: through the water, m/s. For boats whose throttle nobody knows, pass 0 and drives = true, and the speed tells it.</summary>
        public void Step(float dt, float throttle, float speed, bool drives)
        {
            float push = Math.Abs(throttle), way = Math.Clamp(speed / Fast, 0, 1), want = push > .05f ? Math.Clamp(.18f + .5f * push + .35f * way, 0, 1) : drives && speed > 1.4f ? Math.Clamp(.12f + .8f * way, 0, 1) : 0;
            waits = want > 0 ? 0 : waits + dt; bool runs = waits < IdlesFor; On = Toward(On, runs ? 1 : 0, dt * (runs ? 2.2f : 1.6f)); if (!runs) want = 0; Revs += (want - Revs) * (1 - (float)Math.Exp(-dt * (want > Revs ? 1.5f : 1.1f)));
        }
        static float Toward(float a, float b, float step) => a < b ? Math.Min(b, a + step) : Math.Max(b, a - step);
        /// <summary>Volume and pitch of recording 0 (idle), 1 (middle) and 2 (high). The volumes add up to the same loudness everywhere.</summary>
        public (float Volume, float Pitch) Layer(int i)
        {
            float x = Revs * 2, near = Math.Max(0, 1 - Math.Abs(x - i)); float loud = .42f + .58f * Revs; return ((float)Math.Sin(near * Math.PI / 2) * loud * On, Math.Clamp(1 + (x - i) * .22f, .75f, 1.3f) * (.8f + .2f * On));
        }
    }

    /// <summary>How loud each ear hears something at a place, given relative to the head: x right, y up, z ahead, m.</summary>
    public static class EarGain
    {
        /// <summary>Up to here a sound keeps its full loudness, m.</summary>
        public const float Near = 3.5f;
        public static (float Left, float Right) Of(float x, float y, float z)
        {
            float d = (float)Math.Sqrt(x * x + y * y + z * z), far = Near / Math.Max(Near, d), side = d > .01f ? .75f * x / d : 0, turn = (side + 1) * (float)Math.PI / 4, behind = z < 0 && d > .01f ? 1 + .12f * z / d : 1; return (1.414f * far * behind * (float)Math.Cos(turn), 1.414f * far * behind * (float)Math.Sin(turn));
        }
    }

    /// <summary>
    /// Hears water strike the hull: a side or the bow that comes down and is stopped by the sea. Fed with the height of one point of the boat over the water beside it, it answers with the strength of the blow, 0..1, or 0.
    /// </summary>
    public sealed class SlapEar
    {
        /// <summary>Slower than this, m/s, water only laps. The bed of water along the hull has that sound.</summary>
        public const float Least = .38f;
        float was, speed, rest; bool known, struck;
        /// <summary>gap = height of the point over the water, m.</summary>
        public float Step(float dt, float gap)
        {
            if (dt <= 1e-5f) return 0; rest -= dt; if (!known) { known = true; was = gap; speed = 0; return 0; } float raw = (gap - was) / dt; was = gap; if (Math.Abs(raw) > 12) { speed = 0; return 0; } /* a jump of the whole boat */
            float before = speed; speed += (raw - speed) * (1 - (float)Math.Exp(-dt * 18)); if (speed > 0) struck = false; /* one blow each time it comes down */ if (before < -Least && speed > before && rest <= 0 && !struck) { struck = true; rest = .45f; return Math.Clamp((-before - Least) / 1.4f + .05f, .05f, 1); } return 0;
        }
        public void Clear() => known = false;
    }

    /// <summary>Several places on one hull. A blow at one of them silences all for a while, so that a drifting boat isn't knocked all the time; a hard blow is let through sooner.</summary>
    public sealed class HullBlows
    {
        readonly SlapEar[] ears; float quiet; public HullBlows(int places) { ears = new SlapEar[places]; for (int i = 0; i < places; i++) ears[i] = new SlapEar(); }
        public void Wait(float dt) => quiet -= dt;
        /// <summary>How hard the sea strikes this place now, 0 for not at all. Call Wait once a frame first.</summary>
        public float Step(int place, float dt, float gap) { float hit = ears[place].Step(dt, gap); if (hit <= 0 || quiet > 5 * hit) return 0; quiet = 7; return hit; }
    }

    /// <summary>When the next bird calls, and which. Gulls and terns fly by day and stay down in a storm; terns leave New Jersey for the winter, but the reef is fished in summer.</summary>
    public sealed class BirdCalls
    {
        readonly TakePicker pick; float wait = 4; public BirdCalls(int seed) { pick = new TakePicker(seed); }
        /// <summary>0 at night and in a storm, 1 on a fair day.</summary>
        public static float Active(float hour, float wind, float rain) { float day = Math.Clamp(Math.Min(hour - 5, 21 - hour), 0, 1); return day * (1 - Math.Clamp((wind - 10) / 8, 0, 1)) * (1 - .8f * Math.Clamp(rain, 0, 1)); }
        /// <summary>True when one calls now. east, up and north place it around the listener in metres.</summary>
        public bool Step(float dt, float active, out bool tern, out float east, out float up, out float north)
        {
            tern = false; east = up = north = 0; if (active <= .01f) return false; wait -= dt * active; if (wait > 0) return false; bool answers = pick.Range(0, 1) < .3f; wait = answers ? pick.Range(1.2f, 2.8f) : pick.Range(7, 24);
            tern = pick.Range(0, 1) < .45f; float turn = pick.Range(0, 2 * (float)Math.PI), far = pick.Range(18, 75); east = far * (float)Math.Cos(turn); north = far * (float)Math.Sin(turn); up = pick.Range(7, 22); return true;
        }
    }

    /// <summary>Turns movement over the deck into footfalls.</summary>
    public sealed class Footfalls
    {
        float walked, x, z; bool known; public void Clear() => known = false;
        /// <summary>Place on the deck or the ground, metres. Answers 0 between steps, otherwise how hard the foot lands, 0..1.</summary>
        public float Step(float dt, float nowX, float nowZ)
        {
            if (!known) { known = true; x = nowX; z = nowZ; walked = .4f; return 0; } float dx = nowX - x, dz = nowZ - z, d = (float)Math.Sqrt(dx * dx + dz * dz); x = nowX; z = nowZ; if (d > .6f || dt <= 1e-5f) return 0; float v = d / dt; if (v < .12f) { walked = Math.Min(.45f, walked + dt * .3f); return 0; }
            walked += d; float stride = .55f + .16f * Math.Min(v, 4); if (walked < stride) return 0; walked = 0; return Math.Clamp(.35f + .16f * v, 0, 1);
        }
    }
}
