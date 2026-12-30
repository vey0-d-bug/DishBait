using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Leviathan.Client
{
    /// <summary>
    /// Remembers that a mouse button went down until the game has looked. When the PC stalls, a quick click begins and ends within one frame, and a game that only asks "is it down now?" never hears of it.
    /// It goes by the mouse events themselves.
    /// </summary>
    public static class QuickClicks
    {
        static bool left, right, listening;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Listen() { if (listening) return; listening = true; InputSystem.onEvent += Hear; }
        public static void Stop() { if (listening) InputSystem.onEvent -= Hear; listening = left = right = false; }
        static void Hear(InputEventPtr e, InputDevice device)
        {
            if (device is not Mouse m || !e.IsA<StateEvent>() && !e.IsA<DeltaStateEvent>()) return;
            if (m.leftButton.ReadValueFromEvent(e, out float l) && l > .5f) left = true; if (m.rightButton.ReadValueFromEvent(e, out float r) && r > .5f) right = true;
        }
        /// <summary>Which buttons were down at any moment since the last call.</summary>
        public static (bool Left, bool Right) Take() { var t = (left, right); left = right = false; return t; }
    }
}
