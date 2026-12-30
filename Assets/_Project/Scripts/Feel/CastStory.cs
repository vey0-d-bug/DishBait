using System;
using System.Collections.Generic;
using System.Globalization;
using Leviathan.Contracts;

namespace Leviathan.Feel
{
    /// <summary>One line of a fish's story, and the record it was read from.</summary>
    public struct StoryStep { public double Time; public string Text; public SenseChannel Sense; public TraceReason Reason; /** Signal over threshold, or below 0 when the record has no threshold. */ public float Share; }

    public sealed class FishStory
    {
        public uint FishId; public string Headline; /** What the player can change. Empty when the record points to nothing they control. */ public string Try = "";
        public readonly List<StoryStep> Steps = new(); public float Closest = float.MaxValue; public int Rank; public double Last;
    }

    /// <summary>
    /// Puts a cast into words. Every sentence comes from one fish record: which sense, which reason, how strong against what that fish needed. What wasn't recorded isn't explained.
    /// </summary>
    public sealed class CastStory
    {
        public string Title, Summary; public readonly List<FishStory> Fish = new();

        public static CastStory Tell(CastRecord c, bool feet)
        {
            var s = new CastStory { Title = c.Over ? "What the fish sensed" : "Practice: what the fish sense now" }; var by = new Dictionary<uint, FishStory>(); var from = new Dictionary<uint, TraceRecord>();
            foreach (var r in c.Traces)
            {
                var t = r.Trace; if (!by.TryGetValue(t.FishId, out var f)) { by[t.FishId] = f = new FishStory { FishId = t.FishId, Rank = -1 }; s.Fish.Add(f); }
                f.Closest = Math.Min(f.Closest, t.DistanceM); f.Last = t.Time; float share = t.Threshold > 1e-9f ? t.Signal / t.Threshold : -1; f.Steps.Add(new StoryStep { Time = t.Time, Sense = t.Sense, Reason = t.Reason, Share = share, Text = f.Steps.Exists(x => x.Reason == TraceReason.Hooked) && Refusal(t.Reason) ? Refused(t) + ", with the hook in" : Step(r, share, feet) }); // the bait is in its mouth now, so its distance says nothing
                // The headline is how far it got, then the last thing that turned it away.
                int rank = Rank(t.Reason); if (rank >= f.Rank) { f.Rank = rank; from[t.FishId] = r; }
            }
            int noticed = 0, took = 0; foreach (var f in s.Fish)
            {
                var r = from[f.FishId]; TraceRecord? end = null; foreach (var x in c.Traces) if (x.Trace.FishId == f.FishId && Refusal(x.Trace.Reason)) end = x; float share = r.Trace.Threshold > 1e-9f ? r.Trace.Signal / r.Trace.Threshold : -1;
                bool aware = f.Rank >= 2 || f.Steps.Exists(x => x.Reason == TraceReason.Detected); if (aware) noticed++; if (f.Rank >= 5) took++;
                string net = f.Rank == 6 && r.Trace.Reason == TraceReason.Hooked ? Netted(c, f.FishId) : ""; f.Headline = f.Rank switch { 6 => r.Trace.Reason == TraceReason.HookThrown ? "Hooked, then lost: the hook came out" : "Hooked" + net, 5 => Held(c, f), 4 when end != null => Refused(end.Value.Trace), 4 => Refused(r.Trace), 3 => $"Came to {Metres(f.Closest, feet)}. No reason for leaving was recorded", 2 => $"{Notice(r.Trace.Sense)} the bait from {Metres(r.Trace.DistanceM, feet)} and stayed where it was", _ => Nearly(r.Trace, share) };
                f.Try = f.Rank == 6 ? "" : Advice(end?.Trace.Reason ?? r.Trace.Reason);
            }
            s.Fish.Sort((a, b) => a.Rank != b.Rank ? b.Rank.CompareTo(a.Rank) : a.Closest.CompareTo(b.Closest));
            string time = c.Seconds >= 60 ? $"{(int)c.Seconds / 60} min {(int)c.Seconds % 60} s" : $"{c.Seconds:0} s"; int nearly = s.Fish.Count - noticed;
            s.Summary = $"Cast {c.Id}, {time} long. " + (s.Fish.Count == 0 ? "No fish noticed your bait." : (noticed == 0 ? "No fish noticed your bait" : $"{noticed} fish noticed your bait") + (took > 0 ? $", {took} took it" : "") + (nearly > 0 ? $", {nearly} came close to noticing" : "") + ".") + (c.Lost > 0 ? $" {c.Lost} records were lost, so this may be incomplete." : ""); return s;
        }

        static int Rank(TraceReason r) => r switch { TraceReason.Hooked => 6, TraceReason.HookThrown => 6, TraceReason.Took => 5, TraceReason.Spat => 5, TraceReason.Approached => 3, TraceReason.Detected => 2, TraceReason.BelowThreshold => 0, TraceReason.Blocked => 0, _ => 4 };
        static bool Refusal(TraceReason r) => (byte)r >= (byte)TraceReason.TooFast;

        /// <summary>What the net's own record says about this fish. Whether it came aboard isn't in it, so that isn't claimed.</summary>
        static string Netted(CastRecord c, uint fish)
        {
            bool ever = false; foreach (var n in c.Net) ever |= n.Fish == fish; if (!ever) return ""; var last = c.Net[^1]; return last.Fish != fish || c.End - last.Time > .3 && c.Over ? ", in the net, and out of it again" : c.Over ? ", and in the net when the cast ended" : ", and in the net";
        }
        /// <summary>A fish that took the bait: how long it held on, if both ends were recorded.</summary>
        static string Held(CastRecord c, FishStory f)
        {
            double took = double.NaN, spat = double.NaN; foreach (var r in c.Traces) if (r.Trace.FishId == f.FishId) { if (r.Trace.Reason == TraceReason.Took) { took = r.Trace.Time; spat = double.NaN; } else if (r.Trace.Reason == TraceReason.Spat) spat = r.Trace.Time; }
            if (double.IsNaN(spat)) return "Took the bait"; if (double.IsNaN(took)) return "Spat the bait out"; string held = $"Held the bait for {N(spat - took, "0.0")} s, then spat it out";
            foreach (var x in c.Felt) if (x.Time >= took - .1 && x.Time <= spat + .1 && x.Kind is CueKind.Bite or CueKind.SlackDrop) return held + (x.Time - took < .15 ? ". You could feel it at once" : $". You could feel it after {N(x.Time - took, "0.0")} s"); return held;
        }
        static string Nearly(in FishDiagnosticTrace t, float share) => t.Reason == TraceReason.Blocked ? "Something stood between this fish and the bait" : share >= 0 ? $"Didn't notice the bait. {Name(t.Sense)} came closest, {Percent(share)} of what this fish needs" : $"Didn't notice the bait by {Name(t.Sense).ToLowerInvariant()}";
        static string Refused(in FishDiagnosticTrace t) => t.Reason switch
        {
            TraceReason.TooFast => "Turned away: the bait moved too fast", TraceReason.TooSlow => "Turned away: the bait moved too slowly", TraceReason.TooLarge => "Turned away: the bait was too large", TraceReason.OffBottom => "Turned away: the bait was too far off the bottom",
            TraceReason.LineSeen => "Turned away: it saw the line", TraceReason.KnownLure => "Turned away: it remembered being hooked on this", TraceReason.WaterTooCold => "Wouldn't feed: the water is too cold for it", TraceReason.WaterTooWarm => "Wouldn't feed: the water is too warm for it", TraceReason.LowOxygen => "Wouldn't feed: too little oxygen in the water",
            TraceReason.NotHungry => "Wasn't hungry", TraceReason.TooFarFromHome => "Turned back: too far from its place", TraceReason.SeenTooOften => "Turned away: it had seen this too often", TraceReason.SettledIn => "Stayed put: it had settled in", TraceReason.TooBright => "Didn't come up: it was too bright", TraceReason.Tired => "Was too tired to chase", TraceReason.SpookedByBoat => "Fled from the boat", TraceReason.SpookedByShadow => "Fled from a shadow", TraceReason.SpookedByNoise => "Fled from a noise", _ => $"Left. Reason {(byte)t.Reason} has no words yet",
        };
        static string Step(in TraceRecord r, float share, bool feet)
        {
            var t = r.Trace; string at = Metres(t.DistanceM, feet), much = share < 0 ? "" : share >= 1 ? $" ({N(share, "0.0")} times its limit)" : $" ({Percent(share)} of its limit)";
            string water = !r.Water.Known ? "" : t.Sense == SenseChannel.Sight ? r.Water.Contrast == 0 ? ". Something solid was in the way" : $". Contrast left: {Percent(r.Water.Contrast)}" : t.Sense == SenseChannel.Smell ? $". Scent: {Percent(r.Water.Scent)} of fresh squid" : "";
            return t.Reason switch { TraceReason.Detected => $"{Notice(t.Sense)} the bait at {at}{(share < 0 ? "" : $" ({N(share, "0.0")} times what it needs)")}{water}", TraceReason.BelowThreshold => $"{Name(t.Sense)} at {at}: {(share >= 0 ? Percent(share) + " of what it needs" : "too weak")}{water}", TraceReason.Blocked => $"{Name(t.Sense)} blocked at {at}", TraceReason.Approached => $"Came closer, now {at}", TraceReason.Took => "Took the bait", TraceReason.Spat => "Spat it out", TraceReason.Hooked => "Hooked", TraceReason.HookThrown => "Threw the hook", _ => $"{Refused(t)}, at {at}{much}{water}" };
        }
        /// <summary>General fishing knowledge about a recorded reason. It never claims that the fish would have bitten.</summary>
        static string Advice(TraceReason r) => r switch
        {
            TraceReason.TooFast => "Try a slower drift or retrieve", TraceReason.TooSlow => "Try moving the bait more", TraceReason.TooLarge => "Try a smaller bait", TraceReason.OffBottom => "Try more sinker or more line out", TraceReason.LineSeen => "Try a thinner or longer leader",
            TraceReason.KnownLure => "Try a different bait", TraceReason.SeenTooOften => "Rest this spot, or try a different bait", TraceReason.TooFarFromHome => "Try a drift closer to the wreck", TraceReason.TooBright => "Try early or late in the day", TraceReason.SpookedByBoat => "Try a longer drift away from the boat", TraceReason.SpookedByShadow => "Try keeping the sun in front of you", TraceReason.SpookedByNoise => "Try less motor and lighter steps", TraceReason.Spat => "Try setting the hook sooner", _ => "",
        };

        public static string Name(SenseChannel s) => s switch { SenseChannel.Sight => "Sight", SenseChannel.LateralLine => "Side line", SenseChannel.Hearing => "Hearing", SenseChannel.Smell => "Smell", SenseChannel.Taste => "Taste", SenseChannel.Touch => "Touch", _ => "No sense named" };
        static string Notice(SenseChannel s) => s switch { SenseChannel.Sight => "Saw", SenseChannel.LateralLine => "Felt the water move from", SenseChannel.Hearing => "Heard", SenseChannel.Smell => "Smelled", SenseChannel.Taste => "Tasted", SenseChannel.Touch => "Touched", _ => "Noticed" };
        public static string Metres(float m, bool feet) => feet ? $"{N(m * 3.28084, m < 3 ? "0.0" : "0")} ft" : $"{N(m, "0.0")} m";
        static string Percent(float share) => share > 0 && share < .01f ? "under 1%" : $"{N(Math.Floor(share * 100 + .0001), "0")}%"; // 99.6% must not read as enough
        static string N(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
    }
}
