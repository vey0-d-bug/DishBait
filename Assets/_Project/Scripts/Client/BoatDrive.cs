using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>
    /// Turns the propellers and the wheel of the center console and trims its engines a little. It goes by how the boat moves, so it also works for the boats of others, whose throttle this PC doesn't know.
    /// The hoses belong to the deck, so the engines only tilt, by a few degrees, and don't turn sideways.
    /// </summary>
    public sealed class BoatDrive : MonoBehaviour
    {
        readonly Transform[] engine = new Transform[2], prop = new Transform[2]; Transform wheel; Quaternion wheelRest; static readonly Vector3 Column = new(0, .574f, -.819f); /* the wheel leans back, and its lean is part of the mesh */ Vector3 was; float yawWas, speed, turn, spin, trim; bool begun;
        void Awake()
        {
            foreach (var t in GetComponentsInChildren<Transform>(true)) switch (t.name) { case "Engine0": engine[0] = t; break; case "Engine1": engine[1] = t; break; case "Prop0": prop[0] = t; break; case "Prop1": prop[1] = t; break; case "BoatWheel": wheel = t; wheelRest = t.localRotation; break; }
        }
        void LateUpdate()
        {
            float dt = Time.deltaTime; if (dt < 1e-4f) return; Vector3 p = transform.position; float yaw = transform.eulerAngles.y; if (!begun || (p - was).sqrMagnitude > 25) { begun = true; was = p; yawWas = yaw; return; }
            float ease = 1 - Mathf.Exp(-dt * 3); speed = Mathf.Lerp(speed, Vector3.Dot(p - was, transform.forward) / dt, ease); turn = Mathf.Lerp(turn, Mathf.DeltaAngle(yawWas, yaw) / dt, ease); was = p; yawWas = yaw;
            // Drifting, the propellers stand still. A propeller goes forward about 0.35 m with each turn. More than 3 turns a second only looks like a blur that runs backwards, so it stops there.
            float turns = Mathf.Abs(speed) < .6f ? 0 : Mathf.Clamp(speed / .35f, -3, 3); spin = Mathf.Repeat(spin + turns * 360 * dt, 360); for (int i = 0; i < 2; i++) if (prop[i] != null) prop[i].localRotation = Quaternion.Euler(0, 0, i == 0 ? spin : -spin);
            trim = Mathf.Lerp(trim, Mathf.Clamp01((Mathf.Abs(speed) - 4) / 6) * 4, ease); foreach (var e in engine) if (e != null) e.localRotation = Quaternion.Euler(trim, 0, 0); if (wheel != null) wheel.localRotation = Quaternion.AngleAxis(Mathf.Clamp(turn * 6, -200, 200), Column) * wheelRest; // clockwise for the helmsman is to starboard
        }
    }
}
