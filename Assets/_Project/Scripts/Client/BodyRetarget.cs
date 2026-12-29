using System.Collections.Generic;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>
    /// Lets any rigged humanoid replace the built-in angler. The built-in skeleton still computes every pose, unseen, and this
    /// copies the turn of each bone since its rest pose onto the matching bone of the custom body.
    /// </summary>
    public sealed class BodyRetarget : MonoBehaviour
    {
        static readonly (string mine, HumanBodyBones bone, string child)[] Map = { ("Hips", HumanBodyBones.Hips, null), ("Spine", HumanBodyBones.Spine, null), ("Chest", HumanBodyBones.Chest, null), ("Head", HumanBodyBones.Head, null), ("UpperArmL", HumanBodyBones.LeftUpperArm, "LowerArmL"), ("LowerArmL", HumanBodyBones.LeftLowerArm, "HandL"), ("HandL", HumanBodyBones.LeftHand, null), ("UpperArmR", HumanBodyBones.RightUpperArm, "LowerArmR"), ("LowerArmR", HumanBodyBones.RightLowerArm, "HandR"), ("HandR", HumanBodyBones.RightHand, null), ("ThighL", HumanBodyBones.LeftUpperLeg, "ShinL"), ("ShinL", HumanBodyBones.LeftLowerLeg, "FootL"), ("FootL", HumanBodyBones.LeftFoot, null), ("ThighR", HumanBodyBones.RightUpperLeg, "ShinR"), ("ShinR", HumanBodyBones.RightLowerLeg, "FootR"), ("FootR", HumanBodyBones.RightFoot, null) };
        readonly List<(Transform src, Transform dst, Quaternion srcRest, Quaternion dstRest)> links = new(); Transform srcHips, dstHips; float hipScale = 1;

        /// <summary>Returns false when the model has no humanoid avatar, so the caller can keep the built-in body.</summary>
        public bool Bind(Transform source, Animator target)
        {
            if (target == null || !target.isHuman) return false; target.enabled = false; var by = new Dictionary<string, Transform>(); foreach (var t in source.GetComponentsInChildren<Transform>()) by[t.name] = t; var dst = new Dictionary<string, Transform>(); foreach (var (n, b, _) in Map) { var t = target.GetBoneTransform(b); if (t != null) dst[n] = t; } if (!dst.ContainsKey("Hips")) return false;
            // Bring the custom rest pose to ours first (T-pose to A-pose), limb by limb from the body outward.
            foreach (var (n, _, child) in Map) if (child != null && dst.ContainsKey(n) && dst.ContainsKey(child)) dst[n].rotation = Quaternion.FromToRotation(dst[child].position - dst[n].position, by[child].position - by[n].position) * dst[n].rotation;
            foreach (var (n, _, _) in Map) if (dst.TryGetValue(n, out var d)) links.Add((by[n], d, by[n].rotation, d.rotation)); srcHips = by["Hips"]; dstHips = dst["Hips"]; hipScale = (dstHips.position.y - target.transform.position.y) / Mathf.Max(.2f, srcHips.position.y - source.position.y); target.transform.localScale /= hipScale; foreach (var r in source.GetComponentsInChildren<Renderer>()) r.enabled = false; return true;
        }
        public void LateUpdate() { Quaternion body = transform.rotation; foreach (var (s, d, sr, dr) in links) d.rotation = s.rotation * Quaternion.Inverse(sr) * dr; if (dstHips != null) dstHips.position = srcHips.position; }
    }
}
