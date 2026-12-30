using System;
using Leviathan.FishSim;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Landing
{
    /// <summary>
    /// The landing net as drawn: hoop, handle and a mesh bag that hangs, trails in the current and closes round the fish. ItemForge puts it on the prefab NewLandingNet and fills the lists.
    /// Call Show once per drawn frame while the net is out, and Hide when it is put away.
    /// </summary>
    public sealed class LandingNetModel : MonoBehaviour
    {
        /// <summary>One material as it is dry, and the same one soaked.</summary>
        [Serializable] public struct Pair { public Material Dry, Wet; }
        public Transform Root; public Transform[] Bones; public Quaternion RootRest; public Quaternion[] Rest; public Pair[] Materials;
        const float DriesIn = 90f; // s until the twine looks dry again after it left the water
        /// <summary>The handle slides out as far as the net reaches: two shapes of the frame, one longer and one shorter, in metres.</summary>
        public const string LongShape = "Long", ShortShape = "Short"; public const float Longer = .72f, Shorter = .80f, SlidesFrom = 1.205f, /* from the simulated grip to the hoop when nothing slides */ Usual = 2.35f;
        public SkinnedMeshRenderer[] Frames = Array.Empty<SkinnedMeshRenderer>();
        BagCloth bag; Renderer[] drawn; float wetFor; bool wet;

        public static string BoneName(int row, int column) => $"Bag_{row}_{column}";

        /// <summary>Give the fish while some of it is in the bag. flow is the current at the hoop, surface the height of the water there.</summary>
        public void Show(in NetView net, bool hasFish, in HookedView fish, float surface, float3 flow, float dt)
        {
            if (bag == null) bag = new BagCloth(); if (!gameObject.activeSelf) gameObject.SetActive(true); bag.Step(net, hasFish, fish, surface, flow, dt);
            transform.position = net.Hoop; // the levels of detail go by this place, and by the origin the net would be out of sight
            Root.SetPositionAndRotation(net.Hoop, (Quaternion)net.Rotation * RootRest); float slide = math.distance(net.Hoop, net.Grip) - Usual;
            foreach (var f in Frames) { f.SetBlendShapeWeight(f.sharedMesh.GetBlendShapeIndex(LongShape), 100 * math.saturate(slide / Longer)); f.SetBlendShapeWeight(f.sharedMesh.GetBlendShapeIndex(ShortShape), 100 * math.saturate(-slide / Shorter)); }
            for (int r = 1; r < BagCloth.Rows; r++) for (int c = 0; c < BagCloth.Columns; c++) { int i = (r - 1) * BagCloth.Columns + c; bag.Bone(r, c, out var at, out var turn); Bones[i].SetPositionAndRotation(at, (Quaternion)turn * Rest[i]); }
            wetFor = net.Hoop.y < surface ? DriesIn : Mathf.Max(0f, wetFor - dt); if (wetFor > 0f != wet) Soak(!wet);
        }
        public void Hide() { bag = null; if (gameObject.activeSelf) gameObject.SetActive(false); }

        void Soak(bool on)
        {
            wet = on; if (drawn == null) drawn = GetComponentsInChildren<Renderer>(true);
            foreach (var r in drawn) { var m = r.sharedMaterials; for (int i = 0; i < m.Length; i++) foreach (var p in Materials) if (m[i] == p.Dry || m[i] == p.Wet) { m[i] = on ? p.Wet : p.Dry; break; } r.sharedMaterials = m; }
        }
    }
}
