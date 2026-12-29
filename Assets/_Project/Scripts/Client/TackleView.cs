using System;
using System.Collections.Generic;
using Leviathan.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Leviathan.Client
{
    /// <summary>Tube mesh rebuilt each frame along a point list, used for rod blanks and lines.</summary>
    public sealed class LiveTube
    {
        public readonly Mesh Mesh = new() { name = "LiveTube" }; readonly int sides, rings; readonly Vector3[] v, n; readonly Vector2[] uv; readonly float vScale;
        public LiveTube(int rings, int sides, float metresPerTile) { this.rings = rings; this.sides = sides; vScale = metresPerTile; Mesh.MarkDynamic(); v = new Vector3[rings * (sides + 1)]; n = new Vector3[v.Length]; uv = new Vector2[v.Length]; var t = new int[(rings - 1) * sides * 6]; int k = 0; for (int r = 0; r < rings - 1; r++) for (int s = 0; s < sides; s++) { int a = r * (sides + 1) + s, b = a + sides + 1; t[k++] = a; t[k++] = a + 1; t[k++] = b; t[k++] = a + 1; t[k++] = b + 1; t[k++] = b; } Mesh.vertices = v; Mesh.uv = uv; Mesh.triangles = t; }
        public void Set(Matrix4x4 toLocal, IReadOnlyList<Vector3> p, Func<int, float> radius)
        {
            Vector3 up = Vector3.up; float len = 0;
            for (int r = 0; r < rings; r++) { Vector3 c = p[r], d = (p[Mathf.Min(rings - 1, r + 1)] - p[Mathf.Max(0, r - 1)]); d = d.sqrMagnitude > 1e-12f ? d.normalized : Vector3.forward; if (Mathf.Abs(Vector3.Dot(up, d)) > .95f) up = Mathf.Abs(d.y) < .9f ? Vector3.up : Vector3.right; Vector3 x = Vector3.Cross(up, d).normalized, y = Vector3.Cross(d, x); up = y; if (r > 0) len += Vector3.Distance(p[r], p[r - 1]); float q = radius(r); for (int s = 0; s <= sides; s++) { float a = s * 2 * Mathf.PI / sides; Vector3 m = x * Mathf.Cos(a) + y * Mathf.Sin(a); int i = r * (sides + 1) + s; v[i] = toLocal.MultiplyPoint3x4(c + m * q); n[i] = toLocal.MultiplyVector(m); uv[i] = new Vector2(s / (float)sides, len / vScale); } }
            Mesh.vertices = v; Mesh.normals = n; Mesh.uv = uv; Mesh.RecalculateBounds(); Mesh.RecalculateTangents();
        }
    }

    /// <summary>A rod with reel, guides, line and lure, bent by the real load.</summary>
    public sealed class RodView : MonoBehaviour
    {
        GameAssets g; Loadout gear; bool built; Transform handle, reel, rotor, crank, lure, bobber; readonly Transform[] guides = new Transform[6]; MeshFilter blankMf, lineMf, runMf; LiveTube blank, line, run; readonly Vector3[] curve = new Vector3[RodFlex.Segments + 1], run12 = new Vector3[8]; VerletLine rope; Vector3 lurePos; bool ropeReady; public float CrankAngle; public Transform Reel => reel; public Transform Handle => handle; public Transform CrankKnob { get; private set; } public Vector3 Tip => curve[RodFlex.Segments]; public Transform LureT => lure; public Transform BobberT => bobber; public bool UseBobber; public float LineWidthScale = 1; public Vector3[] LinePoints => rope?.P; public bool HideLure;
        static readonly string[] LurePrefabs = { "LureCrank", "LureSpinner", "LureSpoon", "LureFly", "LureShad", "LureJig", "LureRig", "LureBucktail", "LureHiLo" };
        public static string LurePrefab(int i) => LurePrefabs[i];
        /// <summary>Tidal current here, set once a frame, so the drawn line bows with it.</summary>
        public static Vector3 Tide;
        public static float Seat(Loadout l) => l.Rod == 3 ? .36f : .384f;

        public void Build(GameAssets a, Loadout l)
        {
            if (built && l.Equals(gear)) return; g = a; gear = l; built = true; foreach (Transform t in transform) Destroy(t.gameObject);
            handle = new GameObject("Handle").transform; handle.SetParent(transform, false); g.Spawn(l.Rod == 3 ? "HandleBoat" : "HandleSpin", handle); reel = SpawnReel(g, l, handle, out rotor, out crank); reel.localPosition = l.ReelDef.Baitcaster ? new Vector3(0, l.Reel == 3 ? .0585f : .034f, Seat(l)) : new Vector3(0, -.0745f, .384f);
            CrankKnob = new GameObject("Knob").transform; CrankKnob.SetParent(crank, false); CrankKnob.localPosition = l.Reel == 3 ? new Vector3(.032f, .062f, 0) : l.ReelDef.Baitcaster ? new Vector3(.02f, .045f, 0) : new Vector3(.055f, -.0515f, 0);
            MeshFilter Tube(string n, string mat, out LiveTube lt, int rings, int sides, float per) { var o = new GameObject(n); o.transform.SetParent(transform, false); var mf = o.AddComponent<MeshFilter>(); lt = new LiveTube(rings, sides, per); mf.sharedMesh = lt.Mesh; var mr = o.AddComponent<MeshRenderer>(); mr.sharedMaterial = g.Mat(mat); return mf; }
            blankMf = Tube("Blank", "CarbonRod", out blank, RodFlex.Segments + 1, 16, .05f); string lm = l.LineDef.Material == LineMaterial.Braid ? "FxLineBraid" : "FxLineClear"; lineMf = Tube("Line", lm, out line, 48, 5, .01f); lineMf.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off; runMf = Tube("GuideLine", lm, out run, 8, 5, .01f);
            for (int i = 0; i < guides.Length; i++) guides[i] = g.Spawn("Guide" + Mathf.Min(3, i * 4 / guides.Length), transform).transform;
            lure = g.Spawn(LurePrefabs[l.Lure], transform).transform; if (l.Weight > 0) { var w = g.Spawn("Sinker", lure).transform; w.localPosition = l.Lure == 8 ? new Vector3(0, -.28f, 0) : new Vector3(0, -.09f, .02f); w.localScale = Vector3.one * Mathf.Pow(l.WeightDef.Ounces / 4f, 1f / 3f); } bobber = g.Spawn("Bobber", transform).transform; bobber.localScale = Vector3.one * 1.9f; bobber.gameObject.SetActive(false); rope = new VerletLine(48, l.LineDef); ropeReady = false;
        }

        public static Transform SpawnReel(GameAssets g, Loadout l, Transform parent, out Transform rotor, out Transform crank)
        {
            var r = new GameObject("Reel").transform; r.SetParent(parent, false); rotor = null;
            if (l.Reel == 3) { g.Spawn("BoatReel", r); crank = g.Spawn("BoatCrank", r).transform; crank.localPosition = new Vector3(.0435f, 0, 0); return r; }
            if (l.ReelDef.Baitcaster) { g.Spawn("BaitBody", r); crank = g.Spawn("BaitHandle", r).transform; crank.localPosition = new Vector3(.0505f, .001f, 0); return r; }
            var body = g.Spawn("SpinBody", r); rotor = g.Spawn("SpinRotor", r).transform; var spool = g.Spawn("SpinSpool", r); g.Spawn(l.LineDef.Material == LineMaterial.Braid ? "SpinLineBraid" : "SpinLineClear", r); crank = g.Spawn("SpinHandle", r).transform; crank.localPosition = new Vector3(.0165f, -.004f, -.018f);
            if (l.Reel == 1) foreach (var mr in r.GetComponentsInChildren<MeshRenderer>()) { var ms = mr.sharedMaterials; for (int i = 0; i < ms.Length; i++) if (ms[i].name == "M_ReelBody") ms[i] = g.Mat("ReelCopper"); else if (ms[i].name == "M_ReelAccent") ms[i] = g.Mat("ReelBlue"); mr.sharedMaterials = ms; } return r;
        }

        /// <summary>Places the rod. dir runs from butt to tip, down is the side the guides sit on for a spinning rod.</summary>
        public void Pose(Vector3 butt, Vector3 dir, Vector3 upHint, Vector3 load, float dt, float retrieve)
        {
            var rod = gear.RodDef; handle.SetPositionAndRotation(butt, Quaternion.LookRotation(dir, upHint)); RodFlex.Solve(rod, butt, dir, load, curve); float start = rod.Handle; var pts = new Vector3[RodFlex.Segments + 1]; float skip = start / rod.Length; for (int i = 0; i < pts.Length; i++) pts[i] = Along(Mathf.Lerp(skip, 1, i / (pts.Length - 1f)));
            blank.Set(transform.worldToLocalMatrix, pts, i => Mathf.Lerp(gear.Rod == 3 ? .0112f : .0062f, rod.TipRadius * 1.15f, Mathf.Pow(i / (float)RodFlex.Segments, .85f))); bool top = gear.ReelDef.Baitcaster; Vector3 side = top ? handle.up : -handle.up;
            for (int i = 0; i < guides.Length; i++) { float t = 1 - Mathf.Pow(1 - (i + 1f) / guides.Length, 1.35f) * (1 - skip - .16f); Vector3 p = Along(t), q = (Along(Mathf.Min(1, t + .01f)) - Along(t - .02f)).normalized; guides[i].SetPositionAndRotation(p, Quaternion.LookRotation(q, -Vector3.ProjectOnPlane(side, q))); }
            run12[0] = reel.TransformPoint(top ? new Vector3(0, .016f, .026f) : new Vector3(.028f, .006f, .046f)); for (int i = 0; i < 6; i++) { float h = Mathf.Lerp(.026f, .008f, i / 5f); run12[i + 1] = guides[i].position - guides[i].up * h; } run12[7] = curve[RodFlex.Segments]; CrankAngle += retrieve * dt * 620f; if (crank != null) crank.localRotation = Quaternion.Euler(CrankAngle, 0, 0); if (rotor != null) rotor.localRotation = Quaternion.Euler(0, 0, CrankAngle * 5.2f);
        }
        Vector3 Along(float t) { float f = Mathf.Clamp01(t) * RodFlex.Segments; int i = Mathf.Min((int)f, RodFlex.Segments - 1); return Vector3.Lerp(curve[i], curve[i + 1], f - i); }

        public void Line(Vector3 target, bool wet, float lineOut, Vector3 wind, Vector3 cam, float dt, Func<float, float, float> bed, Func<float, float, float> surf, Vector3 lureVel, bool moving)
        {
            Vector3 tip = Tip; bool bob = UseBobber && wet; Vector3 end = target; if (bob) { float y = surf != null ? surf(target.x, target.z) : 0; end = new Vector3(target.x, y, target.z); }
            if (!ropeReady || (rope.P[47] - end).sqrMagnitude > 90) { rope.Reset(tip, end); ropeReady = true; } float dist = Vector3.Distance(tip, end); float rest = Mathf.Max(dist * .996f, Mathf.Min(lineOut, dist * 1.035f)); if (wet && Tide.sqrMagnitude > .001f) rest = Mathf.Max(rest, dist * (1.004f + .05f * Mathf.Clamp01(Tide.magnitude * gear.LineDef.DiameterMm * 3f))); int n = Mathf.Clamp(Mathf.CeilToInt(dt * 90), 1, 4); for (int i = 0; i < n; i++) rope.Step(dt / n, tip, end, rest, wind, Tide, bed, null);
            float baseR = gear.LineDef.DiameterMm * .0005f; line.Set(transform.worldToLocalMatrix, rope.P, i => Mathf.Max(baseR, Vector3.Distance(rope.P[i], cam) * .00026f * LineWidthScale)); run.Set(transform.worldToLocalMatrix, run12, i => Mathf.Max(baseR, Vector3.Distance(run12[i], cam) * .00026f * LineWidthScale));
            lure.gameObject.SetActive(!HideLure); bobber.gameObject.SetActive(bob); if (bob) { bobber.position = end + Vector3.up * .002f; bobber.rotation = Quaternion.Slerp(bobber.rotation, Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, (tip - end).normalized, .35f)), 1 - Mathf.Exp(-dt * 5)); lure.position = end + Vector3.down * .42f; } else lure.position = target;
            Vector3 face = wet && lureVel.sqrMagnitude > .01f ? lureVel.normalized : (tip - target).normalized; if (!wet) face = Vector3.Lerp(face, Vector3.up, .7f); if (face.sqrMagnitude > .1f) lure.rotation = Quaternion.LookRotation(face, Mathf.Abs(face.y) > .95f ? Vector3.forward : Vector3.up) * Quaternion.Euler(0, wet && moving ? Mathf.Sin(Time.time * 34) * 9 : 0, wet && moving ? Mathf.Sin(Time.time * 34 + 1) * 13 : 0); lurePos = target;
        }
        public void ShowLine(bool on) { if (lineMf != null) { lineMf.gameObject.SetActive(on); runMf.gameObject.SetActive(on); } }
    }

    /// <summary>Swims a fish: a travelling wave down the spine whose size follows speed.</summary>
    /// <summary>Current state of one fish as its eyes need it. Target is the lure it is minding, when HasTarget.</summary>
    public struct FishSense { public FishMode Mode; public float Stamina, Speed; public bool Held, HasTarget; public Vector3 Target; }

    /// <summary>One eyeball on its own bone. Aim turns it toward a direction, within the reach and speed the caller gives for the species.</summary>
    public sealed class FishEye
    {
        public Transform Bone; public int Side; public Vector3 Out; Quaternion turn = Quaternion.identity; public float Angle => Quaternion.Angle(Quaternion.identity, turn);
        /// <summary>Sets the turn directly, for a caller that already works in the head's space.</summary>
        public void Set(Quaternion local) { turn = local; Bone.localRotation = local; }
        /// <summary>world is a direction, or zero to look straight out. reach in degrees, speed in degrees per second.</summary>
        public void Aim(Vector3 world, float reach, float speed, float dt)
        {
            Quaternion want = Quaternion.identity; if (world.sqrMagnitude > 1e-6f) { Vector3 d = Bone.parent.InverseTransformDirection(world.normalized); want = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(Out, d), reach); }
            turn = Quaternion.RotateTowards(turn, want, speed * dt); Bone.localRotation = turn;
        }
    }

    public sealed class FishView : MonoBehaviour
    {
        static readonly string[] Names = { "Trout", "Grayling", "Chinook", "Char", "Cod", "Halibut", "Leviathan", "Flounder", "SeaBass" }; public SpeciesId Species; Transform[] spine; Quaternion[] rest; bool flat; public float Phase, Speed, Bend, Limp;
        public static FishView Create(GameAssets g, SpeciesId s, float kg, Transform parent) { var go = g.Spawn(Names[(int)s], parent); var f = go.AddComponent<FishView>(); f.Species = s; f.flat = s is SpeciesId.AtlanticHalibut or SpeciesId.SummerFlounder; go.transform.localScale = Vector3.one * Core.Species.Get(s).LengthFor(kg); f.Init(); return f; }
        readonly List<Transform[]> chains = new();
        /// <summary>Eyes that can turn, for species whose model has them. Empty for the others.</summary>
        public readonly List<FishEye> Eyes = new();
        /// <summary>What the fish is doing right now, straight from the simulation. This is what an eye has to go on.</summary>
        public FishSense Sense;
        void Init() { bool first = true; foreach (var sm in GetComponentsInChildren<SkinnedMeshRenderer>(true)) { var l = new List<Transform>(); foreach (var b in sm.bones) if (b.name.StartsWith("Spine")) l.Add(b); else if (first && b.name is "EyeL" or "EyeR") Eyes.Add(new FishEye { Bone = b, Side = b.name == "EyeL" ? 0 : 1, Out = flat ? Vector3.up : b.localPosition.x < 0 ? Vector3.left : Vector3.right }); if (first) chains.Add(l.ToArray()); first = false; sm.updateWhenOffscreen = false; } }
        public void LateUpdate()
        {
            float amp = Mathf.Lerp(2.2f, 9.5f, Mathf.Clamp01(Speed)) * (1 - Limp); Vector3 axis = flat ? Vector3.right : Vector3.up;
            foreach (var c in chains) for (int i = 0; i < c.Length; i++) { float k = i / (c.Length - 1f); c[i].localRotation = Quaternion.AngleAxis(Mathf.Sin(Phase - k * 3.6f) * amp * (.18f + 1.05f * k * k) + Bend * (.3f + .7f * k), axis) * Quaternion.AngleAxis(Limp * 5f * k, Vector3.right); }
        }
    }

    public sealed class BoatView : MonoBehaviour
    {
        public ushort Id; Vector3 smooth; float pitch, roll, y; bool init; float lift; public float Speed; public Vector3 Heading => transform.forward; float sprayT; List<GameObject> runoff;
        public void Tick(Vector3 pos, Quaternion rot, float speed, SectorRig rig, WeatherFx fx, float dt)
        {
            Speed = speed; float yaw = rot.eulerAngles.y; Quaternion q = Quaternion.Euler(0, yaw, 0); Vector3 f = q * Vector3.forward, r = q * Vector3.right; const float hl = 3.6f, hb = 1.2f; float bow = rig.Height(pos.x + f.x * hl, pos.z + f.z * hl), st = rig.Height(pos.x - f.x * hl, pos.z - f.z * hl), pl = rig.Height(pos.x - r.x * hb, pos.z - r.z * hb), sb = rig.Height(pos.x + r.x * hb, pos.z + r.z * hb), c = rig.Height(pos.x, pos.z);
            float ty = (bow + st + pl + sb + 2 * c) / 6f, tp = -Mathf.Atan2(bow - st, 2 * hl) * Mathf.Rad2Deg * .8f - Mathf.Clamp(speed * .5f, 0, 3), tr = Mathf.Atan2(pl - sb, 2 * hb) * Mathf.Rad2Deg * -.55f; float k = init ? 1 - Mathf.Exp(-dt * 6.5f) : 1; float oldY = y; y = Mathf.Lerp(y, ty, k); pitch = Mathf.Lerp(pitch, tp, k); roll = Mathf.Lerp(roll, tr, k * .8f); init = true; var rt = Quaternion.Euler(pitch, yaw, roll); float need = 0;
            // A real hull is pushed up by a wave before it comes over the side: keep the sea below the gunwale at every point of the deck.
            for (int i = -3; i <= 4; i++) for (int j = -1; j <= 1; j++) { Vector3 o = rt * new Vector3(j * (i > 2 ? .55f : 1.2f), .98f, i * 1.05f); need = Mathf.Max(need, rig.Height(pos.x + o.x, pos.z + o.z) - (y + o.y)); }
            lift = Mathf.Max(need, lift * Mathf.Exp(-dt * 1.6f)); transform.SetPositionAndRotation(new Vector3(pos.x, y + .02f + lift, pos.z), rt);
            if (runoff == null) { runoff = new List<GameObject>(); foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "Runoff") runoff.Add(t.gameObject); } bool wetDeck = RippleField.Instance != null && RippleField.Instance.Rain > .3f; foreach (var o in runoff) if (o.activeSelf != wetDeck) o.SetActive(wetDeck);
            var rf = RippleField.Instance; if (rf != null && speed > .4f) { Vector3 b = transform.TransformPoint(new Vector3(0, 0, 4.4f)), s = transform.TransformPoint(new Vector3(0, 0, -5)); rf.Splash(b, .5f, .012f * Mathf.Min(speed, 6), .05f * speed); rf.Splash(s, .8f, -.01f * Mathf.Min(speed, 6), .09f * speed); }
            sprayT -= dt; float slam = bow - (y + f.y) - .25f; if (fx != null && sprayT < 0 && (slam > .22f || speed > 5)) { sprayT = .06f; for (int s = -1; s <= 1; s += 2) fx.Spray(transform.TransformPoint(new Vector3(s * 1.15f, .35f, 3.1f)), r * s * (1.6f + slam * 2) + Vector3.up * (1.8f + 3.2f * Mathf.Clamp(slam, 0, 1.2f)) + f * speed * .3f, 26, .35f, 1.1f); }
        }
    }
}
