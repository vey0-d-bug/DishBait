using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>Commodity prices: each sale pushes a species down, time and noise bring it back.</summary>
    public sealed class FishMarket
    {
        readonly float[] demand = new float[Species.Places]; readonly float[] trend = new float[Species.Places]; readonly Rng rng;
        public FishMarket(ulong seed) { rng = new Rng(seed); for (int i = 0; i < demand.Length; i++) demand[i] = rng.Range(0.9f, 1.15f); }
        public float Demand(SpeciesId s) => demand[(int)s];
        public float Trend(SpeciesId s) => trend[(int)s];
        public void SetDemand(SpeciesId s, float d, float t) { demand[(int)s] = d; trend[(int)s] = t; }
        public float PricePerKg(SpeciesId s) => Species.Get(s).BasePrice * demand[(int)s];
        /// <summary>Bigger fish of a species are worth more per kilo.</summary>
        public int Quote(SpeciesId s, float kg) { var d = Species.Get(s); return Mathf.Max(1, Mathf.RoundToInt(kg * PricePerKg(s) * Mathf.Lerp(0.85f, 1.9f, Mathf.Clamp01(kg / d.TrophyKg)))); }
        public int Sell(SpeciesId s, float kg) { int c = Quote(s, kg); var d = Species.Get(s); demand[(int)s] = Mathf.Max(0.35f, demand[(int)s] * (1f - 0.05f * Mathf.Clamp(kg / d.TypicalKg, 0.1f, 4f))); return c; }
        public void Step(float dt)
        {
            for (int i = 0; i < demand.Length; i++) { float b = demand[i]; demand[i] = Mathf.Clamp(b + (1f - b) * dt * 0.004f + rng.Gaussian() * 0.004f * Mathf.Sqrt(dt), 0.3f, 1.9f); trend[i] = Mathf.Lerp(trend[i], (demand[i] - b) / Mathf.Max(1e-4f, dt), 1f - Mathf.Exp(-dt / 20f)); }
        }
    }

    [Serializable] public sealed class CatchRecord { public string Angler; public SpeciesId Species; public float Kg, LengthM; public SectorId Sector; public double When; public bool Kept; public int Value; public string FishName; }

    [Serializable]
    public sealed class PlayerProfile
    {
        public string Name = "Angler"; public int Credits = 250; public float Xp; public float ConservationRep; public Loadout Gear = Loadout.Starter;
        public List<int> OwnedRods = new() { 0, 1, 4 }, OwnedReels = new() { 0, 4 }, OwnedLines = new() { 0, 1 }, OwnedLures = new() { 0, 1, 2, 3, 8 }, OwnedWeights = new() { 0, 1, 2, 3 }, OwnedLeaders = new() { 0, 1 }, OwnedSoft = new() { 0 }, OwnedNatural = new() { 0 };
        /// <summary>Which of the Outboards hangs on the boat.</summary>
        public byte Engine;
        /// <summary>The angler has switched New Jersey's size and catch limits off. What they keep is counted all the same.</summary>
        public bool NoLimits; public DayBag Today = new();
        static readonly List<int> everyColour = new() { 0, 1, 2, 3 }; public const int Slots = 9;
        public List<CatchRecord> TrophyWall = new(), Logbook = new();
        public int Level => 1 + Mathf.FloorToInt(Mathf.Sqrt(Xp / 60f));

        public List<int> Owned(int slot) => slot switch { 0 => OwnedRods, 1 => OwnedReels, 2 => OwnedLines, 3 => OwnedLures, 4 => OwnedWeights, 5 => OwnedLeaders, 6 => OwnedSoft, 7 => everyColour, _ => OwnedNatural };
        public static int Price(int slot, int i) => slot switch { 0 => TackleCatalog.Rods[i].Price, 1 => TackleCatalog.Reels[i].Price, 2 => TackleCatalog.Lines[i].Price, 3 => TackleCatalog.Lures[i].Price, 4 => TackleCatalog.Weights[i].Price, 5 => TackleCatalog.Leaders[i].Price, 6 => TackleCatalog.SoftBaits[i].Price, 7 => 0, _ => TackleCatalog.NaturalBaits[i].Price };
        public static int CountOf(int slot) => slot switch { 0 => TackleCatalog.Rods.Length, 1 => TackleCatalog.Reels.Length, 2 => TackleCatalog.Lines.Length, 3 => TackleCatalog.Lures.Length, 4 => TackleCatalog.Weights.Length, 5 => TackleCatalog.Leaders.Length, 6 => TackleCatalog.SoftBaits.Length, 7 => TackleCatalog.BaitColours.Length, _ => TackleCatalog.NaturalBaits.Length };
        public Loadout InlandGear = Loadout.Starter;
        /// <summary>The Jersey boat lends its drift outfit: it is in hand on arrival, and your own rod is back when you leave.</summary>
        public void Arrive(SectorId s)
        {
            var d = Loadout.FlukeDrift; bool drift = Gear.Rod == d.Rod; if (s == SectorId.JerseyReef) { void Lend(System.Collections.Generic.List<int> l, int i) { if (!l.Contains(i)) l.Add(i); } Lend(OwnedRods, d.Rod); Lend(OwnedReels, d.Reel); Lend(OwnedLines, d.Line); Lend(OwnedLures, d.Lure); Lend(OwnedWeights, d.Weight); Lend(OwnedLeaders, d.Leader); Lend(OwnedLures, TackleCatalog.Bucktail); if (TackleCatalog.Offered(3, TackleCatalog.Jighead)) Lend(OwnedLures, TackleCatalog.Jighead); Lend(OwnedWeights, 7); if (TackleCatalog.Offered(6, 2)) Lend(OwnedSoft, 2); if (TackleCatalog.Offered(8, 1)) Lend(OwnedNatural, 1); /* the mate's bucket: a jig of each kind, a 3 oz lead, a pack of mullets and squid */ if (!drift) { InlandGear = Gear; Gear = d; } }
            else if (drift) Gear = Owns(InlandGear) && InlandGear.Rod != d.Rod ? InlandGear : Loadout.Starter;
        }
        public bool Owns(Loadout g) => g.Valid && OwnedRods.Contains(g.Rod) && OwnedReels.Contains(g.Reel) && OwnedLines.Contains(g.Line) && OwnedLures.Contains(g.Lure) && OwnedWeights.Contains(g.Weight) && OwnedLeaders.Contains(g.Leader) && OwnedSoft.Contains(g.Soft) && everyColour.Contains(g.Colour) && OwnedNatural.Contains(g.Natural);
        public bool Buy(int slot, int i)
        {
            if (slot < 0 || slot >= Slots || i < 0 || i >= CountOf(slot) || !TackleCatalog.Offered(slot, i) || Owned(slot).Contains(i) || Credits < Price(slot, i)) return false;
            Credits -= Price(slot, i); Owned(slot).Add(i); return true;
        }

        /// <summary>May this angler keep the fish? Limits hold on the Jersey reef only, and not for those who switched them off.</summary>
        public CatchVerdict Judge(SpeciesId s, float metres, SectorId sector, double now) => NoLimits || sector != SectorId.JerseyReef ? CatchVerdict.Keep : JerseyLimits.Judge(s, metres, Today.Count(s, WorldClock.DayOf(now)));

        /// <summary>Books a landed fish. Keeping sells it, or hangs a trophy on the wall. Releasing earns reputation.</summary>
        public CatchRecord Book(Fish f, SectorId sector, bool keep, int bounty, FishMarket market, double now)
        {
            var r = new CatchRecord { Angler = Name, Species = f.Def.Id, Kg = f.Kg, LengthM = f.Length, Sector = sector, When = now, Kept = keep, FishName = f.Name };
            Xp += 8f + 30f * f.Kg / f.Def.TypicalKg;
            if (keep) { if (sector == SectorId.JerseyReef) Today.Add(f.Def.Id, WorldClock.DayOf(now)); r.Value = market.Sell(f.Def.Id, f.Kg); if (f.IsTrophy) TrophyWall.Add(r); }
            else { ConservationRep += 1f + 4f * Mathf.Clamp(f.Kg / f.Def.TrophyKg, 0, 3); Xp += 10f; }
            Credits += r.Value + bounty; Logbook.Add(r); if (Logbook.Count > 200) Logbook.RemoveAt(0); return r;
        }

        /// <summary>Reads progress that came over the network. Whatever makes no sense is dropped or brought into range.</summary>
        public static PlayerProfile FromGuest(string json)
        {
            PlayerProfile p = null; try { if (!string.IsNullOrEmpty(json)) p = JsonUtility.FromJson<PlayerProfile>(json); } catch (ArgumentException) { } p ??= new PlayerProfile(); var fresh = new PlayerProfile();
            p.Name ??= "Angler"; p.Credits = Mathf.Clamp(p.Credits, 0, 100000000); if (!(p.Xp >= 0 && p.Xp < 1e9f)) p.Xp = 0; if (!(p.ConservationRep >= 0 && p.ConservationRep < 1e9f)) p.ConservationRep = 0; p.Logbook ??= new(); p.TrophyWall ??= new();
            p.OwnedRods ??= new(); p.OwnedReels ??= new(); p.OwnedLines ??= new(); p.OwnedLures ??= new(); p.OwnedWeights ??= new(); p.OwnedLeaders ??= new(); p.OwnedSoft ??= new(); p.OwnedNatural ??= new();
            for (int s = 0; s < Slots; s++) { if (s == 7) continue; int k = s, n = CountOf(s); var l = p.Owned(s); l.RemoveAll(i => i < 0 || i >= n); foreach (int i in fresh.Owned(k)) if (!l.Contains(i)) l.Add(i); }
            if (!p.Owns(p.InlandGear)) p.InlandGear = Loadout.Starter; if (!p.Owns(p.Gear)) p.Gear = p.InlandGear; p.Engine = Outboards.Clean(p.Engine); if (p.Today?.Kept == null || p.Today.Kept.Count > 500) p.Today = new(); return p;
        }

        public void Save(string path) { Directory.CreateDirectory(Path.GetDirectoryName(path)); string tmp = path + ".tmp"; File.WriteAllText(tmp, JsonUtility.ToJson(this, true)); if (File.Exists(path)) File.Replace(tmp, path, path + ".bak"); else File.Move(tmp, path); }
        public static PlayerProfile Load(string path) { try { if (File.Exists(path)) { var p = JsonUtility.FromJson<PlayerProfile>(File.ReadAllText(path)); if (p != null && p.Gear.Valid) { p.Engine = Outboards.Clean(p.Engine); p.Today = new(); /* the clock starts at day 0 with every launch */ return p; } } } catch (Exception e) when (e is IOException or ArgumentException) { Debug.LogWarning($"Save {path} could not be read: {e.Message}"); } return null; }
    }

    /// <summary>Heaviest catches weighed in at Timberline Marina.</summary>
    public sealed class Leaderboard
    {
        public readonly List<CatchRecord> Top = new(); public const int Size = 10;
        /// <summary>Returns the rank from 1, or 0 when the catch is not on the board.</summary>
        public int Submit(CatchRecord r) { int i = Top.FindIndex(x => Score(r) > Score(x)); if (i < 0) i = Top.Count; if (i >= Size) return 0; Top.Insert(i, r); if (Top.Count > Size) Top.RemoveAt(Size); return i + 1; }
        /// <summary>Weight against the species' trophy weight, so that a big grayling can beat an average cod.</summary>
        public static float Score(CatchRecord r) => r.Kg / Species.Get(r.Species).TrophyKg;
    }
}
