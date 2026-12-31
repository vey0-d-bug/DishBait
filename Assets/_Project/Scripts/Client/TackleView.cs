using System;
using System.Collections.Generic;
using System.Linq;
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
    public sealed partial class RodView : MonoBehaviour
    {
        Transform tipTop; Vector3 roller, reelTop; float rigLength; GameAssets g; Loadout gear; bool built; Transform handle, reel, rotor, crank, lure, bobber; Transform[] guides = new Transform[6]; Transform spool, lever, star; bool drift; float[] ringUp; MeshFilter blankMf, lineMf, runMf; LiveTube blank, line, run; readonly Vector3[] curve = new Vector3[RodFlex.Segments + 1]; Vector3[] run12 = new Vector3[8]; VerletLine rope; Vector3 lurePos; bool ropeReady; public float CrankAngle, SpoolTurn; /** Line running off the spool, m/s. */ public float PayOut; public Transform Reel => reel; public Transform Handle => handle; public Transform CrankKnob { get; private set; } public Vector3 Tip => curve[RodFlex.Segments]; public Transform LureT => lure; public Transform BobberT => bobber; public bool UseBobber; public float LineWidthScale = 1; public Vector3[] LinePoints => rope?.P; public bool HideLure;
        static readonly string[] LurePrefabs = { "LureCrank", "LureSpinner", "LureSpoon", "LureFly", "LureShad", "LureJig", "LureRig", "LureBucktail", "LureHiLo", "LureJighead" };
        public static string LurePrefab(int i) => LurePrefabs[i];
        /// <summary>Tidal current here, set once a frame, so the drawn line bows with it.</summary>
        public static Vector3 Tide;
        public static float Seat(Loadout l) => l.Rod == 4 ? .37f : l.Rod == 3 ? .36f : .384f;
        static readonly float[] DriftRings = { .0232f, .0196f, .0167f, .0145f, .0127f, .0113f, .0102f, .0093f, .0086f, .008f }, DriftAt = { .88f, 1.07f, 1.24f, 1.39f, 1.525f, 1.645f, 1.755f, 1.855f, 1.95f, 2.04f };

        public void Build(GameAssets a, Loadout l)
        {
            if (built && l.Equals(gear)) return; g = a; gear = l; built = true; foreach (Transform t in transform) Destroy(t.gameObject);
            handle = new GameObject("Handle").transform; handle.SetParent(transform, false); drift = l.Rod == 4 && g.HasNew("DriftRodHandle"); g.Spawn(drift ? "DriftRodHandle" : l.Rod >= 3 ? "HandleBoat" : "HandleSpin", handle); reel = SpawnReel(g, l, handle, out rotor, out crank); bool driftReel = l.Reel == 4 && g.HasNew("DriftBody"); spool = reel.Find("DriftSpool"); lever = reel.Find("DriftLever"); star = reel.Find("DriftStar"); reel.localPosition = driftReel ? new Vector3(0, .0475f, Seat(l)) : l.ReelDef.Baitcaster ? new Vector3(0, l.Reel >= 3 ? .0585f : .034f, Seat(l)) : new Vector3(0, -.0745f, .384f);
            CrankKnob = new GameObject("Knob").transform; CrankKnob.SetParent(crank, false); CrankKnob.localPosition = driftReel ? new Vector3(.0405f, -.061f, 0) : l.Reel >= 3 ? new Vector3(.032f, .062f, 0) : l.ReelDef.Baitcaster ? new Vector3(.02f, .045f, 0) : new Vector3(.055f, -.0515f, 0);
            MeshFilter Tube(string n, string mat, out LiveTube lt, int rings, int sides, float per) { var o = new GameObject(n); o.transform.SetParent(transform, false); var mf = o.AddComponent<MeshFilter>(); lt = new LiveTube(rings, sides, per); mf.sharedMesh = lt.Mesh; var mr = o.AddComponent<MeshRenderer>(); mr.sharedMaterial = g.Mat(mat); return mf; }
            blankMf = Tube("Blank", "CarbonRod", out blank, RodFlex.Segments + 1, 16, .05f); string lm = l.LineDef.Material == LineMaterial.Braid ? "FxLineBraid" : "FxLineClear"; lineMf = Tube("Line", lm, out line, 48, 5, .01f); lineMf.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off; runMf = Tube("GuideLine", lm, out run, l.Rod == 4 && g.HasNew("DriftRodHandle") ? 12 : 8, 5, .01f);
            guides = new Transform[drift ? 10 : 6]; ringUp = drift ? DriftRings : null; if (drift) for (int i = 0; i < 10; i++) guides[i] = g.Spawn("DriftGuide" + i, transform).transform; else for (int i = 0; i < guides.Length; i++) guides[i] = g.Spawn("Guide" + (g.HasNew("Guide5") ? i : Mathf.Min(3, i * 4 / guides.Length)), transform).transform; tipTop = drift ? g.Spawn("DriftTipTop", transform).transform : g.HasNew("TipTop") ? g.Spawn("TipTop", transform).transform : null; reelTop = driftReel ? new Vector3(0, .0222f, .0022f) : new Vector3(0, .016f, .026f); roller = g.HasNew("SpinBody") ? new Vector3(-.0305f, .0083f, .054f) : new Vector3(.028f, .006f, .046f); rigLength = l.Lure != 8 ? 0 : g.HasNew("LureHiLo") ? 1.21f : .28f;
            lure = g.Spawn(LurePrefabs[l.Lure], transform).transform; if (l.Lure == 8 && g.HasNew("LureHiLo")) { var own = lure.Find("Sinker"); own.gameObject.SetActive(l.Weight > 0); own.localScale = Vector3.one * Mathf.Pow(Mathf.Max(.5f, l.WeightDef.Ounces) / 8f, 1f / 3f); } else if (l.IsJig) lure.localScale = Vector3.one * HeadScale(l.LeadOunces); else if (l.Weight > 0) { var w = g.Spawn("Sinker", lure).transform; w.localPosition = l.Lure == 8 ? new Vector3(0, -.28f, 0) : new Vector3(0, -.09f, .02f); w.localScale = Vector3.one * Mathf.Pow(l.WeightDef.Ounces / 4f, 1f / 3f); } bobber = g.Spawn("Bobber", transform).transform; bobber.localScale = Vector3.one * 1.9f; bobber.gameObject.SetActive(false); rope = new VerletLine(48, l.LineDef); ropeReady = false;
        }

        public static Transform SpawnReel(GameAssets g, Loadout l, Transform parent, out Transform rotor, out Transform crank)
        {
            var r = new GameObject("Reel").transform; r.SetParent(parent, false); rotor = null;
            if (l.Reel == 4 && g.HasNew("DriftBody")) { g.Spawn("DriftBody", r); var sp = g.Spawn("DriftSpool", r).transform; g.Spawn("DriftLine", sp); g.Spawn("DriftStar", r).transform.localPosition = new Vector3(.0375f, -.0075f, -.0095f); g.Spawn("DriftLever", r).transform.localPosition = new Vector3(.0262f, .0155f, -.0155f); crank = g.Spawn("DriftHandle", r).transform; crank.localPosition = new Vector3(.0375f, -.0075f, -.0095f); return r; }
            if (l.Reel >= 3) { g.Spawn("BoatReel", r); crank = g.Spawn("BoatCrank", r).transform; crank.localPosition = new Vector3(.0435f, 0, 0); return r; }
            if (l.ReelDef.Baitcaster) { g.Spawn("BaitBody", r); crank = g.Spawn("BaitHandle", r).transform; crank.localPosition = new Vector3(.0505f, .001f, 0); return r; }
            var body = g.Spawn("SpinBody", r); rotor = g.Spawn("SpinRotor", r).transform; var spool = g.Spawn("SpinSpool", r); g.Spawn(l.LineDef.Material == LineMaterial.Braid ? "SpinLineBraid" : "SpinLineClear", r); crank = g.Spawn("SpinHandle", r).transform; crank.localPosition = new Vector3(.0165f, -.004f, -.018f);
            if (l.Reel == 1) foreach (var mr in r.GetComponentsInChildren<MeshRenderer>()) { var ms = mr.sharedMaterials; for (int i = 0; i < ms.Length; i++) if (ms[i] == null) continue; else if (ms[i].name == "M_ReelBody") ms[i] = g.Mat("ReelCopper"); else if (ms[i].name == "M_NewReelBody") ms[i] = g.Mat("NewReelCopper"); else if (ms[i].name == "M_ReelAccent") ms[i] = g.Mat("ReelBlue"); mr.sharedMaterials = ms; } return r;
        }

        /// <summary>Places the rod. dir runs from butt to tip, down is the side the guides sit on for a spinning rod.</summary>
        public void Pose(Vector3 butt, Vector3 dir, Vector3 upHint, Vector3 load, float dt, float retrieve)
        {
            var rod = gear.RodDef; handle.SetPositionAndRotation(butt, Quaternion.LookRotation(dir, upHint)); RodFlex.Solve(rod, butt, dir, load, curve); Dress(rod, dt, retrieve);
        }
        /// <summary>Lays blank, rings, reel and the line through the rings along the bent rod.</summary>
        void Dress(RodDef rod, float dt, float retrieve)
        {
            float start = drift ? .62f : rod.Handle; /* the drift rod's blank shows below its last thread wraps */ var pts = new Vector3[RodFlex.Segments + 1]; float skip = start / rod.Length; for (int i = 0; i < pts.Length; i++) pts[i] = Along(Mathf.Lerp(skip, 1, i / (pts.Length - 1f)));
            blank.Set(transform.worldToLocalMatrix, pts, i => Mathf.Lerp(gear.Rod == 3 ? .0112f : gear.Rod == 4 ? .0066f : .0062f, gear.Rod == 4 ? .0013f : rod.TipRadius * 1.15f, Mathf.Pow(i / (float)RodFlex.Segments, .85f))); bool top = gear.ReelDef.Baitcaster; Vector3 side = top ? handle.up : -handle.up;
            for (int i = 0; i < guides.Length; i++) { float t = drift ? DriftAt[i] / rod.Length : 1 - Mathf.Pow(1 - (i + 1f) / guides.Length, 1.35f) * (1 - skip - .16f); Vector3 p = Along(t), q = (Along(Mathf.Min(1, t + .01f)) - Along(t - .02f)).normalized; guides[i].SetPositionAndRotation(p, Quaternion.LookRotation(q, (drift ? 1 : -1) * Vector3.ProjectOnPlane(side, q))); }
            if (tipTop != null) { Vector3 q = (curve[RodFlex.Segments] - curve[RodFlex.Segments - 1]).normalized; tipTop.SetPositionAndRotation(curve[RodFlex.Segments], Quaternion.LookRotation(q, (drift ? 1 : -1) * Vector3.ProjectOnPlane(side, q))); }
            if (run12.Length != guides.Length + 2) run12 = new Vector3[guides.Length + 2]; run12[0] = reel.TransformPoint(top ? reelTop : roller); for (int i = 0; i < guides.Length; i++) { float h = ringUp != null ? -ringUp[i] : Mathf.Lerp(.026f, .008f, i / (guides.Length - 1f)); run12[i + 1] = guides[i].position - guides[i].up * h; } run12[^1] = curve[RodFlex.Segments]; if (retrieve > 0) CrankAngle = Mathf.Repeat(CrankAngle + retrieve * dt * 620f, 360); else if (CrankAngle > 0) { CrankAngle += dt * 260f; if (CrankAngle >= 360) CrankAngle = 0; } /* the hand brings the handle round to where it rests well */ if (crank != null) crank.localRotation = Quaternion.Euler(CrankAngle, 0, 0); if (spool != null) { SpoolTurn = Mathf.Repeat(SpoolTurn + (simulated ? -simRpm * 6 * dt : retrieve * dt * 620f * 6f - PayOut * dt * 57.3f / .018f), 36000); /* it winds in over the top, and pays out the other way */ spool.localRotation = Quaternion.Euler(-SpoolTurn, 0, 0); if (lever != null && !simulated) lever.localRotation = Quaternion.Euler(PayOut > .05f ? -24 : 0, 0, 0); } if (rotor != null) rotor.localRotation = Quaternion.Euler(0, 0, CrankAngle * 5.2f);
        }
        Vector3 Along(float t) { float f = Mathf.Clamp01(t) * RodFlex.Segments; int i = Mathf.Min((int)f, RodFlex.Segments - 1); return Vector3.Lerp(curve[i], curve[i + 1], f - i); }

        public void Line(Vector3 target, bool wet, float lineOut, Vector3 wind, Vector3 cam, float dt, Func<float, float, float> bed, Func<float, float, float> surf, Vector3 lureVel, bool moving)
        {
            Vector3 tip = Tip; bool bob = UseBobber && wet; Vector3 end = target; if (bob) { float y = surf != null ? surf(target.x, target.z) : 0; end = new Vector3(target.x, y, target.z); }
            // A bottom rig hangs between the line and its sinker: the sinker is where the simulation says, the line ends at the top of the rig.
            Vector3 hang = Vector3.up; if (rigLength > 0) { float far = Vector3.Distance(tip, target); if (wet && far > .1f) hang = Vector3.Slerp((tip - target) / far, Vector3.up, .35f); end = far > rigLength + .05f ? target + hang * rigLength : tip; }
            if (!ropeReady || (rope.P[47] - end).sqrMagnitude > 90) { rope.Reset(tip, end); ropeReady = true; } float dist = Vector3.Distance(tip, end); float rest = Mathf.Max(dist * .996f, Mathf.Min(lineOut, dist * 1.035f)); if (wet && Tide.sqrMagnitude > .001f) rest = Mathf.Max(rest, dist * (1.004f + .05f * Mathf.Clamp01(Tide.magnitude * gear.LineDef.DiameterMm * 3f))); int n = Mathf.Clamp(Mathf.CeilToInt(dt * 90), 1, 4); for (int i = 0; i < n; i++) rope.Step(dt / n, tip, end, rest, wind, Tide, bed, null);
            float baseR = gear.LineDef.DiameterMm * .0005f, thin = Views.LineRadius(1) * LineWidthScale; line.Set(transform.worldToLocalMatrix, rope.P, i => Mathf.Max(baseR, thin * Vector3.Distance(rope.P[i], cam))); run.Set(transform.worldToLocalMatrix, run12, i => Mathf.Max(baseR, thin * Vector3.Distance(run12[i], cam)));
            lure.gameObject.SetActive(!HideLure); bobber.gameObject.SetActive(bob); if (bob) { bobber.position = end + Vector3.up * .002f; bobber.rotation = Quaternion.Slerp(bobber.rotation, Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, (tip - end).normalized, .35f)), 1 - Mathf.Exp(-dt * 5)); lure.position = end + Vector3.down * .42f; } else lure.position = target;
            Vector3 face = wet && lureVel.sqrMagnitude > .01f ? lureVel.normalized : (tip - target).normalized; if (!wet) face = Vector3.Lerp(face, Vector3.up, .7f); if (face.sqrMagnitude > .1f) lure.rotation = Quaternion.LookRotation(face, Mathf.Abs(face.y) > .95f ? Vector3.forward : Vector3.up) * Quaternion.Euler(0, wet && moving ? Mathf.Sin(Time.time * 34) * 9 : 0, wet && moving ? Mathf.Sin(Time.time * 34 + 1) * 13 : 0); if (rigLength > 0) { lure.position = end; lure.rotation = Quaternion.FromToRotation(Vector3.up, hang); } lurePos = target;
        }
        public void ShowLine(bool on) { if (lineMf != null) { lineMf.gameObject.SetActive(on); runMf.gameObject.SetActive(on); } }
    }

    /// <summary>Swims a fish: a travelling wave down the spine whose size follows speed.</summary>
    /// <summary>What one fish is doing right now, as its eyes need it. Target is the lure it is minding, when HasTarget.</summary>
    public struct FishSense { public FishMode Mode; public float Stamina, Light, TurnAhead; public bool Held, HasTarget; public Vector3 Target; }

    public sealed partial class FishView : MonoBehaviour
    {
        static readonly string[] Names = { "Trout", "Grayling", "Chinook", "Char", "Cod", "Halibut", "Leviathan", "Flounder", "SeaBass", "Trout", "Dogfish", "Skate", "Bluefish" }; public static string ModelOf(SpeciesId s) => (int)s < Names.Length ? Names[(int)s] : null; public SpeciesId Species; Transform[] spine; Quaternion[] rest; bool flat; public float Phase, Speed, Bend, Limp;
        public static FishView Create(GameAssets g, SpeciesId s, float kg, Transform parent) { string model = Names[(int)s]; /* the newest fish only exist as finished models: a copy of the project without those files shows the nearest built-in one */ if (s >= SpeciesId.SmoothDogfish && !g.HasNew(model)) model = s == SpeciesId.ClearnoseSkate ? "Flounder" : "Cod"; var go = g.Spawn(model, parent); var f = go.AddComponent<FishView>(); f.Species = s; f.Sense = new FishSense { Mode = FishMode.Cruise, Stamina = 1, Light = 1 }; f.flat = s is SpeciesId.AtlanticHalibut or SpeciesId.SummerFlounder or SpeciesId.ClearnoseSkate; go.transform.localScale = Vector3.one * Core.Species.Get(s).LengthFor(kg); f.Init(); return f; }
        readonly List<Transform[]> chains = new();
        /// <summary>The bone of the back that is nearest to this place. What a hand holds moves with it.</summary>
        public Transform BoneNear(Vector3 at) { Transform best = transform; float least = float.MaxValue; foreach (var b in chains[0]) { float d = (b.position - at).sqrMagnitude; if (d < least) { least = d; best = b; } } return best; }
        static ulong born; Transform root, eyeL, eyeR, jaw, gillL, gillR; float breath, gape; Quaternion restL, restR; Vector3 posL, posR; FishEyes eyes; readonly List<SkinnedMeshRenderer> lids = new(); bool newEyes; float shut;
        /// <summary>What the fish is doing right now, straight from the simulation. This is what its eyes have to go on.</summary>
        public FishSense Sense;
        readonly Transform[] wings = new Transform[6]; float flap;
        /// <summary>A skate swims with its wings: a wave runs out from the body to the tips, up on both sides at once. Lying still it only trembles a little at the edge.</summary>
        void Flap()
        {
            flap = Mathf.Lerp(flap, Mathf.Clamp01(.05f + 1.5f * Speed) * (1 - Limp), 1 - Mathf.Exp(-Time.deltaTime * 4));
            for (int i = 0; i < 3; i++) { float a = Mathf.Sin(Phase - i * 2 * Mathf.PI / 7) * (i == 0 ? 7 : i == 1 ? 9 : 10) * flap + Limp * 6; wings[i].localRotation = Quaternion.AngleAxis(a, Vector3.forward); wings[i + 3].localRotation = Quaternion.AngleAxis(-a, Vector3.forward); }
        }
        void Init() { bool first = true; foreach (var sm in GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(r => r.bones.Length)) /* the body before its eyeballs, which hang on one bone */ { var l = new List<Transform>(); foreach (var b in sm.bones.OrderBy(b => b.name, StringComparer.Ordinal)) if (b.name.StartsWith("Spine")) l.Add(b); else if (!first) continue; else if (b.name == "Jaw") jaw = b; else if (b.name == "GillL") gillL = b; else if (b.name == "GillR") gillR = b; else if (b.name == "Root") root = b; else if (b.name == "EyeL") eyeL = b; else if (b.name == "EyeR") eyeR = b; else if (b.name.StartsWith("Wing")) wings[(b.name[4] == 'L' ? 0 : 3) + b.name[5] - '0'] = b; if (first) chains.Add(l.ToArray()); first = false; sm.updateWhenOffscreen = false; if (sm.name.Contains("_ball")) newEyes = true; if (sm.sharedMesh.blendShapeCount > 0) lids.Add(sm); } shut = newEyes && Species == SpeciesId.RainbowTrout ? 1.6f : 0; // the new trout rests with its mouth a little open
            if (eyeL != null && eyeR != null) { restL = eyeL.localRotation; restR = eyeR.localRotation; posL = eyeL.localPosition; posR = eyeR.localPosition; eyes = new FishEyes(EyeProfile.For(Species), ++born * 2654435761UL); } }
        public void LateUpdate()
        {
            float amp = Mathf.Lerp(2.2f, 9.5f, Mathf.Clamp01(Speed)) * (1 - Limp); Vector3 axis = flat ? Vector3.right : Vector3.up;
            foreach (var c in chains) for (int i = 0; i < c.Length; i++) { float k = i / (c.Length - 1f); c[i].localRotation = Quaternion.AngleAxis(Mathf.Sin(Phase - k * 3.6f) * amp * (.18f + 1.05f * k * k) + Bend * (.3f + .7f * k), axis) * Quaternion.AngleAxis(Limp * 5f * k, Vector3.right); }
            if (bones > 0) BendBySimulation(axis); if (wings[0] != null) Flap();
            if (jaw != null)
            {   // Breathing pumps the jaw a little before the gill covers. A tired fish and one out of the water breathe harder; a striking one opens wide.
                float dt = Time.deltaTime, need = Sense.Held ? 1 : Mathf.Clamp01(1 - Sense.Stamina + .5f * Mathf.Clamp01(Speed)); breath += dt * Mathf.Lerp(1.2f, 2.2f, need) * Mathf.PI * 2; float want = Sense.Mode == FishMode.Strike && !Sense.Held ? 26 : Sense.Held ? 9 : Sense.Mode == FishMode.Hooked ? 7 : 1.5f; if (Mouth >= 0) want = Mathf.Lerp(1.5f, 26, Mouth); gape = Mathf.Lerp(gape, want, 1 - Mathf.Exp(-dt * (want > gape ? 18 : 6)));
                float mouth = gape + (.5f + .5f * Mathf.Sin(breath)) * Mathf.Lerp(2.5f, 7f, need), cover = (.5f + .5f * Mathf.Sin(breath - 1.3f)) * Mathf.Lerp(4, 12, need); bool skate = Species == SpeciesId.ClearnoseSkate; /* its mouth is underneath and opens downward, the flounder's opens to the side */ if (skate) cover *= .3f; jaw.localRotation = Quaternion.AngleAxis(mouth - shut, flat && !skate ? Vector3.down : Vector3.right); Vector3 open = flat ? Vector3.right : Vector3.up; gillL.localRotation = Quaternion.AngleAxis(cover, open); gillR.localRotation = Quaternion.AngleAxis(-cover, open);
            }
            if (eyes == null) return;
            // The head answers the tail beat with a small swing, and the eyes hold against it.
            root.localRotation = Quaternion.AngleAxis(float.IsNaN(HeadTurn) ? Mathf.Sin(Phase + 2.6f) * amp * .22f : HeadTurn * Mathf.Rad2Deg, axis); if (Species == SpeciesId.SummerFlounder) Ripple(); float size = transform.lossyScale.x;
            eyes.Step(Time.deltaTime, new EyeInput { HeadPos = transform.position, HeadRot = eyeL.parent.rotation, Length = size, Mood = FishEyes.MoodOf(Sense.Mode, Sense.Held), HasTarget = Sense.HasTarget, Target = Sense.Target, TurnAhead = Sense.TurnAhead, Stamina = Sense.Stamina, Light = Sense.Light });
            eyeL.localRotation = eyes.Left * restL; eyeR.localRotation = eyes.Right * restR; if (flat && newEyes) { float sink = 1 - eyes.Raise; Vector3 into = Vector3.up * (sink * .34f * .0195f); eyeL.localPosition = posL - into; eyeR.localPosition = posR - into; foreach (var l in lids) l.SetBlendShapeWeight(0, Mathf.Clamp01(sink * .34f) * 100); } else if (flat) { float sink = (eyes.Raise - 1) * .3f * .018f; eyeL.localPosition = posL + eyes.P.AxisL * sink; eyeR.localPosition = posR + eyes.P.AxisR * sink; }
        }
    }

    public sealed class BoatView : MonoBehaviour
    {
        public AnchorState Anchor { get; private set; } Transform grapnel; MeshRenderer ropeR; LiveTube rope; readonly Vector3[] ropeAt = new Vector3[40];
        /// <summary>Drift or way over the ground, m/s.</summary>
        public Vector3 Over { get; private set; }
        /// <summary>Draws the anchor and its rope from the bow: tight while it hauls, slack and lying on the bottom near the anchor while it holds.</summary>
        public void ShowAnchor(GameAssets g, AnchorState state, Vector3 at, System.Func<float, float, float> bed)
        {
            Anchor = state; if (state == AnchorState.Up) { if (grapnel != null) { grapnel.gameObject.SetActive(false); ropeR.gameObject.SetActive(false); } return; }
            if (grapnel == null) { grapnel = g.Spawn("Grapnel", transform.parent).transform; var o = new GameObject("Anchor rope"); o.transform.SetParent(transform.parent, false); rope = new LiveTube(ropeAt.Length, 8, .12f); o.AddComponent<MeshFilter>().sharedMesh = rope.Mesh; ropeR = o.AddComponent<MeshRenderer>(); ropeR.sharedMaterial = g.Mat("Rope"); }
            grapnel.gameObject.SetActive(true); ropeR.gameObject.SetActive(true); Vector3 bow = transform.TransformPoint(BoatAnchor.Cleat), d = bow - at; Vector3 flat = new Vector3(d.x, 0, d.z); bool lies = state == AnchorState.Holding; Quaternion up = Quaternion.LookRotation(flat.sqrMagnitude > .01f ? flat : Vector3.forward), q = lies ? up * Quaternion.Euler(62, 0, 0) : Quaternion.FromToRotation(Vector3.up, d.normalized);
            grapnel.SetPositionAndRotation(at, Quaternion.Slerp(grapnel.rotation, q, 1 - Mathf.Exp(-Time.deltaTime * 5))); Vector3 ring = grapnel.TransformPoint(0, .62f, 0); float slack = lies ? 1 : 0;
            // When the boat lies over its anchor, the rope hangs straight down the stem and under the keel. It never cuts through the hull.
            float ahead = Vector3.Dot(-flat.normalized, transform.forward), hang = flat.magnitude > .3f ? Mathf.Clamp01(.6f - ahead) : 0; Vector3 bend = Vector3.Lerp(Vector3.Lerp(bow, ring, .1f), new Vector3(bow.x, Mathf.Min(bow.y, transform.position.y - 1.1f), bow.z) + transform.forward * .06f, hang); if (bend.y < ring.y) bend = Vector3.Lerp(bow, ring, .1f);
            for (int i = 0; i < ropeAt.Length; i++) { float t = i / (ropeAt.Length - 1f); const float Knee = .85f; Vector3 p = t < Knee ? Vector3.Lerp(ring, bend, t / Knee) : Vector3.Lerp(bend, bow, (t - Knee) / (1 - Knee)); p.y -= t >= Knee ? 0 : slack * 4 * (t / Knee) * (1 - t / Knee) * (1 - t / Knee) * Mathf.Min(3f, .10f * d.magnitude); if (bed != null) p.y = Mathf.Max(p.y, bed(p.x, p.z) + .02f); ropeAt[i] = p; } rope.Set(ropeR.transform.worldToLocalMatrix, ropeAt, _ => .011f);
        }
        /// <summary>Set by App: ropes on, and a friend's boat close by.</summary>
        public bool Tied, FriendNear; readonly MeshRenderer[] lineR = new MeshRenderer[2]; readonly LiveTube[] lines = new LiveTube[2]; readonly Vector3[] lineAt = new Vector3[16], cleatA = new Vector3[2], cleatB = new Vector3[2];
        /// <summary>The bow and stern line to another boat, hanging a little when the hulls lie close. Null takes them away.</summary>
        public void ShowRopes(GameAssets g, BoatView to)
        {
            if (to == null) { if (lineR[0] != null) foreach (var r in lineR) r.gameObject.SetActive(false); return; }
            if (lineR[0] == null) for (int k = 0; k < 2; k++) { var o = new GameObject("Mooring line"); o.transform.SetParent(transform.parent, false); lines[k] = new LiveTube(lineAt.Length, 8, .12f); o.AddComponent<MeshFilter>().sharedMesh = lines[k].Mesh; lineR[k] = o.AddComponent<MeshRenderer>(); lineR[k].sharedMaterial = g.Mat("Rope"); }
            Mooring.Cleats(transform.position, transform.rotation, to.transform.position, to.transform.rotation, cleatA, cleatB);
            for (int k = 0; k < 2; k++) { lineR[k].gameObject.SetActive(true); Vector3 a = transform.TransformPoint(cleatA[k]), b = to.transform.TransformPoint(cleatB[k]); float sag = Mathf.Max(0, 1.2f - Vector3.Distance(a, b)) * .3f + .03f; for (int i = 0; i < lineAt.Length; i++) { float t = i / (lineAt.Length - 1f); lineAt[i] = Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4 * t * (1 - t)); } lines[k].Set(lineR[k].transform.worldToLocalMatrix, lineAt, _ => .009f); }
        }
        void OnDestroy() { if (grapnel != null) { Destroy(grapnel.gameObject); Destroy(ropeR.gameObject); } foreach (var r in lineR) if (r != null) Destroy(r.gameObject); }
        /// <summary>The new center console has a finer bow: its stem enters the water at z 3.7.</summary>
        bool Sharp { get { if (sharp == 0) sharp = (drive = GetComponent<BoatDrive>()) != null ? 1 : -1; return sharp > 0; } } int sharp; BoatDrive drive;
        /// <summary>The outboards that its owner picked. They change on a boat that has just appeared or lies nearly still, not under way.</summary>
        public void Engines(GameAssets g, int which) { if (Sharp && (!init || Speed < 1.5f)) drive.Fit(g, which); }
        public ushort Id; readonly BoatRide ride = new(); Vector3 last; float y; bool init; public float Speed; public Vector3 Heading => transform.forward; float sprayT; List<GameObject> runoff;
        public void Tick(Vector3 pos, Quaternion rot, float speed, SectorRig rig, WeatherFx fx, float dt)
        {
            Speed = speed; float yaw = rot.eulerAngles.y; Quaternion q = Quaternion.Euler(0, yaw, 0); Vector3 f = q * Vector3.forward, r = q * Vector3.right; Vector3 travel = init && dt > 1e-4f ? Vector3.ClampMagnitude((pos - last) / dt, 14) : Vector3.zero; travel.y = 0; Over = Vector3.Lerp(Over, travel, 1 - Mathf.Exp(-dt * 1.5f)); last = pos; init = true;
            ride.Step(dt, pos, yaw, travel, rig.Height); y = ride.Pos.y; transform.SetPositionAndRotation(ride.Pos, ride.Rot); const float hl = 3.6f; float bow = rig.Height(pos.x + f.x * hl, pos.z + f.z * hl);
            if (runoff == null) { runoff = new List<GameObject>(); foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "Runoff") runoff.Add(t.gameObject); } bool wetDeck = RippleField.Instance != null && RippleField.Instance.Rain > .3f; foreach (var o in runoff) if (o.activeSelf != wetDeck) o.SetActive(wetDeck);
            var rf = RippleField.Instance; if (rf != null && speed > .4f) { Vector3 b = transform.TransformPoint(new Vector3(0, 0, Sharp ? 3.7f : 4.4f)), s = transform.TransformPoint(new Vector3(0, 0, -5)); rf.Splash(b, .5f, .012f * Mathf.Min(speed, 6), .05f * speed); rf.Splash(s, .8f, -.01f * Mathf.Min(speed, 6), .09f * speed); }
            sprayT -= dt; float slam = bow - (y + transform.forward.y * hl) - .25f; if (fx != null && sprayT < 0 && (slam > .22f || speed > 5)) { sprayT = .06f; for (int s = -1; s <= 1; s += 2) fx.Spray(transform.TransformPoint(Sharp ? new Vector3(s * .62f, .35f, 2.95f) : new Vector3(s * 1.15f, .35f, 3.1f)), r * s * (1.6f + slam * 2) + Vector3.up * (1.8f + 3.2f * Mathf.Clamp(slam, 0, 1.2f)) + f * speed * .3f, 26, .35f, 1.1f); }
        }
    }
}
