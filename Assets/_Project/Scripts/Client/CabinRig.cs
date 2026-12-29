using System;
using Leviathan.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.HighDefinition;

namespace Leviathan.Client
{
    /// <summary>The tackle cabin: shows the chosen rig on the table and frames it.</summary>
    public sealed class CabinRig : MonoBehaviour
    {
        public static CabinRig Active { get; private set; } public Transform View, RodSpot, LureSpot; public Light Lamp; App app; Transform shown; RodView rod; void OnEnable() => Active = this; void OnDisable() { if (Active == this) Active = null; }
        public void Enter(App a) { app = a; Place(); }
        void Place() { if (app == null) return; app.Cam.transform.SetPositionAndRotation(View.position, View.rotation); app.Cam.fieldOfView = 47; }
        void LateUpdate() { if (app != null && app.InBench) Place(); }
        public void Show(Loadout g)
        {
            if (shown != null) Destroy(shown.gameObject); shown = new GameObject("Rig").transform; shown.SetParent(transform, false); rod = new GameObject("Rod").AddComponent<RodView>(); rod.transform.SetParent(shown, false); rod.Build(app != null ? app.Assets : FindAnyObjectByType<App>().Assets, g); rod.Pose(RodSpot.position, RodSpot.forward, RodSpot.up, Vector3.zero, 0, 0); rod.HideLure = true; rod.ShowLine(false); rod.LureT.gameObject.SetActive(false); var lure = app.Assets.Spawn(RodView.LurePrefab(g.Lure), shown).transform; lure.SetPositionAndRotation(LureSpot.position, LureSpot.rotation);
        }
    }
}
