using System.Collections.Generic;
using Leviathan.Core;
using Leviathan.Net;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>A full-body angler: walk cycle, casting, reeling and fighting poses driven by the replicated session.</summary>
    public sealed class AvatarView : MonoBehaviour
    {
        static readonly string[] Bodies = { "AnglerA", "AnglerB", "AnglerC", "AnglerD" }; static readonly Color[] Jackets = { new(.30f, .32f, .25f), new(.42f, .11f, .08f), new(.10f, .17f, .27f), new(.44f, .33f, .10f), new(.20f, .30f, .27f), new(.28f, .16f, .10f), new(.16f, .17f, .19f), new(.24f, .29f, .36f) }, Vests = { new(.50f, .44f, .30f), new(.36f, .38f, .24f), new(.20f, .24f, .28f), new(.48f, .30f, .12f) };
        readonly Dictionary<string, Transform> b = new(); readonly Dictionary<string, Quaternion> bind = new(); float phase, walk, lean, flat; public RodView Rod { get; private set; } GameAssets g; Transform body; readonly Balance balance = new(); Vector3 posWas; bool stood; public bool HasRod = true; public string Pose; public Vector3 RodTip => Rod != null ? Rod.Tip : transform.position; float seed;

        /// <summary>Everybody who can be bumped into.</summary>
        public static readonly List<AvatarView> All = new(); public bool Self; void OnEnable() => All.Add(this); void OnDisable() => All.Remove(this);
        /// <summary>How far to step aside so that nobody stands inside somebody else.</summary>
        public static Vector3 Elbow(Vector3 at, float room = .52f) { Vector3 push = Vector3.zero; foreach (var a in All) { if (a.Self) continue; Vector3 d = at - a.transform.position; if (Mathf.Abs(d.y) > 1.2f) continue; d.y = 0; float m = d.magnitude; if (m < room) push += (m > .01f ? d / m : Vector3.right) * (room - m); } return push; }

        public static AvatarView Create(GameAssets g, Transform parent, int palette, bool storm, bool custom = false)
        {
            var go = new GameObject("Angler"); go.transform.SetParent(parent, false); var a = go.AddComponent<AvatarView>(); a.g = g; a.Self = custom; a.seed = palette * 1.7f; a.body = g.Spawn(storm ? "Storm" : Bodies[palette % Bodies.Length], go.transform).transform; foreach (var t in a.body.GetComponentsInChildren<Transform>()) { a.b[t.name] = t; a.bind[t.name] = t.localRotation; }
            if (!storm) foreach (var r in a.body.GetComponentsInChildren<SkinnedMeshRenderer>()) { var m = r.materials; foreach (var x in m) { if (x.name.StartsWith("M_JacketCloth")) x.SetColor("_BaseColor", Jackets[palette % Jackets.Length]); else if (x.name.StartsWith("M_VestCloth")) x.SetColor("_BaseColor", Vests[palette % Vests.Length]); else if (x.name.StartsWith("M_CapCloth")) x.SetColor("_BaseColor", Jackets[(palette * 3 + 2) % Jackets.Length]); else if (x.name.StartsWith("M_TrouserCloth")) x.SetColor("_BaseColor", Color.Lerp(new Color(.36f, .33f, .26f), Jackets[(palette + 5) % Jackets.Length], .35f)); } r.materials = m; }
            if (custom && g.CustomBody != null) { var cb = Instantiate(g.CustomBody, go.transform, false); if (!go.AddComponent<BodyRetarget>().Bind(a.body, cb.GetComponentInChildren<Animator>())) Destroy(cb); }
            var rod = new GameObject("Rod"); rod.transform.SetParent(go.transform, false); a.Rod = rod.AddComponent<RodView>(); return a;
        }

        static void Aim(Transform t, Vector3 from, Vector3 to) { t.rotation = Quaternion.FromToRotation(from, to) * t.rotation; }
        void Arm(string s, Vector3 target, Vector3 pole)
        {
            Transform u = b["UpperArm" + s], l = b["LowerArm" + s], h = b["Hand" + s]; u.localRotation = bind["UpperArm" + s]; l.localRotation = bind["LowerArm" + s]; h.localRotation = bind["Hand" + s]; Vector3 a = u.position; float la = Vector3.Distance(a, l.position), lb = Vector3.Distance(l.position, h.position); Vector3 d = target - a; float dist = Mathf.Clamp(d.magnitude, .12f, la + lb - .004f); d.Normalize(); float cos = (la * la + dist * dist - lb * lb) / (2 * la * dist); Vector3 bend = Vector3.ProjectOnPlane(pole, d).normalized; Vector3 elbow = a + d * (la * cos) + bend * (la * Mathf.Sqrt(Mathf.Max(0, 1 - cos * cos))); Aim(u, l.position - a, elbow - a); Aim(l, h.position - l.position, a + d * dist - l.position);
        }
        void Leg(string s, float swing, float knee, float ankle) { b["Thigh" + s].localRotation = Quaternion.Euler(swing, 0, 0); b["Shin" + s].localRotation = Quaternion.Euler(knee, 0, 0); b["Foot" + s].localRotation = Quaternion.Euler(ankle + flat, 0, 0); }

        public void Tick(in PlayerState p, Vector3 pos, Quaternion rot, float speed, Vector3 lure, Vector3 wind, Vector3 cam, SectorRig rig, bool onBoat, Quaternion deck, float dt, System.Func<float, float, float> bed)
        {
            // The same balance as the player's: the deck, the walking and the pull of the line all move the body.
            Vector3 vel = stood && dt > 1e-4f ? (pos - posWas) / dt : Vector3.zero; if (vel.magnitude > 15) { vel = Vector3.zero; balance.Reset(); } posWas = pos; stood = true; balance.Tick(dt, onBoat ? vel : vel * .16f, onBoat ? deck * Vector3.up : Vector3.up, p.TipLoad); Quaternion upright = rot, tip = balance.Rotation; rot = tip * rot; Vector3 leanLocal = Quaternion.Inverse(upright) * new Vector3(balance.Lean.x, 0, balance.Lean.y), deckLocal = Quaternion.Inverse(upright) * (deck * Vector3.up); flat = (onBoat ? Mathf.Asin(Mathf.Clamp(deckLocal.z, -.5f, .5f)) : 0) * Mathf.Rad2Deg - leanLocal.z * Mathf.Rad2Deg;
            transform.SetPositionAndRotation(pos, rot); walk = Mathf.MoveTowards(walk, speed > .15f ? 1 : 0, dt * 4); phase += dt * 5.6f * Mathf.Max(.6f, speed / 1.4f); float t = Time.time + seed, s = Mathf.Sin(phase); bool fight = p.State is AnglerState.Fighting or AnglerState.HookSet; float want = fight ? 5 + 5 * p.Tension : 0; lean = Mathf.Lerp(lean, want, 1 - Mathf.Exp(-dt * 4));
            float crouch = fight ? .07f + .05f * p.Tension : onBoat ? .035f : 0; crouch = Mathf.Clamp(crouch + balance.Knee * .8f, 0, .3f); b["Hips"].localPosition = new Vector3(0, .95f - crouch * .75f - walk * .018f + walk * .02f * Mathf.Abs(Mathf.Cos(phase)), 0); b["Hips"].localRotation = Quaternion.Euler(0, walk * s * 5, 0); b["Spine"].localRotation = Quaternion.Euler(-lean * .5f + walk * 3 + Mathf.Sin(t * 1.1f) * .6f, 0, 0); b["Chest"].localRotation = Quaternion.Euler(-lean * .4f + Mathf.Sin(t * 1.1f + .5f) * .9f, -walk * s * 6, 0); b["Head"].localRotation = Quaternion.Euler(lean * .55f + 4 + Mathf.Sin(t * .37f) * 3, Mathf.Sin(t * .23f) * 9 * (HasRod ? .5f : 1.6f), 0);
            float cr = crouch * 190; Leg("L", -cr * .55f + walk * s * 27 - (fight ? 13 : 2), cr + walk * Mathf.Max(0, -Mathf.Cos(phase)) * 42 + (fight ? 4 : 2), -cr * .45f + (fight ? 9 : 0)); Leg("R", -cr * .55f - walk * s * 27 + (fight ? 15 : 3), cr + walk * Mathf.Max(0, Mathf.Cos(phase)) * 42 + (fight ? 10 : 2), -cr * .45f - (fight ? 22 : 4));
            Vector3 f = rot * Vector3.forward, r = rot * Vector3.right, u = tip * Vector3.up;
            if (!HasRod || walk > .5f && p.State == AnglerState.Idle && !onBoat)
            {
                Rod.gameObject.SetActive(HasRod); float sw = walk * s * 24; if (Pose == "work") { Arm("L", pos + f * (.42f + .03f * Mathf.Sin(t * 2)) - r * .16f + u * 1.02f, -r - u); Arm("R", pos + f * (.44f + .05f * Mathf.Sin(t * 2.6f + 1)) + r * (.14f + .04f * Mathf.Sin(t * 1.7f)) + u * 1.05f, r - u); b["Spine"].localRotation = Quaternion.Euler(13, 0, 0); b["Head"].localRotation = Quaternion.Euler(24, 0, 0); return; }
                if (Pose == "talk") { float ges = Mathf.Max(0, Mathf.Sin(t * .8f)); Arm("L", pos + f * .12f - r * .27f + u * .86f, -r - f); Arm("R", pos + f * (.30f + .08f * ges) + r * .24f + u * (.92f + .22f * ges + .03f * Mathf.Sin(t * 5) * ges), r - u); return; }
                if (Pose == "sit") { b["Hips"].localPosition = new Vector3(0, .55f, -.05f); Leg("L", -84, 82, 0); Leg("R", -80, 78, 0); Arm("L", pos + f * .42f - r * .1f + u * .72f, -r - u); Arm("R", pos + f * .42f + r * .1f + u * .74f, r - u); b["Head"].localRotation = Quaternion.Euler(26, 0, 0); return; }
                Arm("L", pos + f * (.06f - sw * .008f) - r * .28f + u * .84f, -f - r); if (HasRod) { Vector3 bt = pos + r * .27f + u * .92f + f * .08f; Vector3 dr = (f * .55f + u * .8f).normalized; Arm("R", bt + dr * .3f, r - f); Rod.Build(g, p.Gear); Rod.Pose(bt, dr, -f, Vector3.zero, dt, 0); Rod.HideLure = true; Rod.ShowLine(false); Rod.LureT.gameObject.SetActive(false); } else Arm("R", pos + f * (.06f + sw * .008f) + r * .28f + u * .84f, -f + r); return;
            }
            Rod.gameObject.SetActive(true); Rod.HideLure = p.State == AnglerState.TrophyReveal; Rod.ShowLine(p.State != AnglerState.TrophyReveal); Vector3 dir = p.RodDir.sqrMagnitude > .1f ? p.RodDir.normalized : (f + u).normalized; Vector3 butt = pos + u * (1.0f - crouch) + f * .15f + r * .02f; Rod.Build(g, p.Gear); bool spin = !p.Gear.ReelDef.Baitcaster; bool reeling = p.State == AnglerState.LureInWater || fight; Rod.Pose(butt, dir, Vector3.Cross(dir, rot * Vector3.right), p.TipLoad, dt, reeling ? .9f : 0);
            bool wet = p.State is AnglerState.LureInWater or AnglerState.BiteAlert or AnglerState.HookSet or AnglerState.Fighting; Rod.UseBobber = p.Gear.LureDef.Type == LureType.Fly; Vector3 end = wet || p.State == AnglerState.Flight ? lure : Rod.Tip + Vector3.down * .45f; Rod.Line(end, wet, Vector3.Distance(Rod.Tip, end) * (fight ? 1f : 1.02f), wind, cam, dt, bed, rig.Height, Vector3.zero, false);
            Vector3 fore = butt + dir * (Rod.Handle != null ? RodView.Seat(p.Gear) + .02f : .4f); Vector3 knob = Rod.CrankKnob.position; if (spin) { Arm("L", fore + dir * .015f - r * .03f, -r - u * .6f); Arm("R", reeling ? knob - r * -.04f : butt + dir * .10f, r - u * .7f); } else { Arm("L", fore + dir * .13f - u * .03f, -r - u * .6f); Arm("R", reeling ? knob + r * .03f : butt + dir * .08f, r - u * .7f); }
            foreach (var (h, sg) in new[] { ("HandL", -1f), ("HandR", 1f) }) { Transform ht = b[h]; Vector3 cur = (ht.parent.rotation * bind[h]) * new Vector3(sg * .075f, -.1f, .01f).normalized; Vector3 to = Vector3.ProjectOnPlane(cur, dir).normalized; if (to.sqrMagnitude > .1f) Aim(ht, cur, Vector3.Slerp(cur, to, .6f)); }
        }
    }
}
