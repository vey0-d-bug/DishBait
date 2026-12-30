using System;
using System.Collections.Generic;
using UnityEngine;

namespace Leviathan.Core
{
    public enum FishMode : byte { Cruise, Feed, Investigate, Stalk, Strike, Hooked, Flee, Rest }

    [Serializable]
    public struct FishGenome
    {
        public float Growth, Boldness, Metabolism, Hue, Spots, Vigour;
        public static FishGenome Random(Rng r) => new() { Growth = r.Range(0.7f, 1.3f), Boldness = r.Value, Metabolism = r.Range(0.75f, 1.25f), Hue = r.Range(-1f, 1f), Spots = r.Value, Vigour = r.Range(0.8f, 1.2f) };
        public static FishGenome Cross(in FishGenome a, in FishGenome b, Rng r)
        {
            float M(float x, float y, float lo, float hi) => Mathf.Clamp((r.Chance(0.5f) ? x : y) + r.Gaussian() * 0.04f * (hi - lo), lo, hi);
            return new FishGenome { Growth = M(a.Growth, b.Growth, 0.6f, 1.45f), Boldness = M(a.Boldness, b.Boldness, 0, 1), Metabolism = M(a.Metabolism, b.Metabolism, 0.7f, 1.3f), Hue = M(a.Hue, b.Hue, -1, 1), Spots = M(a.Spots, b.Spots, 0, 1), Vigour = M(a.Vigour, b.Vigour, 0.7f, 1.3f) };
        }
    }

    /// <summary>One bad experience with a lure and the line it was tied to.</summary>
    [Serializable]
    public struct LureMemory { public byte Lure; public byte Line; public float Fear; public double When; }

    public sealed class Fish
    {
        public uint Id; public SpeciesDef Def; public FishGenome Genome;
        public float Kg, AgeYears;
        public Vector3 Pos, Vel;
        public FishMode Mode;
        public float Hunger, Curiosity, Wariness;   // 0..1
        public float Stamina = 1, Lactate;          // 0..1
        public float DepthShift;                    // metres deeper than usual, learned from fear
        public float ModeTimer, TailPhase, Yaw, Pitch;
        /// <summary>On the hook: how hard it works, 0..1, and the swing of a head shake in degrees.</summary>
        public float Effort, HeadShake;
        public Vector3 Goal; public uint TargetSession;
        public readonly List<LureMemory> Memory = new();
        public readonly List<byte> LuresInJaw = new();
        public string Name; public int TimesCaught, TimesEscaped;
        /// <summary>It lives in the reef simulation of a player's PC, not in this ecosystem.</summary>
        public bool Visitor;
        public readonly List<FishingSession> HookedBy = new();
        public float Length => Def.LengthFor(Kg);
        public bool IsTrophy => Kg >= Def.TrophyKg;
        public float ThrustN => Def.Strength * Mathf.Pow(Kg, 2f / 3f) * Genome.Vigour;

        public float FearOf(int lure, int line, double now)
        {
            float f = 0;
            foreach (var m in Memory)
            {
                float fade = Mathf.Exp(-(float)((now - m.When) / (WorldClock.SecondsPerDay * 6)));
                float same = (m.Lure == lure ? 0.75f : 0.12f) + (m.Line == line ? 0.25f : 0.05f);
                f = 1f - (1f - f) * (1f - Mathf.Clamp01(m.Fear * fade * same));
            }
            return f;
        }

        public void Remember(int lure, int line, float fear, double now)
        {
            for (int i = 0; i < Memory.Count; i++)
                if (Memory[i].Lure == lure && Memory[i].Line == line) { Memory[i] = new LureMemory { Lure = (byte)lure, Line = (byte)line, Fear = Mathf.Clamp01(Memory[i].Fear + fear * 0.6f), When = now }; return; }
            if (Memory.Count >= 12) Memory.RemoveAt(0);
            Memory.Add(new LureMemory { Lure = (byte)lure, Line = (byte)line, Fear = Mathf.Clamp01(fear), When = now });
        }
    }

    [Serializable] public sealed class Bounty { public uint FishId; public string FishName; public SpeciesId Species; public float Kg; public int Reward; public string LostBy; public int Escapes; public SectorId Sector; }

    /// <summary>All fish of one sector, and the rules that move and feed them.</summary>
    public sealed class Ecosystem
    {
        public readonly SectorId Sector; public readonly Bathymetry Bed; public readonly Hydrology Water;
        public readonly List<Fish> Fish = new();
        public readonly List<Bounty> Bounties = new();
        public double Now; public float Solunar;
        /// <summary>Animals within this distance of an active lure think at full rate, the others at a quarter.</summary>
        const float ActiveRange = 60f;
        readonly Rng rng; uint nextId; int tick;
        public Vector2 Home = Vector2.zero; public float HomeRadius;

        static readonly string[] Titles = { "Old Scarjaw", "The Grey Duchess", "Ironside", "Moonback", "Widow of the Drop-off", "Copper King", "Silent Tom", "Hollow Eye", "Thunderfin", "The Ferryman" };

        public Ecosystem(SectorId sector, Bathymetry bed, Hydrology water, ulong seed, uint firstId = 1, float populationScale = 1f)
        {
            Sector = sector; Bed = bed; Water = water; rng = new Rng(seed); nextId = firstId; HomeRadius = bed.Size * 0.46f;
            foreach (var def in Species.All)
            {
                if (Array.IndexOf(def.Sectors, sector) < 0) continue;
                int n = def.IsBoss ? 1 : Mathf.Max(1, Mathf.RoundToInt(def.Population * populationScale));
                for (int i = 0; i < n; i++) Spawn(def, FishGenome.Random(rng), -1);
            }
        }

        /// <summary>A fish that was caught in the reef simulation, for the catch screen and the logbook. It is not added to the water here.</summary>
        public static Fish Guest(SpeciesDef def, float kg) { var f = new Fish { Id = uint.MaxValue, Def = def, Genome = default, Kg = kg, Visitor = true }; if (f.IsTrophy) f.Name = Titles[(int)(kg * 1000) % Titles.Length]; return f; }

        public Fish Spawn(SpeciesDef def, FishGenome g, float kg)
        {
            var f = new Fish { Id = nextId++, Def = def, Genome = g };
            if (kg < 0) kg = Mathf.Clamp(def.TypicalKg * Mathf.Exp(rng.Gaussian() * 0.52f) * g.Growth, def.MinKg, def.MaxKg);
            f.Kg = kg; f.AgeYears = Mathf.Clamp(1f + 9f * Mathf.Pow(kg / def.MaxKg, 0.6f), 1, 30);
            f.Hunger = rng.Range(0.2f, 0.8f); f.Curiosity = rng.Range(0.3f, 1f); f.Wariness = Mathf.Clamp01(def.Wariness * Mathf.Lerp(1.25f, 0.75f, g.Boldness) * Mathf.Lerp(0.8f, 1.25f, Mathf.InverseLerp(0, def.TrophyKg, kg)));
            if (f.IsTrophy) f.Name = def.IsBoss ? "The Leviathan" : Titles[(int)(f.Id % (uint)Titles.Length)];
            if (!Bed.TryFindWater(rng, Home, HomeRadius, Mathf.Max(1f, def.DepthMin), out var p) && !Bed.TryFindWater(rng, Home, HomeRadius, 1f, out p)) p = Home;
            f.Pos = new Vector3(p.x, f.Def.Bottom ? -Bed.DepthAt(p.x, p.y) + 0.3f : -Mathf.Min(PreferredDepth(f), Bed.DepthAt(p.x, p.y) * 0.85f), p.y);
            f.Goal = f.Pos; f.Yaw = rng.Range(0, 360); f.TailPhase = rng.Range(0, 6.28f);
            Fish.Add(f); return f;
        }

        /// <summary>Places every fish again inside the home circle.</summary>
        public void Gather() { foreach (var f in Fish) { if (!Bed.TryFindWater(rng, Home, HomeRadius, Mathf.Max(1f, f.Def.DepthMin), out var p) && !Bed.TryFindWater(rng, Home, HomeRadius, 1f, out p)) p = Home; f.Pos = new Vector3(p.x, f.Def.Bottom ? -Bed.DepthAt(p.x, p.y) + 0.3f : -Mathf.Min(PreferredDepth(f), Bed.DepthAt(p.x, p.y) * 0.85f), p.y); f.Goal = f.Pos; } }

        /// <summary>How well a depth suits a fish: temperature, oxygen, light and learned fear.</summary>
        public float Comfort(Fish f, float depth)
        {
            float t = (Water.TemperatureAt(depth) - f.Def.TempOpt) / f.Def.TempWidth;
            float o = Mathf.Clamp01((Water.OxygenAt(depth) - f.Def.MinOxygen + 2f) / 2.5f);
            float l = 1f - Mathf.Abs(Water.LightAt(depth) - f.Def.LightPreference) * 0.6f;
            float outside = Mathf.Max(0, f.Def.DepthMin + f.DepthShift - depth) + Mathf.Max(0, depth - f.Def.DepthMax - f.DepthShift);
            return Mathf.Exp(-t * t * 0.5f) * o * l * Mathf.Exp(-outside * 0.35f);
        }

        public float PreferredDepth(Fish f)
        {
            float best = f.Def.DepthMin, score = -1;
            for (int i = 0; i <= 14; i++) { float d = Mathf.Lerp(f.Def.DepthMin * 0.7f, f.Def.DepthMax + f.DepthShift, i / 14f), s = Comfort(f, d); if (s > score) { score = s; best = d; } }
            return best;
        }

        /// <summary>0..1 readiness to feed, from the environment and the fish's own hunger.</summary>
        public float FeedingDrive(Fish f, float pressureTrend)
        {
            float env = 0.35f + 0.35f * Solunar + 0.35f * Water.Hatch * f.Def.HatchFeeding;
            env += Mathf.Clamp(-pressureTrend * 0.05f, -0.15f, 0.2f); // fish feed before a front, and sulk after it
            env *= Mathf.Lerp(1f, 0.6f, Mathf.Clamp01(Water.Turbidity - 0.4f));
            return Mathf.Clamp01(env * (0.45f + 0.9f * f.Hunger)) * Mathf.Clamp01(Comfort(f, -f.Pos.y) + 0.25f);
        }

        /// <summary>0..1 appeal of a lure to a fish, with fear of known tackle taken off.</summary>
        public float LureAppeal(Fish f, FishingSession s)
        {
            var lure = s.Gear.LureDef;
            float light = Water.LightAt(-s.LurePos.y), murk = Water.Turbidity;
            float seen = lure.Flash * light * (1f - murk) + lure.Vibration * (0.35f + 0.65f * murk);
            float speed = s.LureSpeed, ideal = Mathf.Lerp(0.5f, 1.4f, f.Def.Aggression);
            float motion = Mathf.Exp(-Mathf.Pow((speed - ideal) / 0.9f, 2)) * 0.75f + 0.25f;
            float spook = s.Gear.Visibility * light * (1f - murk) * f.Wariness * 0.6f;
            float size = lure.SizeCm * 0.01f / (f.Length * 0.22f); float fit = Mathf.Exp(-Mathf.Pow(Mathf.Log(Mathf.Max(0.05f, size)), 2) * 0.25f);
            float a = f.Def.LureAffinity[lure.Type] * Mathf.Clamp01(0.35f + seen) * motion * fit - spook;
            if (f.Def.Bottom) a *= s.OnBottom || s.Stir > 0.1f ? 1.25f : 0.12f; // flounder watch the sand, and rarely rise for a rig that floats above it
            a *= 1f + 0.7f * s.Stir;
            return Mathf.Clamp01(a * (1f - f.FearOf(s.Gear.Lure, s.Gear.Line, Now)));
        }

        public void Step(float dt, float pressureTrend, IReadOnlyList<FishingSession> sessions)
        {
            tick++;
            for (int i = Fish.Count - 1; i >= 0; i--)
            {
                var f = Fish[i];
                bool near = f.Mode == FishMode.Hooked;
                if (!near && sessions != null) foreach (var s in sessions) if ((s.LurePos - f.Pos).sqrMagnitude < ActiveRange * ActiveRange) { near = true; break; }
                if (near) Think(f, dt, pressureTrend, sessions);
                else if ((tick + i) % 4 == 0) Think(f, dt * 4, pressureTrend, sessions);
            }
        }

        void Think(Fish f, float dt, float pressureTrend, IReadOnlyList<FishingSession> sessions)
        {
            f.Hunger = Mathf.Clamp01(f.Hunger + dt * 0.0012f * f.Genome.Metabolism);
            f.Curiosity = Mathf.Clamp01(f.Curiosity + dt * 0.004f);
            if (f.Mode != FishMode.Hooked)
            {
                f.Stamina = Mathf.Clamp01(f.Stamina + dt * 0.01f); f.Lactate = Mathf.Clamp01(f.Lactate - dt * 0.004f);
                f.DepthShift = Mathf.Max(0, f.DepthShift - dt * 0.0005f);
            }
            f.ModeTimer -= dt;
            float cruise = 0.35f * Mathf.Pow(f.Length, 0.5f) + 0.12f;
            switch (f.Mode)
            {
                case FishMode.Hooked: return; // the session moves a hooked fish
                case FishMode.Cruise:
                case FishMode.Feed:
                case FishMode.Rest:
                    if (f.ModeTimer <= 0 || (f.Goal - f.Pos).sqrMagnitude < 1f) ChooseGoal(f, pressureTrend);
                    Swim(f, f.Goal, f.Mode == FishMode.Rest ? cruise * 0.3f : cruise, dt);
                    LookForLure(f, dt, pressureTrend, sessions);
                    break;
                case FishMode.Investigate:
                case FishMode.Stalk:
                    {
                        var s = Find(sessions, f.TargetSession);
                        if (s == null || s.State != AnglerState.LureInWater || !s.LureWet) { Leave(f); break; }
                        float dist = Vector3.Distance(f.Pos, s.LurePos), appeal = LureAppeal(f, s) * (0.4f + 0.6f * FeedingDrive(f, pressureTrend));
                        Vector3 behind = s.LurePos - (s.LurePos - f.Pos).normalized * (f.Mode == FishMode.Stalk ? f.Length * 0.8f : 1.6f + f.Length);
                        Swim(f, behind, Mathf.Min(cruise * 2.2f, cruise + dist * 0.5f), dt);
                        if (f.ModeTimer > 0) break;
                        f.ModeTimer = rng.Range(0.5f, 1.1f);
                        if (f.Mode == FishMode.Investigate)
                        {
                            f.Curiosity *= 0.9f;
                            if (appeal < 0.05f) { Leave(f); break; }
                            if (dist < 2.5f + f.Length && rng.Chance(0.35f + appeal)) f.Mode = FishMode.Stalk;
                            else if (rng.Chance(0.12f * f.Wariness)) Leave(f);
                        }
                        else if (dist < 0.7f + f.Length * 1.3f && rng.Chance(Mathf.Clamp01(appeal * 1.3f * Mathf.Lerp(1.2f, 0.65f, f.Wariness)))) { f.Mode = FishMode.Strike; f.ModeTimer = 1.4f; }
                        else if (dist < 1f + f.Length * 1.3f && rng.Chance(0.4f)) s.Tap();
                        else if (rng.Chance(0.16f * f.Wariness)) { f.Remember(s.Gear.Lure, s.Gear.Line, 0.06f, Now); Leave(f); }
                        break;
                    }
                case FishMode.Strike:
                    {
                        var s = Find(sessions, f.TargetSession);
                        if (s == null || !s.LureWet || f.ModeTimer <= 0) { Leave(f); break; }
                        Swim(f, s.LurePos, 2.2f + 2.4f * f.Length, dt, 9f);
                        if (Vector3.Distance(f.Pos + Forward(f) * f.Length * 0.45f, s.LurePos) < 0.35f + f.Length * 0.35f) { if (!s.OnFishStrike(f)) Leave(f); else f.ModeTimer = 2.5f; }
                        break;
                    }
                case FishMode.Flee:
                    Swim(f, f.Goal, 1.6f + 1.6f * f.Length, dt, 6f);
                    if (f.ModeTimer <= 0) { f.Mode = FishMode.Cruise; f.ModeTimer = 0; }
                    break;
            }
        }

        static FishingSession Find(IReadOnlyList<FishingSession> l, uint id) { if (l != null) foreach (var s in l) if (s.Id == id) return s; return null; }
        public static Vector3 Forward(Fish f) => Quaternion.Euler(f.Pitch, f.Yaw, 0) * Vector3.forward;

        void Leave(Fish f) { f.Mode = FishMode.Cruise; f.TargetSession = 0; f.ModeTimer = 0; f.Curiosity *= 0.5f; }

        public void Spook(Fish f, Vector3 from, float seconds)
        {
            f.Mode = FishMode.Flee; f.ModeTimer = seconds; f.TargetSession = 0;
            Vector3 away = f.Pos - from; away.y = 0; if (away.sqrMagnitude < 0.01f) away = Forward(f);
            Vector3 g = f.Pos + away.normalized * (12f + 6f * f.Length); g.y = f.Pos.y - 3f; f.Goal = g;
        }

        void LookForLure(Fish f, float dt, float trend, IReadOnlyList<FishingSession> sessions)
        {
            if (sessions == null) return;
            foreach (var s in sessions)
            {
                if (s.State != AnglerState.LureInWater || !s.LureWet || s.Sector != Sector) continue;
                float vision = (4f + 14f * Water.LightAt(-s.LurePos.y) * (1f - Water.Turbidity) + 8f * s.Gear.LureDef.Vibration) * (f.Def.IsBoss ? 2.5f : 1f);
                if ((s.LurePos - f.Pos).sqrMagnitude > vision * vision) continue;
                float p = LureAppeal(f, s) * (0.25f + FeedingDrive(f, trend)) * (0.4f + 0.6f * f.Curiosity);
                if (!rng.Chance(1f - Mathf.Exp(-p * 0.9f * dt))) continue;
                f.Mode = FishMode.Investigate; f.TargetSession = s.Id; f.ModeTimer = rng.Range(0.8f, 1.8f); return;
            }
        }

        void ChooseGoal(Fish f, float trend)
        {
            float drive = FeedingDrive(f, trend);
            f.Mode = f.Lactate > 0.55f ? FishMode.Rest : rng.Chance(drive) ? FishMode.Feed : FishMode.Cruise;
            f.ModeTimer = rng.Range(6f, 22f);
            float want = PreferredDepth(f);
            if (f.Mode == FishMode.Feed) { f.Hunger = Mathf.Max(0.12f, f.Hunger - 0.02f); want *= Mathf.Lerp(1f, 0.45f, Water.Hatch * f.Def.HatchFeeding); }
            for (int k = 0; k < 10; k++)
            {
                float a = rng.Range(0, Mathf.PI * 2), r = rng.Range(6f, 34f) * Mathf.Pow(f.Length, 0.3f);
                var g = new Vector3(f.Pos.x + Mathf.Cos(a) * r, 0, f.Pos.z + Mathf.Sin(a) * r);
                if ((new Vector2(g.x, g.z) - Home).magnitude > HomeRadius) continue;
                float bed = Bed.DepthAt(g.x, g.z);
                if (bed < Mathf.Max(0.8f, f.Def.DepthMin * 0.8f)) continue;
                g.y = f.Def.Bottom ? -(bed - 0.10f - f.Length * 0.12f) : -Mathf.Clamp(want + rng.Range(-1f, 1f), 0.3f, Mathf.Max(0.35f, bed - 0.25f - f.Length * 0.15f)); f.Goal = g; return;
            }
            f.Goal = new Vector3(Home.x, -want, Home.y);
        }

        void Swim(Fish f, Vector3 goal, float speed, float dt, float agility = 2.2f)
        {
            Vector3 to = goal - f.Pos; float d = to.magnitude;
            Vector3 want = d > 0.02f ? to / d * Mathf.Min(speed, d * 1.6f + 0.05f) : Vector3.zero;
            f.Vel = Vector3.Lerp(f.Vel, want, 1f - Mathf.Exp(-agility * dt));
            Move(f, dt);
        }

        /// <summary>Applies velocity, keeps the fish in water, and turns the body along its path.</summary>
        public void Move(Fish f, float dt)
        {
            f.Pos += f.Vel * dt;
            float bed = Bed.HeightAt(f.Pos.x, f.Pos.z), clear = 0.12f + f.Length * 0.12f;
            if (f.Pos.y < bed + clear) { f.Pos.y = bed + clear; if (f.Vel.y < 0) f.Vel.y = 0; }
            float top = f.Mode == FishMode.Hooked ? 1.2f : -0.12f - f.Length * 0.1f;
            if (f.Pos.y > top) { f.Pos.y = top; if (f.Vel.y > 0) f.Vel.y = 0; }
            if (bed > -0.25f) { Vector3 n = Bed.NormalAt(f.Pos.x, f.Pos.z); n.y = 0; f.Vel += n.normalized * dt * 4f; f.Pos += n.normalized * dt * 1.5f; }
            float half = Bed.Size * 0.49f; f.Pos.x = Mathf.Clamp(f.Pos.x, -half, half); f.Pos.z = Mathf.Clamp(f.Pos.z, -half, half);
            float sp = f.Vel.magnitude;
            if (sp > 0.03f)
            {
                var look = Quaternion.LookRotation(f.Vel / sp).eulerAngles; float k = 1f - Mathf.Exp((f.Mode == FishMode.Hooked ? -2.6f : -5f) * dt);
                f.Yaw = Mathf.LerpAngle(f.Yaw, look.y, k); f.Pitch = Mathf.LerpAngle(f.Pitch, Mathf.Clamp(Mathf.DeltaAngle(0, look.x), -50, 50), k);
            }
            // Swimming free, the tail beats with the speed. On the hook the line does the pulling, so it beats with the fish's own effort: about 3 a second at most for a 60 cm fish, less for a big one.
            f.TailPhase += dt * (f.Mode == FishMode.Hooked ? 6.283f * Mathf.Lerp(0.35f, 3.1f, f.Effort) * Mathf.Pow(0.6f / Mathf.Max(0.2f, f.Length), 0.4f) : 3f + 7f * sp / Mathf.Max(0.2f, f.Length));
            if (f.TailPhase > 628.3f) f.TailPhase -= 628.3f;
        }

        /// <summary>A fish broke the line: it keeps the lure, learns, moves deeper, and trophies get a price on their head.</summary>
        public Bounty OnLineSnapped(Fish f, FishingSession s, string angler)
        {
            f.LuresInJaw.Add(s.Gear.Lure); f.TimesEscaped++;
            f.Remember(s.Gear.Lure, s.Gear.Line, 0.95f, Now);
            f.Wariness = Mathf.Clamp01(f.Wariness + 0.2f); f.DepthShift += Mathf.Max(2f, f.Def.DepthMax * 0.12f);
            Spook(f, s.RodTip, 8f);
            if (!f.IsTrophy) return null;
            var b = Bounties.Find(x => x.FishId == f.Id);
            if (b == null) { b = new Bounty { FishId = f.Id, FishName = f.Name, Species = f.Def.Id, Sector = Sector }; Bounties.Add(b); }
            b.Kg = f.Kg; b.LostBy = angler; b.Escapes = f.TimesEscaped; b.Reward = Mathf.RoundToInt(f.Kg * f.Def.BasePrice * (0.5f + 0.5f * f.TimesEscaped));
            return b;
        }

        public void OnThrewHook(Fish f, FishingSession s) { f.TimesEscaped++; f.Remember(s.Gear.Lure, s.Gear.Line, 0.5f, Now); f.Wariness = Mathf.Clamp01(f.Wariness + 0.08f); Spook(f, s.RodTip, 5f); }

        /// <summary>Takes a landed fish out for good, and pays any bounty. A young one of the same line replaces it.</summary>
        public int Keep(Fish f)
        {
            int reward = ClaimBounty(f); Fish.Remove(f);
            var mates = Fish.FindAll(x => x.Def == f.Def);
            var g = mates.Count > 1 ? FishGenome.Cross(rng.Pick(mates).Genome, rng.Pick(mates).Genome, rng) : FishGenome.Random(rng);
            Spawn(f.Def, g, f.Def.IsBoss ? -1 : Mathf.Lerp(f.Def.MinKg, f.Def.TypicalKg, rng.Range(0.1f, 0.6f)));
            return reward;
        }

        public int ClaimBounty(Fish f) { var b = Bounties.Find(x => x.FishId == f.Id); if (b == null) return 0; Bounties.Remove(b); return b.Reward; }

        public void Release(Fish f, FishingSession s, Vector3 at)
        {
            f.HookedBy.Clear(); f.TimesCaught++; f.Pos = new Vector3(at.x, Mathf.Min(at.y, -0.4f), at.z); f.LuresInJaw.Clear();
            f.Remember(s.Gear.Lure, s.Gear.Line, 0.7f, Now); Spook(f, s.RodTip, 6f); f.Lactate = 0.9f;
        }

        /// <summary>Released and surviving fish go on growing, along a curve that flattens at the species maximum.</summary>
        public void GrowDays(float days)
        {
            foreach (var f in Fish)
            {
                float room = 1f - Mathf.Pow(f.Kg / (f.Def.MaxKg * 1.05f), 1f / 3f);
                f.Kg = Mathf.Min(f.Def.MaxKg, f.Kg * (1f + Mathf.Max(0, room) * 0.012f * days * f.Genome.Growth * (0.6f + 0.6f * (1f - f.Hunger))));
                f.AgeYears += days / 365f;
                if (f.IsTrophy && f.Name == null) f.Name = Titles[(int)(f.Id % (uint)Titles.Length)];
            }
        }

        public Fish Get(uint id) => Fish.Find(x => x.Id == id);

        /// <summary>Fish inside a vertical slice: x runs along the heading, within halfWidth of the plane.</summary>
        public void QuerySonar(Vector3 centre, Vector3 heading, float range, float halfWidth, List<SonarEcho> into)
        {
            into.Clear(); heading.y = 0; heading.Normalize(); Vector3 side = Vector3.Cross(Vector3.up, heading);
            foreach (var f in Fish)
            {
                Vector3 d = f.Pos - centre; float along = Vector3.Dot(d, heading);
                if (Mathf.Abs(along) > range || Mathf.Abs(Vector3.Dot(d, side)) > halfWidth) continue;
                into.Add(new SonarEcho { Along = along, Depth = -f.Pos.y, Length = f.Length, Species = f.Def.Id, FacingRight = Vector3.Dot(f.Vel, heading) >= 0 });
            }
        }
    }

    public struct SonarEcho { public float Along, Depth, Length; public SpeciesId Species; public bool FacingRight; }

    /// <summary>Bed profile and thermocline under a sonar slice.</summary>
    public static class Sonar
    {
        public static void Profile(Bathymetry bed, Vector3 centre, Vector3 heading, float range, float[] depths)
        {
            heading.y = 0; heading.Normalize();
            for (int i = 0; i < depths.Length; i++) { Vector3 p = centre + heading * Mathf.Lerp(-range, range, i / (depths.Length - 1f)); depths[i] = bed.DepthAt(p.x, p.z); }
        }
    }
}
