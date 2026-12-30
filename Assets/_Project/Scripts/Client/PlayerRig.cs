using System;
using Leviathan.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.HighDefinition;

namespace Leviathan.Client
{
    /// <summary>Local input, cameras (first person, third person, lure cam), first-person arms and the catch reveal.</summary>
    public sealed partial class PlayerRig : MonoBehaviour
    {
        App app; RodView rod; Transform handL, handR, handNet, handCradle, handTail, revealRoot; ArmRig armL, armR; bool heldFlat; float heldLength; FishView held; uint heldId;
        /// <summary>Feet of the player.</summary>
        public Vector3 Pos;
        /// <summary>Where the player looks, in degrees.</summary>
        public float Yaw, Pitch = 8;
        /// <summary>Which way the body faces. Walking goes by this. A mouse turns body and view together.</summary>
        public float Heading;
        /// <summary>Where the rod points: casts and fights go by this, not by the camera.</summary>
        public Quaternion RodAim => Quaternion.Euler(Pitch - rodTurn.y, Yaw + rodTurn.x, 0);
        /// <summary>Strength of sway, shake, bob and landing dip in the view, 0 to 1.</summary>
        public float ViewEffects = 1;
        public bool ThirdPerson, LureCam, Reeling, InputOff; public PersonMover Mover { get; private set; } public PersonBody Body => Mover.Body; public readonly LureCamera Lure = new(); public PlayerControls Controls;
        Vector2 rodTurn; float lift = .5f, sendT, dripT, lineWas, charge, resetHeld, spin; int drag; bool strike, snap = true, resetDone; Vector3 deck, sent, shoulders, shoulderVel; readonly ArmSpring arms = new(); BoatView boat; bool boatUp;
        float flick; /// <summary>The hands jerk the rod up for a moment.</summary>
        public void Flick() => flick = 1;
        public RodView Rod => rod; public Vector3 Flat => Quaternion.Euler(0, Yaw, 0) * Vector3.forward; public Transform Reveal => revealRoot; public BoatView Boat => boat; public Vector3 DeckSpot => deck;
        // Rod grip in camera space. ShotDirector and look-dev may change them.
        public Vector3 GripPos = new(-.265f, -.455f, .300f), GripDir = new(.31f, .78f, .54f), GripUp = new(-.62f, .50f, -.30f); public float FpBlend = 1;

        public void Init(App a) { app = a; rod = new GameObject("FP rod").AddComponent<RodView>(); rod.transform.SetParent(transform, false); Transform Hand(string n) { var t = a.Assets.Spawn(n, transform).transform; t.gameObject.SetActive(false); return t; } handL = Hand("FpRodL"); handR = Hand("FpReelR"); handNet = Hand("FpNetR"); handCradle = Hand("FpCradleL"); handTail = Hand("FpTailR"); armL = new ArmRig(a.Assets, transform, false); armR = new ArmRig(a.Assets, transform, true); armL.Show(false); armR.Show(false); Mover = new PersonMover(transform); }
        public void ResetTo(SectorId s) { snap = true; LureCam = false; var p = WorldLayout.Spawn[(int)s]; Yaw = p.Yaw; Pitch = s == SectorId.NordicFjord ? 6 : 9; Pos = p.Pos; Heading = Yaw; Mover.Reset(); boat = null; }
        void Lock(bool on) { if (app.Testing) return; Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !on; }

        public void Tick(float dt, Bathymetry bed, Func<float, float, float> bedF)
        {
            var net = app.Net; if (!net.Players.TryGetValue(net.Id, out var meT)) return; var me = meT.B; var self = net.Self; boat = me.Boat >= 0 && app.Boats.TryGetValue((ushort)me.Boat, out var bv) ? bv : null;
            if (snap) { Pos = me.Pos; deck = me.DeckPos; Yaw = Heading = me.Yaw; snap = false; Mover.Reset(); }
            bool modal = app.Hud.ModalOpen || app.InBench; var c = PlayerControls.FromKeyboardAndMouse(InputOff ? null : Keyboard.current, InputOff ? null : Mouse.current); Menus(c, self); if (modal) { Lock(false); c = c.MenuOnly(); } else if (!InputOff && Mouse.current != null && app.Shots == null) Lock(true); if (app.Shots != null) c.Look = Vector2.zero; 
            if (app.Reef is { On: true } && c.Net && !modal && self.State != AnglerState.TrophyReveal) { c.Look = Vector2.zero; c.Reel = false; } /* the hand and the mouse are at the net */ Controls = c; if (app.Reef is { NetInHand: true } netting) WatchNet(netting, dt);
            Look(c, self); if (!modal) Commands(dt, c, self, me); Walk(dt, c, self, me, bed, modal); Send(dt, c, self); Cameras(dt, self, bedF); Arms(dt, self, me, bedF); RevealTick(dt, self);
        }

        void Menus(in PlayerControls c, in Net.SelfState self)
        {
            bool modal = app.Hud.ModalOpen || app.InBench; if (c.Bench) { if (app.InBench) app.CloseBench(); else if (!modal) app.OpenBench(); } if (c.Atlas && !app.InBench) app.Hud.ShowAtlas(!app.Hud.AtlasOpen);
            if (c.Back) { if (app.Hud.TalkOpen) app.Talk.Close(); else if (app.InBench) app.CloseBench(); else if (app.Hud.AtlasOpen) app.Hud.ShowAtlas(false); else app.Hud.ShowPause(!app.Hud.PauseOpen); } if (self.State == AnglerState.TrophyReveal) { if (c.Keep) app.Resolve(true); if (c.Release) app.Resolve(false); }
        }

        void Look(in PlayerControls c, in Net.SelfState self)
        {
            rodTurn = c.RodAim; if (LureCam) { Lure.Turn(c.Look, c.Zoom); return; } Yaw += c.Look.x; Pitch = Mathf.Clamp(Pitch - c.Look.y, -70, 72); Heading = Yaw; if (c.Zoom != 0) drag += c.Zoom > 0 ? 1 : -1;
        }

        void Commands(float dt, in PlayerControls c, in Net.SelfState self, in Net.PlayerState me)
        {
            drag += c.Drag; strike |= c.Strike; if (c.LureCam) { LureCam = !LureCam && self.LureWet; if (LureCam) Lure.Begin(Yaw + 90); Views.Cut(); } if (c.Corner) { LurePicture.Wanted = !LurePicture.Wanted; app.Hud.Note(LurePicture.Wanted ? "Small lure picture on" : "Small lure picture off", 1.6f); } if (c.ThirdPerson) ThirdPerson = !ThirdPerson; if (c.Gauges) app.HudOn = !app.HudOn; if (c.KeyList) Hud.KeyList = !Hud.KeyList; if (c.Assist) app.Net.Assist();
            // With a fish on, the key has to be held, so a slip of the finger does not lose it.
            bool fish = self.State is AnglerState.Fighting or AnglerState.HookSet; if (!c.ResetLine) { resetHeld = 0; resetDone = false; } else if (!resetDone) { resetHeld += dt; if (self.State is AnglerState.TrophyReveal || self.State == AnglerState.Idle && app.Reef is not { NeedsRig: true }) resetDone = true; else if (!fish || resetHeld > .8f) { if (app.Reef is { On: true } r) r.ResetLine(); else app.Net.ResetLine(); resetDone = true; } else app.Hud.Note("Keep holding to let this fish go", .3f); }
            if (c.Tie && boat != null) app.Net.ToggleTie();
            if (c.Anchor && boat != null)
            {
                var a = boat.Anchor; Vector3 bow = boat.transform.TransformPoint(BoatAnchor.Cleat); var bed = app.Bed(app.Net.World.Sector); if (a is AnchorState.Falling or AnchorState.Holding) { app.Net.ToggleAnchor(); app.Hud.Note("Hauling the anchor", 2.5f); }
                else if (bed != null && !BoatAnchor.CanReach(bed.HeightAt(bow.x, bow.z))) app.Hud.Note($"Too deep to anchor here. The rope reaches {BoatAnchor.MaxDepth * 3.28f:0} ft.", 3); else if (boat.Speed > 3) app.Hud.Note("Slow down before you drop the anchor", 3); else { app.Net.ToggleAnchor(); app.Hud.Note("Anchor away", 2); }
            }
            if (boat != null) { bool holds = boat.Anchor == AnchorState.Holding; if (holds && !boatUp) app.Hud.Note("The anchor holds", 2.5f); boatUp = holds; if (boat.Anchor != AnchorState.Up && Mathf.Abs(c.Throttle) > .1f) app.Hud.Note("Haul the anchor with X before you drive", 1); }
        }

        void Walk(float dt, in PlayerControls c, in Net.SelfState self, in Net.PlayerState me, Bathymetry bed, bool modal)
        {
            // The bench is a scene of its own, and the docks are switched off behind it. The body waits.
            if (app.InBench || app.Rig == null || !app.Rig.Outdoor) return; bool rodBusy = self.State is AnglerState.Fighting or AnglerState.BiteAlert or AnglerState.HookSet; bool free = !modal && !LureCam && (rodBusy || self.State is AnglerState.Idle or AnglerState.LureInWater);
            Vector3 wish = free ? Quaternion.Euler(0, Heading, 0) * new Vector3(c.Move.x, 0, c.Move.y) : Vector3.zero, load = Load(self); float top = rodBusy ? 1.1f : c.Run ? PersonBody.Run : PersonBody.Walk; bool jump = free && !rodBusy && c.Jump; Vector3 aside = AvatarView.Elbow(Pos) * Mathf.Min(1, dt * 12);
            if (boat != null) { deck = Mover.OnDeck(dt, deck, boat.transform, wish, Mathf.Min(top, c.Run ? 3.2f : 2f), jump, load); if (aside != Vector3.zero) deck = DeckShape.Slide(deck, Quaternion.Euler(0, -boat.transform.eulerAngles.y, 0) * aside); Pos = boat.transform.TransformPoint(deck); return; }
            if (aside != Vector3.zero && Body.Grounded) wish = Vector3.ClampMagnitude(wish + aside.normalized * .6f, 1);
            Pos = Mover.Ashore(dt, Pos, wish, top, jump, bed, app.Rig.Water != null ? app.Rig.Height : null, RodView.Tide, load); if (wish == Vector3.zero && !Mover.Climbing && Body.Grounded && Body.Speed < .1f && Vector3.Distance(Pos, me.Pos) > 2.5f) { Pos = me.Pos; Mover.Reset(); }
        }

        /// <summary>Pull of the line on the rod, in newtons.</summary>
        Vector3 Load(in Net.SelfState self) => self.State >= AnglerState.LureInWater && self.State != AnglerState.TrophyReveal && rod.Tip != Vector3.zero ? (self.Lure - rod.Tip).normalized * self.TensionN : Vector3.zero;

        void Send(float dt, in PlayerControls c, in Net.SelfState self)
        {
            bool cast = c.Reel && !Body.Swimming && !Mover.Climbing; lift = Mathf.MoveTowards(lift, self.State == AnglerState.Fighting && c.Pump ? 1 : .45f, dt * 2.6f); Vector3 aim = RodAim * Vector3.forward; Reeling = cast && self.State is AnglerState.LureInWater or AnglerState.Fighting && cast; if (app.Shots != null) app.Shots.DriveInput(ref cast, ref aim, ref lift); bool reef = app.Reef is { On: true }; if (reef) { cast = strike = false; drag = 0; }
            sendT -= dt; if (sendT > 0 && !strike) return; sendT = 1 / 60f; Vector3 at = boat != null ? deck : Pos; bool moved = (at - sent).sqrMagnitude > 1e-6f; sent = at; app.Net.SendInput(cast, strike, drag, aim, lift, moved, at, Heading, boat != null ? c.Throttle : 0, boat != null ? c.Steer : 0, LureCam); strike = false; drag = 0;
        }

        void Cameras(float dt, in Net.SelfState self, Func<float, float, float> bedF)
        {
            if (app.Shots != null && app.Shots.OwnsCamera) { app.Shots.PlaceCamera(app.Cam); return; } var cam = app.Cam.transform; if (LureCam && !self.LureWet) { LureCam = false; Views.Cut(); } var sector = app.Net.World.Sector; var bed = app.Bed(sector);
            if (LureCam) { Lure.Tick(dt, self.Lure, bedF, app.Rig != null ? app.Rig.Height(self.Lure.x, self.Lure.z) : 0, sector == SectorId.JerseyReef ? p => Wrecks.Distance(sector, bed, p) < .2f : null); cam.SetPositionAndRotation(Lure.Eye, Lure.Look); app.Cam.fieldOfView = 66; return; }
            float strain = self.BreakN > 0 && self.State == AnglerState.Fighting ? self.TensionN / self.BreakN : 0; BodyView.Eyes(Body, Pos, Quaternion.Euler(Pitch, Yaw, 0), boat != null ? boat.transform.rotation * Quaternion.Euler(0, -boat.transform.eulerAngles.y, 0) : Quaternion.identity, strain, ViewEffects, out var eye, out var view);
            if (ThirdPerson) { Vector3 at = Pos + Vector3.up * 1.45f + view * new Vector3(.65f, .35f, -3.1f); if (bedF != null) at.y = Mathf.Max(at.y, bedF(at.x, at.z) + .3f); cam.SetPositionAndRotation(at, view); app.Cam.fieldOfView = 60; } else { cam.SetPositionAndRotation(eye, view); app.Cam.fieldOfView = 62; }
        }

        /// <summary>Middle of the shoulders at eye height. Arms and rod hang from here, not from the camera.</summary>
        Vector3 Shoulders => Pos + Body.Balance.Rotation * Vector3.up * (PersonBody.Eye - Body.Balance.Knee);

        public void Arms(float dt, in Net.SelfState self, in Net.PlayerState me, Func<float, float, float> bedF)
        {
            if (app.Reef is { On: true }) { HoldReefRod(dt, Controls); return; } // drawn after the simulation has moved, by DrawReefRod
            bool on = !ThirdPerson && !LureCam && self.State != AnglerState.TrophyReveal && FpBlend > .5f; rod.gameObject.SetActive(on || LureCam); if (Body.Swimming || Mover.Climbing) { on = false; rod.gameObject.SetActive(LureCam); } if (revealRoot == null) { if (on) { armL.Use(handL); armR.Use(handR); } armL.Show(on); armR.Show(on); } if (!on && !LureCam) return; var cam = app.Cam.transform; bool posed = app.Shots != null && app.Shots.OwnsCamera; rod.Build(app.Assets, me.Gear); float tilt = self.State switch { AnglerState.ChargingCast => -58 * self.Charge, AnglerState.Flight => 34, AnglerState.Fighting => Mathf.Lerp(14, -16, lift), _ => Mathf.Lerp(3, -6, lift) }; flick = Mathf.MoveTowards(flick, 0, dt * 3.2f); tilt -= 24 * Mathf.Sin(flick * Mathf.PI); charge = Mathf.Lerp(charge, tilt, 1 - Mathf.Exp(-dt * (self.State == AnglerState.Flight ? 18 : 7))); Vector3 origin = posed ? cam.position : Shoulders, v = dt > 1e-4f ? Vector3.ClampMagnitude((origin - shoulders) / dt, 12) : shoulderVel; if ((origin - shoulders).sqrMagnitude > 4) v = Vector3.zero; Vector3 bump = dt > 1e-4f ? (v - shoulderVel) / dt : Vector3.zero; shoulders = origin; shoulderVel = v;
            Quaternion body = posed ? cam.rotation : LureCam ? Quaternion.Euler(8, Yaw, 0) : RodAim; if (posed) arms.Tick(dt, body, Vector3.zero, Vector3.zero); else arms.Tick(dt, body, Load(self), bump); origin += body * arms.Offset; body *= arms.Turn; Quaternion sway = Quaternion.Euler(charge + Mathf.Sin(Time.time * 1.1f) * .5f, Mathf.Sin(Time.time * .7f) * .5f, 0);
            Vector3 dir = body * sway * GripDir.normalized, up = body * sway * GripUp, butt = origin + body * GripPos; bool wet = self.LureWet; Vector3 end = wet || self.State == AnglerState.Flight ? self.Lure : rod.Tip + Vector3.down * .5f; Vector3 load = self.State >= AnglerState.LureInWater ? (end - rod.Tip).normalized * self.TensionN : Vector3.down * .15f; rod.PayOut = Mathf.Lerp(rod.PayOut, dt > 1e-4f ? Mathf.Clamp((self.LineOut - lineWas) / dt, 0, 8) : 0, .3f); if (dt > 1e-4f) spin = Mathf.Lerp(spin, (lineWas - self.LineOut) / dt / 1.25f, 1 - Mathf.Exp(-dt * 6)); lineWas = self.LineOut; rod.Pose(butt, dir, up, load, dt, Reeling ? Mathf.Clamp(spin, .7f, 3.4f) : 0); rod.UseBobber = me.Gear.LureDef.Type == LureType.Fly || app.Shots != null && app.Shots.ForceBobber; if (app.Shots != null) app.Shots.LineEnd(ref end, ref wet); rod.Line(end, wet, Mathf.Max(self.LineOut, .5f), app.Net.World.Weather.WindVector * .5f, cam.position, dt, bedF, app.Rig != null ? app.Rig.Height : null, Vector3.zero, Reeling);
            // Left hand closes round the seat with the reel stem between the fingers, right hand turns the crank knob.
            Transform h = rod.Handle; Quaternion view = body * sway, lr = view * Quaternion.LookRotation(HandLFwd, HandLUp), rr = view * Quaternion.LookRotation(HandRFwd, HandRUp); if (!on || revealRoot != null) return; Vector3 eye = posed ? cam.position : Shoulders; Quaternion chest = Quaternion.Euler(0, posed ? cam.eulerAngles.y : Yaw, 0); armL.Reach(Hold.Rod, h.TransformPoint(0, 0, RodView.Seat(me.Gear) + .035f), h.forward, lr, eye, chest); armR.Reach(Hold.Knob, rod.CrankKnob.position, Vector3.zero, rr, eye, chest);
        }
        public Vector3 HandLFwd = new(.47f, -.54f, .69f), HandLUp = new(-.82f, -.07f, .57f), HandRFwd = new(-.70f, .38f, .60f), HandRUp = new(.22f, .84f, -.50f), GripCentre = new(-.002f, -.033f, .083f), PinchCentre = new(-.035f, -.060f, .098f);

        // ---- Catch reveal: wet hands hold the landed fish in front of the camera.
        void RevealTick(float dt, in Net.SelfState self)
        {
            bool on = self.State == AnglerState.TrophyReveal && !(app.Shots != null && app.Shots.OwnsCamera); if (!on && HoldReveal && revealRoot != null) { var at = app.Cam.transform; float size = Mathf.Clamp(held.transform.localScale.x, .3f, 1.05f); revealRoot.SetPositionAndRotation(at.position + at.rotation * new Vector3(0, -.10f, .55f + size * .45f), at.rotation); held.Limp = .55f; return; } if (!on) { if (revealRoot != null && app.Shots == null) { Destroy(revealRoot.gameObject); revealRoot = null; app.Hud.ShowReveal(false); if (app.Rig != null) Dof(false, 1); } return; }
            if (revealRoot == null) { Net.FishState f; if (app.Reef?.Caught is { } own) f = own; else if (app.Net.Fish.TryGetValue(self.Fish, out var t)) f = t.B; else return; MakeReveal(f.Species, f.Kg); app.Hud.ShowReveal(true, f, app.Net.Market); Pitch = 14; Dof(true, .95f); }
            var c = app.Cam.transform; float scale = Mathf.Clamp(held.transform.localScale.x, .3f, 1.05f); revealRoot.SetPositionAndRotation(c.position + c.rotation * new Vector3(0, -.10f - .02f * Mathf.Sin(Time.time * 1.3f), .55f + scale * .45f), c.rotation * Quaternion.Euler(0, 0, Mathf.Sin(Time.time * .9f) * 1.5f)); held.Phase += dt * 5; held.Limp = .55f; held.Speed = .2f + .5f * Mathf.Max(0, Mathf.Sin(Time.time * .7f) - .7f); dripT -= dt; if (dripT < 0) { dripT = .05f; app.Fx.Drip(held.transform.TransformPoint(new Vector3(0, -.11f, UnityEngine.Random.Range(-.42f, .42f)))); }
        }
        public void Dof(bool on, float focus) { if (app.Rig.Global.profile.TryGet(out DepthOfField d)) { d.active = on; d.focusDistance.value = focus; } app.CamData.physicalParameters.aperture = on ? 2.2f : 8; app.CamData.physicalParameters.focusDistance = focus; }

        /// <summary>Fish lies across the view, head to the left. Local x runs right, z away from the viewer.</summary>
        public Transform MakeReveal(SpeciesId s, float kg)
        {
            if (revealRoot != null) Destroy(revealRoot.gameObject); revealRoot = new GameObject("Reveal").transform; held = FishView.Create(app.Assets, s, kg, revealRoot); float L = held.transform.localScale.x; if (L > 1.05f) held.transform.localScale *= 1.05f / L; L = held.transform.localScale.x; held.transform.localRotation = Quaternion.LookRotation(Vector3.left, Vector3.up) * Quaternion.Euler(-4, 0, 0); held.Limp = .5f; held.Sense = new FishSense { Mode = FishMode.Hooked, Held = true, Stamina = .35f, Light = 1 };
heldLength = L; heldFlat = s is SpeciesId.SummerFlounder or SpeciesId.AtlanticHalibut; return revealRoot;
        }
        /// <summary>One hand under the fish, the other round its tail. Both arms come from the shoulders, wherever the fish is held.</summary>
        void LateUpdate()
        {
            if (revealRoot == null || armL == null) return; armL.Use(handCradle); armR.Use(handTail); armL.Show(true); armR.Show(true); var cam = app.Cam.transform; Quaternion chest = Quaternion.Euler(0, cam.eulerAngles.y, 0), q = revealRoot.rotation; float L = heldLength;
            armL.Reach(Hold.Cradle, revealRoot.TransformPoint(-.10f * L, (heldFlat ? -.045f : -.112f) * L, -.005f), Vector3.zero, q * Quaternion.LookRotation(new Vector3(.62f, .10f, .78f), new Vector3(0, -1, .15f)), cam.position, chest); armR.Reach(Hold.Tail, revealRoot.TransformPoint(.385f * L, 0, 0), revealRoot.rotation * Vector3.left, q * Quaternion.LookRotation(new Vector3(-.25f, .35f, .9f), new Vector3(.1f, -.9f, .35f)), cam.position, chest);
        }
        /// <summary>For pictures: keeps a fish in the hands without a catch.</summary>
        public bool HoldReveal;
        public FishView Held => held;
    }
}
