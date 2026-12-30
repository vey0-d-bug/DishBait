using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>What a hand is doing. It takes the hand a moment to go from one to another.</summary>
    public enum Grip { Rod, Net, Knob, Cradle, Tail }

    /// <summary>One of the player's own arms on screen. ArmSolver finds the pose, this moves the bones, and picks the shapes of palm and sleeve that go with it.</summary>
    public sealed class ArmRig
    {
        const float Change = .28f; // seconds from one grip to the next
        readonly ArmModel model; readonly ArmSolver arm; readonly Transform root; readonly float[] fingers = new float[21], was = new float[21], mix = new float[21]; readonly float[] shape = new float[3], shapeWas = new float[3], folds; Grip grip; bool shown, fresh; float since = Change; RigidTransform handWas; float swingWas; Vector3 seen; Quaternion faced = Quaternion.identity;
        public Transform Hand => model.Bones[ArmSolver.Hand]; public ArmSolver Solver => arm;

        public ArmRig(GameAssets a, Transform parent, bool right) { model = a.Spawn(right ? "PlayerArmR" : "PlayerArmL", parent).GetComponent<ArmModel>(); root = model.transform; arm = new ArmSolver(right); folds = new float[model.SleeveLies.Length]; root.gameObject.SetActive(false); }
        /// <summary>A hidden arm forgets its pose.</summary>
        public void Show(bool on) { if (shown == on) return; shown = on; root.gameObject.SetActive(on); if (on) { arm.Restart(); fresh = true; since = Change; } }

        /// <summary>
        /// Holds a thing. eye and body: the middle of the shoulders at eye height and the way the body faces. at: the middle of what is held. along: the way it runs, from the little finger to the thumb, or the axle of a knob. radius: how thick it is.
        /// </summary>
        public void Hold(Grip g, Vector3 at, Vector3 along, float radius, Vector3 eye, Quaternion body, float dt)
        {
            Show(true); if (fresh) { grip = g; fresh = false; } else if (g != grip) { if (since >= Change) fingers.CopyTo(was, 0); else mix.CopyTo(was, 0); for (int i = 0; i < 3; i++) shapeWas[i] = Weight(i); handWas = arm.Pose[ArmSolver.Hand]; swingWas = arm.Swing; grip = g; since = 0; arm.Restart(); }
            seen = eye; faced = body; Quaternion home = Quaternion.Inverse(body); float3 p = home * (at - eye), way = home * along;
            var goal = g switch { Grip.Knob => ArmHold.Knob(p, way, fingers), Grip.Cradle => ArmHold.Under(p, way, radius, home * Vector3.up, fingers), Grip.Tail => ArmHold.Tail(p, way, radius, home * Vector3.up, fingers), _ => ArmHold.Bar(ArmData.Bars, radius, p, way, false, fingers) };
            arm.Solve(goal); int now = g == Grip.Knob ? 1 : g == Grip.Cradle ? 2 : 0; for (int i = 0; i < 3; i++) shape[i] = i == now ? 1 : 0; since += dt;
            if (since < Change)
            {
                float t = math.smoothstep(0, 1, since / Change); var to = arm.Pose[ArmSolver.Hand]; float swing = math.lerp(swingWas, arm.Swing, t); for (int i = 0; i < 21; i++) mix[i] = math.lerp(was[i], fingers[i], t); arm.Follow(math.lerp(handWas.pos, to.pos, t), math.slerp(handWas.rot, to.rot, t), swing); arm.Close(mix);
            }
            else arm.Close(fingers); Draw();
        }
        float Weight(int i) => since >= Change ? shape[i] : math.lerp(shapeWas[i], shape[i], math.smoothstep(0, 1, since / Change));

        void Draw()
        {
            root.SetPositionAndRotation(seen, faced); var pose = arm.Pose; var bones = model.Bones; for (int i = 0; i < bones.Length; i++) bones[i].SetLocalPositionAndRotation(pose[i].pos, pose[i].rot); for (int i = 0; i < 3; i++) model.Hand.SetBlendShapeWeight(model.HandShapes[i], 100 * Weight(i));
            ArmHold.Folds(arm.Lie, model.SleeveLies, folds); for (int i = 0; i < folds.Length; i++) model.Sleeve.SetBlendShapeWeight(i, 100 * folds[i]);
        }
    }
}
