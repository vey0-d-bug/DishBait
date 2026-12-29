using System;
using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>
    /// How a standing person keeps their feet: an upside-down pendulum on the ankles, held up by reflexes that lag a little and can only push so hard.
    /// A moving deck, a pulling fish or a sudden stop tips it. What the legs cannot hold costs a step. Used for the player and every other angler.
    /// </summary>
    public sealed class Balance
    {
        public const float Mass = 82, Hip = .95f, Gravity = 9.81f, MaxLean = .30f; const float K = Gravity / Hip, Reflex = .24f, MaxPush = 3.6f;
        Vector2 lean, leanVel, felt, push; Vector3 lastVel, accel; float knee, kneeVel, rest; bool begun;
        /// <summary>Tilt from upright in radians, toward world x and z.</summary>
        public Vector2 Lean => lean;
        /// <summary>How far the knees have given, in metres.</summary>
        public float Knee => knee;
        public int Steps { get; private set; }
        /// <summary>Speed of the step that caught the fall in this update, or zero.</summary>
        public Vector2 Step { get; private set; }
        public Quaternion Rotation => Quaternion.AngleAxis(lean.magnitude * Mathf.Rad2Deg, lean.sqrMagnitude > 1e-9f ? new Vector3(lean.y, 0, -lean.x) : Vector3.right);

        public void Reset() { lean = leanVel = felt = push = Vector2.zero; accel = Vector3.zero; knee = kneeVel = 0; begun = false; Step = Vector2.zero; }
        /// <summary>Knees take the landing.</summary>
        public void Land(float speed) => kneeVel += Mathf.Min(speed, 7) * .75f;

        /// <param name="ground">Velocity of what the person stands on, plus the part of their own walking the body has to follow.</param>
        /// <param name="up">Which way the surface faces.</param>
        /// <param name="load">Pull on the hands in newtons.</param>
        public void Tick(float dt, Vector3 ground, Vector3 up, Vector3 load, float handHeight = 1.25f, bool feetDown = true)
        {
            Step = Vector2.zero; if (dt < 1e-5f) return; if (!begun || (ground - lastVel).magnitude > 6) { begun = true; lastVel = ground; }
            accel = Vector3.Lerp(accel, Vector3.ClampMagnitude((ground - lastVel) / dt, 14), 1 - Mathf.Exp(-dt / .06f)); lastVel = ground; dt = Mathf.Min(dt, .1f); int n = Mathf.CeilToInt(dt * 120); float h = dt / n;
            for (int i = 0; i < n; i++)
            {
                push = feetDown ? (new Vector2(load.x, load.z) * (handHeight / (Mass * Hip * Hip)) - new Vector2(accel.x, accel.z) / Hip) : Vector2.zero; felt = Vector2.Lerp(felt, push, 1 - Mathf.Exp(-h / Reflex));
                // Leaning away from a push balances it, and the body goes along with a tilting deck a little.
                Vector2 want = Vector2.ClampMagnitude(-felt / K + new Vector2(up.x, up.z) * .45f, MaxLean * .85f); const float w = 4.4f;
                Vector2 hold = Vector2.ClampMagnitude(-(K + w * w) * (lean - want) - 2 * .75f * w * leanVel - K * want - felt, feetDown ? MaxPush + felt.magnitude * .5f : 1.5f);
                leanVel += (feetDown ? K * lean + push + hold : -12f * lean - 5f * leanVel) * h; lean += leanVel * h; rest -= h;
                Vector2 fall = lean + leanVel / Mathf.Sqrt(K); if (feetDown && fall.magnitude > MaxLean && rest < 0) { Steps++; rest = .55f; Step = fall.normalized * Mathf.Min(1.6f, .5f + fall.magnitude * 1.6f); lean *= .6f; leanVel *= .15f; kneeVel += .35f; }
                if (lean.magnitude > MaxLean * 1.25f) { lean = lean.normalized * (MaxLean * 1.25f); leanVel *= .5f; }
                kneeVel += (-190f * knee - 19f * kneeVel + (feetDown ? Mathf.Clamp(accel.y, -8, 12) : -2f)) * h; knee += kneeVel * h; if (knee > .42f) { knee = .42f; kneeVel = Mathf.Min(0, kneeVel); } if (knee < -.05f) { knee = -.05f; kneeVel = Mathf.Max(0, kneeVel); }
            }
        }
    }

    /// <summary>A person who walks: weight, push-off and braking, jumping, wading and swimming. The caller moves them against the world and reports back.</summary>
    public sealed class PersonBody
    {
        public const float Radius = .24f, Height = 1.78f, Eye = 1.63f, StepUp = .36f, Walk = 2.6f, Run = 4.7f, JumpSpeed = 2.75f, SwimDepth = 1.42f;
        public Vector3 Vel; public bool Grounded = true; public readonly Balance Balance = new(); public float Stride, Wet; float winded, airTime, coyote;
        public bool Swimming => !Grounded && Wet > 1.1f; public float Speed => new Vector2(Vel.x, Vel.z).magnitude; public float AirTime => airTime;
        public void Reset() { Vel = Vector3.zero; Grounded = true; Balance.Reset(); winded = airTime = 0; Wet = 0; }

        /// <summary>Works out this frame's move in metres.</summary>
        /// <param name="wish">Wanted direction, length 0 to 1.</param>
        /// <param name="water">Depth of water over the feet.</param>
        public Vector3 Drive(float dt, Vector3 wish, float topSpeed, bool jump, Vector3 normal, float water, Vector3 current, Vector3 load)
        {
            Wet = water; winded -= dt; coyote = Grounded ? .1f : coyote - dt; bool swim = Swimming; float wade = Mathf.Clamp01(water / 1.2f); Vector3 flat = new(Vel.x, 0, Vel.z), drift = new Vector3(current.x, 0, current.z) * (swim ? 1 : Grounded ? .18f * wade : 0);
            float top = swim ? 1.0f : topSpeed * Mathf.Lerp(1, .34f, wade) * (winded > 0 ? .45f : 1); bool steep = Grounded && normal.y < .64f; Vector3 want = Vector3.ClampMagnitude(new Vector3(wish.x, 0, wish.z), 1) * (steep ? top * .25f : top) + drift;
            // Feet can only push so hard: quick to brake, slower to get going, and hardly anything in the air.
            float grip = swim ? 2.2f : Grounded ? (want.sqrMagnitude < flat.sqrMagnitude ? 13f : 9f) * Mathf.Lerp(1, .5f, wade) : 1.4f; flat = Vector3.MoveTowards(flat, want, grip * dt);
            if (!Grounded) flat += new Vector3(load.x, 0, load.z) / Balance.Mass * dt; if (steep) { Vector3 down = new Vector3(normal.x, 0, normal.z).normalized; flat += down * (Balance.Gravity * Mathf.Sqrt(1 - normal.y * normal.y) * .8f * dt); }
            float y = Vel.y; if (Grounded && y < 0) y = 0; if (jump && coyote > 0 && winded <= 0 && !steep && water < .9f) { y = JumpSpeed * Mathf.Lerp(1, .6f, wade); Grounded = false; coyote = 0; Balance.Land(-1.2f); }
            if (!Grounded) { y -= Balance.Gravity * dt * (1 - Mathf.Min(water / SwimDepth, 1.35f)); if (water > .2f) { float f = Mathf.Exp(-dt * 3.2f * Mathf.Min(1, water)); y *= f; } airTime += dt; }
            Vel = new Vector3(flat.x, y, flat.z); return Vel * dt;
        }

        /// <summary>Tells the body how the move ended: what it really covered, and whether there is ground under the feet.</summary>
        public void Settle(float dt, Vector3 moved, bool grounded)
        {
            if (dt < 1e-5f) return; Vector3 real = moved / dt; Vector2 a = new(Vel.x, Vel.z), b = new(real.x, real.z); if (b.magnitude < a.magnitude) { Vel.x = real.x; Vel.z = real.z; }
            if (grounded && !Grounded) { float hit = Mathf.Max(0, -Vel.y); Balance.Land(hit); if (hit > 5.5f) winded = .7f; } else if (!grounded && Vel.y > 0 && real.y < Vel.y * .4f) Vel.y = Mathf.Max(0, real.y);
            Grounded = grounded; if (grounded) { airTime = 0; Vel.y = 0; Stride += Speed * dt / 1.5f; }
        }

        /// <summary>Balance for this frame. Walking tips the body only a little, the ground's own motion fully.</summary>
        public void Sway(float dt, Vector3 groundVel, Vector3 up, Vector3 load)
        {
            Balance.Tick(dt, groundVel + new Vector3(Vel.x, 0, Vel.z) * .16f, up, load, 1.25f, Grounded); if (Balance.Step != Vector2.zero && Grounded) Vel += new Vector3(Balance.Step.x, 0, Balance.Step.y);
        }
    }

    /// <summary>What is solid on the sportfisher, in boat space, measured from the model in Tools/blender/boats.py.</summary>
    public static class DeckShape
    {
        public const float Floor = .62f, Stern = -4.62f, Bow = 4.3f; /** Feet clear an edge this high without a jump. */ public const float Lip = .14f;
        public static readonly (Vector2 min, Vector2 max, float top)[] Boxes = { (new(-.60f, -.56f), new(.60f, .63f), 2.08f), (new(-.52f, -1.42f), new(.52f, -.76f), 1.57f), (new(-.75f, 1.57f), new(.75f, 2.73f), 1.03f) };
        /// <summary>Half the width between the gunwales at a place along the boat.</summary>
        public static float Inside(float z) { float q = Mathf.Clamp01((z / WorldLayout.BoatLength + .5f - .55f) / .45f); return Mathf.Max(0, WorldLayout.BoatBeam * .5f * Mathf.Pow(1 - Mathf.Pow(q, 2.4f), .72f) - .26f); }
        public static float FloorAt(Vector3 p, float reach = Lip) { float y = Floor; foreach (var b in Boxes) if (p.x > b.min.x && p.x < b.max.x && p.z > b.min.y && p.z < b.max.y && b.top <= p.y + reach) y = Mathf.Max(y, b.top); return y; }

        /// <summary>Moves a place on deck out of everything solid.</summary>
        public static Vector3 Clear(Vector3 p, float r = PersonBody.Radius)
        {
            if (!float.IsFinite(p.x + p.y + p.z)) return WorldLayout.BoatDeckSpots[0];
            for (int k = 0; k < 4; k++)
            {
                bool hit = false; foreach (var b in Boxes)
                {
                    if (b.top <= p.y + Lip) continue; Vector2 c = new(p.x, p.z), near = new(Mathf.Clamp(c.x, b.min.x, b.max.x), Mathf.Clamp(c.y, b.min.y, b.max.y)), d = c - near; float m = d.magnitude; if (m >= r - 1e-4f) continue; hit = true;
                    if (m > 1e-4f) c = near + d / m * r; else { float l = c.x - b.min.x, q = b.max.x - c.x, s = c.y - b.min.y, t = b.max.y - c.y, e = Mathf.Min(Mathf.Min(l, q), Mathf.Min(s, t)); if (e == l) c.x = b.min.x - r; else if (e == q) c.x = b.max.x + r; else if (e == s) c.y = b.min.y - r; else c.y = b.max.y + r; }
                    p.x = c.x; p.z = c.y;
                }
                p.z = Mathf.Clamp(p.z, Stern + r, Bow); while (Inside(p.z) < r + .02f) p.z -= .02f; float w = Inside(p.z) - r; p.x = Mathf.Clamp(p.x, -w, w); if (!hit) break;
            }
            p.y = Mathf.Clamp(p.y, Floor, Floor + 2.2f); return p;
        }
        /// <summary>A move in small pieces, so a fast one cannot jump through the console.</summary>
        public static Vector3 Slide(Vector3 from, Vector3 step) { int n = Mathf.Clamp(Mathf.CeilToInt(step.magnitude / .08f), 1, 24); for (int i = 0; i < n; i++) from = Clear(from + step / n); return from; }
    }
}
