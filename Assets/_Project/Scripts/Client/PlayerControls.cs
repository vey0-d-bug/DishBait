using UnityEngine;
using UnityEngine.InputSystem;

namespace Leviathan.Client
{
    /// <summary>
    /// Everything a player can ask for in one frame, whatever they hold in their hands. Mouse and keyboard fill it here, and nowhere else are keys read
    /// for play. A gamepad or a headset only has to fill the same fields.
    /// </summary>
    public struct PlayerControls
    {
        /// <summary>Walking, relative to the body: x right, y forward, length up to 1.</summary>
        public Vector2 Move;
        /// <summary>Turn of the view this frame, in degrees: x right, y up.</summary>
        public Vector2 Look;
        /// <summary>Extra turn of the rod against the view, in degrees. Zero with a mouse.</summary>
        public Vector2 RodAim;
        public bool Reel, Strike, Pump, Jump, Run, Assist, Anchor, Tie, ResetLine, Talk;
        /// <summary>Lowers the rod while held.</summary>
        public bool Lower;
        /// <summary>The landing net, while held. Mouse is its raw movement in pixels, and NetLift how hard the hands lift, 0 to 1.</summary>
        public bool Net; public Vector2 Mouse; public float NetLift;
        /// <summary>Opens or closes the replay of the last cast.</summary>
        public bool Why;
        /// <summary>Clicks of the drag, up or down.</summary>
        public int Drag;
        public float Zoom, Throttle, Steer;
        /// <summary>The boat stereo: on or off, one song on or back, one step louder or softer.</summary>
        public bool Stereo; public int Song, StereoVolume;
        public bool LureCam, Corner, ThirdPerson, Gauges, Bench, Atlas, Back, Keep, Release, KeyList, BoatMenu;

        public static PlayerControls FromKeyboardAndMouse(Keyboard kb, Mouse ms)
        {
            var c = new PlayerControls(); var quick = QuickClicks.Take(); if (ms != null) { c.Mouse = ms.delta.ReadValue(); c.Look = c.Mouse * .075f; /* A quick click can begin and end within one slow frame. Then the button is up again when we look, but it was pressed, and that must count. */ c.Reel = ms.leftButton.isPressed || quick.Left; c.NetLift = c.Reel ? 1 : 0; c.Strike = ms.rightButton.wasPressedThisFrame || quick.Right && !ms.rightButton.isPressed; c.Pump = ms.rightButton.isPressed || quick.Right; c.Zoom = ms.scroll.ReadValue().y; }
            if (kb == null) return c; float Axis(Key plus, Key minus) => (kb[plus].isPressed ? 1 : 0) - (kb[minus].isPressed ? 1 : 0); bool Hit(Key k) => kb[k].wasPressedThisFrame;
            c.Move = Vector2.ClampMagnitude(new Vector2(Axis(Key.D, Key.A), Axis(Key.W, Key.S)), 1); c.Run = kb.leftShiftKey.isPressed; c.Jump = Hit(Key.Space); if (Hit(Key.R)) c.Drag = c.Run ? -1 : 1; c.ResetLine = kb.qKey.isPressed; c.Anchor = Hit(Key.X); c.Tie = Hit(Key.T); c.Assist = Hit(Key.G); c.Talk = Hit(Key.E);
            c.Throttle = kb.upArrowKey.isPressed ? 1 : kb.downArrowKey.isPressed ? -.4f : 0; c.Steer = Axis(Key.RightArrow, Key.LeftArrow);
            c.Stereo = Hit(Key.B); if (Hit(Key.N)) c.Song = c.Run ? -1 : 1; c.StereoVolume = (Hit(Key.Equals) ? 1 : 0) - (Hit(Key.Minus) ? 1 : 0);
            c.LureCam = Hit(Key.C); c.Corner = Hit(Key.P); c.ThirdPerson = Hit(Key.V); c.Gauges = Hit(Key.H); c.Bench = Hit(Key.Tab); c.Atlas = Hit(Key.M); c.Back = Hit(Key.Escape); c.Keep = Hit(Key.K); c.Release = Hit(Key.L); c.Net = kb.fKey.isPressed; c.Lower = kb.ctrlKey.isPressed; c.Why = Hit(Key.Y); c.KeyList = Hit(Key.F1); c.BoatMenu = Hit(Key.O); return c;
        }
        /// <summary>What is left while a menu is open: only the keys that work menus.</summary>
        public PlayerControls MenuOnly() => new() { Bench = Bench, Atlas = Atlas, Back = Back, Keep = Keep, Release = Release, Talk = Talk, BoatMenu = BoatMenu };
    }
}
