using System;
using UnityEngine;

namespace Leviathan.Core
{
    public enum AnchorState : byte { Up, Falling, Holding, Rising }

    /// <summary>How a boat with the engine off moves over the ground.</summary>
    public static class BoatDrift
    {
        /// <summary>The tide carries the hull, and the wind pushes its sides and top along at about a twentieth of its own speed.</summary>
        public static Vector3 Velocity(Vector3 tide, Vector3 wind) => new Vector3(tide.x, 0, tide.z) * .45f + new Vector3(wind.x, 0, wind.z) * .055f;
        /// <summary>The tide at one place of the Jersey map, m/s, where somebody knows it better than one number for the whole sea: the inlet runs ten times as hard as the reef. Called from the server's thread.</summary>
        public static System.Func<float, float, Vector3, Vector3> Stream;
        /// <summary>A drifting boat slowly turns its side to the wind.</summary>
        public static void Swing(BoatBody b, Vector3 wind, float dt)
        {
            wind.y = 0; float speed = wind.magnitude; if (speed < .5f) return; Vector3 f = b.Rot * Vector3.forward; f.y = 0; f.Normalize(); Vector3 beam = Vector3.Cross(Vector3.up, wind / speed); if (Vector3.Dot(beam, f) < 0) beam = -beam;
            b.AngVel += Vector3.up * (Vector3.SignedAngle(f, beam, Vector3.up) * Mathf.Deg2Rad * .012f * Mathf.Min(speed, 10) * dt);
        }
    }

    /// <summary>A grapnel on a rope from the bow. It takes time to fall, bites on the bottom, lets the boat lie back on the rope, and takes longer to haul up.</summary>
    public sealed class BoatAnchor
    {
        public const float MaxDepth = 60, FallSpeed = 5.5f, HaulSpeed = 3.2f; public static readonly Vector3 Cleat = new(0, 1.80f, 4.92f);
        public AnchorState State { get; private set; } public Vector3 Point { get; private set; }
        public static bool CanReach(float bottom) => bottom is < -1.5f and > -MaxDepth;
        /// <summary>How far the boat may lie from the spot above the anchor.</summary>
        public static float Scope(float depth) => 2f + .10f * depth;

        public bool Toggle(BoatBody b, Func<float, float, float> bed)
        {
            if (State is AnchorState.Falling or AnchorState.Holding) { State = AnchorState.Rising; return true; }
            Vector3 p = b.Pos + b.Rot * Cleat; if (State == AnchorState.Up) { if (!CanReach(bed(p.x, p.z)) || new Vector2(b.Vel.x, b.Vel.z).magnitude > 3f) return false; Point = p; } State = AnchorState.Falling; return true;
        }

        /// <summary>Sets an anchor that already holds, when a boat comes over from another world.</summary>
        public void Hold(Vector3 point) { Point = point; State = AnchorState.Holding; }

        public void Step(float dt, BoatBody b, Func<float, float, float> bed)
        {
            if (State == AnchorState.Up) return; Vector3 bow = b.Pos + b.Rot * Cleat, p = Point; float floor = bed(p.x, p.z);
            if (State == AnchorState.Falling) { p.y -= (p.y > 0 ? 7f : FallSpeed) * dt; if (p.y <= floor + .1f) { p.y = floor + .1f; State = AnchorState.Holding; } Point = p; return; }
            if (State == AnchorState.Rising) { Vector3 to = bow - p; float step = HaulSpeed * dt; if (to.magnitude <= step + .3f) { State = AnchorState.Up; return; } Point = p + to.normalized * step; return; }
            Vector3 d = p - bow; d.y = 0; float far = d.magnitude, over = far - Scope(-floor); if (over <= 0 || far < .01f) return; d /= far;
            float away = -Vector3.Dot(new Vector3(b.Vel.x, 0, b.Vel.z), d); b.Vel += d * ((Mathf.Min(over * .6f, 2.2f) + Mathf.Max(0, away) * 1.4f) * dt);
            Vector3 f = b.Rot * Vector3.forward; f.y = 0; b.AngVel += Vector3.up * ((Vector3.SignedAngle(f, d, Vector3.up) * Mathf.Deg2Rad * .16f * Mathf.Clamp01(over) - b.AngVel.y * .35f) * dt);
        }
    }
}
