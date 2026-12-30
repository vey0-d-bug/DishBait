using System.Collections.Generic;
using Leviathan.Core;
using Leviathan.Tackle;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>
    /// A soft bait or a small fish that bends. The model lies straight along Z with its front at the origin and its tail towards minus Z, and has a chain of bones named Bend0, Bend1 and so on from front to tail.
    /// The simulation says which way the back trails and where the tail is in its beat; this spreads both along the chain. It adds no motion of its own.
    /// </summary>
    public sealed class BaitView : MonoBehaviour
    {
        readonly List<Transform> bones = new(); readonly List<Quaternion> rest = new(); readonly List<Material> own = new(); bool flat; static readonly int BaseColour = Shader.PropertyToID("_BaseColor");
        public static BaitView Spawn(GameAssets g, BaitDef def, Color? tint, Transform parent)
        {
            var v = g.Spawn(def.Model, parent).AddComponent<BaitView>(); v.flat = def.Flat; var all = v.GetComponentsInChildren<Transform>(true); for (int i = 0; ; i++) { Transform b = null; foreach (var t in all) if (t.name == "Bend" + i) { b = t; break; } if (b == null) break; v.bones.Add(b); v.rest.Add(b.localRotation); }
            if (tint is { } c) { var made = new Dictionary<Material, Material>(); foreach (var r in v.GetComponentsInChildren<Renderer>(true)) { var m = r.sharedMaterials; for (int i = 0; i < m.Length; i++) { if (m[i] == null || !m[i].HasProperty(BaseColour)) continue; if (!made.TryGetValue(m[i], out var mine)) { mine = made[m[i]] = new Material(m[i]); mine.SetColor(BaseColour, m[i].GetColor(BaseColour) * c); v.own.Add(mine); } m[i] = mine; } r.sharedMaterials = m; } } return v; // materials of its own: with a property block the card loses track of where a moving bait was and smears it
        }
        void OnDestroy() { foreach (var m in own) Destroy(m); }
        /// <summary>front is where its front end sits and back the way it leaves from there, up its upper side, trail the way its back end points, phase and swing the beat of the tail in radians.</summary>
        public void Pose(Vector3 front, Vector3 back, Vector3 up, Vector3 trail, float phase, float swing)
        {
            for (int i = 0; i < bones.Count; i++) bones[i].localRotation = rest[i]; transform.SetPositionAndRotation(front, Quaternion.LookRotation(-back, up)); int n = bones.Count; if (n == 0) return; Vector3 axis = Vector3.Cross(back, trail); float turn = Vector3.Angle(back, trail) / n; axis = axis.sqrMagnitude > 1e-8f ? axis.normalized : up; Vector3 beat = flat ? transform.right : transform.up; // a tail on edge beats sideways, a strip lying flat ripples up and down
            for (int i = 0; i < n; i++) { float along = (i + 1f) / n, wave = swing * Mathf.Rad2Deg * along * 2 / (n + 1f) * Mathf.Sin(phase - along * 3.5f); bones[i].rotation = Quaternion.AngleAxis(turn, axis) * Quaternion.AngleAxis(wave, beat) * bones[i].rotation; } // a bone carries the ones behind it, so the turns add up
        }
    }

    public sealed partial class RodView
    {
        Transform head; BaitView soft, natural;
        static float HeadScale(float ounces) => Mathf.Pow(ounces / 3f, 1f / 3f); // jig models are made at 3 oz
        /// <summary>Head and baits of the tackle in hand. The parts that this rig doesn't have stay null.</summary>
        void SpawnBaits()
        {
            head = gear.IsJig ? g.Spawn(LurePrefabs[gear.Lure], rig).transform : null; if (head != null) head.localScale = Vector3.one * HeadScale(gear.LeadOunces); if (!TackleCatalog.TakesBait(gear.Lure)) return;
            soft = gear.Soft > 0 ? BaitView.Spawn(g, TackleCatalog.SoftBaits[gear.Soft], TackleCatalog.BaitTints[gear.Colour], rig) : null; natural = gear.Natural > 0 ? BaitView.Spawn(g, TackleCatalog.NaturalBaits[gear.Natural], null, rig) : null;
        }
        /// <summary>The new models have the line's eye at their origin; the older bucktail has it on top of its head.</summary>
        static Vector3 EyeOf(GameAssets g, int lure) => lure == TackleCatalog.Bucktail && !g.HasNew("LureBucktail") ? new Vector3(0, .0155f, .004f) : Vector3.zero;
        void PoseBaits(TackleSim sim, bool visible)
        {
            if (head != null) head.gameObject.SetActive(visible); if (soft != null) soft.gameObject.SetActive(visible); if (natural != null) natural.gameObject.SetActive(visible); if (!visible) return;
            var k = sim.Look(); Vector3 eye = k.Eye, back = k.Back, up = k.Up, trail = k.Trail, front, bend;
            if (sim.Setup.Rig.Head is { } h) { var turn = Quaternion.LookRotation(-back, up); head.SetPositionAndRotation(eye - turn * (EyeOf(g, gear.Lure) * head.localScale.x), turn); Vector3 middle = eye - up * (float)(h.Thickness * .5); front = middle + back * (float)(h.Length * .5); bend = front + back * (float)h.Shank; }
            else { front = eye + back * .012f; bend = eye + back * .038f; }
            if (soft != null) soft.Pose(front, back, up, trail, k.Phase.x, k.Swing.x);
            if (natural != null) { Vector3 to = (Vector3)k.Tail - (Vector3)k.Nose; to = to.sqrMagnitude > 1e-8f ? to.normalized : trail; Vector3 top = Vector3.ProjectOnPlane(k.Alive ? Vector3.up : up, to); natural.Pose(bend, to, top.sqrMagnitude > 1e-4f ? top.normalized : Vector3.Cross(to, Vector3.right).normalized, to, k.Phase.y, k.Swing.y); }
        }
        /// <summary>The chosen jig and baits laid out on the table of the cabin.</summary>
        public static void LayOut(GameAssets g, Loadout l, Transform parent, Vector3 at, Quaternion turn)
        {
            var lure = g.Spawn(LurePrefab(l.Lure), parent).transform; lure.SetPositionAndRotation(at, turn); if (l.IsJig) lure.localScale = Vector3.one * HeadScale(l.LeadOunces); if (!TackleCatalog.TakesBait(l.Lure)) return;
            int n = 1; void Lay(BaitDef d, Color? c) { var v = BaitView.Spawn(g, d, c, parent); Vector3 back = turn * Vector3.back, up = turn * Vector3.up; v.Pose(at + turn * new Vector3(.045f * n++, 0, .05f), back, up, back, 0, 0); }
            if (l.Soft > 0) Lay(TackleCatalog.SoftBaits[l.Soft], TackleCatalog.BaitTints[l.Colour]); if (l.Natural > 0) Lay(TackleCatalog.NaturalBaits[l.Natural], null);
        }
    }
}
