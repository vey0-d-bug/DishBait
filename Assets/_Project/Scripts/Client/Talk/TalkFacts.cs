using System; using System.Collections.Generic; using System.Linq; using Leviathan.Core;
namespace Leviathan.Talk
{
    public enum Topic : byte { Hello, Biting, Market, Bounty, MyCatch, Lost, Weather, Board }

    /// <summary>What the client already knows. Filled in from NetClient, so nothing here asks the server for more.</summary>
    public struct TalkInput
    {
        public string Player; public float Hour; public WeatherState Weather; public float Solunar; public FishMarket Market; public double Now;
        public IReadOnlyList<CatchRecord> Feed, Board; public IReadOnlyList<Bounty> Bounties;
        public bool JustLost;   // the player's last fight ended in SessionEvent.LineSnapped or HookThrown
        public SectorId Trip;   // where the player last fished, or is asking about
    }

    /// <summary>True things a character may mention. The game owns every name and number: a speaker only ever writes {key}.</summary>
    public sealed class TalkFacts
    {
        readonly Dictionary<string, (string value, string hint)> facts = new(); readonly HashSet<string> flags = new();
        public IEnumerable<string> Keys => facts.Keys; public bool Has(string k) => facts.ContainsKey(k) || flags.Contains(k);
        public string Value(string k) => facts[k].value; public string Hint(string k) => facts[k].hint; public IEnumerable<string> Flags => flags;
        void Put(string k, string v, string hint) { if (!string.IsNullOrWhiteSpace(v)) facts[k] = (Clean(v), hint); }
        /// <summary>Player-made names are shown as plain text: no braces, markup or line breaks, and a sane length.</summary>
        static string Clean(string s) { var c = s.Where(ch => !char.IsControl(ch) && ch is not ('<' or '>' or '{' or '}')).ToArray(); var t = new string(c).Trim(); return t.Length > 40 ? t.Substring(0, 40) : t; }
        static string Kg(float k) => (k < 10 ? k.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : k.ToString("0", System.Globalization.CultureInfo.InvariantCulture)) + " kg";
        public static string Place(SectorId s) => s switch { SectorId.AlpineLake => "the alpine lake", SectorId.TimberlineMarina => "the marina", SectorId.NordicFjord => "the fjord", SectorId.ChinookRun => "Chinook Run", _ => "the Jersey reef" };

        public static TalkFacts From(in TalkInput i)
        {
            var f = new TalkFacts(); var w = i.Weather; string me = i.Player; var market = i.Market; f.Put("player", me, "the player's name");
            f.flags.Add(i.Hour < 5 || i.Hour >= 21 ? "night" : i.Hour < 11 ? "morning" : i.Hour < 17 ? "afternoon" : "evening");
            if (w.Lightning > 0.2f || w.WindSpeed > 17) f.flags.Add("storm"); if (w.Rain > 0.15f) f.flags.Add("rain"); if (w.Mist > 0.6f) f.flags.Add("mist"); if (w.WindSpeed > 7) f.flags.Add("windy");
            if (w.Rain <= 0.15f && w.Cloud < 0.5f) f.flags.Add("clear"); if (w.Cloud >= 0.7f) f.flags.Add("cloudy"); if (w.AirTemp < 9) f.flags.Add("cold");
            f.flags.Add(i.Solunar > 0.55f ? "bite_good" : i.Solunar < 0.2f ? "bite_slow" : "bite_fair");
            f.Put("wind", $"{Math.Round(w.WindKnots):0} knots", "wind speed"); f.Put("wind_from", Compass(w.WindCompass), "where the wind comes from"); f.Put("air", $"{Math.Round(w.AirTemp):0} degrees", "air temperature");
            if (i.Market != null)
            {
                var sell = Species.All.Where(s => !s.IsBoss).OrderByDescending(s => market.Demand(s.Id)).ToArray(); var hi = sell[0]; var lo = sell[^1];
                if (i.Market.Demand(hi.Id) > 1.05f) { f.Put("high_fish", hi.Name, "fish paying above its usual price"); f.Put("high_price", $"{Math.Round(i.Market.PricePerKg(hi.Id)):0} credits a kilo", "its price"); }
                if (i.Market.Demand(lo.Id) < 0.95f) { f.Put("low_fish", lo.Name, "fish paying below its usual price"); f.Put("low_price", $"{Math.Round(i.Market.PricePerKg(lo.Id)):0} credits a kilo", "its price"); }
            }
            var other = i.Feed?.LastOrDefault(r => r.Angler != me); if (other != null) { f.Put("other_angler", other.Angler, "another angler, who landed the latest catch"); f.Put("other_fish", Species.Get(other.Species).Name, "the fish that angler landed"); f.Put("other_kg", Kg(other.Kg), "its weight"); f.Put("other_place", Place(other.Sector), "where it was caught"); }
            var mine = i.Feed?.LastOrDefault(r => r.Angler == me); if (mine != null) { f.Put("my_fish", Species.Get(mine.Species).Name, "the fish the player landed last"); f.Put("my_kg", Kg(mine.Kg), "its weight"); f.flags.Add(mine.Kept ? "my_kept" : "my_released"); if (mine.Kg >= Species.Get(mine.Species).TrophyKg) f.flags.Add("my_trophy"); }
            var b = i.Bounties?.OrderByDescending(x => x.Reward).FirstOrDefault(); if (b != null) { f.Put("bounty_name", b.FishName, "nickname of a wanted fish"); f.Put("bounty_fish", Species.Get(b.Species).Name, "its species"); f.Put("bounty_reward", $"{b.Reward} credits", "the reward"); f.Put("bounty_place", Place(b.Sector), "where it lives"); f.Put("bounty_lost_by", b.LostBy, "the angler it got away from"); }
            if (i.Board != null && i.Board.Count > 0) { var t = i.Board[0]; f.Put("top_angler", t.Angler, "the angler leading the board"); f.Put("top_fish", Species.Get(t.Species).Name, "the leading fish"); f.Put("top_kg", Kg(t.Kg), "its weight"); if (t.Angler == me) f.flags.Add("i_lead"); }
            if (i.JustLost) f.flags.Add("just_lost");
            // Advice from the species table: depth and habit, the same things a field guide says. No live fish positions.
            var trip = i.Trip == SectorId.TimberlineMarina ? SectorId.AlpineLake : i.Trip; var d = Species.All.Where(s => !s.IsBoss && s.Sectors.Contains(trip)).OrderByDescending(s => s.Bottom).ThenByDescending(s => s.Population).First(); // the reef's fish is the flounder
            f.Put("tip_fish", d.Name, "a common fish at that place"); f.Put("tip_place", Place(trip), "where the player fishes"); f.Put("tip_depth", $"{Math.Round(d.DepthMin):0} to {Math.Round(d.DepthMax):0} metres", "depth it lives at"); f.flags.Add(d.Bottom ? "tip_bottom" : d.LightPreference < 0.3f ? "tip_dark" : "tip_shallow");
            return f;
        }
        static string Compass(string c) => c switch { "N" => "north", "NE" => "northeast", "E" => "east", "SE" => "southeast", "S" => "south", "SW" => "southwest", "W" => "west", _ => "northwest" };

        /// <summary>The keys that matter for a topic, so the model gets a short list.</summary>
        public IEnumerable<string> For(Topic t) { string[] p = t switch { Topic.Biting => new[] { "tip_", "other_" }, Topic.Market => new[] { "high_", "low_" }, Topic.Bounty => new[] { "bounty_" }, Topic.MyCatch => new[] { "my_" }, Topic.Lost => new[] { "tip_" }, Topic.Weather => new[] { "wind", "air" }, Topic.Board => new[] { "top_" }, _ => new[] { "other_", "wind" } }; return facts.Keys.Where(k => k == "player" || p.Any(k.StartsWith)); }
        /// <summary>Puts the real names and numbers in, with a capital wherever a sentence starts with one.</summary>
        public string Fill(string line) => System.Text.RegularExpressions.Regex.Replace(line, @"(^|[.!?]\s+)?\{([a-z_]+)\}", m => { string v = facts[m.Groups[2].Value].value; return m.Groups[1].Success ? m.Groups[1].Value + char.ToUpperInvariant(v[0]) + v.Substring(1) : v; });
        /// <summary>Made up by players, so the model is told only that it is a name.</summary>
        public static bool PlayerMade(string k) => k is "player" or "other_angler" or "bounty_lost_by" or "top_angler" or "bounty_name";
        /// <summary>A model that writes a known value out in full means the tag, so put the tag back.</summary>
        public string Retag(string line, Topic t) { foreach (var k in For(t).Where(k => !PlayerMade(k)).OrderByDescending(k => facts[k].value.Length)) line = System.Text.RegularExpressions.Regex.Replace(line, @"(?<![\w{])" + System.Text.RegularExpressions.Regex.Escape(facts[k].value) + @"(?![\w}])", "{" + k + "}", System.Text.RegularExpressions.RegexOptions.IgnoreCase); return Tidy(line); }

        /// <summary>Repairs the slips a model makes around a tag: a unit or "the" that the value already holds, "the Mara", and a missing comma after the player's name.</summary>
        public string Tidy(string line)
        {
            const System.Text.RegularExpressions.RegexOptions I = System.Text.RegularExpressions.RegexOptions.IgnoreCase;
            foreach (var k in TalkCheck.KeysIn(line).Distinct().Where(facts.ContainsKey).ToArray())
            {
                string tag = "{" + k + "}", v = facts[k].value; var w = v.Split(' ');
                for (int n = 1; n < w.Length; n++) line = System.Text.RegularExpressions.Regex.Replace(line, System.Text.RegularExpressions.Regex.Escape(tag) + @"\s+" + System.Text.RegularExpressions.Regex.Escape(string.Join(" ", w.Skip(n))) + @"\b", tag, I);
                string extra = k.EndsWith("_price") ? "per kilo(gram)?|each kilo|/kg" : k.EndsWith("_kg") ? "kilograms?|kilos?|kg" : k == "air" ? "temperature" : null; if (extra != null) line = System.Text.RegularExpressions.Regex.Replace(line, System.Text.RegularExpressions.Regex.Escape(tag) + @"\s*\b(" + extra + @")\b", tag, I);
                if (k == "wind_from") line = System.Text.RegularExpressions.Regex.Replace(line, @"\b(from|out of)\s+\{wind_from\}", "$1 the {wind_from}", I); if (k == "tip_depth") line = System.Text.RegularExpressions.Regex.Replace(line, @"\bthe\s+\{tip_depth\}", tag, I);
                if (k == "wind") line = System.Text.RegularExpressions.Regex.Replace(line, @"(?<=\w\s)(that|this|those|these)\s+\{wind\}", "$1 wind, {wind}", I).Replace("those wind", "that wind").Replace("these wind", "this wind"); else if (v.StartsWith("the ")) line = System.Text.RegularExpressions.Regex.Replace(line, @"\b(that|this)\s+(the\s+)?" + System.Text.RegularExpressions.Regex.Escape(tag), tag, I);
                if (PlayerMade(k) || v.StartsWith("the ")) line = System.Text.RegularExpressions.Regex.Replace(line, @"\b(the|a|an)\s+" + System.Text.RegularExpressions.Regex.Escape(tag), tag, I);
                else if (k is "wind" or "air" || k.EndsWith("_price") || k == "bounty_reward") line = System.Text.RegularExpressions.Regex.Replace(line, @"\b(a|an)\s+" + System.Text.RegularExpressions.Regex.Escape(tag), tag, I);
            }
            return System.Text.RegularExpressions.Regex.Replace(line, @"(^|[.!?]\s+)\{player\}\s+(?=(I|I'm|I'd|you|you're|bring|get|keep|don't|stay|come|check|watch|the|that|your|what|how|have|try|go)\b)", "$1{player}, ", I);
        }
        /// <summary>True when there is something real to say about a topic. When there isn't, a model invents it, so a written line is used.</summary>
        public bool Something(Topic t) => t switch { Topic.Lost => Has("just_lost"), Topic.Board => Has("top_fish"), Topic.Bounty => Has("bounty_name"), Topic.MyCatch => Has("my_fish"), Topic.Market => Has("high_fish") || Has("low_fish"), _ => true };
        /// <summary>The moment in plain words, for the model.</summary>
        public string Scene(Topic t)
        {
            var b = new List<string>(); b.Add("It is " + (Has("night") ? "night" : Has("morning") ? "morning" : Has("afternoon") ? "afternoon" : "evening") + (Has("storm") ? " in a dangerous storm" : Has("rain") ? " and raining" : Has("mist") ? " and misty" : Has("clear") ? " with a clear sky" : Has("cloudy") ? " and cloudy" : "") + ".");
            if (t == Topic.Biting) { b.Add(Has("bite_good") ? "The fish are feeding well." : Has("bite_slow") ? "The fishing is slow." : "The fishing is fair."); if (Has("tip_fish")) b.Add("{tip_fish} " + (Has("tip_bottom") ? "lie on the bottom." : Has("tip_dark") ? "stay deep, in the dark." : "come up shallow.")); }
            if (t == Topic.MyCatch) b.Add(!Has("my_fish") ? "The player has caught nothing lately." : (Has("my_trophy") ? "The player's fish was a trophy. " : "") + (Has("my_released") ? "The player let the fish go, so it can't be sold." : "The player sold the fish."));
            if (t == Topic.Lost) b.Add(Has("just_lost") ? "The player hooked a fish and it got away. It is gone now, so talk about losing it or about next time." : "The player has not lost a fish."); if (t == Topic.Board && Has("i_lead")) b.Add("The player is leading the board."); if (t == Topic.Bounty && !Has("bounty_name")) b.Add("There are no bounties."); if (t == Topic.Bounty && Has("bounty_name")) b.Add("{bounty_name} is a fish that got away from {bounty_lost_by}. Anyone who catches it gets the reward."); if (t == Topic.Board) b.Add("The board is for players. You are not on it."); return string.Join(" ", b);
        }
    }
}
