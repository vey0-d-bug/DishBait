using System; using System.Collections.Generic; using System.Diagnostics; using System.Linq; using System.Net.Http; using System.Net.Http.Headers; using System.Text; using System.Threading; using System.Threading.Tasks; using UnityEngine;
namespace Leviathan.Talk
{
    /// <summary>Talks to llama-server (llama.cpp, MIT), which runs as its own process on this PC. A crash there never touches the game.</summary>
    public sealed class LocalModel : IDisposable
    {
        [Serializable] sealed class Reply { public Choice[] choices; } [Serializable] sealed class Choice { public Message message; } [Serializable] sealed class Message { public string content; }
        readonly HttpClient http; readonly Process proc; public bool Ready { get; private set; }
        public LocalModel(string address, string key) { http = new HttpClient { BaseAddress = new Uri(address), Timeout = Timeout.InfiniteTimeSpan }; http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key); }
        LocalModel(string address, string key, Process p) : this(address, key) { proc = p; }

        /// <summary>Starts the helper. gpuLayers 0 keeps it off the graphics card, 99 puts it all there. It listens on this PC only, with a random key.</summary>
        public static LocalModel Launch(string exe, string model, int port, int gpuLayers, int threads = 4, string logFile = null)
        {
            string key = Guid.NewGuid().ToString("N"); var i = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in new[] { "-m", model, "--host", "127.0.0.1", "--port", port.ToString(), "-c", "2048", "-np", "1", "-t", threads.ToString(), "-ngl", gpuLayers.ToString(), "--cache-ram", "0" }) i.ArgumentList.Add(a);
            i.Environment["LLAMA_API_KEY"] = key; if (logFile != null) i.Environment["LLAMA_ARG_LOG_FILE"] = i.Environment["LLAMA_LOG_FILE"] = logFile;
            // Without these the helper still works on the graphics card, even with no layers there.
            if (gpuLayers == 0) { i.Environment["LLAMA_ARG_DEVICE"] = "none"; i.Environment["GGML_VK_VISIBLE_DEVICES"] = ""; }
            var p = Process.Start(i); try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { } if (!ClosesWithGame.Adopt(p)) { p.Kill(); throw new InvalidOperationException("Windows would not tie the helper to the game"); } return new LocalModel($"http://127.0.0.1:{port}", key, p);
        }
        /// <summary>True once the model has loaded. Call now and then until it is.</summary>
        public async Task<bool> Check() { try { using var c = new CancellationTokenSource(1000); using var r = await http.GetAsync("/health", c.Token).ConfigureAwait(false); return Ready = r.IsSuccessStatusCode; } catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { return Ready = false; } }

        public static string Prompt(Persona who) => $"You are {who.Name}, {who.Voice} You are on the dock of Timberline Marina in a fishing game, talking to a player.\nAnswer in one or two short, complete spoken sentences, in your own voice. Use the facts you are given and make up no others. For any fish, name, place, price, weight or wind speed, write its tag in braces, like {{player}}. Never list tags without a sentence around them.";
        /// <summary>What the player asks, with the moment and the facts. Player-made names are never shown, only their tags.</summary>
        public static string Turn(Topic t, TalkFacts f) => f.Scene(t) + "\nFacts: " + string.Join("; ", f.For(t).Select(k => "{" + k + "} is " + (TalkFacts.PlayerMade(k) ? f.Hint(k) : f.Hint(k) + ", " + f.Value(k)))) + ".\nPlayer: " + Ask(t);
        static string Ask(Topic t) => t switch { Topic.Biting => "What's biting?", Topic.Market => "How are fish prices?", Topic.Bounty => "Any bounties?", Topic.MyCatch => "Did you hear about my last catch?", Topic.Lost => "I had one on the line...", Topic.Weather => "What do you make of the weather?", Topic.Board => "Who's leading the board?", _ => "Hello!" };

        /// <summary>One try: the line with its tags still in it, or null. Must still pass TalkCheck. No forced JSON: with it, Bolt E2B answered in fragments.</summary>
        public async Task<string> Line(Persona who, Topic topic, TalkFacts f, IEnumerable<(Topic topic, string text)> examples, CancellationToken stop)
        {
            var b = new StringBuilder("{\"messages\":[{\"role\":\"system\",\"content\":").Append(Quote(Prompt(who))).Append('}');
            foreach (var (t, text) in examples) b.Append(",{\"role\":\"user\",\"content\":").Append(Quote(Turn(t, f))).Append("},{\"role\":\"assistant\",\"content\":").Append(Quote(text)).Append('}');
            b.Append(",{\"role\":\"user\",\"content\":").Append(Quote(Turn(topic, f))).Append("}],\"max_tokens\":70,\"temperature\":0.9,\"top_p\":0.95,\"cache_prompt\":true,\"chat_template_kwargs\":{\"enable_thinking\":false}}");
            using var c = new StringContent(b.ToString(), Encoding.UTF8, "application/json"); using var r = await http.PostAsync("/v1/chat/completions", c, stop).ConfigureAwait(false); if (!r.IsSuccessStatusCode) { string e = (await r.Content.ReadAsStringAsync().ConfigureAwait(false)).Replace('\n', ' '); throw new HttpRequestException($"HTTP {(int)r.StatusCode} {(e.Length > 200 ? e.Substring(0, 200) : e)}"); }
            var a = JsonUtility.FromJson<Reply>(await r.Content.ReadAsStringAsync().ConfigureAwait(false)); string s = a?.choices is { Length: > 0 } ? a.choices[0].message?.content : null; return string.IsNullOrWhiteSpace(s) ? null : f.Retag(s.Trim().Trim('"', '\u201c', '\u201d').Trim(), topic);
        }
        static string Quote(string s) { var b = new StringBuilder("\""); foreach (char ch in s) b.Append(ch switch { '"' => "\\\"", '\\' => "\\\\", '\n' => "\\n", _ => ch < 32 ? " " : ch.ToString() }); return b.Append('"').ToString(); }
        public void Dispose() { http.Dispose(); if (proc != null) { try { if (!proc.HasExited) proc.Kill(); } catch (InvalidOperationException) { } proc.Dispose(); } }
    }

    public readonly struct Spoken { public readonly string Text, Why; public readonly bool Live; public Spoken(string t, bool live, string why) { Text = t; Live = live; Why = why; } }

    /// <summary>Asks the model, checks what it says, and uses a written line when it is off, late, broken or wrong.</summary>
    public sealed class MarinaTalk
    {
        readonly ScriptedTalk script; public LocalModel Model; public float Patience = 1.5f; public int Tries = 3; readonly SemaphoreSlim one = new(1, 1); readonly Queue<string> recent = new(); /// <summary>Every refused try, with its tags still in it, for the log. Can be called from another thread.</summary>
        public Action<Persona, Topic, string, string> Refused;
        /// <summary>Trouble in a row: an error or an empty reply counts 2, a late one 1, and any real reply clears it.</summary>
        volatile int trouble; public bool Broken => trouble >= 4; public void Mend() => trouble = 0;
        public MarinaTalk(ScriptedTalk s) { script = s; }
        /// <summary>Nobody says the same thing twice in a row, or leans on one pet phrase.</summary>
        string Stale(string line)
        {
            if (recent.Contains(line)) return "said already"; if (line.Contains("old days") && recent.Any(x => x.Contains("old days"))) return "pet phrase";
            string First(string x) { string w = x.TrimStart().Split(' ')[0].TrimEnd(',', '.', '!', '?'); return w.StartsWith("{") || w is "Morning" or "Evening" or "Hey" or "Well" or "I" or "I'm" or "The" or "That" or "That's" or "It" or "It's" or "There" or "There's" or "You" or "Your" ? null : w; }
            string f = First(line); return f != null && recent.Skip(Math.Max(0, recent.Count - 3)).Any(x => First(x) == f) ? "same opening" : null;
        }
        public async Task<Spoken> Say(Persona who, Topic topic, TalkFacts f)
        {
            string why = "model off"; var m = Model;
            if (m != null && !f.Something(topic)) why = "nothing to say"; else if (m != null && m.Ready && one.Wait(0)) try
            {
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(Patience)); for (int k = 0; k < Tries; k++) { List<(Topic, string)> like; lock (script) like = script.Examples(who, topic, f); string line = await m.Line(who, topic, f, like, stop.Token).ConfigureAwait(false); if (line == null) { trouble += 2; why = "empty"; Refused?.Invoke(who, topic, why, ""); break; } trouble = 0; why = TalkCheck.RefuseLive(line, topic, f) ?? Stale(line); if (why == null) { recent.Enqueue(line); if (recent.Count > 12) recent.Dequeue(); return new Spoken(f.Fill(line), true, null); } Refused?.Invoke(who, topic, why, line); }
            }
            catch (OperationCanceledException) { why = "too slow"; trouble++; } catch (Exception e) when (e is HttpRequestException or ArgumentException or System.IO.IOException or ObjectDisposedException) { why = "model error: " + (e.Message.StartsWith("HTTP ") ? e.Message : e.GetType().Name); trouble += 2; }
            finally { one.Release(); }
            else if (m != null) why = m.Ready ? "busy" : "still loading";
            lock (script) return new Spoken(script.Pick(who, topic, f), false, why);
        }
    }
}
