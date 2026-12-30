using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Leviathan.Core;
using Leviathan.Talk;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Leviathan.Client
{
    /// <summary>
    /// Talking to the people at the marina. Answers come from a small language model in a helper program when one is there, and from written lines
    /// otherwise. The model never sees or writes a real name or number: TalkCheck decides what may be said, and the game fills in the facts.
    /// </summary>
    public sealed class TalkHost : MonoBehaviour
    {
        const string Setting = "talk.live"; const int FreeCardMb = 4096; public const float Reach = 3f;
        App app; MarinaTalk talk; LocalModel model; bool starting, tried, justLost, busy; int visit, failures; float pollT; SectorId trip = SectorId.JerseyReef; string log; Townsfolk.Resident near;
        /// <summary>Where the model runs. The graphics card answers faster, the processor leaves the frame rate alone.</summary>
        public static bool OnCard { get => PlayerPrefs.GetInt("talk.card", 1) == 1; set => PlayerPrefs.SetInt("talk.card", value ? 1 : 0); }
        /// <summary>For the test: what to talk about instead of the real world.</summary>
        public Func<TalkInput, TalkInput> Pretend;
        public static bool Live { get => PlayerPrefs.GetInt(Setting, 1) == 1; set => PlayerPrefs.SetInt(Setting, value ? 1 : 0); }
        public Townsfolk.Resident Near => near; public bool Ready => model != null && model.Ready; public bool Busy => busy; /// <summary>How often the helper stopped answering on this visit.</summary>
        public int Failures => failures; public Spoken Last { get; private set; } public string Why { get; private set; } = "not started";

        public void Init(App a)
        {
            app = a; string p = Path.Combine(Application.streamingAssetsPath, "Talk", "lines.txt"); if (!File.Exists(p)) { Debug.LogWarning("[LVN] marina talk: no written lines, so nobody talks"); enabled = false; return; }
            talk = new MarinaTalk(new ScriptedTalk(File.ReadAllText(p), Environment.TickCount)); talk.Refused = (who, t, why, line) => Write($"refused          {who.Name,-5} {t,-8} [{why}] {line}"); log = Path.Combine(Application.persistentDataPath, "marina_talk.log");
        }

        /// <summary>The app passes these on, because the connection changes when friends' games merge.</summary>
        public void OnEvent(uint id, SessionEvent e) { if (app == null || id != app.Net.Id) return; if (e is SessionEvent.LineSnapped or SessionEvent.HookThrown) justLost = true; else if (e == SessionEvent.Landed) justLost = false; }

        void Update()
        {
            if (app == null || app.Net == null || !app.Net.Ready) return; var s = app.Net.World.Sector; bool here = s == SectorId.TimberlineMarina && !app.Loading; if (s != SectorId.TimberlineMarina) trip = s;
            if (here && Live && app.Shots == null) { if (!starting && !tried && model == null) StartModel(); } else if (s != SectorId.TimberlineMarina || !Live) { StopModel(); tried = false; failures = 0; }
            // A helper that has stopped answering is started once more, on the processor. If that fails too, the written lines do the rest of the visit.
            if (model != null && talk.Broken && !busy) { StopModel(); Why = "the helper stopped answering"; Debug.LogWarning("[LVN] marina talk: " + Why + (failures == 0 ? ", starting it again on the processor" : ", using the written lines")); tried = failures++ > 0; }
            if (model != null && !model.Ready && (pollT -= Time.unscaledDeltaTime) < 0) { pollT = .5f; _ = Poll(model); }
            near = here && app.Net.Self.State == AnglerState.Idle && !app.InBench && Townsfolk.Instance != null ? Townsfolk.Instance.Closest(app.Player.Pos, app.Player.Flat, Reach) : null; app.Hud.TalkHint(near != null && !app.Hud.ModalOpen ? Persona.At(near.Index, near.Pose).Name : null);
            if (app.Player.Controls.Talk) { if (app.Hud.TalkOpen) Close(); else if (near != null && !app.Hud.ModalOpen) Open(); } if (app.Hud.TalkOpen && !here) Close();
        }

        Townsfolk.Resident with; Persona who;
        void Open() { with = near; who = Persona.At(with.Index, with.Pose); with.Facing = app.Player.Pos; app.Hud.ShowTalk(who.Name, t => _ = Ask(t), justLost); _ = Ask(Topic.Hello); }
        public void Close() { if (with != null) with.Facing = null; with = null; app.Hud.HideTalk(); }

        /// <summary>One question and its answer. Resumes on the main thread.</summary>
        public async Task Ask(Topic topic)
        {
            if (busy || who == null) return; busy = true; var speaker = who; var w = app.Net.World; var clock = Stopwatch.StartNew();
            try
            {
                var about = new TalkInput { Player = app.Net.Name, Hour = (float)(w.ClockSeconds % 86400 / 3600), Weather = w.Weather, Solunar = w.Solunar, Market = app.Net.Market, Now = w.ClockSeconds, Feed = app.Net.Feed.ToArray(), Board = app.Net.Board.ToArray(), Bounties = app.Net.Bounties.ToArray(), JustLost = justLost, Trip = trip }; if (Pretend != null) about = Pretend(about); var f = TalkFacts.From(about);
                var said = await talk.Say(speaker, topic, f); if (this == null) return; Last = said; Write($"{(said.Live ? "live   " : "written")} {clock.ElapsedMilliseconds,5} ms  {speaker.Name,-5} {topic,-8} {(said.Why != null ? "[" + said.Why + "] " : "")}{said.Text}"); if (app.Hud.TalkOpen && who == speaker) app.Hud.TalkSays(speaker.Name, said.Text);
            }
            catch (Exception e) { Debug.LogException(e); }
            finally { busy = false; }
        }

        void Write(string s) { lock (talk) try { File.AppendAllText(log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {s}\n"); } catch (IOException) { } }

        // ---- The helper program.
        static string Folder() => new[] { Environment.GetEnvironmentVariable("LEVIATHAN_TALK"), Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Talk"), @"C:\dev\leviathan-talk" }.FirstOrDefault(d => !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, "llama", "llama-server.exe")) && File.Exists(Path.Combine(d, "models", ModelFile)));
        const string ModelFile = "Nemotron-3.5-Bolt-E2B-Q4_K_M.gguf";

        async void StartModel()
        {
            starting = tried = true; int mine = ++visit; bool card = OnCard && failures == 0; talk.Mend(); string helperLog = Path.Combine(Path.GetDirectoryName(log), card ? "marina_helper_card.log" : "marina_helper_processor.log"); talk.Patience = card ? 1.5f : 2.5f; string dir = Folder(); if (dir == null) { starting = false; Why = "no model on this PC"; Debug.Log("[LVN] marina talk: " + Why + ", using the written lines"); return; }
            var (m, why) = await Task.Run(() =>
            {
                try
                {
                    int free = card ? CardFree() : FreeCardMb; if (free < FreeCardMb) return ((LocalModel)null, $"{free} MB of graphics memory free, {FreeCardMb} needed"); var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
                    return (LocalModel.Launch(Path.Combine(dir, "llama", "llama-server.exe"), Path.Combine(dir, "models", ModelFile), port, card ? 99 : 0, 4, helperLog), (string)null);
                }
                catch (Exception e) { return (null, e.GetType().Name + ": " + e.Message); }
            });
            starting = false; if (m == null) { Why = why; Debug.Log("[LVN] marina talk: " + why + ", using the written lines"); return; }
            if (this == null || mine != visit) { m.Dispose(); return; } model = m; talk.Model = m; Why = "loading";
        }
        async Task Poll(LocalModel m) { if (await m.Check() && m == model && Why != "ready") { Why = "ready"; Debug.Log("[LVN] marina talk: the live model is ready"); } }
        void StopModel() { visit++; if (model == null) return; talk.Model = null; model.Dispose(); model = null; Why = "stopped"; }

        /// <summary>Free graphics memory in MB, from the driver's own tool. Zero when there is no NVIDIA card.</summary>
        static int CardFree()
        {
            try { using var p = Process.Start(new ProcessStartInfo("nvidia-smi", "--query-gpu=memory.free --format=csv,noheader,nounits") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }); string s = p.StandardOutput.ReadToEnd(); p.WaitForExit(3000); return int.TryParse(s.Split('\n')[0].Trim(), out int mb) ? mb : 0; }
            catch (System.ComponentModel.Win32Exception) { return 0; }
        }
        /// <summary>Stops the helper, so that the next visit or frame starts it again with new settings.</summary>
        public void Restart() { StopModel(); tried = false; failures = 0; }
        /// <summary>Speaks as one of the six characters, whoever stands nearby. For the test.</summary>
        public void Become(Persona p) => who = p;
        void OnApplicationQuit() => StopModel(); void OnDestroy() => StopModel();
    }
}
