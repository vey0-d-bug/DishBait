using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>
    /// Sits on the listener, behind every sound of the game, and lets nothing through while the game is muted. Turning the volume down is not enough: sound that is computed live, such as the rod and reel,
    /// still came through at volume zero.
    /// </summary>
    public sealed class Hush : MonoBehaviour
    {
        static volatile bool closed = true;
        /// <summary>Closed is silent. It starts closed, before the game has read a single setting.</summary>
        public static bool Closed { get => closed; set => closed = value; }
        /// <summary>Runs on the sound thread, last of all.</summary>
        void OnAudioFilterRead(float[] data, int channels) => Pass(data);
        public static void Pass(float[] data) { if (closed) System.Array.Clear(data, 0, data.Length); }
    }
}
