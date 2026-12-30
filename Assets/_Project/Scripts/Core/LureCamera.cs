using System;
using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>Circles the lure at a chosen angle and distance, and stays in the water: above the sand, under the surface and outside the wrecks.</summary>
    public sealed class LureCamera
    {
        public const float Near = .35f, Far = 5f, OffSand = .22f, UnderSurface = .16f; public float Yaw = 90, Pitch = 12, Distance = 1.1f; /** Aims this far above the lure, for a rig whose baits hang over the sinker. */ public float Raise = .06f; Vector3 target; float seen = 1.1f; bool begun;
        public Vector3 Eye { get; private set; } public Quaternion Look { get; private set; } = Quaternion.identity;
        public void Begin(float yaw) { begun = false; Yaw = yaw; Pitch = 12; seen = Distance; }
        public void Turn(Vector2 look, float zoom) { Yaw += look.x; Pitch = Mathf.Clamp(Pitch - look.y, -40, 80); if (zoom != 0) Distance = Mathf.Clamp(Distance * Mathf.Exp(-Mathf.Sign(zoom) * .16f), Near, Far); }

        /// <param name="blocked">True where the camera may not be, such as inside a wreck.</param>
        public void Tick(float dt, Vector3 lure, Func<float, float, float> bed, float surface, Func<Vector3, bool> blocked = null)
        {
            if (!begun || (target - lure).sqrMagnitude > 9) { begun = true; target = lure; } target = Vector3.Lerp(target, lure, 1 - Mathf.Exp(-dt * 14)); seen = Mathf.Lerp(seen, Distance, 1 - Mathf.Exp(-dt * 8));
            Vector3 back = Quaternion.Euler(Pitch, Yaw, 0) * Vector3.back, from = target + Vector3.up * Raise; float open = seen; if (blocked != null) for (float d = .15f; d <= seen; d += .1f) if (blocked(from + back * d)) { open = Mathf.Max(.2f, d - .15f); break; }
            Vector3 eye = from + back * open; float sand = bed != null ? bed(eye.x, eye.z) + OffSand : float.MinValue; eye.y = Mathf.Max(Mathf.Min(eye.y, surface - UnderSurface), sand);
            // In very shallow water the sand and the surface meet. Above the sand wins.
            Vector3 to = from - eye; if (to.sqrMagnitude < .01f) to = -back; Eye = eye; Look = Quaternion.LookRotation(to);
        }
    }
}
