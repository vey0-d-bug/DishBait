using Unity.Mathematics;
using static Unity.Mathematics.math;
using Quat = Unity.Mathematics.quaternion;

namespace Leviathan.Client
{
    /// <summary>
    /// A fish that hangs head up from a hand at its lower jaw. It swings as a pendulum with some water left in it: behind every move of the hand, and when it beats its tail.
    /// Everything is seen from the chest, x right, y up, z ahead. No Unity types, so it can be tested anywhere.
    /// </summary>
    public sealed class FishHang
    {
        /// <summary>How far it hangs out of the plumb line: x to the right, y ahead, and how far it has turned about the plumb line, in radians.</summary>
        public float2 Lean; public float Turn; float2 speed; float spin, beatAt = 1.3f, beat, time; float3 was, wasSpeed; bool begun; uint seed = 1;
        /// <summary>How hard the tail beats now, 0 to 1.</summary>
        public float Beat => beat;
        const float Damp = .13f, Slow = 3.2f;

        /// <summary>A short time later. grip: where the hand holds the jaw, not turning with the chest. length: the fish's.</summary>
        public void Step(float3 grip, float length, float dt)
        {
            if (dt < 1e-5f) return; if (!begun || distance(grip, was) > .5f) { was = grip; wasSpeed = default; begun = true; } dt = min(dt, .1f); float3 v = (grip - was) / dt, push = clamp((v - wasSpeed) / dt, -25, 25); was = grip; wasSpeed = v; time += dt;
            if (time > beatAt) { beat = .55f + .45f * Next(); beatAt = time + 2.2f + 3.5f * Next(); speed += new float2(Next() - .5f, .5f * (Next() - .5f)) * 1.1f; spin += (Next() - .5f) * 1.4f; } beat *= exp(-dt * 2.6f);
            float reach = .62f * max(length, .2f), w2 = 9.81f / reach, w = sqrt(w2); int n = (int)ceil(dt / .004f); float h = dt / n;
            for (int i = 0; i < n; i++) { speed += h * (-w2 * sin(Lean) - push.xz / reach - 2 * Damp * w * speed); Lean += h * speed; spin += h * (-Slow * Slow * Turn - .5f * Slow * spin); Turn += h * spin; }
            Lean = clamp(Lean, -.9f, .9f); Turn = clamp(Turn, -.7f, .7f);
        }
        float Next() { seed = seed * 747796405u + 2891336453u; uint x = ((seed >> (int)((seed >> 28) + 4)) ^ seed) * 277803737u; return ((x >> 22) ^ x) * 2.3283064e-10f; }

        /// <summary>How the model lies: z towards the head and up, its upper side towards the eye. hold: where the hand has it, from the middle of the model, in fish lengths. Its weight comes to rest below the hand. upright: a fish that shows its side.</summary>
        public quaternion Pose(float3 hold, bool upright = false)
        {
            if (upright) { var roll = Quat.AxisAngle(new float3(0, 0, 1), -PI / 2); return mul(Quat.AxisAngle(new float3(0, 1, 0), Further), mul(Pose(rotate(roll, hold)), roll)); } // the belly takes the place of the flatfish's jaw side
            float3 up = new(0, 1, 0), d = normalize(new float3(hold.x, 0, hold.z - Weight)); quaternion plumb = Quat.AxisAngle(up, -atan2(d.x, d.z)) /* the way from the weight to the hand becomes the model's z */, stand = Quat.LookRotation(up, new float3(0, 0, -1));
            return mul(mul(Quat.AxisAngle(new float3(0, 0, 1), Lean.x), Quat.AxisAngle(new float3(1, 0, 0), -Lean.y)), mul(Quat.AxisAngle(up, Turn + Aside), mul(stand, plumb)));
        }
        /// <summary>The middle of its weight, ahead of the middle of the model, and how far it is turned out of the eye's way, so that one sees it is not a plate.</summary>
        const float Weight = .05f, Aside = .42f, Further = .30f /* its thick lips want the thumb from the side */;

        /// <summary>Where the hand holds it, from the middle of the shoulders at eye height. A long fish is held higher, so that more of it is in the picture.</summary>
        public static float3 At(float length) => new(-.11f, lerp(0, .04f, saturate((length - .4f) / .5f)), .42f);
    }
}
