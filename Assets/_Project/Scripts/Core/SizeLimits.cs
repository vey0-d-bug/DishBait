using System;
using System.Collections.Generic;
using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>
    /// Reads a fish on the ruler: from the snout to the tip of the tail, down to the last full eighth of an inch. It knows nothing of screens or of rules, so a weigh-in can use it as it is.
    /// </summary>
    public static class FishRuler
    {
        public const float Inch = .0254f;
        /// <summary>Full eighths of an inch. The hundredth of an eighth on top keeps a fish of exactly 18 inches from losing one to rounding.</summary>
        public static int Eighths(float metres) => Mathf.Max(0, Mathf.FloorToInt(metres / Inch * 8 + .01f));
        public static float Inches(float metres) => Eighths(metres) / 8f;
        /// <summary>As on a tape: 18 in, 12 1/2 in, 15 3/8 in.</summary>
        public static string Text(float metres) => Say(Eighths(metres));
        public static string TextOfInches(float inches) => Say(Mathf.RoundToInt(inches * 8));
        static string Say(int eighths) { int whole = eighths / 8, part = eighths % 8, of = 8; while (part > 0 && part % 2 == 0) { part /= 2; of /= 2; } return part == 0 ? $"{whole} in" : whole == 0 ? $"{part}/{of} in" : $"{whole} {part}/{of} in"; }
    }

    public enum CatchVerdict : byte { Keep, Short, BagFull, Closed }

    /// <summary>What was kept on one day of the game's clock.</summary>
    [Serializable] public sealed class DayBag
    {
        public int Day; public List<int> Kept = new();
        public int Count(SpeciesId s, int day) { int n = 0; if (day == Day) foreach (int k in Kept) if (k == (int)s) n++; return n; }
        public void Add(SpeciesId s, int day) { if (day != Day) { Day = day; Kept.Clear(); } Kept.Add((int)s); }
    }

    /// <summary>
    /// New Jersey's limits for anglers in 2026, for the fish of the reef. Read on 2026-12-31 in "2026 New Jersey Recreational Fishing Seasons, Minimum Size and Possession Limits", updated October 5, 2026:
    /// https://www.eregulations.com/newjersey/fishing/saltwater/state-size-possession-limits. Smooth dogfish: the page /sharks next to it, updated May 11, 2026. Skates are on neither page, so they have no limit.
    /// The special rules for Delaware Bay, for the shore of Island Beach State Park and for party boats are left out: the reef is none of these.
    /// </summary>
    public static class JerseyLimits
    {
        public const string Source = "New Jersey, 2026 season, read December 31, 2026";
        /// <summary>The game's clock counts days but has no date. June 15 stands for all of them, a day on which everything on the reef is open.</summary>
        public const int GameDate = 615;
        /// <summary>From and To are month * 100 + day, both included.</summary>
        public readonly struct Season { public readonly int From, To, Bag; public Season(int from, int to, int bag) { From = from; To = to; Bag = bag; } }
        public sealed class Rule { public SpeciesId Species; /** 0 where any size may be kept. */ public float MinInches; /** Empty where any number may be kept all year. */ public Season[] Seasons = Array.Empty<Season>(); }
        public static readonly Rule[] Rules =
        {
            new() { Species = SpeciesId.SummerFlounder, MinInches = 18, Seasons = new Season[] { new(504, 925, 3) } },
            new() { Species = SpeciesId.BlackSeaBass, MinInches = 12.5f, Seasons = new Season[] { new(515, 621, 10), new(622, 922, 1), new(923, 1031, 10), new(1101, 1231, 15) } },
            new() { Species = SpeciesId.Bluefish, Seasons = new Season[] { new(101, 1231, 5) } },
            new() { Species = SpeciesId.SmoothDogfish },
            new() { Species = SpeciesId.ClearnoseSkate },
        };
        public static Rule For(SpeciesId s) => Array.Find(Rules, r => r.Species == s);
        /// <summary>How many of a kind may be kept on a date. 0 out of season, int.MaxValue without a limit.</summary>
        public static int Bag(Rule r, int date = GameDate) { if (r.Seasons.Length == 0) return int.MaxValue; foreach (var s in r.Seasons) if (date >= s.From && date <= s.To) return s.Bag; return 0; }

        /// <summary>May this fish be kept, by an angler who already has that many of its kind today?</summary>
        public static CatchVerdict Judge(SpeciesId s, float metres, int had, int date = GameDate)
        {
            var r = For(s); if (r == null) return CatchVerdict.Keep; int bag = Bag(r, date); if (bag == 0) return CatchVerdict.Closed;
            return FishRuler.Inches(metres) < r.MinInches ? CatchVerdict.Short : had >= bag ? CatchVerdict.BagFull : CatchVerdict.Keep;
        }

        /// <summary>One sentence for the angler, or null when the fish may be kept.</summary>
        public static string Why(CatchVerdict v, SpeciesId s, float metres)
        {
            if (v == CatchVerdict.Keep) return null; string name = Species.Get(s).Name.ToLowerInvariant(); var r = For(s);
            return v switch { CatchVerdict.Short => $"Too short: {FishRuler.Text(metres)}. A {name} must be {FishRuler.TextOfInches(r.MinInches)}.", CatchVerdict.BagFull => $"You already kept {Bag(r)} {name} today, and that's the limit.", _ => $"The season for {name} is closed." };
        }
    }
}
