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
                if (gear.IsJig) { rig = new GameObject("Jig").transform; rig.SetParent(transform, false); sinker = hook = bait = null; }
                else { rig = g.Spawn("LureHiLo", transform).transform; bool sold = gear.Soft == 0 && gear.Natural == 0; foreach (Transform t in rig) t.gameObject.SetActive(t.name is "Sinker" or "Hook0" || t.name == "Bait0" && sold); sinker = rig.Find("Sinker"); hook = rig.Find("Hook0"); bait = sold ? rig.Find("Bait0") : null; rigOunces = -1; }
                rig.SetPositionAndRotation(Vector3.zero, Quaternion.identity); SpawnBaits();
            }
            Simulated(true); int n = sim.WriteLine(linePoints); if (n < 2) return; float thin = Views.LineRadius(1) * LineWidthScale; for (int i = 0; i < Rings; i++) { var p = linePoints[Mathf.Min(i, n - 1)]; simAt[i] = p.Position; simR[i] = i >= n || p.Opacity <= 0 ? 0 : Mathf.Max(p.Radius, thin * Vector3.Distance(p.Position, cam)); } simTube.Set(transform.worldToLocalMatrix, simAt, i => simR[i]);
            bool lost = sim.State == RigState.Lost; PoseBaits(sim, !lost && !HideLure); if (sinker == null) { lurePos = sim.Bait; return; }
            // Each part hangs down from its own eye, along its own minus Y.
            float ounces = (float)(sim.Setup.Rig.SinkerKg / .02835); if (ounces != rigOunces) { rigOunces = ounces; sinker.localScale = Vector3.one * Mathf.Pow(Mathf.Max(.5f, ounces) / 8f, 1f / 3f); }
            hook.gameObject.SetActive(!lost && !HideLure); if (bait != null) bait.gameObject.SetActive(!lost && !HideLure); sinker.gameObject.SetActive(!lost && !sim.SinkerGone && !HideLure);
            sim.SinkerPose(false, out var c, out var q); Vector3 down = (Quaternion)q * Vector3.forward; sinker.SetPositionAndRotation((Vector3)c - down * (float)(sim.Setup.Rig.SinkerLength * .68), Hang(sinker, down)); sim.HookPose(false, out var h, out var hq); Vector3 along = (Quaternion)hq * Vector3.back; var turn = Hang(hook, along); hook.SetPositionAndRotation(h, turn); if (bait != null) bait.SetPositionAndRotation((Vector3)h + turn * new Vector3(.008f, -.038f, 0), turn); lurePos = h;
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
        /// <summary>How far the head turns against the tail, radians, about the same axis as the joints. Not a number when the picture has to make it up.</summary>
        public float HeadTurn = float.NaN;
        /// <summary>How much the long fins along both edges of a flounder ripple, 0 to 1. It crawls with them.</summary>
        public float Fins;
        readonly List<(SkinnedMeshRenderer r, int first)> edges = new(); static readonly Dictionary<Mesh, Mesh> rippled = new(); bool edged; float ripple, finsNow;

        /// <summary>A wave runs along the edge fins from head to tail. The fins have no bones, so it is made of four shapes: two waves a quarter apart, each up and down.</summary>
        void Ripple()
        {
            if (!edged)
            {
                edged = true; foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var from = r.sharedMesh; if (from == null || !from.isReadable || r.bones.Length < 8 || !r.name.Contains("_LOD0")) continue;
                    if (!rippled.TryGetValue(from, out var to) || to == null) rippled[from] = to = WithRipple(from, r); if (to == from) continue; edges.Add((r, from.blendShapeCount)); r.sharedMesh = to;
                }
            }
            if (edges.Count == 0) return; finsNow = Mathf.Lerp(finsNow, Fins, 1 - Mathf.Exp(-Time.deltaTime * 4)); ripple = Mathf.Repeat(ripple + Time.deltaTime * 2 * Mathf.PI * 1.8f, 2 * Mathf.PI); float s = Mathf.Sin(ripple) * finsNow * 100, c = Mathf.Cos(ripple) * finsNow * 100;
            foreach (var (r, first) in edges) { r.SetBlendShapeWeight(first, Mathf.Max(0, c)); r.SetBlendShapeWeight(first + 1, Mathf.Max(0, -c)); r.SetBlendShapeWeight(first + 2, Mathf.Max(0, s)); r.SetBlendShapeWeight(first + 3, Mathf.Max(0, -s)); }
        }
        const float RippleSize = .012f, RippleLength = .24f; // shares of the body length [E]

        /// <summary>The same mesh with the four shapes added. Its own measure says where the edge is: the outer fifth of the half width at each place along the body.</summary>
        Mesh WithRipple(Mesh from, SkinnedMeshRenderer r)
        {
            // Every point hangs on bones that stand as they were bound, except that this fish may already be bent. So the bind pose of the head is used for all of them.
            int head = Array.FindIndex(r.bones, b => b != null && b.name == "Root"); if (head < 0) return from; Quaternion now = r.bones[head].localRotation; r.bones[head].localRotation = Quaternion.identity; Matrix4x4 m = transform.worldToLocalMatrix * r.bones[head].localToWorldMatrix * from.bindposes[head], back = m.inverse; r.bones[head].localRotation = now;
            var v = from.vertices; var p = new Vector3[v.Length]; float lo = float.MaxValue, hi = float.MinValue; for (int i = 0; i < v.Length; i++) { p[i] = m.MultiplyPoint3x4(v[i]); lo = Mathf.Min(lo, p[i].z); hi = Mathf.Max(hi, p[i].z); }
            float length = hi - lo; if (length < 1e-4f) return from; const int Bins = 48; var half = new float[Bins]; int Bin(float z) => Mathf.Clamp((int)((z - lo) / length * Bins), 0, Bins - 1); foreach (var q in p) half[Bin(q.z)] = Mathf.Max(half[Bin(q.z)], Mathf.Abs(q.x));
            var shapes = new Vector3[4][]; for (int k = 0; k < 4; k++) shapes[k] = new Vector3[v.Length]; Vector3 up = back.MultiplyVector(Vector3.up * (RippleSize * length));
            for (int i = 0; i < v.Length; i++)
            {
                float along = (hi - p[i].z) / length, edge = Mathf.Abs(p[i].x) / Mathf.Max(1e-5f, half[Bin(p[i].z)]), w = Mathf.SmoothStep(0, 1, (edge - .8f) / .2f) * Mathf.SmoothStep(0, 1, (along - .12f) / .12f) * Mathf.SmoothStep(0, 1, (.80f - along) / .12f); if (w <= 0) continue;
                float a = along * 2 * Mathf.PI / RippleLength; Vector3 c = up * (w * Mathf.Cos(a)), s = up * (w * Mathf.Sin(a)); shapes[0][i] = c; shapes[1][i] = -c; shapes[2][i] = s; shapes[3][i] = -s;
            }
            var mesh = Instantiate(from); mesh.name = from.name + " fins"; for (int k = 0; k < 4; k++) mesh.AddBlendShapeFrame("Ripple" + k, 100, shapes[k], null, null); return mesh;
        }

        /// <summary>The bend of each joint from head to tail in radians, from the simulation.</summary>
        public void Joints(float[] q, int count) { bones = count; if (count == 0) return; simJoints ??= new float[count]; if (simJoints.Length < count) simJoints = new float[count]; Array.Copy(q, simJoints, count); }

        // ---- flatfish ----
        // Average colour of the sands (Tools/blender/seasand.py) and of a flounder's upper side as it is painted, all linear. A summer flounder takes on how bright and how brown the bottom is.
        static readonly Vector3 OnSand = new(.206f, .189f, .151f), OnGravel = new(.213f, .191f, .152f), OnSilt = new(.112f, .101f, .077f), Skin = new(.197f, .139f, .077f);
        static readonly int Tint = Shader.PropertyToID("_BaseColor"); Vector3 floorNow; float bare; bool dressed; Vector4 worn; List<(Material m, Color own, Vector3 paint)> skin; void OnDestroy() { if (skin != null) foreach (var (m, _, _) in skin) Destroy(m); }

        /// <summary>Average linear colour of the upper side as this material paints it. ItemForge measures it and writes it on the material: the fins are painted much paler than the body.</summary>
        static Vector3 Paint(Material m)
        {
            var s = m.GetTag("LvnPaint", false, "").Split(' '); if (s.Length != 3) return Skin; var c = System.Globalization.CultureInfo.InvariantCulture;
            return float.TryParse(s[0], System.Globalization.NumberStyles.Float, c, out float r) && float.TryParse(s[1], System.Globalization.NumberStyles.Float, c, out float g) && float.TryParse(s[2], System.Globalization.NumberStyles.Float, c, out float b) && Mathf.Min(r, Mathf.Min(g, b)) > .005f ? new Vector3(r, g, b) : Skin;
        }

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
            var kind = ground.At(at.x, at.z); Vector3 floor = kind == SubstrateId.Silt ? OnSilt : kind == SubstrateId.Gravel ? OnGravel : OnSand; float slow = dressed ? 1 - Mathf.Exp(-dt / (off > .3f ? 8f : 40f)) : 1; floorNow = Vector3.Lerp(floorNow, floor, slow); bare = Mathf.Lerp(bare, Mathf.Clamp01((off - .3f) / .9f), slow); dressed = true;
            if (skin == null)
            {   // Body, fins and eyelids, not the eyes and the mouth. The lids carry the body's own picture, so they take its measure: anything else leaves a brown patch round the eyes. Each fish gets materials of its own: with a property block instead, the card loses track of where the fish was a frame ago and smears it.
                skin = new List<(Material, Color, Vector3)>(); var mine = new Dictionary<Material, Material>();
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                {
                    var m = r.sharedMaterials; bool any = false;
                    for (int i = 0; i < m.Length; i++) if (m[i] != null && m[i].HasProperty(Tint) && (m[i].name.Contains("Body") || m[i].name.Contains("Fin") || m[i].name.Contains("Eyelid") || m[i].name.Contains("FishFlounder"))) { if (!mine.TryGetValue(m[i], out var own)) { own = mine[m[i]] = new Material(m[i]); skin.Add((own, m[i].GetColor(Tint).linear, Paint(m[i]))); } m[i] = own; any = true; }
                    if (any) r.sharedMaterials = m;
                }
                int body = skin.FindIndex(x => x.m.name.Contains("Body")); if (body >= 0) for (int i = 0; i < skin.Count; i++) if (skin[i].m.name.Contains("Eyelid")) skin[i] = (skin[i].m, skin[i].own, skin[body].paint);
            }
            Vector4 wear = new(floorNow.x, floorNow.y, floorNow.z, bare * .2f); if ((wear - worn).sqrMagnitude < 4e-7f) return; worn = wear; float M(float a, float b) => Mathf.Lerp(Mathf.Clamp(a / b, .2f, 1.8f), 1, bare);
            foreach (var (m, own, paint) in skin) m.SetColor(Tint, new Color(own.r * M(floorNow.x, paint.x), own.g * M(floorNow.y, paint.y), own.b * M(floorNow.z, paint.z), own.a).gamma);
        }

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
        const float LowRod = ArmHold.LowRod, HighRod = ArmHold.HighRod, RestLift = .45f; float reefLift = RestLift, liftSpeed, rodYaw, rodYawSpeed, turnedAt = -9;

        /// <summary>
        /// The right button raises the rod and Ctrl lowers it, for as long as they are held. A quick press is a jig, or a strike. The rod does not follow the view up and down.
        /// With a fish beside the boat it stays where it is left and moves slowly, so that the head can be led over the net. With the rig hanging at the tip it goes up gently, or the sinker would swing itself off.
        /// </summary>
        void HoldReefRod(float dt, in PlayerControls c)
        {
            float want = c.Pump ? 1 : c.Lower ? 0 : RestLift; if (app.Reef.FishBeside) { reefLift = Mathf.Clamp01(reefLift + ((c.Pump ? 1 : 0) - (c.Lower ? 1 : 0)) * .48f * dt); liftSpeed = 0; } else reefLift = Mathf.SmoothDamp(reefLift, want, ref liftSpeed, app.Reef.Rod.State != RigState.Out ? .30f : want > reefLift ? .075f : .16f, 9, dt); // A person turns with the rod, and not as fast as a mouse flicks. A rig that hangs at the tip would be flung off.
            float side = Yaw + rodTurn.x; if (Time.time - turnedAt > .5f) { rodYaw = side; rodYawSpeed = 0; } turnedAt = Time.time; rodYaw = Mathf.SmoothDampAngle(rodYaw, side, ref rodYawSpeed, .07f, app.Reef.Rod.State == RigState.Out ? 420 : 200, Mathf.Max(dt, 1e-4f)); Quaternion flat = Quaternion.Euler(0, rodYaw, 0); float up = Mathf.Lerp(LowRod, HighRod, reefLift); RodTurn = flat * Quaternion.Euler(-up, 0, 0); RodButt = Shoulders + flat * (Vector3)ArmHold.Butt(up);
        }

        /// <summary>Draws hands, rod and line after the simulation has moved.</summary>
        public void DrawReefRod(float dt, in Net.PlayerState me)
        {
            var sim = app.Reef.Rod; bool on = !ThirdPerson && !LureCam && app.Reef.Caught == null && revealRoot == null && FpBlend > .5f && !Body.Swimming && !Mover.Climbing; rod.gameObject.SetActive(on || LureCam); rod.Build(app.Assets, me.Gear); if (revealRoot == null) { armL.Show(on); armR.Show(on); }
            Reeling = Controls.Reel && !app.Reef.NetInHand && !app.Reef.FreeSpool /* then it is the thumb that brakes */ && sim.State == RigState.Out; float turns = Mathf.Abs((float)(sim.SpoolRpm / sim.Setup.Reel.GearRatio)); var tip = app.Reef.Sim.Feel.Tip; float shake = Feel.FeelSettings.TipShake; rod.HideLure = app.Reef.Caught != null; bool atSpool = AtSpool(dt, sim); rod.ReelFrom(sim, lever, app.Reef.Drag, dt); rod.PoseFrom(sim, RodButt, RodTurn, Reeling ? Mathf.Clamp(turns, 20, 420) : 0, new Vector2(tip.Across, tip.Up) * shake, dt); if (!on && !LureCam) return; rod.LineFrom(sim, app.Cam.transform.position); if (!on) return;
            Quaternion chest = Quaternion.Euler(0, rodYaw, 0); Transform h = rod.Handle; armL.Hold(Grip.Rod, h.TransformPoint(0, 0, ArmHold.DriftGrip), h.forward, ArmHold.DriftRadius, Shoulders, chest, dt);
            if (NetToHold(out var n)) { Vector3 way = ((Vector3)n.Hoop - (Vector3)n.Grip).normalized; armR.Hold(Grip.Net, (Vector3)n.Grip + way * ArmHold.NetGrip, way, ArmHold.NetRadius, Shoulders, chest, dt); }
            else if (atStar && rod.HasLever) armR.Hold(Grip.Star, rod.Star.position + h.right * .0065f, h.right, 0, Shoulders, chest, dt, .15f);
            else if (atSpool && rod.HasLever) armR.HoldSpool(rod.Reel.position, h.forward, h.up, thumbOn, thumbPress, thumbLever, Shoulders, chest, dt);
            else armR.Hold(Grip.Knob, rod.CrankKnob.position, h.right, 0, Shoulders, chest, dt, Reeling ? .13f : .24f);
        }
        /// <summary>The mouse moves the net now, so the eyes follow it down to the water by themselves.</summary>
        void WatchNet(ReefPlay reef, float dt) { if (!reef.Sim.Net.TryGetNet(app.Net.Id, out var n)) return; Vector3 to = (Vector3)n.Hoop - (Pos + Vector3.up * PersonBody.Eye); float down = Mathf.Atan2(-to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg; Pitch = Mathf.Lerp(Pitch, Mathf.Clamp(down - 9, 10, 48), 1 - Mathf.Exp(-dt * 3)); }

        /// <summary>Back to the older drawn line.</summary>
        public void LineOff() { if (rod != null) { rod.HideLure = false; rod.Simulated(false); } }
    }
}
