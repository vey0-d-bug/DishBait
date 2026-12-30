using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>What a hand is doing. It takes the hand a moment to go from one to another.</summary>
    public enum Grip { Rod, Net, Knob, Belly, Tail, Jaw, Spool, Star }

    /// <summary>One of the player's own arms on screen. ArmSolver finds the pose, this moves the bones, and picks the shapes of palm and sleeve that go with it.</summary>
    public sealed class ArmRig
    {
        const int Shapes = 7; // bar, knob, belly, tail, flat fish, jaw, spool: the order of ArmForge.HandShapes
        const float Usual = .28f; float change = Usual, shifting = 9; // seconds from one grip to the next, and since the fingers began to shift
        readonly ArmModel model; readonly ArmSolver arm; readonly Transform root; readonly float[] fingers = new float[21], was = new float[21], mix = new float[21], closed = new float[21]; readonly float[] shape = new float[Shapes], shapeWas = new float[Shapes], folds; float2 wrapped; Grip grip; bool shown, fresh; float since = Usual; RigidTransform handWas; float swingWas; Vector3 seen; Quaternion faced = Quaternion.identity;
        public Transform Hand => model.Bones[ArmSolver.Hand]; public ArmSolver Solver => arm;

        public ArmRig(GameAssets a, Transform parent, bool right) { model = a.Spawn(right ? "PlayerArmR" : "PlayerArmL", parent).GetComponent<ArmModel>(); root = model.transform; arm = new ArmSolver(right); folds = new float[model.SleeveLies.Length]; root.gameObject.SetActive(false); }
        /// <summary>A hidden arm forgets its pose.</summary>
        public void Show(bool on) { if (shown == on) return; shown = on; root.gameObject.SetActive(on); if (on) { arm.Restart(); fresh = true; since = change; } }

        /// <summary>
        /// Holds a bar or a knob. eye and body: the middle of the shoulders at eye height and the way the body faces. at: the middle of what is held. along: the way it runs, from the little finger to the thumb, or the axle of a knob. radius: how thick it is.
        /// </summary>
        public void Hold(Grip g, Vector3 at, Vector3 along, float radius, Vector3 eye, Quaternion body, float dt, float within = Usual)
        {
            Take(g, eye, body, out var home, within); float3 p = home * (at - eye), way = home * along;
            Close(g == Grip.Knob || g == Grip.Star ? ArmHold.Knob(p, way, fingers) : ArmHold.Bar(ArmData.Bars, radius, p, way, false, fingers), g == Grip.Knob || g == Grip.Star ? 1 : 0, dt);
        }
        /// <summary>Behind the drift reel. spool: its middle, along: to the tip of the rod, up: to the side of the reel. The rest as in ArmHold.Thumb.</summary>
        public void HoldSpool(Vector3 spool, Vector3 along, Vector3 up, float on, float press, float lever, Vector3 eye, Quaternion body, float dt)
        {
            Take(Grip.Spool, eye, body, out var home, .16f); var goal = ArmHold.Spool(home * (spool - eye), home * along, home * up, fingers); ArmHold.Thumb(fingers, on, press, lever); Close(goal, 6, dt);
        }
        /// <summary>Holds a fish by its lower jaw. The place is in the world.</summary>
        public void HoldJaw(ArmHold.FishPlace jaw, Vector3 eye, Quaternion body, float dt) { Take(Grip.Jaw, eye, body, out var home); jaw.At = home * ((Vector3)jaw.At - eye); jaw.Along = home * jaw.Along; jaw.Up = home * jaw.Up; Close(ArmHold.Jaw(jaw, fingers), 5, dt); }
        /// <summary>The hand has arrived at this grip.</summary>
        public bool Holds(Grip g) => shown && !fresh && grip == g && since >= change;
        /// <summary>The fingers open a little and close again, one after the other.</summary>
        public void Shift() { if (shifting > 1) shifting = 0; }
        /// <summary>Holds a landed fish at its belly or at its tail. The place is in the world. The fingers close until they touch the skin, once for each fish.</summary>
        public void Hold(Grip g, in ArmHold.FishHold fish, ArmHold.FishPlace place, Vector3 eye, Quaternion body, float dt)
        {
            bool begins = Take(g, eye, body, out var home); place.At = home * ((Vector3)place.At - eye); place.Along = home * place.Along; place.Up = home * place.Up; var goal = g == Grip.Belly ? fish.Left(place, fingers) : fish.Right(place, fingers);
            float2 size = new(place.Wide, place.High); if (begins || math.any(math.abs(size - wrapped) > .001f)) { wrapped = size; arm.Solve(goal); ArmHold.Wrap(arm, place, fingers); fingers.CopyTo(closed, 0); } closed.CopyTo(fingers, 0); Close(goal, fish.Flat ? 4 : g == Grip.Belly ? 2 : 3, dt);
        }

        /// <summary>True if the hand was not holding this until now.</summary>
        bool Take(Grip g, Vector3 eye, Quaternion body, out Quaternion home, float within = Usual)
        {
            Show(true); bool begins = fresh || g != grip; if (fresh) { grip = g; fresh = false; } else if (g != grip) { if (since >= change) fingers.CopyTo(was, 0); else mix.CopyTo(was, 0); for (int i = 0; i < Shapes; i++) shapeWas[i] = Weight(i); handWas = arm.Pose[ArmSolver.Hand]; swingWas = arm.Swing; grip = g; since = 0; change = within; arm.Restart(); }
            seen = eye; faced = body; home = Quaternion.Inverse(body); return begins;
        }
        void Close(in ArmGoal goal, int now, float dt)
        {
            if (shifting < 1) { shifting += dt; for (int d = 1; d < 5; d++) { float t = math.saturate((shifting - .09f * (4 - d)) / .55f), open = math.sin(t * math.PI); open *= open; int k = 5 + (d - 1) * 4; fingers[k + 1] -= .20f * open; fingers[k + 2] -= .14f * open; } }
            arm.Solve(goal); for (int i = 0; i < Shapes; i++) shape[i] = i == now ? 1 : 0; since += dt;
            if (since < change)
            {
                float t = math.smoothstep(0, 1, since / change); var to = arm.Pose[ArmSolver.Hand]; float swing = math.lerp(swingWas, arm.Swing, t); for (int i = 0; i < 21; i++) mix[i] = math.lerp(was[i], fingers[i], t); arm.Follow(math.lerp(handWas.pos, to.pos, t), math.slerp(handWas.rot, to.rot, t), swing); arm.Close(mix);
            }
            else arm.Close(fingers); Draw();
        }
        float Weight(int i) => since >= change ? shape[i] : math.lerp(shapeWas[i], shape[i], math.smoothstep(0, 1, since / change));

        void Draw()
        {
            root.SetPositionAndRotation(seen, faced); var pose = arm.Pose; var bones = model.Bones; for (int i = 0; i < bones.Length; i++) bones[i].SetLocalPositionAndRotation(pose[i].pos, pose[i].rot); for (int i = 0; i < Shapes; i++) model.Hand.SetBlendShapeWeight(model.HandShapes[i], 100 * Weight(i));
            ArmHold.Folds(arm.Lie, model.SleeveLies, folds); for (int i = 0; i < folds.Length; i++) model.Sleeve.SetBlendShapeWeight(i, 100 * folds[i]);
        }
    }
}
