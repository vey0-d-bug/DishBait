using System;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>What a hand model needs to know to hold something: the middle of its grip, the way the held thing runs through it, and where the wrist is. All in the hand's own space.</summary>
    public struct Hold
    {
        public Vector3 Centre, Along, Wrist, Stub;
        const float Knuckle = .034f;
        /// <summary>arm is the way of the forearm the hand was modelled with, for a left hand. The numbers are those of Tools/blender/people.py.</summary>
        static Hold Make(Vector3 centre, Vector3 along, Vector3 arm, bool right) { Vector3 u = arm.normalized, w = new Vector3(.001f, -.001f, .004f) + (Vector3.back + u).normalized * Knuckle; Vector3 M(Vector3 v) => right ? new Vector3(-v.x, v.y, v.z) : v; return new Hold { Centre = M(centre), Along = M(along), Wrist = M(w), Stub = M(u) }; }
        public static readonly Hold Rod = Make(new Vector3(-.002f, -.033f, .083f), Vector3.right, new Vector3(-.27f, .03f, -.25f), false), Net = Make(new Vector3(-.002f, -.033f, .083f), Vector3.right, new Vector3(-.17f, .05f, -.36f), true), Knob = Make(new Vector3(.035f, -.060f, .098f), Vector3.zero, new Vector3(-.03f, -.02f, -.40f), true), Cradle = Make(new Vector3(0, -.026f, .065f), Vector3.zero, new Vector3(-.06f, .05f, -.40f), false), Tail = Make(new Vector3(0, -.036f, .080f), Vector3.right, new Vector3(-.08f, .05f, -.40f), true);
    }

    /// <summary>
    /// One of the player's own arms: a hand that holds something, and one whole sleeve that runs from the shoulder over a real elbow to the wrist. The hand decides, the arm follows.
    /// The elbow hangs down and out as far as the reach allows, and the hand turns round what it holds until the wrist is as straight as it can be.
    /// </summary>
    public sealed class ArmRig
    {
        const int Bones = 24; const float Upper = .335f, Fore = .315f, Length = .68f, Cuff = .014f; // metres. The sleeve's own length runs from the cuff to the shoulder
        readonly Transform[] bones = new Transform[Bones]; readonly GameObject sleeve; readonly float side; /** Where the shoulder sits from the eye, and which way the elbow hangs, both for the right arm. */ public static Vector3 ShoulderAt = new(.185f, -.25f, -.05f), ElbowTo = new(.75f, -.66f, -.10f), ElbowLeft = new(.90f, -.45f, 0); /* the left arm holds the rod from the side, so its elbow stands out further */ readonly Vector3[] path = new Vector3[49]; readonly float[] run = new float[49]; Transform hand; public Transform Hand => hand;

        public ArmRig(GameAssets a, Transform parent, bool right)
        {
            side = right ? 1 : -1; var model = a.Spawn(right ? "SleeveR" : "SleeveL", parent); var from = model.GetComponentInChildren<MeshFilter>(); var mesh = UnityEngine.Object.Instantiate(from.sharedMesh); var mats = from.GetComponent<MeshRenderer>().sharedMaterials; UnityEngine.Object.Destroy(model);
            sleeve = new GameObject(right ? "Right sleeve" : "Left sleeve"); sleeve.transform.SetParent(parent, false); float step = Length / (Bones - 1); var pose = new Matrix4x4[Bones]; for (int i = 0; i < Bones; i++) { bones[i] = new GameObject("Arm" + i).transform; bones[i].SetParent(sleeve.transform, false); pose[i] = Matrix4x4.Translate(new Vector3(0, 0, i * step)); }
            var v = mesh.vertices; var w = new BoneWeight[v.Length]; for (int i = 0; i < v.Length; i++) { float t = Mathf.Clamp(-v[i].z / step, 0, Bones - 1.001f); int k = (int)t; w[i] = new BoneWeight { boneIndex0 = k, boneIndex1 = k + 1, weight0 = 1 - (t - k), weight1 = t - k }; } mesh.boneWeights = w; mesh.bindposes = pose;
            var r = sleeve.AddComponent<SkinnedMeshRenderer>(); r.sharedMesh = mesh; r.sharedMaterials = mats; r.bones = bones; r.rootBone = bones[Bones / 2]; r.quality = SkinQuality.Bone2; r.updateWhenOffscreen = true;
        }
        public void Use(Transform h) { if (hand == h) return; if (hand != null) hand.gameObject.SetActive(false); hand = h; }
        public void Show(bool on) { if (sleeve.activeSelf != on) sleeve.SetActive(on); if (hand != null && hand.gameObject.activeSelf != on) hand.gameObject.SetActive(on); }

        /// <summary>
        /// eye and body: where the head is and which way the body faces. at: the point to hold. along: how the held thing runs, or zero when the hand may turn freely about it. hint: a natural way for the hand to start from.
        /// </summary>
        public void Reach(in Hold h, Vector3 at, Vector3 along, Quaternion hint, Vector3 eye, Quaternion body, float ease = 1)
        {
            if (hand == null) return; Vector3 shoulder = eye + body * new Vector3(side * ShoulderAt.x, ShoulderAt.y, ShoulderAt.z), to = side < 0 ? ElbowLeft : ElbowTo, bend = body * new Vector3(side * to.x, to.y, to.z).normalized; Quaternion q = hint; bool held = along != Vector3.zero; if (held) q = Quaternion.FromToRotation(q * h.Along, along) * q; Vector3 wrist = default, elbow = default, reach = shoulder;
            for (int pass = 0; pass < 4; pass++)
            {
                wrist = at + q * (h.Wrist - h.Centre); reach = shoulder; elbow = Elbow(ref reach, wrist, bend); Vector3 want = (elbow - wrist).normalized, stub = q * h.Stub;
                if (held) { Vector3 a = Vector3.ProjectOnPlane(stub, along), b = Vector3.ProjectOnPlane(want, along); if (a.sqrMagnitude > 1e-5f && b.sqrMagnitude > 1e-5f) q = Quaternion.AngleAxis(Vector3.SignedAngle(a, b, along) * .8f * ease, along.normalized) * q; }
                else q = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(stub, want), .55f * ease) * q;
            }
            wrist = at + q * (h.Wrist - h.Centre); reach = shoulder; elbow = Elbow(ref reach, wrist, bend); hand.SetPositionAndRotation(at - q * h.Centre, q); Lay(wrist, q * h.Stub, elbow, reach, q * Vector3.up);
        }

        /// <summary>The shoulder leans after the hand by up to 9 cm. Beyond that the arm is straight.</summary>
        static Vector3 Elbow(ref Vector3 shoulder, Vector3 wrist, Vector3 bend)
        {
            Vector3 d = wrist - shoulder; float far = d.magnitude, most = (Upper + Fore) * .97f; if (far > most) { shoulder += d / far * Mathf.Min(.09f, far - most); d = wrist - shoulder; far = d.magnitude; } float len = Mathf.Clamp(far, .12f, most); Vector3 dir = d / Mathf.Max(far, 1e-4f), side = Vector3.ProjectOnPlane(bend, dir).normalized;
            float along = (Upper * Upper - Fore * Fore + len * len) / (2 * len), up = Mathf.Sqrt(Mathf.Max(0, Upper * Upper - along * along)); return shoulder + dir * (along * far / len) + side * up;
        }

        /// <summary>The middle line of the sleeve: out of the cuff along the hand's own wrist, over into the forearm, round the elbow, and up to the shoulder.</summary>
        void Lay(Vector3 wrist, Vector3 stub, Vector3 elbow, Vector3 shoulder, Vector3 up)
        {
            Vector3 fore = (elbow - wrist).normalized, high = (shoulder - elbow).normalized, a = wrist - stub * Cuff, b = wrist + stub * .045f, c = wrist + stub * .045f + (elbow - wrist - stub * .045f).normalized * .075f; Vector3 e0 = elbow - fore * .075f, e1 = elbow + high * .075f; int n = path.Length;
            static Vector3 Curve(Vector3 p, Vector3 q, Vector3 r, float t) => Vector3.Lerp(Vector3.Lerp(p, q, t), Vector3.Lerp(q, r, t), t);
            for (int i = 0; i < n; i++) { float t = i / (n - 1f); path[i] = t < .25f ? Curve(a, b, c, t / .25f) : t < .45f ? Vector3.Lerp(c, e0, (t - .25f) / .20f) : t < .70f ? Curve(e0, elbow, e1, (t - .45f) / .25f) : Vector3.Lerp(e1, shoulder, (t - .70f) / .30f); }
            run[0] = 0; for (int i = 1; i < n; i++) run[i] = run[i - 1] + Vector3.Distance(path[i], path[i - 1]); float whole = run[n - 1], step = whole / (Bones - 1); int k = 0; Vector3 was = (path[1] - path[0]).normalized; Quaternion turn = Quaternion.LookRotation(-was, up);
            for (int i = 0; i < Bones; i++)
            {
                float s = i * step; while (k < n - 2 && run[k + 1] < s) k++; float f = Mathf.Clamp01((s - run[k]) / Mathf.Max(1e-6f, run[k + 1] - run[k])); Vector3 p = Vector3.Lerp(path[k], path[k + 1], f), now = (path[Mathf.Min(n - 1, k + 2)] - path[Mathf.Max(0, k - 1)]).normalized; turn = Quaternion.FromToRotation(was, now) * turn; was = now; bones[i].SetPositionAndRotation(p, turn);
            }
        }
    }
}
