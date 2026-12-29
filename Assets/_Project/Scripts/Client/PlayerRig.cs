using System;
using Leviathan.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.HighDefinition;

namespace Leviathan.Client
{
    /// <summary>Local input, cameras (first person, third person, lure cam), first-person arms and the catch reveal.</summary>
    public sealed class PlayerRig : MonoBehaviour
    {
        App app; public Vector3 Pos; public float Yaw, Pitch = 8; public bool ThirdPerson, LureCam, Reeling, InputOff; float lift = .5f, sendT; int drag; bool strike; RodView rod; Transform handL, handR, revealRoot; FishView held; uint heldId; float idle, bob, dripT; Vector3 lureView; float charge; public RodView Rod => rod; public Vector3 Flat => Quaternion.Euler(0, Yaw, 0) * Vector3.forward; Vector3 deck; bool snap = true; float lureYaw = 90; public Transform Reveal => revealRoot;
        // Rod grip in camera space. ShotDirector and look-dev may change them.
        public Vector3 GripPos = new(-.265f, -.455f, .300f), GripDir = new(.31f, .78f, .54f), GripUp = new(-.62f, .50f, -.30f); public float FpBlend = 1;

        public void Init(App a) { app = a; rod = new GameObject("FP rod").AddComponent<RodView>(); rod.transform.SetParent(transform, false); handL = a.Assets.Spawn("HandRodL", transform).transform; handR = a.Assets.Spawn("HandReelR", transform).transform; }
        public void ResetTo(SectorId s) { snap = true; LureCam = false; var p = WorldLayout.Spawn[(int)s]; Yaw = p.Yaw; Pitch = s == SectorId.NordicFjord ? 6 : 9; Pos = p.Pos; }
        void Lock(bool on) { Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !on; }

        public void Tick(float dt, Bathymetry bed, Func<float, float, float> bedF)
        {
            var net = app.Net; if (!net.Players.TryGetValue(net.Id, out var meT)) return; var me = meT.B; var self = net.Self; bool boat = me.Boat >= 0 && app.Boats.ContainsKey((ushort)me.Boat); if (snap) { Pos = me.Pos; deck = me.DeckPos; Yaw = me.Yaw; snap = false; }
            var kb = InputOff ? null : Keyboard.current; var ms = InputOff ? null : Mouse.current; bool modal = app.Hud.ModalOpen || app.InBench; bool cast = false; Vector2 mv = Vector2.zero; float thr = 0, steer = 0; if (ms != null && !modal && app.Shots == null) { Lock(true); Vector2 d = ms.delta.ReadValue() * .075f; if (LureCam) lureYaw += d.x; else { Yaw += d.x; Pitch = Mathf.Clamp(Pitch - d.y, -70, 72); } cast = ms.leftButton.isPressed; if (ms.rightButton.wasPressedThisFrame) strike = true; float sc = ms.scroll.ReadValue().y; if (sc != 0) drag += sc > 0 ? 1 : -1; } else if (modal) Lock(false);
            if (kb != null)
            {
                if (!modal) { if (kb.wKey.isPressed) mv.y++; if (kb.sKey.isPressed) mv.y--; if (kb.aKey.isPressed) mv.x--; if (kb.dKey.isPressed) mv.x++; if (kb.rKey.wasPressedThisFrame) drag += kb.leftShiftKey.isPressed ? -1 : 1; if (kb.cKey.wasPressedThisFrame) LureCam = !LureCam && self.LureWet; if (kb.vKey.wasPressedThisFrame) ThirdPerson = !ThirdPerson; if (kb.hKey.wasPressedThisFrame) app.HudOn = !app.HudOn; if (kb.gKey.wasPressedThisFrame) net.Assist(); if (boat) { thr = (kb.upArrowKey.isPressed ? 1 : 0) - (kb.downArrowKey.isPressed ? .4f : 0); steer = (kb.rightArrowKey.isPressed ? 1 : 0) - (kb.leftArrowKey.isPressed ? 1 : 0); } }
                if (kb.tabKey.wasPressedThisFrame) { if (app.InBench) app.CloseBench(); else if (!modal) app.OpenBench(); } if (kb.mKey.wasPressedThisFrame && !app.InBench) app.Hud.ShowAtlas(!app.Hud.AtlasOpen); if (kb.escapeKey.wasPressedThisFrame) { if (app.InBench) app.CloseBench(); else if (app.Hud.AtlasOpen) app.Hud.ShowAtlas(false); else app.Hud.ShowPause(!app.Hud.PauseOpen); } if (self.State == AnglerState.TrophyReveal) { if (kb.kKey.wasPressedThisFrame) net.Resolve(true); if (kb.lKey.wasPressedThisFrame) net.Resolve(false); }
            }
            lift = Mathf.MoveTowards(lift, self.State == AnglerState.Fighting && ms != null && ms.rightButton.isPressed ? 1 : .45f, dt * 2.6f); bool free = self.State is AnglerState.Idle or AnglerState.LureInWater; Vector3 step = Quaternion.Euler(0, Yaw, 0) * new Vector3(mv.x, 0, mv.y); if (step.sqrMagnitude > 1) step.Normalize(); bool moving = free && step.sqrMagnitude > .01f; Vector3 sendPos;
            if (boat) { var bv = app.Boats[(ushort)me.Boat]; if (moving) { Vector3 l = bv.transform.InverseTransformDirection(step); l.y = 0; deck += l.normalized * dt * 2.2f; deck.x = Mathf.Clamp(deck.x, -1.15f, 1.15f); deck.z = Mathf.Clamp(deck.z, -3.7f, 2.6f); } Pos = bv.transform.TransformPoint(deck); sendPos = deck; }
            else { if (moving) { Vector3 q = Pos + step * dt * 3f; float g = Ground(q, bed); if (g > -1f && g < Pos.y + .75f) Pos = new Vector3(q.x, Mathf.MoveTowards(Pos.y, g, dt * 5), q.z); bob += dt * 8; } if (!moving && Vector3.Distance(Pos, me.Pos) > 1.5f) Pos = me.Pos; sendPos = Pos; }
            Vector3 aim = Quaternion.Euler(Pitch, Yaw, 0) * Vector3.forward; sendT -= dt; Reeling = cast && self.State is AnglerState.LureInWater or AnglerState.Fighting && cast; if (app.Shots != null) app.Shots.DriveInput(ref cast, ref aim, ref lift); if (sendT <= 0 || strike) { sendT = 1 / 60f; net.SendInput(cast, strike, drag, aim, lift, moving, sendPos, Yaw, thr, steer); strike = false; drag = 0; }
            Cameras(dt, self, boat, moving); Arms(dt, self, me, bedF); RevealTick(dt, self);
        }

        float Ground(Vector3 p, Bathymetry bed) { float g = bed != null ? bed.HeightAt(p.x, p.z) : 0; if (Physics.Raycast(p + Vector3.up * .9f, Vector3.down, out var h, 3f)) g = Mathf.Max(g, h.point.y); return g; }

        void Cameras(float dt, in Net.SelfState self, bool boat, bool moving)
        {
            if (app.Shots != null && app.Shots.OwnsCamera) { app.Shots.PlaceCamera(app.Cam); return; } var c = app.Cam.transform; if (LureCam && !self.LureWet) LureCam = false;
            if (LureCam) { lureView = Vector3.Lerp(lureView, self.Lure, 1 - Mathf.Exp(-dt * 9)); if ((lureView - self.Lure).sqrMagnitude > 4) lureView = self.Lure; Vector3 off = Quaternion.Euler(0, Yaw + lureYaw, 0) * Vector3.forward * -.75f; Vector3 p = lureView + off + Vector3.down * .10f; p.y = Mathf.Min(p.y, -.16f); c.SetPositionAndRotation(p, Quaternion.LookRotation(lureView - p + Vector3.up * .06f)); app.Cam.fieldOfView = 66; return; }
            float eye = 1.63f + (moving ? Mathf.Sin(bob) * .025f : Mathf.Sin(Time.time * 1.2f) * .004f); float tension = self.BreakN > 0 && self.State == AnglerState.Fighting ? self.TensionN / self.BreakN : 0; Quaternion shake = Quaternion.Euler(Mathf.PerlinNoise(Time.time * 9, 0) * tension * .9f, 0, (Mathf.PerlinNoise(0, Time.time * 8) - .5f) * tension * 1.2f); Quaternion look = Quaternion.Euler(Pitch, Yaw, 0) * shake; Vector3 up = boat ? app.Boats[0].transform.up : Vector3.up; if (boat) look = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, up), .5f) * look;
            if (ThirdPerson) { Vector3 t = Pos + Vector3.up * 1.45f; c.SetPositionAndRotation(t + look * new Vector3(.65f, .35f, -3.1f), look); app.Cam.fieldOfView = 60; } else { c.SetPositionAndRotation(Pos + up * eye, look); app.Cam.fieldOfView = 62; }
        }

        public void Arms(float dt, in Net.SelfState self, in Net.PlayerState me, Func<float, float, float> bedF)
        {
            bool on = !ThirdPerson && !LureCam && self.State != AnglerState.TrophyReveal && FpBlend > .5f; rod.gameObject.SetActive(on || LureCam); handL.gameObject.SetActive(on); handR.gameObject.SetActive(on); if (!on && !LureCam) return; var cam = app.Cam.transform; Transform basis = cam; rod.Build(app.Assets, me.Gear); float tilt = self.State switch { AnglerState.ChargingCast => -58 * self.Charge, AnglerState.Flight => 34, AnglerState.Fighting => Mathf.Lerp(14, -16, lift), _ => Mathf.Lerp(3, -6, lift) }; charge = Mathf.Lerp(charge, tilt, 1 - Mathf.Exp(-dt * (self.State == AnglerState.Flight ? 18 : 7))); Quaternion body = LureCam ? Quaternion.Euler(8, Yaw, 0) : cam.rotation; Vector3 origin = LureCam ? Pos + Vector3.up * 1.63f : cam.position; Quaternion sway = Quaternion.Euler(charge + Mathf.Sin(Time.time * 1.1f) * .5f, Mathf.Sin(Time.time * .7f) * .5f, 0);
            Vector3 dir = body * sway * GripDir.normalized, up = body * sway * GripUp, butt = origin + body * GripPos; bool wet = self.LureWet; Vector3 end = wet || self.State == AnglerState.Flight ? self.Lure : rod.Tip + Vector3.down * .5f; Vector3 load = self.State >= AnglerState.LureInWater ? (end - rod.Tip).normalized * self.TensionN : Vector3.down * .15f; rod.Pose(butt, dir, up, load, dt, Reeling ? 1 : 0); rod.UseBobber = me.Gear.LureDef.Type == LureType.Fly || app.Shots != null && app.Shots.ForceBobber; if (app.Shots != null) app.Shots.LineEnd(ref end, ref wet); rod.Line(end, wet, Mathf.Max(self.LineOut, .5f), app.Net.World.Weather.WindVector * .5f, cam.position, dt, bedF, app.Rig != null ? app.Rig.Height : null, Vector3.zero, Reeling);
            // Left hand closes round the seat with the reel stem between the fingers, right hand turns the crank knob.
            Transform h = rod.Handle; Quaternion view = body * sway, lr = view * Quaternion.LookRotation(HandLFwd, HandLUp), rr = view * Quaternion.LookRotation(HandRFwd, HandRUp); handL.SetPositionAndRotation(h.TransformPoint(0, 0, RodView.Seat(me.Gear) + .035f) - lr * GripCentre, lr); handR.SetPositionAndRotation(rod.CrankKnob.position - rr * PinchCentre, rr);
        }
        public Vector3 HandLFwd = new(.47f, -.54f, .69f), HandLUp = new(-.82f, -.07f, .57f), HandRFwd = new(-.70f, .38f, .60f), HandRUp = new(.22f, .84f, -.50f), GripCentre = new(-.002f, -.033f, .083f), PinchCentre = new(-.035f, -.060f, .098f);

        // ---- Catch reveal: wet hands hold the landed fish in front of the camera.
        void RevealTick(float dt, in Net.SelfState self)
        {
            bool on = self.State == AnglerState.TrophyReveal && !(app.Shots != null && app.Shots.OwnsCamera); if (!on) { if (revealRoot != null && app.Shots == null) { Destroy(revealRoot.gameObject); revealRoot = null; app.Hud.ShowReveal(false); if (app.Rig != null) Dof(false, 1); } return; }
            if (revealRoot == null) { if (!app.Net.Fish.TryGetValue(self.Fish, out var t)) return; var f = t.B; MakeReveal(f.Species, f.Kg); app.Hud.ShowReveal(true, f, app.Net.Market); Pitch = 14; Dof(true, .95f); }
            var c = app.Cam.transform; float scale = Mathf.Clamp(held.transform.localScale.x, .3f, 1.05f); revealRoot.SetPositionAndRotation(c.position + c.rotation * new Vector3(0, -.10f - .02f * Mathf.Sin(Time.time * 1.3f), .55f + scale * .45f), c.rotation * Quaternion.Euler(0, 0, Mathf.Sin(Time.time * .9f) * 1.5f)); held.Phase += dt * 5; held.Limp = .55f; held.Speed = .2f + .5f * Mathf.Max(0, Mathf.Sin(Time.time * .7f) - .7f); dripT -= dt; if (dripT < 0) { dripT = .05f; app.Fx.Drip(held.transform.TransformPoint(new Vector3(0, -.11f, UnityEngine.Random.Range(-.42f, .42f)))); }
        }
        public void Dof(bool on, float focus) { if (app.Rig.Global.profile.TryGet(out DepthOfField d)) { d.active = on; d.focusDistance.value = focus; } app.CamData.physicalParameters.aperture = on ? 2.2f : 8; app.CamData.physicalParameters.focusDistance = focus; }

        /// <summary>Fish lies across the view, head to the left. Local x runs right, z away from the viewer.</summary>
        public Transform MakeReveal(SpeciesId s, float kg)
        {
            if (revealRoot != null) Destroy(revealRoot.gameObject); revealRoot = new GameObject("Reveal").transform; held = FishView.Create(app.Assets, s, kg, revealRoot); float L = held.transform.localScale.x; if (L > 1.05f) held.transform.localScale *= 1.05f / L; L = held.transform.localScale.x; held.transform.localRotation = Quaternion.LookRotation(Vector3.left, Vector3.up) * Quaternion.Euler(-4, 0, 0); held.Limp = .5f;
            var l = app.Assets.Spawn("HandCradleL", revealRoot).transform; l.localPosition = new Vector3(-.06f * L, -.118f * L - .030f, -.090f); l.localRotation = Quaternion.LookRotation(new Vector3(.75f, .10f, .65f), new Vector3(0, -1, .15f)); l.localPosition = new Vector3(-.07f * L, -.112f * L, -.005f) - l.localRotation * new Vector3(0, -.026f, .065f); var r = app.Assets.Spawn("HandTailR", revealRoot).transform; r.localPosition = new Vector3(.372f * L + .045f, .050f * L + .045f, -.050f); r.localRotation = Quaternion.LookRotation(new Vector3(-.55f, -.65f, .5f), new Vector3(.62f, -.02f, .78f)); r.localPosition = new Vector3(.385f * L, .003f, -.012f) - r.localRotation * new Vector3(0, -.036f, .080f); return revealRoot;
        }
        public FishView Held => held;
    }

    /// <summary>The tackle cabin: shows the chosen rig on the table and frames it.</summary>
    public sealed class CabinRig : MonoBehaviour
    {
        public static CabinRig Active { get; private set; } public Transform View, RodSpot, ReelSpot, LureSpot; public Light Lamp; App app; Transform shown; RodView rod; void OnEnable() => Active = this; void OnDisable() { if (Active == this) Active = null; }
        public void Enter(App a) { app = a; Place(); }
        void Place() { if (app == null) return; app.Cam.transform.SetPositionAndRotation(View.position, View.rotation); app.Cam.fieldOfView = 47; }
        void LateUpdate() { if (app != null && app.InBench) Place(); }
        public void Show(Loadout g)
        {
            if (shown != null) Destroy(shown.gameObject); shown = new GameObject("Rig").transform; shown.SetParent(transform, false); rod = new GameObject("Rod").AddComponent<RodView>(); rod.transform.SetParent(shown, false); rod.Build(app != null ? app.Assets : FindAnyObjectByType<App>().Assets, g); rod.Pose(RodSpot.position, RodSpot.forward, RodSpot.up, Vector3.zero, 0, 0); rod.HideLure = true; rod.ShowLine(false); rod.LureT.gameObject.SetActive(false); var lure = app.Assets.Spawn(RodView.LurePrefab(g.Lure), shown).transform; lure.SetPositionAndRotation(LureSpot.position, LureSpot.rotation);
        }
    }
}
