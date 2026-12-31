using Leviathan.Core;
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
        int fitted; LODGroup group; LOD[] stock; readonly Transform[] stockEngine = new Transform[2], stockProp = new Transform[2]; readonly GameObject[] hung = new GameObject[2];
        /// <summary>Hangs a pair of outboards on the transom, at the places of the pair that the boat was built with. Number 0 is that pair itself.</summary>
        public void Fit(GameAssets g, int which)
        {
            if (which == fitted) return; string model = Outboards.All[which].Model; if (model != null && !g.Has(model) || engine[0] == null || engine[1] == null) return;
            if (stock == null) { group = engine[0].GetComponentInParent<LODGroup>(); stock = group.GetLODs(); for (int i = 0; i < 2; i++) { stockEngine[i] = engine[i]; stockProp[i] = prop[i]; } }
            for (int i = 0; i < 2; i++) { if (hung[i] != null) Destroy(hung[i]); hung[i] = null; engine[i] = stockEngine[i]; prop[i] = stockProp[i]; stockEngine[i].gameObject.SetActive(model == null); } fitted = which; if (model == null) { group.SetLODs(stock); return; }
            // The new pair joins the detail levels of the boat, so hull and engines change together. Both hang the same way round, or the name on the cowling would be mirrored.
            var levels = new System.Collections.Generic.List<Renderer>[stock.Length]; for (int i = 0; i < levels.Length; i++) levels[i] = new(stock[i].renderers);
            for (int i = 0; i < 2; i++) { var o = hung[i] = g.Spawn(model, stockEngine[i].parent); o.transform.localPosition = stockEngine[i].localPosition; engine[i] = o.transform; prop[i] = o.transform.Find("Prop"); foreach (var r in o.GetComponentsInChildren<Renderer>()) levels[Mathf.Min(r.name[^1] - '0', levels.Length - 1)].Add(r); }
            var fresh = (LOD[])stock.Clone(); for (int i = 0; i < fresh.Length; i++) fresh[i].renderers = levels[i].ToArray(); group.SetLODs(fresh);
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
