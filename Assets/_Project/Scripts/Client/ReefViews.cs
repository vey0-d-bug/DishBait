using System;
using System.Collections.Generic;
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

        // ---- flatfish ----
        // Average colour of the sands (Tools/blender/seasand.py) and of a flounder's upper side as it is painted, all linear. A summer flounder takes on how bright and how brown the bottom is.
        static readonly Vector3 OnSand = new(.206f, .189f, .151f), OnGravel = new(.213f, .191f, .152f), OnSilt = new(.112f, .101f, .077f), Skin = new(.197f, .139f, .077f);
        static readonly int Tint = Shader.PropertyToID("_BaseColor"); Vector3 dress = Vector3.one, worn = Vector3.zero; bool dressed; List<(Material m, Color own)> skin;

        /// <summary>
        /// A flatfish on the bottom lies on the sand as it is: tilted with the ripple under it, not flat across the crests. And its skin slowly takes on the shade of the ground.
        /// Well off the bottom it gets its own colours back. Only the picture changes, the simulation keeps the fish level.
        /// </summary>
        public void OnTheSand(Bathymetry bed, Water.BottomMap ground, ref Vector3 at, ref Quaternion turn, float length, float dt)
        {
            if (!flat) return; float sand = bed.SandAt(at.x, at.z), off = at.y - sand, near = Mathf.Clamp01(1 - (off - .06f) / .12f);
            if (near > 0)
            {
                Vector3 ahead = turn * Vector3.forward, right = turn * Vector3.right; ahead.y = right.y = 0; ahead = ahead.normalized * (.30f * length); right = right.normalized * (.17f * length); float x = at.x, z = at.z;
                float n = bed.SandAt(x + ahead.x, z + ahead.z), s = bed.SandAt(x - ahead.x, z - ahead.z), e = bed.SandAt(x + right.x, z + right.z), w = bed.SandAt(x - right.x, z - right.z);
                Vector3 up = Vector3.Cross(2 * ahead + Vector3.up * (n - s), 2 * right + Vector3.up * (e - w)).normalized; at.y += near * ((n + s + e + w + 2 * sand) / 6 - sand); turn = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, up), near) * turn;
            }
            if (Species != SpeciesId.SummerFlounder) return;
            var kind = ground.At(at.x, at.z); Vector3 floor = kind == SubstrateId.Silt ? OnSilt : kind == SubstrateId.Gravel ? OnGravel : OnSand; float M(float a, float b) => Mathf.Clamp(a / b, .4f, 1.8f);
            Vector3 want = Vector3.Lerp(new Vector3(M(floor.x, Skin.x), M(floor.y, Skin.y), M(floor.z, Skin.z)), Vector3.one, (off - .3f) / .9f); dress = dressed ? Vector3.Lerp(dress, want, 1 - Mathf.Exp(-dt / (off > .3f ? 8f : 40f))) : want; dressed = true;
            if (skin == null)
            {   // Body and fins, not the eyes and the mouth. Each flounder gets its own copy of the material: a property block would take it out of the SRP batcher, the only skinned thing in the game drawn that way.
                skin = new List<(Material, Color)>(); var mine = new Dictionary<Material, Material>();
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                {
                    var m = r.sharedMaterials; bool any = false;
                    for (int i = 0; i < m.Length; i++)
                    {
                        var was = m[i]; if (was == null || !was.HasProperty(Tint) || !(was.name.Contains("Body") || was.name.Contains("Fin") || was.name.Contains("FishFlounder"))) continue;
                        if (!mine.TryGetValue(was, out var own)) { mine[was] = own = new Material(was) { name = was.name }; skin.Add((own, was.GetColor(Tint).linear)); } m[i] = own; any = true;
                    }
                    if (any) r.sharedMaterials = m;
                }
            }
            if ((dress - worn).sqrMagnitude < 1e-6f) return; worn = dress;
            foreach (var (m, own) in skin) m.SetColor(Tint, new Color(own.r * dress.x, own.g * dress.y, own.b * dress.z, own.a).gamma);
        }

        void OnDestroy() { if (skin != null) foreach (var (m, _) in skin) Destroy(m); }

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
        const float LowRod = 15, HighRod = 78, RestLift = .45f; float reefLift = RestLift, liftSpeed;

        /// <summary>The right button raises the rod and Ctrl lowers it, for as long as they are held. A quick press is a jig, or a strike. The rod does not follow the view up and down.</summary>
        void HoldReefRod(float dt, in PlayerControls c)
        {
            float want = c.Pump ? 1 : c.Lower ? 0 : RestLift; reefLift = Mathf.SmoothDamp(reefLift, want, ref liftSpeed, want > reefLift ? .075f : .16f, 9, dt); Quaternion flat = Quaternion.Euler(0, Yaw + rodTurn.x, 0); RodTurn = flat * Quaternion.Euler(-Mathf.Lerp(LowRod, HighRod, reefLift), 0, 0); RodButt = Shoulders + flat * GripPos;
        }

        /// <summary>Draws hands, rod and line after the simulation has moved.</summary>
        public void DrawReefRod(float dt, in Net.PlayerState me)
        {
            var sim = app.Reef.Rod; bool on = !ThirdPerson && !LureCam && app.Reef.Caught == null && FpBlend > .5f && !Body.Swimming && !Mover.Climbing; rod.gameObject.SetActive(on || LureCam); rod.Build(app.Assets, me.Gear); handL.gameObject.SetActive(on); handR.gameObject.SetActive(on && !app.Reef.NetInHand);
            Reeling = Controls.Reel && !app.Reef.NetInHand && sim.State == RigState.Out; float turns = Mathf.Abs((float)(sim.SpoolRpm / sim.Setup.Reel.GearRatio)); var tip = app.Reef.Sim.Feel.Tip; float shake = Feel.FeelSettings.TipShake; rod.HideLure = app.Reef.Caught != null; rod.PoseFrom(sim, RodButt, RodTurn, Reeling ? Mathf.Clamp(turns, 20, 420) : 0, new Vector2(tip.Across, tip.Up) * shake, dt); if (!on && !LureCam) return; rod.LineFrom(sim, app.Cam.transform.position); if (!on) return;
            // The hands keep their grip while the rod goes up and down: the pose that fits the resting rod is turned along with it.
            Quaternion view = RodTurn * Quaternion.Inverse(Quaternion.LookRotation(GripDir, GripUp)), lr = view * Quaternion.LookRotation(HandLFwd, HandLUp), rr = view * Quaternion.LookRotation(HandRFwd, HandRUp); Transform h = rod.Handle; handL.SetPositionAndRotation(h.TransformPoint(0, 0, RodView.Seat(me.Gear) + .035f) - lr * GripCentre, lr); handR.SetPositionAndRotation(rod.CrankKnob.position - rr * PinchCentre, rr);
        }
        /// <summary>Back to the older drawn line.</summary>
        public void LineOff() { if (rod != null) { rod.HideLure = false; rod.Simulated(false); } }
    }
}
