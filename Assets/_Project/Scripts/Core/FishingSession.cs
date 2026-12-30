using System;
using UnityEngine;

namespace Leviathan.Core
{
    public enum AnglerState : byte { Idle, ChargingCast, Flight, LureInWater, BiteAlert, HookSet, Fighting, TrophyReveal }
    public enum SessionEvent : byte { CastStarted, CastReleased, Splash, Nibble, Bite, Strike, HookedUp, MissedStrike, LineSnapped, HookThrown, Landed, Retrieved, Kept, Released, Snagged, Hung, Freed, RigLost, LineReset, Jigged }

    [Serializable]
    public struct AnglerInput
    {
        public bool Cast;       // LMB held: charge, then reel
        /// <summary>Winds at the pace that works a lure. Without it a held reel button soon winds fast.</summary>
        public bool SlowReel;
        public bool Strike;     // RMB pressed this step, held while fighting = pump the rod
        public float DragDelta; // -1..1 notches
        public Vector3 Aim;     // look direction
        public Vector3 Butt;    // rod butt in the world
        public float RodLift;   // 0 lowered .. 1 raised
    }

    /// <summary>One angler with one rod. Runs on the server for players and AI alike.</summary>
    public struct RodReport { public AnglerState State; public Vector3 Lure, LureVel, Tip, Butt, RodDir; public float LineOut, TensionN, DragSlip; public bool Wet, OnBottom; }

    public sealed class FishingSession
    {
        public readonly uint Id; public string AnglerName;
        public SectorId Sector => eco.Sector;
        public Loadout Gear { get; private set; }
        public GearStats Stats { get; private set; }
        public AnglerState State { get; private set; }
        public float Charge { get; private set; }
        public Vector3 LurePos { get; private set; }
        public Vector3 LureVel { get; private set; }
        public float LureSpeed { get; private set; }
        public bool LureWet { get; private set; }
        public float LineOut { get; private set; }
        public float TensionN { get; private set; }
        /// <summary>Wear of whichever part is worse off, main line or leader.</summary>
        public float Wear => Mathf.Max(MainWear, LeaderWear);
        public float MainWear { get; private set; }
        public float LeaderWear { get; private set; }
        /// <summary>The rig is caught on a wreck.</summary>
        public bool Stuck { get; private set; }
        public float DragSetting { get; private set; } = 0.55f;
        public float DragN => Stats.MaxDragN * DragSetting;
        public float DragKg => DragN / 9.81f;
        float MainBreakN => Stats.BreakN * (1f - 0.85f * MainWear);
        float LeaderBreakN => Gear.LeaderDef.Line == null ? float.MaxValue : Gear.LeaderDef.Line.BreakKg * 9.81f * (1f - 0.85f * LeaderWear);
        /// <summary>The weakest part sets the limit.</summary>
        public float BreakN => Mathf.Min(MainBreakN, LeaderBreakN);
        public float Tension => Mathf.Clamp01(TensionN / BreakN);
        public float DragSlip { get; private set; }           // m/s of line leaving the spool
        public float LineDepth => Mathf.Max(0, -LurePos.y);
        public Vector3 RodTip { get; private set; }
        public Vector3 Butt { get; private set; }
        public Vector3 RodDir { get; private set; } = Vector3.forward;
        public Vector3 TipLoad { get; private set; }
        public Fish Hooked { get; private set; }
        public float StateTime { get; private set; }
        public float SlackTime { get; private set; }
        public int BrokenRig { get; private set; }
        public readonly Vector3[] RodCurve = new Vector3[RodFlex.Segments + 1];
        public Func<float, float, float> Surface;             // water height at x, z
        public Vector3 Wind;
        /// <summary>Tidal current at the lure, m/s.</summary>
        public Vector3 Current;
        public bool OnBottom { get; private set; }
        public event Action<FishingSession, SessionEvent> Raised;

        /// <summary>The line parts above this share of its breaking load.</summary>
        public const float SnapTension = 0.95f;
        public const float StrikeWindow = 1.15f;

        Ecosystem eco; readonly Rng rng; bool castWas, strikeWas, dropHeld, touched; Vector3 stuckAt; float stuckHold, rubTimer, overload, burst, burstTimer, drive, shake, shakeSize, biteQuality, jumpTimer, reelHeld, hop, tapT; float stir, fuss; Vector3 runDir, wantDir = Vector3.forward; enum Move : byte { Run, Dig, Shake, Rest } Move move;

        public FishingSession(uint id, string name, Ecosystem e, Loadout gear, ulong seed) { Id = id; AnglerName = name; eco = e; rng = new Rng(seed ^ id * 7919UL); Equip(gear); }

        public bool Equip(Loadout g) { if (!g.Valid || State != AnglerState.Idle) return false; if (g.Line != Gear.Line || Stats.BreakN == 0) MainWear = 0; if (g.Leader != Gear.Leader) LeaderWear = 0; Gear = g; Stats = new GearStats(g); return true; }
        public void MoveTo(Ecosystem e) { Abort(); eco = e; Elsewhere = false; }
        public Ecosystem Eco => eco;

        /// <summary>The player gives up this cast: the line is back on the reel at once. A hooked fish goes free.</summary>
        public bool ResetLine() { if (State is AnglerState.Idle or AnglerState.TrophyReveal) return false; Abort(); LurePos = RodTip + Vector3.down * 0.45f; Raise(SessionEvent.LineReset); return true; }

        /// <summary>Line speed onto the reel in m/s. A short pull works the lure, a held one speeds up to clear the water quickly.</summary>
        float WindSpeed(in AnglerInput input)
        {
            float work = Stats.RetrieveSpeed * 0.62f; if (input.SlowReel) return work; if (!Gear.ReelDef.Drops && Followed) { reelHeld = 0.4f; return work; } // no fish keeps up with a racing lure, so the hand eases off when one comes after it
            return Mathf.Lerp(work, Gear.ReelDef.Drops ? Mathf.Max(4f, Stats.RetrieveSpeed * 3.2f) : Mathf.Max(2.8f, Stats.RetrieveSpeed * 2f), Mathf.SmoothStep(0, 1, (reelHeld - 0.4f) / 1f));
        }
        /// <summary>1 just after a hop of the lure, fading over a few seconds. Fish notice a lure that jumps and flutters down.</summary>
        public float Stir => stir * Mathf.Clamp01(1.6f - 0.35f * fuss);
        /// <summary>A flick of the rod lifts the lure and lets it flutter back. Done without a pause it only frightens fish.</summary>
        void Jig() { if (hop > 0) return; hop = 0.34f; stir = 1; fuss += 1; touched = false; Raise(SessionEvent.Jigged); }
        /// <summary>A fish mouths the bait: a tap the rod tip shows, before it takes for real.</summary>
        public void Tap() { if (State != AnglerState.LureInWater || tapT > 0) return; tapT = 0.16f; Raise(SessionEvent.Nibble); }
        /// <summary>A fish is coming after this lure.</summary>
        public bool Followed { get { foreach (var f in eco.Fish) if (f.TargetSession == Id && f.Mode is FishMode.Investigate or FishMode.Stalk or FishMode.Strike && f.TargetSession == Id && (f.Pos - LurePos).sqrMagnitude < 144f) return true; return false; } }
        public void Abort()
        {
            if (Hooked != null) { var f = Hooked; Unhook(); if (f.HookedBy.Count == 0) eco.OnThrewHook(f, this); }
            Set(AnglerState.Idle); LineOut = 0; TensionN = 0; LureWet = false; DragSlip = 0; OnBottom = false; Stuck = false;
        }

        void Set(AnglerState s) { State = s; StateTime = 0; }
        void Raise(SessionEvent e) => Raised?.Invoke(this, e);
        void Unhook() { if (Hooked == null) return; Hooked.HeadShake = 0; Hooked.Effort = 0; shakeSize = 0; move = Move.Run; Hooked.HookedBy.Remove(this); Hooked = null; }
        float Level(float x, float z) => Surface != null ? Surface(x, z) : 0f;

        /// <summary>True while the player's own PC works out rod, line and fish with the reef simulation. This session then only repeats what it is told.</summary>
        public bool Elsewhere { get; private set; }
        public void RunElsewhere(bool on) { if (on == Elsewhere) return; Elsewhere = on; if (State != AnglerState.TrophyReveal) Abort(); }
        /// <summary>What the player's PC reports a few times a second, so the rest of the world sees the right rod and line.</summary>
        public void Repeat(in RodReport r)
        {
            if (!Elsewhere || State == AnglerState.TrophyReveal) return; if (State != r.State) Set(r.State); LureVel = r.LureVel; LureSpeed = r.LureVel.magnitude; LurePos = r.Lure; LureWet = r.Wet; OnBottom = r.OnBottom; LineOut = r.LineOut; TensionN = r.TensionN; DragSlip = r.DragSlip;
            RodTip = r.Tip; Butt = r.Butt; RodDir = r.RodDir; TipLoad = r.State >= AnglerState.LureInWater ? (r.Lure - r.Tip).normalized * r.TensionN : Vector3.zero;
        }
        /// <summary>The player's PC landed a fish of the reef simulation. From here on it is shown and booked like any other.</summary>
        public void LandElsewhere(Fish f) { if (!Elsewhere || State == AnglerState.TrophyReveal) return; Hooked = f; f.HookedBy.Clear(); f.HookedBy.Add(this); LureWet = false; TensionN = 0; DragSlip = 0; Set(AnglerState.TrophyReveal); Raise(SessionEvent.Landed); }

        public void Step(float dt, in AnglerInput input)
        {
            StateTime += dt; if (Elsewhere) return;
            DragSetting = Mathf.Clamp(DragSetting + input.DragDelta * 0.02f, 0.05f, 1f);
            Butt = input.Butt;
            Vector3 aim = input.Aim.sqrMagnitude > 0.01f ? input.Aim.normalized : Vector3.forward;
            Vector3 flat = new Vector3(aim.x, 0, aim.z).normalized;
            float raise = State == AnglerState.ChargingCast ? Mathf.Lerp(62, 118, Charge) : State == AnglerState.Flight && !Gear.ReelDef.Drops ? 32 : State == AnglerState.Fighting ? Mathf.Lerp(28, 74, input.RodLift) : Mathf.Lerp(38, 62, input.RodLift);
            Vector3 dir = Quaternion.AngleAxis(-raise, Vector3.Cross(Vector3.up, flat)) * flat;
            RodDir = Vector3.Slerp(RodDir, dir, 1f - Mathf.Exp(-dt * (State == AnglerState.Flight ? 16f : 6f)));
            Vector3 load = Vector3.zero;
            if (State >= AnglerState.LureInWater && State != AnglerState.TrophyReveal) { Vector3 to = LurePos - RodTip; if (to.sqrMagnitude > 1e-4f) load = to.normalized * TensionN; }
            else if (State is AnglerState.Idle or AnglerState.ChargingCast) load = Vector3.down * (Gear.RigGrams * 0.00981f);
            TipLoad = load;
            RodFlex.Solve(Gear.RodDef, Butt, RodDir, load, RodCurve);
            RodTip = RodCurve[RodFlex.Segments];

            switch (State)
            {
                case AnglerState.Idle:
                    LurePos = RodTip + Vector3.down * 0.45f; LureVel = Vector3.zero; LureWet = false; LineOut = 0.45f; TensionN = 0; DragSlip = 0;
                    if (input.Cast && !castWas && Gear.ReelDef.Drops) { LurePos = RodTip; LureVel = flat * 0.5f + Vector3.down * 0.8f; dropHeld = true; touched = false; Set(AnglerState.Flight); Raise(SessionEvent.CastReleased); }
                    else if (input.Cast && !castWas) { Charge = 0; touched = false; Set(AnglerState.ChargingCast); Raise(SessionEvent.CastStarted); }
                    break;
                case AnglerState.ChargingCast:
                    LurePos = RodTip + Vector3.down * 0.45f;
                    Charge = Mathf.Min(1f, Charge + dt / 1.25f);
                    if (!input.Cast) { LureVel = CastBallistics.LaunchVelocity(Stats, Charge, aim); LurePos = RodTip; Set(AnglerState.Flight); Raise(SessionEvent.CastReleased); }
                    break;
                case AnglerState.Flight: Fly(dt); break;
                case AnglerState.LureInWater: Work(dt, input); break;
                case AnglerState.BiteAlert:
                    if (Hooked == null) { Set(AnglerState.LureInWater); break; }
                    LurePos = Hooked.Pos + Ecosystem.Forward(Hooked) * Hooked.Length * 0.45f;
                    TensionN = Mathf.Lerp(TensionN, BreakN * 0.12f, 1f - Mathf.Exp(-dt * 8f));
                    if (input.Strike) TryHookSet();
                    else if (StateTime > StrikeWindow) { var f = Hooked; Unhook(); f.Remember(Gear.Lure, Gear.Line, 0.25f, eco.Now); eco.Spook(f, RodTip, 3f); Set(AnglerState.LureInWater); Raise(SessionEvent.MissedStrike); }
                    break;
                case AnglerState.HookSet:
                    LurePos = Hooked.Pos + Ecosystem.Forward(Hooked) * Hooked.Length * 0.45f;
                    if (StateTime > 0.35f) { Set(AnglerState.Fighting); LineOut = Vector3.Distance(RodTip, LurePos); burst = 1; burstTimer = 2.5f; runDir = wantDir = Away(); drive = 0.6f; move = Move.Run; Raise(SessionEvent.HookedUp); }
                    break;
                case AnglerState.Fighting:
                    const float h = 1f / 180f; int n = Mathf.Clamp(Mathf.CeilToInt(dt / h), 1, 40);
                    for (int i = 0; i < n && State == AnglerState.Fighting; i++) Fight(dt / n, input);
                    break;
                case AnglerState.TrophyReveal:
                    TensionN = 0; LurePos = Butt + flat * 0.7f; break;
            }
            castWas = input.Cast; strikeWas = input.Strike;
        }

        Vector3 Away() { Vector3 d = LurePos - RodTip; d.y = 0; return d.sqrMagnitude < 0.01f ? Vector3.forward : d.normalized; }

        void Fly(float dt)
        {
            float k = CastBallistics.DragFactor(Gear.LureDef, Gear.LineDef);
            int n = Mathf.Max(1, Mathf.CeilToInt(dt / 0.005f)); Vector3 p = LurePos, v = LureVel;
            for (int i = 0; i < n; i++)
            {
                CastBallistics.Step(ref p, ref v, Wind, k, dt / n);
                float ground = eco.Bed.HeightAt(p.x, p.z), level = Level(p.x, p.z);
                if (Vector3.Distance(p, RodTip) > Stats.CastDistanceIndex * 1.6f + 20f) { v = Vector3.down * 3f; }
                if (p.y <= Mathf.Max(ground, level))
                {
                    LurePos = p; LineOut = Vector3.Distance(p, RodTip) + 0.4f;
                    if (ground > level - 0.05f) { Set(AnglerState.Idle); Raise(SessionEvent.Snagged); return; }
                    LurePos = new Vector3(p.x, level - 0.02f, p.z); LureVel = Vector3.zero; LureWet = true; Set(AnglerState.LureInWater); Raise(SessionEvent.Splash); return;
                }
            }
            LurePos = p; LureVel = v; LineOut = Vector3.Distance(p, RodTip);
        }

        void Work(float dt, in AnglerInput input)
        {
            if (Stuck) { Hang(dt, input); return; }
            stir = Mathf.Max(0, stir - dt * 0.4f); fuss = Mathf.Max(0, fuss - dt * 0.55f); tapT -= dt; if (input.Strike && !strikeWas) Jig();
            var lure = Gear.LureDef; Vector3 p = LurePos, old = p; float level = Level(p.x, p.z);
            Vector3 to = RodTip - p; float dist = to.magnitude; Vector3 pull = to / Mathf.Max(0.01f, dist);
            // The slanted part of the line under water is what the current pushes on.
            float flow = Current.magnitude, depth = Mathf.Max(0, level - p.y), wetLine = dist * Mathf.Clamp01(depth / Mathf.Max(0.1f, RodTip.y - p.y)), push = BottomRig.LineDragN(wetLine, flow, Gear.LineDef);
            if (!input.Cast) dropHeld = false; // the press that let the rig down does not reel it back up
            bool reeling = input.Cast && !dropHeld; reelHeld = reeling ? reelHeld + dt : 0; if (reeling) touched = false; Vector3 v; float aside = new Vector2(to.x, to.z).magnitude; // from a deck the tip stays metres above the lure, so nearness is judged sideways
            if (reeling)
            {
                float speed = WindSpeed(input);
                LineOut = Mathf.Max(0.5f, LineOut - speed * dt);
                Vector3 flat = new Vector3(pull.x, 0, pull.z).normalized;
                // A crankbait dives when pulled. A sinking lure climbs toward the rod.
                float run = -lure.RunDepth * BottomRig.DiveFactor(Gear.LineDef) * Mathf.Clamp01((aside - 1f) / 5f) + level; float vy = lure.Type is LureType.Crankbait or LureType.Fly ? Mathf.Clamp((run - p.y) * 0.9f, -0.8f, 0.6f) : speed * 0.35f * Mathf.Clamp01(pull.y * 2f);
                v = flat * speed + Vector3.up * vy; if (lure.Type is not (LureType.Crankbait or LureType.Fly) && (Gear.ReelDef.Drops || pull.y > 0.6f)) v = pull * speed; // straight up under the rod, a lure comes in as fast as the line does
                TensionN = Mathf.Lerp(TensionN, 1.2f + lure.MassG * 0.012f + 1.5f * lure.Vibration + 0.6f * push + 0.9f * Mathf.Max(0, speed - 1.2f), 1f - Mathf.Exp(-dt * 6f));
            }
            else
            {
                bool weighted = Gear.Weight > 0; float sink = weighted ? BottomRig.SinkSpeed(Gear.RigGrams) : lure.Type == LureType.Crankbait ? 0.12f : lure.Type == LureType.Fly ? -0.05f : BottomRig.SinkSpeed(lure.MassG);
                if (!weighted && lure.Type != LureType.Fly && -p.y > lure.MaxDepth) sink = 0;
                // Too light for the tide: the rig is carried along, and the pull of the line lifts it off the sand.
                float hold = BottomRig.Hold(Gear.RigGrams, wetLine, flow, Gear.LineDef); sink = Mathf.Lerp(sink * hold - 0.9f * flow * (1f - hold) * Mathf.Clamp01((level - p.y) / 8f), sink, hold * hold);
                v = Vector3.down * sink + Current * (1f - (OnBottom ? hold : 0.35f * hold)); if (!touched) LineOut = Mathf.Max(LineOut, dist);
                TensionN = Mathf.Lerp(TensionN, 0.4f + lure.MassG * 0.004f + 0.5f * push, 1f - Mathf.Exp(-dt * 3f));
            }
            if (hop > 0) { hop -= dt; v = pull * 1.9f + Vector3.up * 0.5f; TensionN = Mathf.Max(TensionN, 5f + Gear.RigGrams * 0.02f); } if (tapT > 0.05f) TensionN = Mathf.Max(TensionN, 6f + 5f * Mathf.Sin(tapT * 60f));
            LureVel = Vector3.Lerp(LureVel, v, 1f - Mathf.Exp(-dt * (hop > 0 ? 14f : 5f))); LureSpeed = LureVel.magnitude;
            p += LureVel * dt; if (p.y > level - 0.02f) p.y = level - 0.02f;
            float bed = eco.Bed.HeightAt(p.x, p.z); OnBottom = p.y < bed + 0.35f;
            if (p.y < bed + 0.05f)
            {
                p.y = bed + 0.05f; AddWear(LureSpeed * dt * 0.0006f); if (!touched && !reeling) { touched = true; LineOut = Vector3.Distance(RodTip, p) + 1.2f; }
                if (reeling && rng.Chance(dt * 0.004f)) { AddWear(0.06f); Raise(SessionEvent.Snagged); }
            }
            if (touched && !reeling)
            {
                // The spool is thumbed once the sinker is down. As the boat drifts the tight line drags the rig along the bottom, and a little line is let out to keep it there.
                Vector3 taut = RodTip - p; float reach = taut.magnitude, over = reach - LineOut; if (over > 0) { p += taut / reach * over; TensionN = Mathf.Lerp(TensionN, 2f + Gear.RigGrams * 0.006f + 0.5f * push, 1f - Mathf.Exp(-dt * 4f)); if (p.y < bed + 0.05f) p.y = bed + 0.05f; }
                if (p.y > bed + 0.3f && LineOut < 1.35f * Mathf.Max(1f, RodTip.y - bed)) LineOut += 0.9f * dt;
            }
            float wreck = Wrecks.Distance(Sector, eco.Bed, p);
            if (wreck < 0.08f)
            {
                // Steel is solid: slide along it if there is a way, otherwise rest against it.
                Vector3 slide = new(p.x, old.y, p.z), drop = new(old.x, p.y, old.z); float moved = LureVel.magnitude * dt; p = Wrecks.Distance(Sector, eco.Bed, slide) >= 0.08f ? slide : Wrecks.Distance(Sector, eco.Bed, drop) >= 0.08f ? drop : Wrecks.Distance(Sector, eco.Bed, old) >= 0f ? old : old + Vector3.up * 0.6f * dt;
                AddWear(0.004f * moved + 0.0004f * dt); if (rng.Chance(0.10f * moved + 0.012f * dt)) { LurePos = stuckAt = p; Stuck = true; stuckHold = rng.Range(25f, 190f); LureVel = Vector3.zero; Raise(SessionEvent.Hung); return; }
            }
            LurePos = p; Rub(dt, LureSpeed);
            if (dist < 2.2f || reeling && aside < 1.6f && level - p.y < 0.8f || bed > level - 0.1f) { Set(AnglerState.Idle); LureWet = false; Raise(SessionEvent.Retrieved); }
        }

        /// <summary>Wear next to the hook. A leader takes it for the main line.</summary>
        public void AddWear(float a) { if (Gear.LeaderDef.Line != null) LeaderWear = Mathf.Clamp01(LeaderWear + a * (1.15f - Gear.LeaderDef.Line.AbrasionResistance)); else AddMainWear(a); }
        void AddMainWear(float a) => MainWear = Mathf.Clamp01(MainWear + a * (1.15f - Gear.LineDef.AbrasionResistance));

        /// <summary>Line lying across a wreck saws on the steel, more the faster it runs and the harder it is pulled. Looked at ten times a second.</summary>
        void Rub(float dt, float speed)
        {
            rubTimer += dt; if (Sector != SectorId.JerseyReef || rubTimer < 0.1f) return; float span = rubTimer; rubTimer = 0;
            float len = Vector3.Distance(LurePos, RodTip), bite = span * (0.004f + 0.012f * speed) * (0.4f + 1.6f * Tension);
            for (int i = 1; i <= 12; i++) { float at = Mathf.Min(len, i * 0.75f); if (Wrecks.Distance(Sector, eco.Bed, Vector3.Lerp(LurePos, RodTip, at / Mathf.Max(0.1f, len))) > 0.06f) continue; if (at <= Gear.LeaderDef.Length) AddWear(bite); else AddMainWear(bite); return; }
        }

        /// <summary>Caught on steel. Reeling loads the line, a pump of the rod may shake the hook loose, and too much pull costs the rig.</summary>
        void Hang(float dt, in AnglerInput input)
        {
            LurePos = stuckAt; LureVel = Vector3.zero; LureSpeed = 0; float dist = Vector3.Distance(RodTip, stuckAt); DragSlip = 0;
            if (input.Cast) LineOut = Mathf.Max(0.5f, LineOut - Stats.RetrieveSpeed * 0.35f * dt); float lineK = Stats.BreakN / (Gear.LineDef.StretchPercent * 0.01f * Mathf.Max(3f, dist)), rodK = Mathf.Max(12f, Stats.Stiffness * 3f), stiff = lineK * rodK / (lineK + rodK), t = Mathf.Max(0, stiff * (dist - LineOut));
            if (t > DragN) { float slip = (t - DragN) / stiff; LineOut += slip; DragSlip = slip / dt; t = DragN; }
            TensionN = Mathf.Lerp(TensionN, t, 1f - Mathf.Exp(-dt * 20f)); AddWear(0.0008f * dt * (1f + 4f * Tension));
            if (TensionN > BreakN * SnapTension) { Stuck = false; BrokenRig++; if (LeaderBreakN < MainBreakN) LeaderWear = 0; else MainWear = LeaderWear = 0; Set(AnglerState.Idle); LureWet = false; TensionN = 0; Raise(SessionEvent.RigLost); return; }
            bool pump = input.Strike && !strikeWas; if (TensionN > stuckHold || pump && rng.Chance(0.28f)) { Stuck = false; LurePos = stuckAt + ((RodTip - stuckAt).normalized + Vector3.up).normalized * 0.35f; LineOut = Mathf.Max(LineOut, dist); Raise(SessionEvent.Freed); }
        }

        /// <summary>Called by a striking fish. Returns false when the lure is not free to take.</summary>
        public bool OnFishStrike(Fish f)
        {
            if (State != AnglerState.LureInWater) return false;
            Hooked = f; f.Mode = FishMode.Hooked; f.HookedBy.Add(this); biteQuality = rng.Range(0.75f, 1f); Set(AnglerState.BiteAlert); Raise(SessionEvent.Bite); return true;
        }

        /// <summary>Chance to set the hook: best just after the take, and falling to nothing at the end of the window.</summary>
        public float HookSetChance(float t) { float timing = t < 0.12f ? Mathf.Lerp(0.55f, 1f, t / 0.12f) : Mathf.Lerp(1f, 0.25f, Mathf.InverseLerp(0.55f, StrikeWindow, t)); return Mathf.Clamp01(timing * Mathf.Lerp(0.7f, 1.12f, Stats.HookPower)); }

        void TryHookSet()
        {
            Raise(SessionEvent.Strike);
            if (rng.Chance(HookSetChance(StateTime) * biteQuality + 0.12f)) { Set(AnglerState.HookSet); TensionN = BreakN * 0.3f; SlackTime = 0; overload = 0; }
            else { var f = Hooked; Unhook(); eco.OnThrewHook(f, this); Set(AnglerState.LureInWater); Raise(SessionEvent.MissedStrike); }
        }

        /// <summary>Puts a fish on the hook directly. Used to join a boss fight and by tests.</summary>
        public void ForceHook(Fish f, float lineOut)
        {
            Hooked = f; f.Mode = FishMode.Hooked; if (!f.HookedBy.Contains(this)) f.HookedBy.Add(this);
            LurePos = f.Pos; LineOut = lineOut; LureWet = true; burst = 1; burstTimer = 2; runDir = wantDir = Away(); drive = 0.6f; move = Move.Run; SlackTime = 0; overload = 0; Set(AnglerState.Fighting); Raise(SessionEvent.HookedUp);
        }

        void Fight(float dt, in AnglerInput input)
        {
            var f = Hooked; if (f == null) { Set(AnglerState.LureInWater); return; }
            Vector3 mouth = f.Pos; Vector3 to = RodTip - mouth; float dist = Mathf.Max(0.05f, to.magnitude); Vector3 pull = to / dist;

            // Line and rod act as springs in series.
            float lineK = Stats.BreakN / (Gear.LineDef.StretchPercent * 0.01f * Mathf.Max(3f, LineOut)), rodK = Mathf.Max(12f, Stats.Stiffness * 3f);
            float stiff = lineK * rodK / (lineK + rodK), stretch = dist - LineOut;
            float t = Mathf.Max(0, stiff * stretch);
            // Rod, line and water soak up the bounce. Without this the fish rings on the line like a weight on a spring.
            if (t > 0) t = Mathf.Max(0, t - Vector3.Dot(f.Vel, pull) * 1.1f * Mathf.Sqrt(stiff * f.Kg * 1.25f));
            // The clutch slips above the drag setting, with some friction left at speed.
            float limit = DragN * (1f + 0.1f * (1f - Gear.ReelDef.Smoothness) * Mathf.Sin(StateTime * 40f)); DragSlip = 0;
            if (t > limit) { float slip = (t - limit) / stiff; LineOut += slip; DragSlip = slip / dt; t = limit; }
            if (LineOut > Gear.ReelDef.SpoolCapacity) { LineOut = Gear.ReelDef.SpoolCapacity; t = Mathf.Max(t, stiff * (dist - LineOut)); }
            if (input.Cast && DragSlip < 0.05f) LineOut = Mathf.Max(0.6f, LineOut - Stats.RetrieveSpeed * (input.SlowReel ? 1f : 1.45f) * Mathf.Clamp01(1.08f - t / Mathf.Max(1f, limit)) * dt);
            TensionN = Mathf.Lerp(TensionN, t, 1f - Mathf.Exp(-dt * 30f));

            // Only the first angler on a shared fish drives its muscles, everybody adds their pull.
            if (f.HookedBy.Count == 0 || f.HookedBy[0] == this)
            {
                burstTimer -= dt;
                if (burstTimer <= 0)
                {
                    // Runs, bottom digs and slow head shakes, with rests between them. The more tired the fish, the longer it rests.
                    float fresh = f.Stamina * (1f - 0.7f * f.Lactate); bool rested = move == Move.Rest; Vector3 away = Away(), side = Vector3.Cross(Vector3.up, away) * rng.Range(-1.1f, 1.1f);
                    bool lifted = f.Def.Bottom && f.Pos.y > eco.Bed.HeightAt(f.Pos.x, f.Pos.z) + 5f; /* a flatfish winched off the sand wants back down */ move = !rested && rng.Chance(Mathf.Lerp(0.75f, 0.35f, fresh) * (lifted ? 0.6f : 1f)) ? Move.Rest : rng.Chance(f.Def.Bottom ? 0.35f : 0.25f) ? Move.Shake : f.Def.Bottom && rng.Chance(0.85f) ? Move.Dig : Move.Run;
                    (burst, burstTimer) = move switch { Move.Rest => (rng.Range(0.04f, 0.10f), rng.Range(0.8f, 2.6f) * Mathf.Lerp(1.6f, 0.8f, fresh)), Move.Shake => (rng.Range(0.35f, 0.55f), rng.Range(1.3f, 2.8f)), Move.Dig => (rng.Range(0.8f, 1f), rng.Range(1.8f, 4.2f) * (lifted ? 1.4f : 1f)), _ => (rng.Range(0.7f, 1f), rng.Range(1f, 3.6f) * (0.5f + f.Def.Endurance)) };
                    wantDir = (move == Move.Dig ? away * 0.2f + side * 0.25f + Vector3.down * (lifted ? 2f : 1.3f) : move == Move.Shake ? away * 0.4f + side * 0.2f + Vector3.down * (f.Def.Bottom ? 0.7f : 0.2f) : away * rng.Range(0.2f, 1f) + side + Vector3.down * rng.Range(0f, f.Def.DepthMin > 6 ? 0.8f : 0.3f)).normalized;
                }
                // Muscles build up and let go, they do not switch.
                f.Effort = Mathf.Lerp(f.Effort, burst * Mathf.Lerp(0.35f, 1f, f.Stamina), 1f - Mathf.Exp(-dt * (burst > f.Effort ? 5f : 3f))); drive = Mathf.Lerp(drive, burst, 1f - Mathf.Exp(-dt * 5f)); runDir = Vector3.Slerp(runDir, wantDir, 1f - Mathf.Exp(-dt * 3f)).normalized;
                shake += dt * 6.283f * 1.5f * Mathf.Pow(0.6f / Mathf.Max(0.2f, f.Length), 0.3f); shakeSize = Mathf.Lerp(shakeSize, move == Move.Shake ? 1f : 0f, 1f - Mathf.Exp(-dt * 4f)); f.HeadShake = 26f * shakeSize * Mathf.Sin(shake);
                float power = f.ThrustN * drive * (1f + 0.45f * shakeSize * Mathf.Abs(Mathf.Cos(shake))) * Mathf.Lerp(0.12f, 1f, f.Stamina) * (1f - 0.6f * f.Lactate), total = 0;
                Vector3 force = runDir * power + Current * (BottomRig.LineDragN(dist * 0.5f, Current.magnitude, Gear.LineDef) / Mathf.Max(0.05f, Current.magnitude));
                foreach (var s in f.HookedBy) { Vector3 d = s.RodTip - f.Pos; float m = s == this ? t : s.TensionN; total += m; if (d.sqrMagnitude > 1e-4f) force += d.normalized * m; }
                float area = 0.06f * Mathf.Pow(f.Kg, 2f / 3f) * 0.12f, sp = f.Vel.magnitude;
                Vector3 drag = -f.Vel * (0.5f * 1000f * 0.9f * area * sp + 2f);
                Vector3 vel = f.Vel + (force + drag) / (f.Kg * 1.25f) * dt;
                jumpTimer -= dt;
                if (f.Pos.y > -0.7f && jumpTimer <= 0 && burst > 0.6f && f.Stamina > 0.25f && rng.Chance(f.Def.JumpChance * dt * 2f)) { vel.y += rng.Range(2.2f, 3.8f); jumpTimer = 5; if (rng.Chance(0.08f + (t < BreakN * 0.05f ? 0.35f : 0))) { Lose(SessionEvent.HookThrown); return; } }
                if (f.Pos.y > 0.05f) vel.y -= 9.81f * dt;
                f.Vel = Vector3.ClampMagnitude(vel, 9f); eco.Move(f, dt);
                float work = (0.12f + drive) * (0.35f + 0.65f * Mathf.Clamp01(total / Mathf.Max(1, f.ThrustN)));
                float rate = 0.05f * work / (0.35f + f.Def.Endurance) * Mathf.Clamp(Mathf.Pow(4f / f.Kg, 0.22f), 0.3f, 1.6f) * (f.Def.IsBoss ? 0.55f * f.HookedBy.Count : 1f);
                f.Stamina = Mathf.Clamp01(f.Stamina - rate * dt); f.Lactate = Mathf.Clamp01(f.Lactate + (rate * 0.8f - 0.004f * (1 - burst)) * dt);
            }
            LurePos = f.Pos + Ecosystem.Forward(f) * f.Length * 0.45f;
            if (eco.Bed.HeightAt(f.Pos.x, f.Pos.z) > f.Pos.y - 0.6f) AddWear(0.0025f * dt * (1f + f.Vel.magnitude));
            Rub(dt, f.Vel.magnitude);

            if (TensionN > BreakN * SnapTension) { overload += dt; if (overload > 0.12f) { Snap(); return; } } else overload = Mathf.Max(0, overload - dt * 2f);
            if (TensionN < BreakN * 0.02f) { SlackTime += dt; if (SlackTime > 1.2f && rng.Chance(dt * 0.35f * SlackTime * (1.3f - Gear.LureDef.HookSharpness))) { Lose(SessionEvent.HookThrown); return; } } else SlackTime = Mathf.Max(0, SlackTime - dt * 3f);
            float landing = 1.8f + Gear.RodDef.Length + f.Length;
            bool enough = !f.Def.IsBoss || f.HookedBy.Count >= 3;
            if (enough && dist < landing && f.Stamina < 0.3f) Land();
        }

        void Snap()
        {
            var f = Hooked; if (LeaderBreakN < MainBreakN) LeaderWear = 0; else MainWear = LeaderWear = 0; Unhook(); BrokenRig++;
            Raise(SessionEvent.LineSnapped);
            if (f.HookedBy.Count == 0) LastBounty = eco.OnLineSnapped(f, this, AnglerName);
            Set(AnglerState.Idle); LureWet = false; TensionN = 0;
        }
        public Bounty LastBounty { get; private set; }

        void Lose(SessionEvent why) { var f = Hooked; Unhook(); if (f.HookedBy.Count == 0) eco.OnThrewHook(f, this); Set(AnglerState.LureInWater); TensionN = 0; Raise(why); }

        void Land()
        {
            var f = Hooked;
            foreach (var s in f.HookedBy.ToArray()) if (s != this) { s.Hooked = null; s.Set(AnglerState.Idle); s.LureWet = false; s.TensionN = 0; s.Raise(SessionEvent.Retrieved); }
            f.HookedBy.Clear(); f.HookedBy.Add(this); f.Vel = Vector3.zero; Set(AnglerState.TrophyReveal); LineOut = 0.6f; TensionN = 0; DragSlip = 0; LureWet = false; Raise(SessionEvent.Landed);
        }

        /// <summary>Ends the reveal. Returns the fish, and the bounty paid for it.</summary>
        public Fish Resolve(bool keep, out int bounty)
        {
            bounty = 0; if (State != AnglerState.TrophyReveal || Hooked == null) return null;
            var f = Hooked; Hooked = null; f.HookedBy.Clear();
            if (f.Visitor) { } else if (keep) bounty = eco.Keep(f); else { bounty = eco.ClaimBounty(f); eco.Release(f, this, Butt + new Vector3(RodDir.x, 0, RodDir.z).normalized * 3f); }
            Set(AnglerState.Idle); Raise(keep ? SessionEvent.Kept : SessionEvent.Released); return f;
        }
    }
}
