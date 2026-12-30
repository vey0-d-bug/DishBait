using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>
    /// How one species' eyes are built and used. Head frame: +Z snout, +Y up, +X right. A flatfish lies with its eyed side up.
    /// [M] measured in this species, [R] measured in a related or stand-in species, [E] estimate. Sources are in fish-eyes.md.
    /// </summary>
    public sealed class EyeProfile
    {
        public Vector3 AxisL, AxisR;          // line of sight at rest
        public Vector3 PosL, PosR;            // eyeball centre, in body lengths from the fish's middle
        public float Range = 20;              // degrees the eye can swing from rest [E]
        public float Twist = 20;              // degrees it can spin about its line of sight [E]
        public bool Yoked = true;             // both eyes flick together
        public float Hold = 0.95f;            // share of a head turn that the eyes cancel [R] goldfish 0.95 +- 0.10
        public float HoldSplit;               // extra for the eye on the outside of a turn, taken off the inside one [R] direction only
        public float Level = 0.7f;            // share of a lasting tilt that the eyes keep cancelling [E]
        public float TrackSpeed = 14;         // deg/s of smooth following [R]
        public float TrackShare = 0.25f;      // share of the angle to a target that the eye turns through; the wide retina covers the rest [E]
        public float FlickMean = 7, FlickSpread = 3, VerticalShare = 0.35f; // degrees [E]
        public float[] FlicksPerMinute;       // by EyeMood
        public float[] Raise;                 // by EyeMood, 0 sunk .. 1 fully raised on its turret
        public float BinocularHalf = 20;      // degrees off the nose within which both eyes turn in [E]
        public float DarkLight = 0.004f;      // light, 0..1, below which it stops following things by sight [E]

        static Vector3 N(float x, float y, float z) => new Vector3(x, y, z).normalized;

        //                                                                 Rest Cruise Feed Look Stalk Strike Hooked Flee Held Buried
        public static readonly EyeProfile RainbowTrout = new()
        {
            AxisL = N(-1, .16f, .14f), AxisR = N(1, .16f, .14f), PosL = new Vector3(-.024f, .014f, .415f), PosR = new Vector3(.024f, .014f, .415f),
            Range = 20, HoldSplit = 0.05f, FlicksPerMinute = new float[]      { 6,   14,    26,  20,  4,    0,     36,    20,  10,  6 },
            Raise = new float[]                                               { 1,   1,     1,   1,   1,    1,     1,     1,   1,   1 },
        };
        public static readonly EyeProfile SummerFlounder = new()
        {
            // Left-eyed: EyeL is the lower eye beside the mouth, EyeR is the one that migrated over the top of the head.
            AxisL = N(-.52f, 1, .20f), AxisR = N(.55f, 1, .20f), PosL = new Vector3(.011f, .026f, .408f), PosR = new Vector3(.046f, .027f, .388f),
            Range = 30, Yoked = false, TrackShare = 0.4f, FlickMean = 12, FlickSpread = 6, VerticalShare = 1f, BinocularHalf = 180,
            // Rest, Cruise, Feed and Look follow Olla 1972 [M]: up to 6-8 a minute lying down, 10-30 with the head raised, seldom when buried.
            FlicksPerMinute = new float[]                                     { 5,   7,     18,  26,  4,    0,     24,    10,  6,   .5f },
            Raise = new float[]                                               { .7f, .85f,  1,   1,   1,    .5f,   .5f,   .3f, .4f, .8f },
        };
        /// <summary>Species without a profile yet borrow the nearest one.</summary>
        public static EyeProfile For(SpeciesId s) => s switch { SpeciesId.SummerFlounder or SpeciesId.AtlanticHalibut => SummerFlounder, SpeciesId.ClearnoseSkate => ClearnoseSkate, _ => RainbowTrout };
        /// <summary>Eyes on top of the disc, looking up and out. How often they move is a guess: the numbers of the flounder, without raising them.</summary>
        public static readonly EyeProfile ClearnoseSkate = new()
        {
            AxisL = N(-.72f, .68f, .12f), AxisR = N(.72f, .68f, .12f), PosL = new Vector3(-.0393f, .0377f, .1521f), PosR = new Vector3(.0393f, .0377f, .1521f),
            Range = 14, HoldSplit = 0.05f, FlicksPerMinute = new float[]      { 3,   5,     10,  12,  4,    0,     16,    10,  5,   .5f },
            Raise = new float[]                                               { 1,   1,     1,   1,   1,    1,     1,     1,   1,   1 },
        };
    }

    public enum EyeMood : byte { Rest, Cruise, Feed, Look, Stalk, Strike, Hooked, Flee, Held, Buried }

    public struct EyeInput
    {
        public Vector3 HeadPos; public Quaternion HeadRot;  // world pose of whatever the eye bones hang from
        public float Length;                                // metres
        public EyeMood Mood;
        public bool HasTarget; public Vector3 Target;       // the lure, in the world
        public float TurnAhead;                             // degrees of yaw about to happen, right positive; 0 if unknown
        public float Stamina, Light;                        // 0..1
        public bool Insensible;                             // killed or stunned: the eyes no longer hold level
    }

    /// <summary>
    /// Both eyes of one fish. Call Step once a frame, then set
    ///   eyeBone.localRotation = eyes.Left * restLocalRotation;
    /// The eyes hold still against the head's motion, jump in quick flicks, and follow a target, within what the species can do.
    /// </summary>
    public sealed class FishEyes
    {
        struct Eye { public Vector3 Axis, Pos; public Quaternion Q, To; public bool Moving; public float T, Dur, Next, Lost, Rest; public int Side; }

        public readonly EyeProfile P;
        public Quaternion Left => l.Q; public Quaternion Right => r.Q;
        public float Raise { get; private set; }            // 0..1
        public int Flicks { get; private set; }             // counted per movement, for tests
        Eye l, r; readonly Rng rng; Quaternion head; Vector3 at; bool begun; EyeMood mood; float turnWait;
        const float MaxStep = 1f / 120f, Blunt = 4f;        // Blunt: degrees off target that the fish lets pass

        public FishEyes(EyeProfile p, ulong seed)
        {
            P = p; rng = new Rng(seed);
            l = new Eye { Axis = p.AxisL, Pos = p.PosL, Q = Quaternion.identity, Side = -1, Next = rng.Range(.2f, 3f) };
            r = new Eye { Axis = p.AxisR, Pos = p.PosR, Q = Quaternion.identity, Side = 1, Next = rng.Range(.2f, 3f) };
        }

        public static EyeMood MoodOf(FishMode m, bool held, bool buried = false) => held ? EyeMood.Held : buried ? EyeMood.Buried : m switch
        {
            FishMode.Rest => EyeMood.Rest, FishMode.Feed => EyeMood.Feed, FishMode.Investigate => EyeMood.Look, FishMode.Stalk => EyeMood.Stalk,
            FishMode.Strike => EyeMood.Strike, FishMode.Hooked => EyeMood.Hooked, FishMode.Flee => EyeMood.Flee, _ => EyeMood.Cruise
        };

        /// <summary>World direction an eye looks along.</summary>
        public Vector3 Sight(bool left) => head * ((left ? l.Q : r.Q) * (left ? l.Axis : r.Axis));
        /// <summary>Degrees an eye has swung from rest.</summary>
        public float Swing(bool left) => left ? Vector3.Angle(l.Q * l.Axis, l.Axis) : Vector3.Angle(r.Q * r.Axis, r.Axis);

        public void Step(float dt, in EyeInput i)
        {
            if (dt <= 0) return;
            if (!begun) { begun = true; head = i.HeadRot; at = i.HeadPos; mood = i.Mood; Raise = P.Raise[(int)i.Mood]; }
            // A respawn or a cut is not a head movement.
            if (Quaternion.Angle(head, i.HeadRot) > 45f && dt < .1f || (i.HeadPos - at).magnitude > 1f + 12f * dt) { head = i.HeadRot; l.Q = r.Q = Quaternion.identity; l.Moving = r.Moving = false; }
            at = i.HeadPos;
            // A new event is worth a look: react within about a sixth of a second instead of at the next idle flick.
            if (i.Mood != mood) { mood = i.Mood; if (mood is EyeMood.Look or EyeMood.Flee or EyeMood.Hooked) { l.Next = Mathf.Min(l.Next, rng.Range(.10f, .22f)); r.Next = Mathf.Min(r.Next, rng.Range(.10f, .30f)); } }
            int n = Mathf.Clamp(Mathf.CeilToInt(dt / MaxStep), 1, 60); Quaternion from = head; float h = dt / n;
            for (int k = 1; k <= n; k++) { Quaternion to = k == n ? i.HeadRot : Quaternion.Slerp(from, i.HeadRot, k / (float)n); Sub(h, Quaternion.Inverse(head) * to, i, to); head = to; }
            Raise = Mathf.Lerp(Raise, i.Insensible ? .5f : P.Raise[(int)i.Mood], 1f - Mathf.Exp(-dt / .18f));
        }

        void Sub(float dt, Quaternion turn, in EyeInput i, Quaternion now)
        {
            if (i.Insensible) { l.Moving = r.Moving = false; float k = 1f - Mathf.Exp(-dt / 1.5f); l.Q = Quaternion.Slerp(l.Q, Quaternion.identity, k); r.Q = Quaternion.Slerp(r.Q, Quaternion.identity, k); return; }
            float yaw = Mathf.DeltaAngle(0, Yaw(turn));
            Quaternion centre = LevelCentre(now);
            Counter(ref l, turn, yaw); Counter(ref r, turn, yaw);
            bool sees = i.HasTarget && i.Light > P.DarkLight && (i.Mood is EyeMood.Look or EyeMood.Stalk or EyeMood.Strike), still = P.FlicksPerMinute[(int)i.Mood] <= 0;
            Quaternion goalL = Quaternion.identity, goalR = Quaternion.identity; bool onL = false, onR = false;
            if (sees) Aim(i, now, out goalL, out goalR, out onL, out onR);

            turnWait -= dt;
            if (Mathf.Abs(i.TurnAhead) > 6f && turnWait <= 0 && !l.Moving && !r.Moving && !sees)
            {   // The eyes jump into a turn just before the head goes, then hold still in the world while the head comes round.
                float a = Mathf.Sign(i.TurnAhead) * Mathf.Min(P.Range * .65f, Mathf.Abs(i.TurnAhead) * .7f); var into = Quaternion.AngleAxis(a, Vector3.up) * centre;
                Go(ref l, into, i.Stamina); Go(ref r, into, i.Stamina); turnWait = .45f; Flicks++;
            }
            else if (P.Yoked)
            {
                // One clock for the pair. The leading eye is the one that is furthest out.
                bool lead = Out(l, centre) > Out(r, centre);
                if (sees) { Follow(ref l, goalL, dt); Follow(ref r, goalR, dt); }
                bool lost = sees && ((onL && l.Lost > .12f) || (onR && r.Lost > .12f));
                l.Next -= dt; bool idle = !still && l.Next <= 0, reset = Mathf.Max(Out(l, centre), Out(r, centre)) > .8f;
                if (!l.Moving && !r.Moving && l.Rest <= 0 && (lost || idle || reset))
                {
                    if (sees && !idle || sees && i.Mood != EyeMood.Look) { Go(ref l, goalL, i.Stamina); Go(ref r, goalR, i.Stamina); }
                    else { var j = reset ? ResetTo(lead ? l : r, centre) : sees ? Glance(lead ? goalL : goalR, l.Axis, .5f) : Glance(centre, l.Axis, 1f); Go(ref l, j, i.Stamina); Go(ref r, j, i.Stamina); }
                    Flicks++; Wait(ref l, i);
                }
            }
            else { Alone(ref l, goalL, onL, centre, i, dt); Alone(ref r, goalR, onR, centre, i, dt); }
            Settle(ref l, centre, sees, dt); Settle(ref r, centre, sees, dt);
        }

        /// <summary>An eye that keeps its own time, as in a flatfish.</summary>
        void Alone(ref Eye e, Quaternion goal, bool on, Quaternion centre, in EyeInput i, float dt)
        {
            if (on) Follow(ref e, goal, dt);
            e.Next -= dt; bool idle = e.Next <= 0 && P.FlicksPerMinute[(int)i.Mood] > 0, lost = on && e.Lost > .12f, reset = Out(e, centre) > .8f;
            if (e.Moving || e.Rest > 0 || !(idle || lost || reset)) return;
            Go(ref e, on && i.Mood != EyeMood.Look || lost ? goal : reset ? ResetTo(e, centre) : on ? Glance(goal, e.Axis, .5f) : Glance(centre, e.Axis, 1f), i.Stamina); Flicks++; Wait(ref e, i);
        }

        /// <summary>Turns the eye against the head, so that it keeps looking at the same place in the world.</summary>
        void Counter(ref Eye e, Quaternion turn, float yaw)
        {
            float g = P.Hold + (Mathf.Abs(yaw) > 1e-4f ? -Mathf.Sign(yaw) * e.Side * P.HoldSplit : 0);
            e.Q = Limit(Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(turn), Mathf.Clamp01(g)) * e.Q, e.Axis);
        }

        /// <summary>Where the eyes rest when the body stays tipped over: part of the way back to level.</summary>
        Quaternion LevelCentre(Quaternion now)
        {
            Vector3 up = Quaternion.Inverse(now) * Vector3.up; float a = Vector3.Angle(Vector3.up, up); if (a < .01f) return Quaternion.identity;
            Vector3 ax = Vector3.Cross(Vector3.up, up); if (ax.sqrMagnitude < 1e-6f) return Quaternion.identity;
            // The answer grows with the sine of the tilt: strongest on its side, gone when fully upside down.
            return Quaternion.AngleAxis(Mathf.Min(P.Range * .9f, Mathf.Sin(a * Mathf.Deg2Rad) * 57.3f * P.Level), ax.normalized);
        }

        void Aim(in EyeInput i, Quaternion now, out Quaternion gl, out Quaternion gr, out bool onL, out bool onR)
        {
            Vector3 to = Quaternion.Inverse(now) * (i.Target - i.HeadPos); float len = Mathf.Max(.05f, i.Length);
            Vector3 dl = (to - l.Pos * len).normalized, dr = (to - r.Pos * len).normalized;
            gl = Limit(Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(l.Axis, dl), P.TrackShare), l.Axis);
            gr = Limit(Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(r.Axis, dr), P.TrackShare), r.Axis);
            if (!P.Yoked)
            {   // First one eye finds the thing while the other keeps watch. Both lock on once the fish commits.
                onL = onR = true; if (i.Mood == EyeMood.Look) { bool left = Vector3.Angle(l.Axis, dl) < Vector3.Angle(r.Axis, dr); onL = left; onR = !left; }
                return;
            }
            // Ahead of the nose both eyes turn in. To one side, the eye on that side leads and the other goes along.
            float off = Vector3.Angle(Vector3.forward, to); onL = onR = true;
            if (off > P.BinocularHalf) { if (to.x < 0) { gr = Limit(gl, r.Axis); onR = false; } else { gl = Limit(gr, l.Axis); onL = false; } }
        }

        void Follow(ref Eye e, Quaternion goal, float dt)
        {
            float off = Quaternion.Angle(e.Q, goal); if (e.Moving) { e.To = goal; e.Lost = 0; return; }
            e.Lost = off > Blunt ? e.Lost + dt : 0;
            if (off > .01f) e.Q = Quaternion.Slerp(e.Q, goal, Mathf.Clamp01(P.TrackSpeed * dt / off));
        }

        Quaternion Glance(Quaternion around, Vector3 axis, float size)
        {
            float a = Mathf.Max(2f, P.FlickMean + rng.Gaussian() * P.FlickSpread) * size * (rng.Chance(.5f) ? 1 : -1), b = rng.Gaussian() * P.FlickMean * P.VerticalShare * size;
            // Side to side as the fish sees it: about head-up for a side-facing eye, about the body's long and cross axes for one that faces up.
            Vector3 side = Mathf.Abs(axis.y) > .7f ? Vector3.right : Vector3.up, over = Vector3.Cross(axis, side).normalized;
            return Quaternion.AngleAxis(a, side) * Quaternion.AngleAxis(b, over) * around;
        }

        /// <summary>From one end of the range back past the middle, as in the quick beat while a fish turns.</summary>
        Quaternion ResetTo(in Eye e, Quaternion centre) => Quaternion.Slerp(Quaternion.identity, centre * Quaternion.Inverse(e.Q), rng.Range(1.2f, 1.6f) * .625f) * e.Q;

        void Go(ref Eye e, Quaternion to, float stamina)
        {
            e.To = Limit(to, e.Axis); float a = Quaternion.Angle(e.Q, e.To); e.Moving = true; e.T = 0; e.Lost = 0;
            e.Dur = (.035f + .0022f * a) * Mathf.Lerp(1.35f, 1f, Mathf.Clamp01(stamina * 2f));   // 10 degrees in about 57 ms [E]
        }

        void Wait(ref Eye e, in EyeInput i)
        {
            float perMin = P.FlicksPerMinute[(int)i.Mood] * (i.Mood is EyeMood.Hooked or EyeMood.Held ? Mathf.Lerp(.35f, 1f, i.Stamina) : 1f);
            // Random waits, with a short pause that no fish skips.
            float mean = perMin > .01f ? 60f / perMin : 1e6f, gap = Mathf.Min(.35f, mean * .3f); e.Next = gap - Mathf.Log(Mathf.Max(1e-4f, 1f - rng.Value)) * (mean - gap);
        }

        void Settle(ref Eye e, Quaternion centre, bool sees, float dt)
        {
            e.Rest -= dt;
            if (e.Moving)
            {
                float s0 = Ease(e.T / e.Dur), s1 = Ease((e.T += dt) / e.Dur); e.Q = Quaternion.Slerp(e.Q, e.To, s0 >= .9999f ? 1f : (s1 - s0) / (1f - s0));
                if (e.T >= e.Dur) { e.Moving = false; e.Rest = .12f; }
            }
            else if (!sees)
            {   // Between flicks the eye barely slips, under a degree a second.
                float off = Quaternion.Angle(e.Q, centre); if (off > .05f) e.Q = Quaternion.Slerp(e.Q, centre, Mathf.Min(.9f, off / 25f) * dt / off);
            }
            e.Q = Limit(e.Q, e.Axis);
        }

        /// <summary>0 at the middle, 1 at the end of what the eye can do.</summary>
        float Out(in Eye e, Quaternion centre)
        {
            Split(e.Q, e.Axis, out _, out float s, out float t); Split(centre, e.Axis, out _, out float s0, out float t0);
            float swing = Vector3.Angle(e.Q * e.Axis, centre * e.Axis);
            return Mathf.Max(swing / Mathf.Max(1f, P.Range), Mathf.Abs(t - t0) / Mathf.Max(1f, P.Twist));
        }

        static float Yaw(Quaternion q) => 2f * Mathf.Atan2(q.y, q.w) * Mathf.Rad2Deg;
        static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * x * (10f + x * (6f * x - 15f)); }

        static void Split(Quaternion q, Vector3 axis, out Quaternion swing, out float swingDeg, out float twistDeg)
        {
            if (q.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            twistDeg = 2f * Mathf.Atan2(q.x * axis.x + q.y * axis.y + q.z * axis.z, q.w) * Mathf.Rad2Deg;
            swing = q * Quaternion.AngleAxis(-twistDeg, axis); swingDeg = Quaternion.Angle(swing, Quaternion.identity);
        }

        Quaternion Limit(Quaternion q, Vector3 axis)
        {
            Split(q, axis, out var swing, out float s, out float t); if (s <= P.Range && Mathf.Abs(t) <= P.Twist) return q;
            if (s > P.Range) swing = Quaternion.Slerp(Quaternion.identity, swing, P.Range / s);
            return swing * Quaternion.AngleAxis(Mathf.Clamp(t, -P.Twist, P.Twist), axis);
        }
    }
}
