using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Leviathan.Client
{
    /// <summary>The boat stereo's box beside the Esc menu: song, buttons, volume and music folder.</summary>
    public sealed class StereoPanel
    {
        static readonly Color Ink = new(.93f, .96f, .97f), Dim = new(.70f, .78f, .81f), Face = new(.13f, .22f, .26f, .78f), Lit = new(.22f, .42f, .48f, .9f), Edge = new(.62f, .74f, .78f, .34f);
        readonly App app; readonly BoatStereo stereo; readonly VisualElement box; readonly Label song, found, folder; readonly Button power, shuffle; readonly Slider volume; string message; float messageEnd;

        public StereoPanel(App a, BoatStereo s)
        {
            app = a; stereo = s; box = new VisualElement(); var y = box.style; y.position = Position.Absolute; y.left = 1170; y.top = 210; y.width = 400; y.paddingLeft = y.paddingRight = 24; y.paddingTop = 20; y.paddingBottom = 22; y.backgroundColor = new Color(.05f, .08f, .1f, .82f); Round(y, 16); app.Hud.Root.Add(box);
            Text(box, "BOAT STEREO", 26, Ink, true); song = Text(box, "", 18, Ink); song.style.marginTop = 6; song.style.whiteSpace = WhiteSpace.Normal; song.style.height = 48; song.style.overflow = Overflow.Hidden; song.enableRichText = false;
            var r = Row(); power = Btn(r, "", stereo.Toggle, 112); Btn(r, "Previous", stereo.Back, 112); Btn(r, "Next", stereo.Next, 112); shuffle = Btn(box, "", () => stereo.SetShuffle(!stereo.Shuffled), 180);
            Text(box, "Stereo volume", 17, Dim).style.marginTop = 12; volume = new Slider(0, 1); volume.style.height = 28; volume.RegisterValueChangedCallback(e => stereo.SetVolume(e.newValue)); box.Add(volume);
            Text(box, "Your music folder", 17, Dim).style.marginTop = 12; folder = Text(box, "", 16, Ink); folder.style.whiteSpace = WhiteSpace.Normal; folder.enableRichText = false; found = Text(box, "", 16, Dim); found.style.whiteSpace = WhiteSpace.Normal; found.style.marginTop = 4;
            r = Row(); Btn(r, "Open folder", Open, 172); Btn(r, "Look again", stereo.Look, 172); r = Row(); Btn(r, "Paste folder path", Paste, 172); Btn(r, "Windows Music", () => stereo.SetFolder(""), 172); box.visible = false;
        }

        /// <summary>No typing in the game: the player copies the folder's path in Windows and presses this.</summary>
        void Paste() { if (string.IsNullOrWhiteSpace(GUIUtility.systemCopyBuffer)) Say("Copy a folder's path in Windows first."); else if (!stereo.SetFolder(GUIUtility.systemCopyBuffer)) Say("The copied text is not a folder on this PC."); }
        void Open() { if (System.IO.Directory.Exists(stereo.Folder)) Application.OpenURL(new Uri(stereo.Folder).AbsoluteUri); else Say("That folder is gone."); }
        void Say(string s) { message = s; messageEnd = Time.unscaledTime + 5; }

        public void Tick()
        {
            bool on = app.Hud.PauseOpen; if (box.visible != on) { box.visible = on; if (on) { volume.SetValueWithoutNotify(stereo.Volume); if (stereo.Songs == 0) stereo.Look(); } } if (!on) return;
            power.text = stereo.On ? "Turn off" : "Turn on"; shuffle.text = stereo.Shuffled ? "Shuffle: on" : "Shuffle: off"; song.text = !stereo.On ? "Off" : stereo.Playing == "" ? "Loading" : stereo.Heard ? stereo.Playing : stereo.Playing + " (waiting for you to be back at your boat)"; folder.text = stereo.Folder;
            found.text = Time.unscaledTime < messageEnd ? message : stereo.Searching ? "Looking for songs" : $"{stereo.Songs} {(stereo.Songs == 1 ? "song" : "songs")}" + (stereo.Skipped > 0 ? $". {stereo.Skipped} more can't be played: only MP3, OGG and WAV work." : "");
        }

        static void Round(IStyle s, float r) { s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = r; s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = 1.5f; s.borderTopColor = s.borderBottomColor = s.borderLeftColor = s.borderRightColor = Edge; }
        static Label Text(VisualElement p, string t, float size, Color c, bool bold = false) { var l = new Label(t); var s = l.style; s.fontSize = size; s.color = c; s.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal; s.marginTop = s.marginBottom = s.marginLeft = s.marginRight = 0; s.paddingTop = s.paddingBottom = s.paddingLeft = s.paddingRight = 0; p.Add(l); return l; }
        VisualElement Row() { var r = new VisualElement(); r.style.flexDirection = FlexDirection.Row; box.Add(r); return r; }
        Button Btn(VisualElement p, string t, Action a, float w)
        {
            var b = new Button(() => { app.Audio.Ui("UiClick"); a(); }) { text = t }; var s = b.style; s.fontSize = 17; s.color = Ink; s.width = w; s.height = 40; s.marginTop = 8; s.marginLeft = 0; s.marginRight = 8; s.paddingLeft = s.paddingRight = 6; s.backgroundColor = Face; Round(s, 9); b.RegisterCallback<PointerEnterEvent>(_ => s.backgroundColor = Lit); b.RegisterCallback<PointerLeaveEvent>(_ => s.backgroundColor = Face); p.Add(b); return b;
        }
    }
}
