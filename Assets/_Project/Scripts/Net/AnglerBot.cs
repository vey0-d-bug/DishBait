using System.Collections.Generic;
using Leviathan.Core;
using UnityEngine;

namespace Leviathan.Net
{
    /// <summary>
    /// An autonomous angler. It uses the same inputs, session and rules as a player: it picks a spot, casts, works the
    /// lure, reacts to bites with human delay, plays fish on the drag, weighs in at Timberline, and travels between waters.
    /// </summary>
    public sealed class AnglerBot
    {
        enum Plan { GoFish, Fish, Haul, WeighIn, Social }
        static readonly string[] Names = { "VALKYRIE_01", "FINN_TIDE", "RIVER_RUNNER", "NORA_REEL", "OLD_BIRCH", "SKADI", "MOSSBACK", "TIDECALLER", "IRONKEEL", "JUNO_CAST", "PIKE_HOLLOW", "EMBERFLY", "GRETA_FJORD", "SALTWICK", "DRIFTER_9", "LOON_LAKE", "CAPT_ODDA", "WREN", "BRINEHEART", "TROUTWISE" };

        readonly Rng rng; public readonly float Skill; Plan plan; SectorId sector; Vector3 spot; float spotYaw, timer, reelTimer, react; bool reeling, charged, rested; int castsLeft; float aimYaw, power;

        readonly AnglerProfile who; float strikeAt = -1, dragAim; CastPlan plan2;
        AnglerBot(ulong seed, SectorId s) { who = AnglerProfile.Roll(new Rng(seed ^ 0xA5A5)); rng = new Rng(seed); Skill = who.Skill; sector = s; plan = Plan.GoFish; }

        public static void Populate(WorldServer w, int count, ulong seed = 99)
        {
            var rng = new Rng(seed); for (int i = 0; i < count; i++) AddOne(w, i, rng); w.BotGoal = count;
        }

        /// <summary>For measuring: every AI angler fishes the Jersey reef with the drift outfit.</summary>
        public static bool AllOnTheReef;
        public static void AddOne(WorldServer w, int i, Rng rng)
        {
            {
                var s = AllOnTheReef || i % 6 == 5 ? SectorId.JerseyReef : i % 5 == 4 ? SectorId.ChinookRun : i % 3 == 2 ? SectorId.NordicFjord : i % 3 == 1 ? SectorId.TimberlineMarina : SectorId.AlpineLake;
                var prof = new PlayerProfile { Name = Names[i % Names.Length], Xp = 60f * Mathf.Pow(rng.Range(14, 44), 2), Credits = rng.Int(300, 9000), Gear = GearFor(s, rng) };
                prof.OwnedRods = new List<int> { 0, 1, 2, 3, 4 }; prof.OwnedReels = new List<int> { 0, 1, 2, 3, 4 }; prof.OwnedLines = new List<int> { 0, 1, 2, 3 }; prof.OwnedLures = new List<int> { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }; prof.OwnedWeights = new List<int> { 0, 1, 2, 3, 4, 5, 6, 7 }; prof.OwnedLeaders = new List<int> { 0, 1, 2, 3 }; prof.OwnedSoft = new List<int> { 0, 1, 2, 3, 4, 5 }; prof.OwnedNatural = new List<int> { 0, 1, 2, 3 };
                var p = w.Join(prof, s, true); p.Bot = new AnglerBot(rng.Next(), s); p.Party = (ushort)(1 + i / 4); p.Bot.ChooseSpot(w, p); p.Pos = p.Bot.spot;
            }
        }

        static Loadout GearFor(SectorId s, Rng r) => s switch
        {
            SectorId.NordicFjord => new Loadout(3, 3, 3, r.Chance(0.6f) ? 6 : 5, 0, 3),
            SectorId.JerseyReef => Drift(new Loadout(4, 4, 1, r.Chance(0.3f) && !AllOnTheReef ? 7 : 8, r.Int(4, 7), r.Int(1, 3)), r),
            SectorId.ChinookRun => new Loadout(2, 1, 1, r.Chance(0.6f) ? 2 : 0),
            _ => new Loadout(r.Int(0, 2), r.Int(0, 2), r.Int(0, 3), r.Int(0, 5)),
        };

        /// <summary>Some on the reef fish the sold rig, others hang on what they believe in. What they pick is part of who they are; whether a fish wants it is up to the fish.</summary>
        static Loadout Drift(Loadout g, Rng r)
        {
            bool jig = g.Lure == TackleCatalog.Bucktail; if (jig && r.Chance(0.5f) && TackleCatalog.Offered(3, TackleCatalog.Jighead)) g.Lure = TackleCatalog.Jighead; if (!jig && r.Chance(0.4f)) return g;
            int soft = r.Int(1, TackleCatalog.SoftBaits.Length), natural = r.Int(0, TackleCatalog.NaturalBaits.Length); if (TackleCatalog.Offered(6, soft)) { g.Soft = (byte)soft; g.Colour = (byte)r.Int(0, TackleCatalog.BaitColours.Length); } if (TackleCatalog.Offered(8, natural)) g.Natural = (byte)natural; return g;
        }

        void ChooseSpot(WorldServer w, ServerPlayer p)
        {
            var list = WorldLayout.Fishing[(int)sector]; if (list.Length == 0) { spot = p.Pos; spotYaw = rng.Range(0, 360); return; }
            int best = 0; float bestD = -1;
            for (int i = 0; i < list.Length; i++) { float near = 99; foreach (var o in w.Players.Values) if (o != p && o.Sector == sector) near = Mathf.Min(near, Vector3.Distance(o.Bot != null ? o.Bot.spot : o.Pos, list[i].Pos)); near += rng.Range(0, 1f); if (near > bestD) { bestD = near; best = i; } }
            spot = list[best].Pos; spotYaw = list[best].Yaw;
        }

        void Begin(WorldServer w, ServerPlayer p, Plan next)
        {
            plan = next; timer = 0; charged = false;
            switch (next)
            {
                case Plan.GoFish:
                    if (rng.Chance(0.3f) && !AllOnTheReef) sector = (SectorId)rng.Int(0, SectorInfo.Count);
                    if (p.Sector != sector) w.Place(p, sector); w.SetGear(p, GearFor(sector, rng)); ChooseSpot(w, p); castsLeft = rng.Int(4, 12); break;
                case Plan.WeighIn: if (p.Sector != SectorId.TimberlineMarina) w.Place(p, SectorId.TimberlineMarina); spot = WorldLayout.WeighIn.Pos + new Vector3(rng.Range(-1.2f, 1.2f), 0, rng.Range(-0.6f, 0.3f)); spotYaw = WorldLayout.WeighIn.Yaw; timer = rng.Range(8, 16); break;
                case Plan.Social: { if (p.Sector != SectorId.TimberlineMarina) w.Place(p, SectorId.TimberlineMarina); var s = rng.Pick(WorldLayout.Social); spot = s.Pos; spotYaw = s.Yaw; timer = rng.Range(20, 60); break; }
            }
        }

        bool Walk(WorldServer w, ServerPlayer p, float dt)
        {
            if (p.BoatId >= 0) { p.Moving = false; return true; }
            Vector3 d = spot - p.Pos; d.y = 0; if (d.magnitude < 0.12f) { p.Moving = false; p.Pos = spot; p.Yaw = Mathf.MoveTowardsAngle(p.Yaw, spotYaw, 160 * dt); return Mathf.Abs(Mathf.DeltaAngle(p.Yaw, spotYaw)) < 5f; }
            Vector3 step = d.normalized * Mathf.Min(1.5f * dt, d.magnitude); p.Pos = new Vector3(p.Pos.x + step.x, Mathf.MoveTowards(p.Pos.y, spot.y, dt * 2f), p.Pos.z + step.z); p.Moving = true; p.Yaw = Mathf.MoveTowardsAngle(p.Yaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 240 * dt); return false;
        }

        public void Step(WorldServer w, ServerPlayer p, float dt)
        {
            var s = p.Session; var input = new AnglerInput { Aim = Quaternion.Euler(-8, p.Yaw, 0) * Vector3.forward, RodLift = 0.4f, SlowReel = true }; timer -= dt; react -= dt;
            switch (plan)
            {
                case Plan.GoFish: if (Walk(w, p, dt)) { plan = Plan.Fish; timer = rng.Range(0.5f, 4f); aimYaw = spotYaw; } break;
                case Plan.WeighIn: if (Walk(w, p, dt) && timer <= 0) Begin(w, p, rng.Chance(0.5f) ? Plan.Social : Plan.GoFish); break;
                case Plan.Social: if (Walk(w, p, dt) && timer <= 0) Begin(w, p, Plan.GoFish); break;
                case Plan.Fish: Fish(w, p, s, ref input, dt); break;
            }
            p.Input = input;
        }

        void Fish(WorldServer w, ServerPlayer p, FishingSession s, ref AnglerInput input, float dt)
        {
            p.Yaw = Mathf.MoveTowardsAngle(p.Yaw, aimYaw, 90 * dt); input.Aim = Quaternion.Euler(-10, p.Yaw, 0) * Vector3.forward;
            // On the reef, the player's PC runs this angler's rod. Here is only decided how long to stay.
            if (s.Elsewhere && s.State != AnglerState.TrophyReveal) { if (s.State == AnglerState.Idle) { if (!rested) castsLeft--; rested = true; if (castsLeft <= 0) Begin(w, p, rng.Chance(0.3f) ? Plan.Social : Plan.GoFish); } else { rested = false; if (s.State == AnglerState.Fighting) { Vector3 at = s.LurePos - p.Pos; aimYaw = Mathf.Atan2(at.x, at.z) * Mathf.Rad2Deg; } } return; }
            switch (s.State)
            {
                case AnglerState.Idle:
                    if (timer > 0) break; if (w.Relocating(p)) { charged = false; break; }
                    if (castsLeft <= 0) { Begin(w, p, rng.Chance(0.3f) ? Plan.Social : Plan.GoFish); break; }
                    if (!charged)
                    {
                        // Read the bottom, pick a landing point, and miss it by a human amount.
                        plan2 = CastPlanner.Best(w, p, spotYaw, p.BoatId >= 0 ? 180f : 60f, who, rng); aimYaw = plan2.Yaw; power = plan2.Power; charged = true; timer = 1f; break;
                    }
                    if (p.Sector == SectorId.NordicFjord && w.AssistBoss(p)) { charged = false; break; }
                    input.Cast = true; if (s.Gear.ReelDef.Drops) { charged = false; castsLeft--; reelTimer = rng.Range(25f, 70f); reeling = false; } break; // a dropped rig is fished along the bottom for a while
                case AnglerState.ChargingCast: input.Cast = s.Charge < power; if (!input.Cast) { charged = false; castsLeft--; reelTimer = rng.Range(1.5f, 5f); reeling = false; } break;
                case AnglerState.LureInWater:
                    reelTimer -= dt; float want = s.Gear.LureDef.RunDepth;
                    if (reelTimer <= 0) { reeling = !reeling; reelTimer = reeling ? rng.Range(1.8f, 5f) : rng.Range(0.4f, 1.6f); }
                    input.Cast = s.Gear.ReelDef.Drops ? reeling && s.StateTime > 20f : s.LineDepth < want * 0.7f && s.Gear.LureDef.Type is not (LureType.Crankbait or LureType.Fly) && s.StateTime < 60 ? false : reeling; input.RodLift = 0.4f + 0.3f * Mathf.Sin(s.StateTime * 2f); if (w.Relocating(p)) input.Cast = true; if (s.Stuck) { input.Cast = false; input.Strike = rng.Chance(0.03f); }
                    strikeAt = -1; break;
                case AnglerState.BiteAlert: if (strikeAt < 0) strikeAt = who.StrikeDelay(rng); if (s.StateTime > strikeAt) input.Strike = true; break;
                case AnglerState.Fighting:
                    // Let a run go, gain line when the fish rests, and keep the drag under the breaking load.
                    dragAim = who.DragTarget(dragAim, s.DragSlip, s.StateTime, dt, rng); float safe = dragAim * s.BreakN / s.Stats.MaxDragN; input.DragDelta = Mathf.Clamp((safe - s.DragSetting) * 12f, -1, 1);
                    input.Cast = s.DragSlip < 0.1f && s.Tension < Mathf.Lerp(0.93f, 0.8f, Skill); input.RodLift = 0.5f + 0.5f * Mathf.Sin(s.StateTime * 1.4f);
                    Vector3 to = s.LurePos - p.Pos; aimYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg; timer = 0;
                    if (s.StateTime > 900) s.Abort(); break;
                case AnglerState.TrophyReveal:
                    if (timer <= 0) timer = rng.Range(4f, 8f) + 0.01f; else if (timer - dt <= 0 || s.StateTime > 9f) { bool big = s.Hooked.IsTrophy; bool keep = big ? rng.Chance(0.5f) : rng.Chance(0.6f); keep = w.ResolveCatch(p, keep) is { Kept: true }; timer = 2f; if (keep && rng.Chance(big ? 1f : 0.3f)) Begin(w, p, Plan.WeighIn); }
                    break;
            }
        }
    }
}
