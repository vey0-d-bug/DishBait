using System;
using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.Tackle;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>The rod, line and rig exactly as the reef simulation has them. Nothing here adds a motion of its own, apart from the shake of the tip.</summary>
    public sealed partial class RodView
    {
        const int Rings = 240; readonly float3[] nodes = new float3[32], nodesWas = new float3[32]; readonly LineCurvePoint[] linePoints = new LineCurvePoint[Rings]; readonly Vector3[] simAt = new Vector3[Rings]; readonly float[] simR = new float[Rings]; LiveTube simTube; MeshFilter simLine; Transform rig, sinker, hook, bait; float rigOunces = -1;

        /// <summary>butt and turn are where the hands hold the rod in this picture. The simulation may be a few milliseconds behind them, so the rod is shifted at the grip and left alone at the tip.</summary>
        public void PoseFrom(TackleSim sim, Vector3 butt, Quaternion turn, float crankRpm, Vector2 shake, float dt)
        {
            handle.SetPositionAndRotation(butt, turn); var def = gear.RodDef; int n = sim.WriteRod(nodes, nodesWas); if (n < 2) return; Vector3 grip = butt + turn * Vector3.forward * (float)sim.Setup.Rod.Handle, off = grip - (Vector3)nodes[0]; if (off.sqrMagnitude > .25f) off = Vector3.zero; float blankLength = def.Length - (float)sim.Setup.Rod.Handle;
            for (int i = 0; i < curve.Length; i++)
            {
                float s = def.Length * i / (curve.Length - 1f) - (float)sim.Setup.Rod.Handle; if (s <= 0) { curve[i] = grip + turn * Vector3.forward * s; continue; }
                float t = Mathf.Clamp01(s / blankLength), at = t * (n - 1); int k = Mathf.Min((int)at, n - 2); curve[i] = Vector3.Lerp(nodes[k], nodes[k + 1], at - k) + off * (1 - t) + turn * new Vector3(shake.x, shake.y, 0) * (t * t);
            }
            Dress(def, dt, crankRpm * 6f / 620f);
        }

        /// <summary>Line, leader, sinker, hook and bait.</summary>
        public void LineFrom(TackleSim sim, Vector3 cam)
        {
            if (simLine == null)
            {
                var o = new GameObject("Simulated line"); o.transform.SetParent(transform, false); simLine = o.AddComponent<MeshFilter>(); simTube = new LiveTube(Rings, 5, .01f); simLine.sharedMesh = simTube.Mesh; o.AddComponent<MeshRenderer>().sharedMaterial = lineMf.GetComponent<MeshRenderer>().sharedMaterial; o.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (rig == null)
            {
                rig = g.Spawn("LureHiLo", transform).transform; foreach (Transform t in rig) t.gameObject.SetActive(t.name is "Sinker" or "Hook0" or "Bait0"); sinker = rig.Find("Sinker"); hook = rig.Find("Hook0"); bait = rig.Find("Bait0"); rigOunces = -1; rig.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
            Simulated(true); int n = sim.WriteLine(linePoints); if (n < 2) return; float thin = Views.LineRadius(1) * LineWidthScale; for (int i = 0; i < Rings; i++) { var p = linePoints[Mathf.Min(i, n - 1)]; simAt[i] = p.Position; simR[i] = i >= n || p.Opacity <= 0 ? 0 : Mathf.Max(p.Radius, thin * Vector3.Distance(p.Position, cam)); } simTube.Set(transform.worldToLocalMatrix, simAt, i => simR[i]);
            // Each part hangs down from its own eye, along its own minus Y.
            float ounces = (float)(sim.Setup.Rig.SinkerKg / .02835); if (ounces != rigOunces) { rigOunces = ounces; sinker.localScale = Vector3.one * Mathf.Pow(Mathf.Max(.5f, ounces) / 8f, 1f / 3f); }
            bool lost = sim.State == RigState.Lost; hook.gameObject.SetActive(!lost && !HideLure); bait.gameObject.SetActive(!lost && !HideLure); sinker.gameObject.SetActive(!lost && !sim.SinkerGone && !HideLure);
            sim.SinkerPose(false, out var c, out var q); Vector3 down = (Quaternion)q * Vector3.forward; sinker.SetPositionAndRotation((Vector3)c - down * (float)(sim.Setup.Rig.SinkerLength * .68), Hang(sinker, down)); sim.HookPose(false, out var h, out var hq); Vector3 along = (Quaternion)hq * Vector3.back; var turn = Hang(hook, along); hook.SetPositionAndRotation(h, turn); bait.SetPositionAndRotation((Vector3)h + turn * new Vector3(.008f, -.038f, 0), turn); lurePos = h;
        }
        /// <summary>Turns a part so that its minus Y points down the given way, by the shortest turn from where it was. That way it never spins by itself.</summary>
        static Quaternion Hang(Transform t, Vector3 down) => Quaternion.FromToRotation(t.rotation * Vector3.down, down) * t.rotation;

        /// <summary>Shows the simulated line, or the older drawn one.</summary>
        public void Simulated(bool on)
        {
            if (simLine != null) simLine.gameObject.SetActive(on); if (rig != null) rig.gameObject.SetActive(on); if (lineMf == null) return; lineMf.gameObject.SetActive(!on); runMf.gameObject.SetActive(!on); lure.gameObject.SetActive(!on && !HideLure); if (on) bobber.gameObject.SetActive(false); if (!on) ropeReady = false;
        }
    }

    public sealed partial class FishView
    {
        /// <summary>How far the mouth is open, 0 to 1, when the simulation says so. Below 0 the picture decides.</summary>
        public float Mouth = -1; float[] simJoints; int bones;
        /// <summary>The bend of each joint from head to tail in radians, for a fish on the hook. None for a free fish.</summary>
        public void Joints(float[] q, int count) { bones = count; if (count == 0) return; simJoints ??= new float[count]; if (simJoints.Length < count) simJoints = new float[count]; Array.Copy(q, simJoints, count); }

        /// <summary>The simulation has fewer joints than the model or more, so each bone takes its share of the joints that lie along it. The whole bend stays the same.</summary>
        void BendBySimulation(Vector3 axis)
        {
            foreach (var c in chains) for (int i = 0; i < c.Length; i++)
            {
                float from = i * bones / (float)c.Length, to = (i + 1) * bones / (float)c.Length, sum = 0; for (int j = (int)from; j < bones && j < to; j++) sum += simJoints[j] * (Mathf.Min(to, j + 1) - Mathf.Max(from, j)); c[i].localRotation = Quaternion.AngleAxis(sum * Mathf.Rad2Deg, axis);
            }
        }
    }

    public sealed partial class PlayerRig
    {
        /// <summary>The end of the rod's handle and the way the rod points, held by the hands. The reef simulation bends the rod from here.</summary>
        public Vector3 RodButt { get; private set; } public Quaternion RodTurn { get; private set; } = Quaternion.identity;
        const float LowRod = 15, HighRod = 78, RestLift = .45f; float reefLift = RestLift, liftSpeed, rodYaw, rodYawSpeed, turnedAt = -9;

        /// <summary>
        /// The right button raises the rod and Ctrl lowers it, for as long as they are held. A quick press is a jig, or a strike. The rod does not follow the view up and down.
        /// With a fish beside the boat it stays where it is left and moves slowly, so that the head can be led over the net. With the rig hanging at the tip it goes up gently, or the sinker would swing itself off.
        /// </summary>
        void HoldReefRod(float dt, in PlayerControls c)
        {
            float want = c.Pump ? 1 : c.Lower ? 0 : RestLift; if (app.Reef.FishBeside) { reefLift = Mathf.Clamp01(reefLift + ((c.Pump ? 1 : 0) - (c.Lower ? 1 : 0)) * .48f * dt); liftSpeed = 0; } else reefLift = Mathf.SmoothDamp(reefLift, want, ref liftSpeed, app.Reef.Rod.State != RigState.Out ? .30f : want > reefLift ? .075f : .16f, 9, dt); // A person turns with the rod, and not as fast as a mouse flicks. A rig that hangs at the tip would be flung off.
            float side = Yaw + rodTurn.x; if (Time.time - turnedAt > .5f) { rodYaw = side; rodYawSpeed = 0; } turnedAt = Time.time; rodYaw = Mathf.SmoothDampAngle(rodYaw, side, ref rodYawSpeed, .07f, app.Reef.Rod.State == RigState.Out ? 420 : 200, Mathf.Max(dt, 1e-4f)); Quaternion flat = Quaternion.Euler(0, rodYaw, 0); RodTurn = flat * Quaternion.Euler(-Mathf.Lerp(LowRod, HighRod, reefLift), 0, 0); RodButt = Shoulders + flat * GripPos;
        }

        /// <summary>Draws hands, rod and line after the simulation has moved.</summary>
        public void DrawReefRod(float dt, in Net.PlayerState me)
        {
            var sim = app.Reef.Rod; bool on = !ThirdPerson && !LureCam && app.Reef.Caught == null && FpBlend > .5f && !Body.Swimming && !Mover.Climbing; rod.gameObject.SetActive(on || LureCam); rod.Build(app.Assets, me.Gear); handL.gameObject.SetActive(on); handR.gameObject.SetActive(on && !app.Reef.NetInHand);
            if (!on) UpperArms(false); Reeling = Controls.Reel && !app.Reef.NetInHand && sim.State == RigState.Out; float turns = Mathf.Abs((float)(sim.SpoolRpm / sim.Setup.Reel.GearRatio)); var tip = app.Reef.Sim.Feel.Tip; float shake = Feel.FeelSettings.TipShake; rod.HideLure = app.Reef.Caught != null; rod.PoseFrom(sim, RodButt, RodTurn, Reeling ? Mathf.Clamp(turns, 20, 420) : 0, new Vector2(tip.Across, tip.Up) * shake, dt); if (!on && !LureCam) return; rod.LineFrom(sim, app.Cam.transform.position); if (!on) return;
            // The hands keep their grip while the rod goes up and down: the pose that fits the resting rod is turned along with it.
            Quaternion rest = Quaternion.Euler(0, rodYaw, 0) * Quaternion.Euler(-Mathf.Lerp(LowRod, HighRod, RestLift), 0, 0) * Quaternion.Inverse(Quaternion.LookRotation(GripDir, GripUp)), view = RodTurn * Quaternion.Inverse(Quaternion.LookRotation(GripDir, GripUp)), lr = Quaternion.Slerp(rest, view, RodTurn.eulerAngles.x > 180 && 360 - RodTurn.eulerAngles.x > Mathf.Lerp(LowRod, HighRod, RestLift) ? .8f : .35f) * Quaternion.LookRotation(HandLFwd, HandLUp), rr = Quaternion.Slerp(rest, view, .30f) * Quaternion.LookRotation(HandRFwd, HandRUp); /* the winding arm comes from the same elbow however high the rod is, so it turns only a little */ Transform h = rod.Handle; handL.SetPositionAndRotation(h.TransformPoint(0, 0, RodView.Seat(me.Gear) + .035f) - lr * GripCentre, lr); handR.SetPositionAndRotation(rod.CrankKnob.position - rr * PinchCentre, rr); UpperArms(true);
        }
        /// <summary>The mouse moves the net now, so the eyes follow it down to the water by themselves.</summary>
        void WatchNet(ReefPlay reef, float dt) { if (!reef.Sim.Net.TryGetNet(app.Net.Id, out var n)) return; Vector3 to = (Vector3)n.Hoop - (Pos + Vector3.up * PersonBody.Eye); float down = Mathf.Atan2(-to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg; Pitch = Mathf.Lerp(Pitch, Mathf.Clamp(down - 9, 10, 48), 1 - Mathf.Exp(-dt * 3)); }

        sealed class Sleeve { public Transform Hand; public Vector3 End, In; public float Radius; public LiveTube Tube; public GameObject Shown; public readonly Vector3[] At = new Vector3[10]; public float Side; }
        Sleeve[] sleeves;
        /// <summary>The hand models end at the elbow. From there a sleeve goes on to the shoulder, so that no open end shows when one looks down or moves the rod.</summary>
        void UpperArms(bool on)
        {
            if (sleeves == null) { if (!on) return; sleeves = new[] { Measure(handL, GripCentre, -1), Measure(handR, PinchCentre, 1) }; } Quaternion flat = Quaternion.Euler(0, rodYaw, 0);
            foreach (var s in sleeves)
            {
                if (s == null) continue; bool show = on && s.Hand.gameObject.activeSelf; if (s.Shown.activeSelf != show) s.Shown.SetActive(show); if (!show) continue; Vector3 elbow = s.Hand.TransformPoint(s.End), into = (s.Hand.TransformPoint(s.In) - elbow).normalized, shoulder = Shoulders + flat * new Vector3(s.Side * .20f, -.24f, -.10f), a = elbow + into * .05f, bend = elbow - into * .09f;
                for (int i = 0; i < s.At.Length; i++) { float t = i / (s.At.Length - 1f); s.At[i] = Vector3.Lerp(Vector3.Lerp(a, bend, t), Vector3.Lerp(bend, shoulder, t), t); } s.Tube.Set(s.Shown.transform.worldToLocalMatrix, s.At, i => Mathf.Lerp(s.Radius * .97f, s.Radius * 1.18f, i / 9f));
            }
        }
        /// <summary>Finds the open end of a hand model: its points farthest from the grip.</summary>
        Sleeve Measure(Transform hand, Vector3 grip, float side)
        {
            float far = 0; Vector3 tip = default; MeshRenderer of = null; Mesh mesh = null; foreach (var f in hand.GetComponentsInChildren<MeshFilter>(true)) { if (f.sharedMesh == null || !f.sharedMesh.isReadable) continue; foreach (var v in f.sharedMesh.vertices) { Vector3 q = hand.InverseTransformPoint(f.transform.TransformPoint(v)); float d = (q - grip).sqrMagnitude; if (d > far) { far = d; tip = q; of = f.GetComponent<MeshRenderer>(); mesh = f.sharedMesh; } } } if (of == null) return null;
            // The ring of the end: everything about as far out along the arm as the farthest point.
            Vector3 along = (tip - grip).normalized; for (int pass = 0; pass < 3; pass++) { Vector3 sum = Vector3.zero; int n = 0; float most = float.MinValue; var vs = mesh.vertices; foreach (var v in vs) most = Mathf.Max(most, Vector3.Dot(hand.InverseTransformPoint(of.transform.TransformPoint(v)) - grip, along)); foreach (var v in vs) { Vector3 q = hand.InverseTransformPoint(of.transform.TransformPoint(v)); if (Vector3.Dot(q - grip, along) > most - .035f) { sum += q; n++; } } tip = sum / Mathf.Max(1, n); along = (tip - grip).normalized; }
            float r = 0; int m = 0; foreach (var v in mesh.vertices) { Vector3 q = hand.InverseTransformPoint(of.transform.TransformPoint(v)) - tip; if (Mathf.Abs(Vector3.Dot(q, along)) > .03f) continue; r += Vector3.ProjectOnPlane(q, along).magnitude; m++; } if (m == 0) return null; r = Mathf.Clamp(r / m, .035f, .09f);
            int part = 0; float best = -1; for (int s = 0; s < mesh.subMeshCount; s++) { var t = mesh.GetTriangles(s); int hits = 0; var vs = mesh.vertices; for (int i = 0; i < t.Length; i += 3) if ((hand.InverseTransformPoint(of.transform.TransformPoint(vs[t[i]])) - tip).sqrMagnitude < .01f) hits++; if (hits > best) { best = hits; part = s; } }
            var o = new GameObject("Upper arm"); o.transform.SetParent(transform, false); var tube = new LiveTube(10, 20, .35f); o.AddComponent<MeshFilter>().sharedMesh = tube.Mesh; var mr = o.AddComponent<MeshRenderer>(); mr.sharedMaterial = of.sharedMaterials[Mathf.Min(part, of.sharedMaterials.Length - 1)]; return new Sleeve { Hand = hand, End = tip, In = tip - along * .1f, Radius = r, Tube = tube, Shown = o, Side = side };
        }
        /// <summary>Back to the older drawn line.</summary>
        public void LineOff() { UpperArms(false); if (rod != null) { rod.HideLure = false; rod.Simulated(false); } }
    }
}
