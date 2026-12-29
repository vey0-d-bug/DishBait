using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Leviathan.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace Leviathan.Client
{
    /// <summary>
    /// The stereo on the player's own boat. It plays the songs of a folder on this computer, and the sound comes from the boat's speakers, so it fades as
    /// the player walks away. Only this player hears it: nothing about it goes over the network.
    /// </summary>
    public sealed class BoatStereo : MonoBehaviour
    {
        const string KeyFolder = "stereo.folder", KeyVolume = "stereo.volume", KeyShuffle = "stereo.shuffle";
        App app; AudioSource source; AudioLowPassFilter water; readonly Playlist list = new(Environment.TickCount); AudioClip clip; UnityWebRequest request; StereoPanel panel;
        string song; int job, failures, ticked = -1; bool paused, scanning; float under, fade, heard; Task<(List<string> songs, int skipped)> scan;

        public bool On { get; private set; }
        /// <summary>Songs found, and music files in formats the game cannot play.</summary>
        public int Songs => list.Count; public int Skipped { get; private set; }
        public bool Searching => scanning; public string Playing { get; private set; } = "";
        /// <summary>The boat is here and the sound is running, not waiting for the player to come back to it.</summary>
        public bool Heard => clip != null && source.isPlaying && fade > 0; public AudioSource Source => source;
        /// <summary>The player's music folder: their own choice, or the Music folder of Windows.</summary>
        public string Folder { get; private set; }
        public float Volume { get; private set; } public bool Shuffled => list.Shuffled;
        static string WindowsMusic => Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);

        public static BoatStereo Create(App app)
        {
            var s = new GameObject("Boat stereo").AddComponent<BoatStereo>(); DontDestroyOnLoad(s.gameObject); s.Init(app); return s;
        }

        void Init(App a)
        {
            app = a; source = gameObject.AddComponent<AudioSource>(); source.playOnAwake = false; source.spatialBlend = 1; source.dopplerLevel = 0; /* the boat's own rocking must not bend the pitch */ source.rolloffMode = AudioRolloffMode.Logarithmic; source.minDistance = StereoSound.Near; source.maxDistance = StereoSound.Far; source.spread = 50; source.priority = 32; source.volume = 0;
            water = gameObject.AddComponent<AudioLowPassFilter>(); water.cutoffFrequency = 22000; Volume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyVolume, .7f)); list.Shuffle(PlayerPrefs.GetInt(KeyShuffle, 0) == 1); string f = PlayerPrefs.GetString(KeyFolder, ""); Folder = f != "" ? f : WindowsMusic; panel = new StereoPanel(app, this);
        }

        // ---- What the player can do. The keys and the panel in the Esc menu both come here.
        public void Toggle() { if (On) { Off(); app.Hud.Note("Stereo off", 1.5f); } else { On = true; failures = 0; Look(); } }
        void Off() { On = false; Playing = ""; Drop(); }
        public void Next() { if (!On) Toggle(); else { failures = 0; Play(list.Next()); } }
        public void Back() { if (!On) Toggle(); else { failures = 0; Play(list.Back()); } }
        public void SetVolume(float v) { Volume = Mathf.Clamp01(v); PlayerPrefs.SetFloat(KeyVolume, Volume); }
        public void SetShuffle(bool on) { list.Shuffle(on); PlayerPrefs.SetInt(KeyShuffle, on ? 1 : 0); }
        /// <summary>Another folder. An empty path goes back to the Music folder of Windows. False when there is no such folder.</summary>
        public bool SetFolder(string path, bool remember = true)
        {
            path = SongFiles.CleanPath(path); if (path != "" && !Directory.Exists(path)) return false; if (remember) PlayerPrefs.SetString(KeyFolder, path); Folder = path != "" ? path : WindowsMusic; Look(); return true;
        }

        /// <summary>Looks through the folder away from the main thread, because a large one takes a while.</summary>
        public void Look() { string at = Folder; scanning = true; scan = Task.Run(() => { var s = SongFiles.Find(at, out int no); return (s, no); }); }
        void Found()
        {
            var t = scan; scan = null; scanning = false; if (t.IsFaulted) { Debug.LogWarning("[LVN] stereo: " + t.Exception.GetBaseException().Message); list.Fill(Array.Empty<string>()); Skipped = 0; } else { list.Fill(t.Result.songs); Skipped = t.Result.skipped; }
            Debug.Log($"[LVN] stereo: {list.Count} songs, {Skipped} files in formats it cannot play"); if (!On) return;
            if (list.Count == 0) { Off(); app.Hud.Note(Skipped > 0 ? "The stereo only plays MP3, OGG and WAV songs" : "No songs in your music folder. Choose one in the Esc menu.", 5); return; }
            if (AudioDirector.Muted) app.Hud.Note("The game's sound is off. Turn it on in the Esc menu to hear the stereo.", 5);
            failures = 0; if (clip == null || song != list.Now) Play(list.Now); // looking again does not cut off the song that is on
        }

        // ---- Playing
        void Play(string path) { Drop(); song = path; if (path != null) StartCoroutine(Load(path, job)); }
        /// <summary>Lets go of the song that is on, and of one that is still loading.</summary>
        void Drop() { job++; source.Stop(); source.clip = null; paused = false; heard = 0; if (clip != null) Destroy(clip); clip = null; request?.Dispose(); request = null; }

        IEnumerator Load(string path, int mine)
        {
            string e = Path.GetExtension(path).ToLowerInvariant(); var type = e == ".mp3" ? AudioType.MPEG : e == ".ogg" ? AudioType.OGGVORBIS : AudioType.WAV; var name = Task.Run(() => SongName.Of(path));
            // A streaming clip is decoded while it plays. Decoding a whole song at once would stop the picture. The Uri takes care of #, % and spaces in names.
            var r = request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path), type); ((DownloadHandlerAudioClip)r.downloadHandler).streamAudio = true; yield return r.SendWebRequest(); if (mine != job) yield break;
            AudioClip c = null; string why = r.error; if (r.result == UnityWebRequest.Result.Success) try { c = DownloadHandlerAudioClip.GetContent(r); } catch (Exception x) { why = x.Message; }
            while (!name.IsCompleted) { yield return null; if (mine != job) { if (c != null) Destroy(c); yield break; } }
            if (c == null || c.loadState == AudioDataLoadState.Failed) { if (c != null) Destroy(c); Failed(path, why); yield break; }
            clip = c; source.clip = c; source.Play(); Playing = name.Status == TaskStatus.RanToCompletion ? name.Result : Path.GetFileNameWithoutExtension(path); if (!AudioDirector.Muted) app.Hud.Note(Playing, 3.5f);
        }

        /// <summary>One bad file is skipped. After a few in a row, or the whole list, the stereo gives up instead of running through the folder.</summary>
        void Failed(string path, string why)
        {
            Debug.LogWarning($"[LVN] stereo: cannot play a {Path.GetExtension(path)} file: {why}"); if (++failures >= Mathf.Min(8, list.Count)) { Off(); app.Hud.Note("The stereo could not play these songs", 4); return; } Play(list.Next());
        }

        // ---- Every frame
        /// <summary>From App, once the world is there. While it is not called, for example while a map loads, the music fades out and waits.</summary>
        public void Tick(bool underwater, bool bench, float dt)
        {
            bool aboard = false; Transform boat = null; if (app.Net.Players.TryGetValue(app.Net.Id, out _)) { boat = MyBoat(); aboard = boat != null && app.Player.Boat != null && app.Player.Boat.transform == boat; Keys(app.Player.Controls, boat, aboard); }
            under = Mathf.MoveTowards(under, underwater ? 1 : 0, dt * 4); if (boat == null || bench) return; ticked = Time.frameCount; transform.position = boat.TransformPoint(StereoSound.Speakers);
        }

        Transform MyBoat()
        {
            foreach (var (id, t) in app.Net.Boats) if (t.B.Owner == app.Net.Id && app.Boats.TryGetValue(id, out var v)) return v.transform; return app.Player.Boat != null ? app.Player.Boat.transform : null;
        }

        void Keys(in PlayerControls c, Transform boat, bool aboard)
        {
            if (!c.Stereo && c.Song == 0 && c.StereoVolume == 0) return; if (!aboard) { app.Hud.Note(boat != null ? "The stereo is on your boat" : "The stereo is on the boat, at the fjord and the reef", 2.5f); return; }
            if (c.Stereo) Toggle(); else if (c.Song > 0) Next(); else if (c.Song < 0) Back(); if (c.StereoVolume != 0) { SetVolume(Mathf.Round(Volume * 10 + c.StereoVolume) / 10); app.Hud.Note($"Stereo volume {Volume * 100:0}%", 1.2f); }
        }

        void LateUpdate()
        {
            if (scan != null && scan.IsCompleted) Found(); panel.Tick(); float dt = Mathf.Min(Time.unscaledDeltaTime, .1f); bool live = On && ticked == Time.frameCount; fade = Mathf.MoveTowards(fade, live ? 1 : 0, dt * 2.5f); source.volume = Volume * fade * StereoSound.Gain(under); water.cutoffFrequency = StereoSound.Cutoff(under); if (clip == null) return;
            if (fade <= 0 && !live) { if (!paused) { source.Pause(); paused = true; } return; } if (paused) { source.UnPause(); paused = false; return; }
            if (source.isPlaying) { heard += dt; if (heard > 2) failures = 0; return; }
            // The song is over. One that ends at once did not really play.
            if (heard < .5f && clip.length > 1) Failed(list.Now, "it ended at once"); else Play(list.Next());
        }
        void OnDestroy() { job++; if (clip != null) Destroy(clip); request?.Dispose(); }
    }
}
