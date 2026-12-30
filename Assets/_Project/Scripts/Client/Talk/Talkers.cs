using System; using System.Collections.Generic; using System.Linq; using Leviathan.Core;
namespace Leviathan.Talk
{
    /// <summary>Who is speaking. The id matches the first column of lines.txt.</summary>
    public sealed class Persona
    {
        public readonly string Id, Name, Voice; Persona(string i, string n, string v) { Id = i; Name = n; Voice = v; }
        public static readonly Persona[] All =
        {
            new("guide", "Nell", "the dock guide. Warm, practical, a little bossy. Gives one useful tip and stops."),
            new("skipper", "Gus", "a retired skipper. Dry, brief, unimpressed by everyone. Gives short verdicts on people, boats and weather."),
            new("buyer", "Ida", "the fish buyer. Quick and sharp, always thinking about price."),
            new("mechanic", "Tomas", "the boat mechanic. Cheerful, easily distracted by engines, never fishes well."),
            new("tackle", "June", "runs the tackle bench. Keen, precise, loves talking about line and hooks."),
            new("bench", "Walt", "an old angler who sits on the bench all day. Gentle, slow, tells tiny stories."),
        };
        /// <summary>One persona for each of the 17 marina spots, fixed so people are the same every visit. Sitting people are Walt's kind.</summary>
        public static Persona At(int spot, string pose) => pose == "sit" ? All[5] : pose == "work" ? All[3] : All[new[] { 0, 1, 2, 4 }[spot % 4]];
    }

    /// <summary>The written lines. Always there, needs no model, and is what players hear whenever the model is off, slow or wrong.</summary>
    public sealed class ScriptedTalk
    {
        readonly struct Entry { public readonly string Who, Text; public readonly Topic Topic; public readonly string[] Needs; public Entry(string w, Topic t, string[] n, string x) { Who = w; Topic = t; Needs = n; Text = x; } }
        readonly List<Entry> lines = new(); readonly Queue<string> said = new(); readonly Random rng; public int Count => lines.Count; public IEnumerable<(string who, Topic topic, string[] needs, string text)> Lines => lines.Select(l => (l.Who, l.Topic, l.Needs, l.Text));
        public ScriptedTalk(string file, int seed)
        {
            rng = new Random(seed); int n = 0;
            foreach (var raw in file.Split('\n')) { n++; var s = raw.Trim(); if (s.Length == 0 || s[0] == '#') continue; var c = s.Split('|'); if (c.Length != 4 || !Enum.TryParse<Topic>(c[1].Trim(), out var t)) throw new FormatException($"lines.txt:{n} needs 'who | Topic | conditions | text'"); string text = c[3].Trim(); lines.Add(new Entry(c[0].Trim(), t, c[2].Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Concat(TalkCheck.KeysIn(text)).Distinct().ToArray(), text)); }
        }
        /// <summary>Written lines that are true now, as examples of how this person talks. Two on the topic, then two others.</summary>
        public List<(Topic topic, string text)> Examples(Persona who, Topic topic, TalkFacts f)
        {
            var can = lines.Where(l => (l.Who == who.Id || l.Who == "*") && l.Needs.All(n => n[0] == '!' ? !f.Has(n.Substring(1)) : f.Has(n))).OrderBy(l => l.Who == "*" ? 1 : 0).ThenBy(_ => rng.Next()).ToList();
            return can.Where(l => l.Topic != topic && l.Who != "*").Take(2).Concat(can.Where(l => l.Topic == topic).Take(2).Reverse()).Select(l => (l.Topic, l.Text)).ToList();
        }
        public bool IsWritten(string text) => lines.Any(l => l.Text == text);
        /// <summary>Picks a line whose facts all hold. The character's own lines and the more specific ones come up more often, and recent ones wait.</summary>
        public string Pick(Persona who, Topic topic, TalkFacts f)
        {
            bool Ok(in Entry l, Topic t) { if (l.Topic != t || (l.Who != "*" && l.Who != who.Id)) return false; foreach (var n in l.Needs) if (n[0] == '!' ? f.Has(n.Substring(1)) : !f.Has(n)) return false; return true; }
            var can = new List<Entry>(); foreach (var l in lines) if (Ok(l, topic)) can.Add(l); if (can.Count == 0) foreach (var l in lines) if (Ok(l, Topic.Hello)) can.Add(l);
            var fresh = can.Where(l => !said.Contains(l.Text)).ToList(); if (fresh.Count == 0) fresh = can.OrderBy(l => said.ToList().LastIndexOf(l.Text)).Take(1).ToList();
            float W(Entry l) => (l.Who == "*" ? 1f : 3f) * (1f + 0.5f * l.Needs.Length); float r = (float)rng.NextDouble() * fresh.Sum(W); var pick = fresh[^1]; foreach (var l in fresh) { r -= W(l); if (r <= 0) { pick = l; break; } }
            said.Enqueue(pick.Text); if (said.Count > 40) said.Dequeue(); return f.Fill(pick.Text);
        }
    }
}
