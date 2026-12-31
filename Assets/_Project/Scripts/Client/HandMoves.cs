using System;
using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.Landing;
using Leviathan.Tackle;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>
    /// The small movements of the hands. They only show what the game already does and never make the player wait: a turn of the reel or a strike cuts every one of them short.
    /// </summary>
    public sealed partial class PlayerRig
    {
        // ---- the right hand at the reel ----
        const float ToLever = .09f, LeverStop = .30f, LeverBack = .12f; /* seconds from the choice to the thumb's push, how long the thumb holds the stopped spool, how long the push back takes */
        bool wasFree; float freeFor, shutFor = 9, quiet, thumbOn = 1, thumbPress, thumbLever, lever, starFor, dragWas = -1, tapIn = 5, tap, regripIn = 8; bool atStar;

        /// <summary>
        /// With the lever off the hand sits behind the reel: the thumb pushes the lever, rides on the line while the rig falls, presses harder to slow it, and stops the spool at the bottom.
        /// It rests there too when nothing happens for a while. For winding it goes to the knob.
        /// </summary>
        bool AtSpool(float dt, TackleSim sim)
        {
            bool free = app.Reef.FreeSpool, knotted = sim.TangleTurns > 0, fish = sim.Fight.Fish.Contact is HookContact.Mouthed or HookContact.Hooked; if (free && !wasFree) freeFor = 0; if (!free && wasFree) shutFor = 0; wasFree = free; freeFor += dt; shutFor += dt; quiet = Reeling || fish ? 0 : quiet + dt;
            bool behind = !Reeling && (free || knotted || shutFor < LeverStop + LeverBack || quiet > (sim.State == RigState.Out ? 1.6f : .7f)); bool ready = armR.Holds(Grip.Spool);
            // What the thumb does. The simulation says how hard it touches: 0.15 rides, 0.6 slows, 1 stops the spool, 0 off it.
            float touch = app.Reef.Thumb, on = 1, press = 0, push = 0;
            if (free) { if (lever < .5f && freeFor < .4f || freeFor < ToLever) push = 1; else { on = Mathf.Clamp01(touch / .15f); press = Mathf.InverseLerp(.15f, 1, touch); } }
            else if (shutFor < LeverStop) press = 1; else if (lever > .5f) push = 1;
            else if (knotted) { on = .5f + .5f * Mathf.Sin(Time.time * 11); press = .4f; } // picks the loops loose
            else if (quiet > 3 && !fish) { tapIn -= dt; if (tapIn < 0) { tapIn = UnityEngine.Random.Range(4f, 10f); tap = 1; } tap = Mathf.MoveTowards(tap, 0, dt * 2.2f); on = 1 - .7f * Mathf.Sin(tap * Mathf.PI); }
            float quick = 1 - Mathf.Exp(-dt * 26); thumbOn = Mathf.Lerp(thumbOn, on, quick); thumbPress = Mathf.Lerp(thumbPress, press, quick); thumbLever = Mathf.Lerp(thumbLever, push, quick);
            // The lever goes over when the thumb is there to push it. Winding engages the reel by itself.
            bool out_ = free ? lever > .5f || ready && thumbLever > .75f || freeFor > .3f : lever > .5f && !Reeling && shutFor < LeverStop + LeverBack && thumbLever < .8f; lever = Mathf.MoveTowards(lever, out_ ? 1 : 0, dt / .05f);
            // Setting the drag: the fingers go to the star wheel, and it turns under them.
            float drag = app.Reef.Drag; if (dragWas >= 0 && Mathf.Abs(drag - dragWas) > .001f) starFor = .55f; dragWas = drag; starFor -= dt; atStar = starFor > 0 && !Reeling && !free && !knotted && shutFor > LeverStop;
            // Hands that hold a rod for long shift a finger now and then.
            if (quiet > 3) { regripIn -= dt; if (regripIn < 0) { regripIn = UnityEngine.Random.Range(6f, 15f); (UnityEngine.Random.value < .7f ? armL : armR).Shift(); } }
            return behind;
        }

        // ---- a fish that hangs by its mouth ----
        FishHang hang; ArmHold.FishPlace jawAt; Transform jawBone; float raised; bool upright;
        /// <summary>How long a landed fish takes to come up into the view.</summary>
        const float Raise = .45f;
        /// <summary>1 when it has just been landed, 0 when it is up.</summary>
        float StillDown => Mathf.Pow(1 - Mathf.Clamp01(raised / Raise), 3);

        // ---- the fish goes: into the boat, or back over the side ----
        const float Lower = .5f; float leaving = -1; bool freed;
        /// <summary>Where the hands have brought a fish that is on its way out of the view: down to the side to keep it, ahead and down to let it go.</summary>
        Vector3 Away { get { float t = Mathf.Clamp01(leaving / Lower); return (freed ? new Vector3(.02f, -.60f, .12f) : new Vector3(.22f, -.62f, -.04f)) * (t * t); } }
        /// <summary>Lowers the fish. Anything the player does with the rod, the net or the view ends it at once.</summary>
        void Leave(float dt, in Net.SelfState self)
        {
            if (leaving < 0) { leaving = 0; app.Hud.ShowReveal(false); if (app.Rig != null) Dof(false, 1); } leaving += dt; var c = Controls; if (leaving >= Lower || c.Reel || c.Pump || c.Net || ThirdPerson || LureCam || self.State != AnglerState.Idle || Body.Swimming) EndReveal(); else if (hang == null) Lying(dt);
        }
        void EndReveal() { if (leaving < 0) { app.Hud.ShowReveal(false); if (app.Rig != null) Dof(false, 1); } leaving = -1; Destroy(revealRoot.gameObject); revealRoot = null; hang = null; }

        // ---- the net ----
        const float NetUp = .28f, NetDown = .22f; NetView netSeen; Vector3 netFrom; float netOut; bool netShown;
        /// <summary>
        /// The simulation has the net in the hand at once, and takes it away at once. Drawn, it comes up from beside the player and goes back there. The bag's cloth swings with it.
        /// False when there is nothing to draw. Winding, a strike or a landed fish end the way back.
        /// </summary>
        public bool NetMoves(ref NetView v, bool has, float dt)
        {
            if (has) { netSeen = v; netFrom = Shoulders; netOut = Mathf.MoveTowards(netOut, 1, dt / NetUp); if (v.FishInside) netOut = 1; }
            else { netOut = Controls.Reel || Controls.Pump || app.Reef.Caught != null || revealRoot != null || ThirdPerson || LureCam ? 0 : Mathf.MoveTowards(netOut, 0, dt / NetDown); if (netOut <= 0) return netShown = false; v = netSeen; float3 went = Shoulders - netFrom; v.Hoop += went; v.Grip += went; v.FishInside = false; v.Velocity = default; }
            float k = Mathf.SmoothStep(1, 0, netOut); Vector3 aside = Quaternion.Euler(0, rodYaw, 0) * new Vector3(.45f, -.55f, -.55f) * k; v.Hoop += (float3)aside + new float3(0, -.5f * k, 0); v.Grip += (float3)aside; netNow = v; return netShown = true;
        }
        NetView netNow; bool NetToHold(out NetView v) { v = netNow; return netShown; }

        void BeginHang(SpeciesId s)
        {
            raised = 0; leaving = -1; hang = null; jawBone = held.Jaw; if (jawBone == null || !ArmHold.ByTheMouth((int)s, out jawAt, out upright)) return;
            Vector3 off = held.transform.InverseTransformPoint(jawBone.position) - (Vector3)ArmHold.JawHinge((int)s); jawAt.At += (float3)Vector3.ClampMagnitude(off, .03f); /* another model of the same fish has its jaw a little higher or lower */ jawAt.At = jawBone.InverseTransformPoint(held.transform.TransformPoint(jawAt.At)); hang = new FishHang(); held.Mouth = upright ? .95f : .72f;
        }
        /// <summary>Lets the fish hang from the hand and swing. Seen from the chest, which turns with the view but does not nod with it.</summary>
        void Hang(Vector3 eye, Quaternion chest, float dt)
        {
            float length = held.transform.localScale.x, t = Time.time; Vector3 at = (Vector3)FishHang.At(length) + new Vector3(.006f * Mathf.Sin(t * .7f), .008f * Mathf.Sin(t * 1.3f) - .55f * StillDown, .005f * Mathf.Sin(t * .9f + 1)) + Away, grip = eye + chest * at;
            hang.Step(Quaternion.Inverse(chest) * grip, length, dt); held.Limp = .25f; held.Bend = 0; held.Speed = .75f * hang.Beat; held.Phase += dt * (4 + 14 * hang.Beat);
            Vector3 hold = held.transform.InverseTransformPoint(jawBone.TransformPoint(jawAt.At)); held.transform.localPosition = Vector3.zero; held.transform.localRotation = Quaternion.identity; Quaternion turn = chest * (Quaternion)hang.Pose(hold, upright); revealRoot.SetPositionAndRotation(grip - turn * (hold * length), turn);
            var j = new ArmHold.FishPlace { At = grip, Along = jawBone.TransformDirection(jawAt.Along), Up = jawBone.TransformDirection(jawAt.Up), Wide = jawAt.Wide * length, High = jawAt.High * length, Firm = jawAt.Firm }; armL.HoldJaw(j, eye, chest, dt); armR.Show(false); // the other hand has the rod, down at the side
        }
    }

    public sealed partial class RodView
    {
        /// <summary>The reel lets its line go by a lever that the thumb pushes. Only the drift reel is built that way.</summary>
        public bool HasLever => lever != null && spool != null;
        public Transform Star => star; const int LoopRings = 40, LoopCount = 5; readonly LiveTube[] loops = new LiveTube[LoopCount]; readonly GameObject[] loopAt = new GameObject[LoopCount]; readonly Vector3[] loopLine = new Vector3[LoopRings]; bool simulated; float simRpm, starTurn;

        /// <summary>Spool, lever and loose line as the simulation has them. push: 0 for a lever in gear, 1 for free spool. drag: how tight the star wheel is.</summary>
        public void ReelFrom(TackleSim sim, float push, float drag, float dt)
        {
            if (!HasLever) return; simulated = true; simRpm = (float)sim.SpoolRpm; lever.localRotation = Quaternion.Euler(-24 * push, 0, 0); if (star != null) { starTurn = Mathf.Lerp(starTurn, drag * 600, 1 - Mathf.Exp(-dt * 9)); star.localRotation = Quaternion.Euler(starTurn, 0, 0); } /* 30 degrees for each step of the drag */ float loose = (float)(sim.TangleTurns > 0 ? sim.TangleTurns : sim.LooseTurns);
            // A spool that turns faster than the line leaves throws loops. They stand out in front and on top, where the reel is open, one more for each loose turn or so.
            for (int k = 0; k < LoopCount; k++)
            {
                float size = Mathf.Clamp01((loose - k * .9f) / 1.6f); bool on = size > .02f; if (loopAt[k] == null) { if (!on) continue; var o = loopAt[k] = new GameObject("Loose loop"); o.transform.SetParent(reel, false); loops[k] = new LiveTube(LoopRings, 5, .01f); o.AddComponent<MeshFilter>().sharedMesh = loops[k].Mesh; o.AddComponent<MeshRenderer>().sharedMaterial = lineMf.GetComponent<MeshRenderer>().sharedMaterial; } loopAt[k].SetActive(on); if (!on) continue;
                float middle = .5f + k * 1.9f + SpoolTurn * Mathf.Deg2Rad * -.13f, high = size * (.017f + .004f * k), way = k % 2 == 0 ? 1 : -1;
                for (int i = 0; i < LoopRings; i++)
                {
                    float u = 2f * i / (LoopRings - 1) - 1, a = middle + u * (1.15f + .12f * k), swell = Mathf.Cos(u * Mathf.PI / 2); swell *= swell; float open = Mathf.Clamp01(.35f + .95f * Mathf.Cos(a) + .45f * Mathf.Sin(a)), r = .0233f + high * swell * open + .0016f * Mathf.Sin(5 * u + k) * swell;
                    loopLine[i] = new Vector3((.004f * (k - 2) + way * .010f * Mathf.Sin(u * 2.6f) * swell) * .95f, r * Mathf.Cos(a), r * Mathf.Sin(a));
                }
                loops[k].Set(Matrix4x4.identity, loopLine, _ => .00042f);
            }
        }
    }

    public sealed partial class FishView
    {
        /// <summary>The lower jaw, for a hand that holds the fish by it. None on the oldest models.</summary>
        public Transform Jaw => jaw;
    }
}
