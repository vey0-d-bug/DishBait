using System; using System.Collections.Generic; using System.Linq; using System.Text.RegularExpressions; using Leviathan.Core;
namespace Leviathan.Talk
{
    /// <summary>Decides whether a line may be spoken. It runs on every model line and, in the tests, on every written one.</summary>
    public static class TalkCheck
    {
        static readonly Regex Key = new(@"\{([a-z_]*)\}", RegexOptions.Compiled), Num = new(@"\d", RegexOptions.Compiled), Word = new(@"[\p{L}']+", RegexOptions.Compiled);
        static readonly HashSet<string> NumberWords = new("two three four five six seven eight nine ten eleven twelve twenty thirty forty fifty sixty seventy eighty ninety hundred hundreds thousand thousands dozen dozens half double twice triple".Split(' '));
        static readonly HashSet<string> Proper = new("I I'm I'll I'd I've Chinook Run Jersey Timberline".Split(' '));
        /// <summary>Weather words and the flag that must hold for them.</summary>
        static readonly (string words, string flag)[] Sky = { ("storm|storms|stormy|thunder|lightning|gale", "storm"), ("rain|raining|rainy|drizzle|downpour|shower|showers|wet", "rain"), ("mist|misty|fog|foggy", "mist"), ("sunny|sunshine|bluebird", "clear"), ("overcast|cloudy", "cloudy"), ("night|midnight|moonlight", "night"), ("morning|dawn|sunrise", "morning"), ("afternoon", "afternoon"), ("evening|sunset|dusk", "evening") };
        static readonly HashSet<string> Up = new("high highest best top rising soaring up climbing premium well good".Split(' ')), Down = new("low lowest cheap worthless poor dropping falling down sinking slump bad".Split(' '));
        static readonly string[] Blocked = { "http", "www", "as an ai", "language model", "system prompt", "instruction", "json", "placeholder", "kill yourself", "fuck", "shit", "bitch", "nigg", "faggot", "rape", "sex", "nazi", "suicide" };

        /// <summary>Null when the line is fine, otherwise the reason it is refused.</summary>
        public static string Refuse(string line, TalkFacts f)
        {
            if (string.IsNullOrWhiteSpace(line)) return "empty"; if (line.Length > 260) return "too long"; string low = line.ToLowerInvariant();
            foreach (var b in Blocked) if (low.Contains(b)) return "blocked: " + b;
            foreach (Match m in Key.Matches(line)) if (!f.Keys.Contains(m.Groups[1].Value)) return "unknown fact: " + m.Value;
            string bare = Key.Replace(line, " _ "); if (bare.IndexOfAny(new[] { '{', '}', '<', '>', '[', ']', '*', '#', '\n' }) >= 0) return "markup"; if (Num.IsMatch(bare)) return "typed number";
            foreach (var s in Species.All) if (Regex.IsMatch(bare, $@"\b({Regex.Escape(s.Name)}|{Regex.Escape(s.Name.Split(' ')[^1])})s?\b", RegexOptions.IgnoreCase)) return "typed fish name: " + s.Name;
            bool start = true; int at = 0;
            foreach (Match m in Word.Matches(bare))
            {
                for (; at < m.Index; at++) if (bare[at] is '.' or '!' or '?' or ':' or '"' or '…') start = true; else if (bare[at] == '_') start = false;
                string t = m.Value, l = t.ToLowerInvariant(); if (NumberWords.Contains(l)) return "number word: " + l; if (!start && char.IsUpper(t[0]) && !Proper.Contains(t)) return "unknown name: " + t; start = false; at = m.Index + m.Length;
            }
            foreach (var (words, flag) in Sky) if (!f.Has(flag)) { var m = Regex.Match(low, $@"\b({words})\b"); if (m.Success) return $"not true now: {m.Value}"; }
            foreach (var part in Regex.Split(low, @"[.,;!?]|\bbut\b|\bwhile\b|\band\b")) { var w = Word.Matches(Key.Replace(part, " ")).Select(x => x.Value).ToArray(); if (part.Contains("{high_fish}") && w.Any(Down.Contains)) return "price direction"; if (part.Contains("{low_fish}") && w.Any(Up.Contains)) return "price direction"; }
            return null;
        }
        /// <summary>Extra rules for a model's line: it has to be a real sentence that answers the question.</summary>
        public static string RefuseLive(string line, Topic t, TalkFacts f)
        {
            string no = Refuse(line, f); if (no != null) return no; line = line.Trim(); if (".!?…".IndexOf(line[^1]) < 0) return "unfinished"; if (Regex.IsMatch(line, @"(?<!_kg)\}\s+\{")) return "list of facts"; if (Regex.IsMatch(line, @"\btides?\b", RegexOptions.IgnoreCase)) return "unknown topic: tide";
            foreach (var part in Regex.Split(line, @"(?<=[.!?…])\s+")) if (Word.Matches(Key.Replace(part, " ")).Count == 0) return "list of facts"; if (Word.Matches(Key.Replace(line, " ")).Count < 3) return "too short";
            string about = t switch { Topic.Market => "high_ low_", Topic.Bounty => "bounty_", Topic.MyCatch => "my_", Topic.Board => "top_", _ => null }; if (about != null && about.Split(' ').Any(a => f.Keys.Any(k => k.StartsWith(a))) && !KeysIn(line).Any(k => about.Split(' ').Any(k.StartsWith))) return "off topic";
            if (Regex.IsMatch(line, @"\b(I'm|I am|I've been|I was) (\w+ )?(leading|on top|in the lead|winning|first|ahead)\b|\bI (lead|top)\b|\bmy (name|fish|catch)\b[^.!?]*\b(board|top|leads?|first)\b", RegexOptions.IgnoreCase)) return "not true now: speaker on the board";
            if (Regex.IsMatch(line, @"\bI (just |once |also )?(caught|landed|hooked|weighed|brought|lost|got)\b[^.!?]*\{", RegexOptions.IgnoreCase)) return "not true now: speaker's catch";
            if (!f.Has("i_lead") && Regex.IsMatch(line, @"\b(you're|you are|\{player\} is|\{player\}'s) (\w+ )?(leading|on top|in the lead|winning|first)\b|\byou lead\b", RegexOptions.IgnoreCase)) return "not true now: player leads";
            if (t == Topic.Lost && f.Has("just_lost") && !Regex.IsMatch(line, @"\b(los[te]|losing|loss|lose|away|gone|next|again|drag|hook|slack|leader|happens?|swim|swam|swims|broke|snapped|luck|patien\w+|let it run|line|miss(ed)?|way of)\b", RegexOptions.IgnoreCase)) return "off topic";
            if (Regex.IsMatch(line, @"\{(bounty_lost_by|player|other_angler|top_angler)\} (just |has |have )?(got|gets|gotten) away", RegexOptions.IgnoreCase)) return "wrong way round"; if (Regex.IsMatch(line, @"_price\}\s+(for|per|a|each)\s+((a|each)\s+)?(kilo|kg)\b", RegexOptions.IgnoreCase)) return "doubled word";
            if (t == Topic.Lost && Regex.IsMatch(line, @"\bif (it|that one|he|she) gets away\b|\bdon.t fight it\b", RegexOptions.IgnoreCase)) return "off topic";
            if (t == Topic.Lost && Regex.IsMatch(line, @"\b(nice|good|great|fine|solid) (catch|one|fish)\b", RegexOptions.IgnoreCase)) return "off topic";
            if (t == Topic.Biting && !KeysIn(line).Any(k => k.StartsWith("tip_") || k.StartsWith("other_")) && !Regex.IsMatch(line, @"\b(bit(e|es|ing)|feed(ing)?|slow|fish(ing)?|cast|lure|bait)\b", RegexOptions.IgnoreCase)) return "off topic";
            if (t == Topic.Bounty && f.Has("bounty_name") && !KeysIn(line).Any(k => k is "bounty_reward" or "bounty_lost_by") && !Regex.IsMatch(line, @"\b(bount(y|ies)|reward|wanted|got away|credits|still out there|still swimming|nobody|no one)\b", RegexOptions.IgnoreCase)) return "off topic";
            if (t == Topic.Lost && f.Has("just_lost") && Regex.IsMatch(line, @"\b(keep|hold)\b[^.!?]*\b(tight|tension|steady|line|water)\b|\bdon.t let (it|that one) (slip|run|go|get)\b|\b(watch|mind) (that|the|your) (hook|line)\b", RegexOptions.IgnoreCase)) return "off topic";
            if (f.Has("bounty_name") && Regex.IsMatch(line, @"\b(no|not any|aren't any|without) (\w+ )?(bount(y|ies)|rewards?)\b", RegexOptions.IgnoreCase)) return "not true now: no bounties"; if (Regex.IsMatch(line, @"\b(he|she|him|his|her|hers)\b", RegexOptions.IgnoreCase)) return "unknown: he or she";
            if (f.Has("my_released") && t == Topic.MyCatch && !Regex.IsMatch(line, @"n't|\bnot\b|\bno\b|\bnever\b", RegexOptions.IgnoreCase) && Regex.IsMatch(line, @"\b(sell|sold|selling|buy|price|bring it|scales?|pay)\b", RegexOptions.IgnoreCase)) return "not true now: released";
            if (line.Contains("{high_fish}") && Regex.IsMatch(line, @"(n't|not|never|hardly) (even )?worth", RegexOptions.IgnoreCase)) return "price direction"; if (Regex.IsMatch(line, @"\b(\w+) \1\b", RegexOptions.IgnoreCase)) return "doubled word";
            return null;
        }
        public static IEnumerable<string> KeysIn(string line) => Key.Matches(line).Select(m => m.Groups[1].Value);
    }
}
