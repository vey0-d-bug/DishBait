using System;
using Leviathan.Core;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>Takes a PersonBody through the drawn world: ground, docks, rocks, trees and water on land, and the deck of a moving boat.</summary>
    public sealed class PersonMover
    {
        public readonly PersonBody Body = new(); readonly CharacterController feet; Vector3 climb; bool climbing; Matrix4x4 boatWas; bool aboard; const float Skin = .025f;
        public bool Climbing => climbing;
        public PersonMover(Transform parent)
        {
            var go = new GameObject("Player body"); go.transform.SetParent(parent, false); feet = go.AddComponent<CharacterController>(); feet.radius = PersonBody.Radius; feet.height = PersonBody.Height; feet.skinWidth = Skin; feet.center = Vector3.up * (PersonBody.Height * .5f + Skin); feet.stepOffset = PersonBody.StepUp; feet.slopeLimit = 52; feet.minMoveDistance = 0; feet.enabled = false;
        }
        public void Reset() { Body.Reset(); climbing = false; aboard = false; feet.enabled = false; }

        /// <summary>One frame on foot or in the water. Returns the new place of the feet.</summary>
        public Vector3 Ashore(float dt, Vector3 pos, Vector3 wish, float top, bool jump, Bathymetry bed, Func<float, float, float> surface, Vector3 current, Vector3 load)
        {
            aboard = false; if (bed == null || dt < 1e-5f) return pos; float sea = surface != null ? surface(pos.x, pos.z) : 0;
            if (climbing)
            {
                Vector3 to = climb; if (pos.y < climb.y - .01f) { to.x = pos.x; to.z = pos.z; } pos = Vector3.MoveTowards(pos, to, dt * 1.7f); if ((pos - climb).sqrMagnitude < 1e-4f) { climbing = false; Body.Vel = Vector3.zero; Body.Settle(dt, Vector3.zero, true); } Body.Sway(dt, Vector3.zero, Vector3.up, load); return pos;
            }
            if (!feet.enabled || (feet.transform.position - pos).sqrMagnitude > 1e-6f) { feet.enabled = false; feet.transform.position = pos; feet.enabled = true; }
            float here = bed.HeightAt(pos.x, pos.z); bool onLand = pos.y < here + .03f; Vector3 normal = onLand ? bed.NormalAt(pos.x, pos.z) : Vector3.up, step = Body.Drive(dt, wish, top, jump, normal, Mathf.Max(0, sea - pos.y), current, load); bool was = Body.Grounded; if (was) step.y -= .06f;
            var hit = feet.Move(step); Vector3 p = feet.transform.position; float half = bed.Size * .47f; p.x = Mathf.Clamp(p.x, -half, half); p.z = Mathf.Clamp(p.z, -half, half); float ground = bed.HeightAt(p.x, p.z); bool below = (hit & CollisionFlags.Below) != 0 && Body.Vel.y <= .01f;
            if (ground > pos.y + .55f) { p = new Vector3(pos.x, Mathf.Max(p.y, here), pos.z); ground = here; } // a cliff is a wall
            bool land = p.y <= ground + .005f || was && !below && Body.Vel.y <= .01f && p.y - ground < .30f; if (land) p.y = ground; bool afloat = sea - p.y > 1.36f; Body.Settle(dt, p - pos, (land || below) && !afloat);
            if (Body.Swimming && (jump || wish.sqrMagnitude > .1f && (hit & CollisionFlags.Sides) != 0)) TryClimb(p, wish, sea);
            Body.Sway(dt, Vector3.zero, Vector3.up, load); return p;
        }

        /// <summary>From the water up onto a dock, a boat or a rock within arm's reach.</summary>
        void TryClimb(Vector3 p, Vector3 wish, float sea)
        {
            Vector3 d = new Vector3(wish.x, 0, wish.z).normalized; if (d == Vector3.zero) return; for (float reach = .45f; reach < 1f; reach += .12f) if (Physics.Raycast(new Vector3(p.x, sea + 1.55f, p.z) + d * reach, Vector3.down, out var h, 1.45f) && h.normal.y > .8f) { Vector3 at = h.point + d * .2f; if (Physics.CheckSphere(at + Vector3.up * 1f, .2f)) continue; climb = at + Vector3.up * .01f; climbing = true; return; }
        }

        /// <summary>One frame on a boat. deck is the place of the feet in the boat's own space.</summary>
        public Vector3 OnDeck(float dt, Vector3 deck, Transform boat, Vector3 wish, float top, bool jump, Vector3 load)
        {
            feet.enabled = false; climbing = false; if (dt < 1e-5f) return deck; Matrix4x4 now = boat.localToWorldMatrix; Vector3 ride = aboard ? (now.MultiplyPoint3x4(deck) - boatWas.MultiplyPoint3x4(deck)) / dt : Vector3.zero; boatWas = now; aboard = true;
            Quaternion toDeck = Quaternion.Euler(0, -boat.eulerAngles.y, 0); Vector3 was = deck, step = Body.Drive(dt, toDeck * wish, top, jump, Vector3.up, 0, Vector3.zero, toDeck * load); deck = DeckShape.Slide(deck, new Vector3(step.x, 0, step.z)); deck.y = was.y + step.y;
            float floor = DeckShape.FloorAt(deck); bool stands = deck.y <= floor || Body.Grounded && Body.Vel.y <= .01f && deck.y - floor < .16f; if (stands) deck.y = floor; Body.Settle(dt, deck - was, stands);
            // The body feels the world, so its own walking is turned back out of boat space for balance.
            Vector3 v = Body.Vel; Body.Vel = boat.rotation * v; Body.Sway(dt, ride, boat.up, load); Body.Vel = Quaternion.Inverse(boat.rotation) * Body.Vel; Body.Vel.y = v.y; return deck;
        }
    }

    /// <summary>
    /// Turns the state of a body into what the eyes see. How is the strength of everything the player did not ask for: sway, shake, bob and landing dip.
    /// 1 on a monitor. A headset would use 0 and take the view from the real head.
    /// </summary>
    public static class BodyView
    {
        public static void Eyes(PersonBody b, Vector3 feet, Quaternion look, Quaternion deck, float strain, float how, out Vector3 eye, out Quaternion view)
        {
            float t = Time.time, walk = Mathf.Clamp01(b.Speed / PersonBody.Walk) * (b.Grounded ? 1 : 0), step = b.Stride * 2 * Mathf.PI; Quaternion lean = Quaternion.Slerp(Quaternion.identity, b.Balance.Rotation, how); float yaw = look.eulerAngles.y;
            float bob = how * (walk * (.024f + .012f * Mathf.Clamp01(b.Speed / PersonBody.Run)) * -Mathf.Cos(step * 2) + (1 - walk) * Mathf.Sin(t * 1.2f) * .004f); if (b.Swimming) bob += how * Mathf.Sin(t * 2.1f) * .03f;
            eye = feet + lean * Vector3.up * (PersonBody.Eye - b.Balance.Knee * how) + Vector3.up * bob + Quaternion.Euler(0, yaw, 0) * Vector3.right * (how * walk * .014f * Mathf.Sin(step));
            Quaternion shake = Quaternion.Euler(Mathf.PerlinNoise(t * 9, 0) * strain * .9f * how, 0, (Mathf.PerlinNoise(0, t * 8) - .5f) * strain * 1.2f * how);
            // The neck keeps the head level, but not quite.
            Quaternion tip = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, deck * Vector3.up), .35f * how) * Quaternion.Slerp(Quaternion.identity, b.Balance.Rotation, .30f * how); view = tip * look * shake;
        }
    }

    /// <summary>Arms with some give. They sink toward a load, trail behind a quick turn and spring back.</summary>
    public sealed class ArmSpring
    {
        Vector3 pos, vel; Vector2 lag; float yaw, pitch; bool begun; public Vector3 Offset => pos; public Quaternion Turn { get; private set; } = Quaternion.identity;
        /// <param name="aim">Where the rod is meant to point.</param><param name="load">Pull on the rod in newtons, world space.</param><param name="bump">Acceleration of the shoulders, world space.</param>
        public void Tick(float dt, Quaternion aim, Vector3 load, Vector3 bump)
        {
            if (dt < 1e-5f) return; Vector3 e = aim.eulerAngles; if (!begun) { begun = true; yaw = e.y; pitch = e.x; } float dy = Mathf.DeltaAngle(yaw, e.y) / dt, dp = Mathf.DeltaAngle(pitch, e.x) / dt; yaw = e.y; pitch = e.x; Quaternion inv = Quaternion.Inverse(aim); Vector3 l = inv * Vector3.ClampMagnitude(load, 220), want = Vector3.ClampMagnitude(l * .0011f - inv * Vector3.ClampMagnitude(bump, 12) * .0035f, .13f);
            dt = Mathf.Min(dt, .1f); int n = Mathf.CeilToInt(dt * 120); for (int i = 0; i < n; i++) { float h = dt / n; vel += ((want - pos) * 150f - vel * 14f) * h; pos += vel * h; }
            lag = Vector2.Lerp(lag, new Vector2(Mathf.Clamp(-dp * .028f, -8, 8), Mathf.Clamp(-dy * .028f, -9, 9)), 1 - Mathf.Exp(-dt * 11)); Turn = Quaternion.Euler(lag.x + Mathf.Clamp(-l.y * .05f, -10, 10), lag.y + Mathf.Clamp(l.x * .05f, -10, 10), 0);
        }
    }
}
