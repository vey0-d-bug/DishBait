using System;
using System.Runtime.InteropServices;
using Leviathan.Core;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>
    /// The two V8 outboards of the player's own boat, simulated live by LeviathanOutboard.dll (source in Native/LeviathanOutboard): cylinders, valves and pipes, turned by the throttle and held back by the propeller.
    /// The plugin works on a thread of its own. Here it is told what the boat does, and its sound is put where the engines are. Without the plugin the boat keeps its recorded engine.
    /// </summary>
    public sealed class OutboardEngines : MonoBehaviour
    {
        [StructLayout(LayoutKind.Sequential)] struct State { public float Throttle, Speed, WetPort, WetStarboard, PortLeft, PortRight, StarboardLeft, StarboardRight, DullHz; public int Run; }
        [StructLayout(LayoutKind.Sequential)] public struct Report { public float PortRpm, StarboardRpm, Share; public int Starved, Ready; }
        const string Dll = "LeviathanOutboard";
        [DllImport(Dll)] static extern int LevOut_Start(int rate); [DllImport(Dll)] static extern void LevOut_Stop(); [DllImport(Dll)] static extern void LevOut_Set(in State s); [DllImport(Dll)] static extern void LevOut_Mix([In, Out] float[] sound, int frames, int channels); [DllImport(Dll)] static extern void LevOut_Status(out Report r);

        /// <summary>Heads of the engines and their propellers, port and starboard, in the boat's space.</summary>
        static readonly Vector3[] Heads = { new(-.42f, .6f, -4.0f), new(.42f, .6f, -4.0f) }, Props = { new(-.42f, -.55f, -4.1f), new(.42f, -.55f, -4.1f) };
        AudioSource source; volatile bool running; State state;
        public Report Now { get; private set; } public bool Ready => running && Now.Ready != 0;

        /// <summary>Null when the plugin can't be loaded.</summary>
        public static OutboardEngines Create()
        {
            try { if (LevOut_Start(AudioSettings.outputSampleRate) == 0) return null; } catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { Debug.LogWarning("[LVN] sound: recorded engine, because the simulated one can't be loaded: " + e.Message); return null; }
            var o = new GameObject("Outboard engines"); DontDestroyOnLoad(o); var m = o.AddComponent<OutboardEngines>(); m.running = true;
            // Unity only calls OnAudioFilterRead on a source that plays something, so it plays silence. Place and distance are worked out here, not by Unity.
            m.source = o.AddComponent<AudioSource>(); m.source.playOnAwake = false; m.source.spatialBlend = 0; m.source.clip = AudioClip.Create("Silence", 48000, 1, 48000, false); m.source.loop = true; m.source.Play(); return m;
        }
        void OnDestroy() { if (!running) return; running = false; LevOut_Stop(); }
        void OnAudioFilterRead(float[] sound, int channels) { if (running) LevOut_Mix(sound, sound.Length / channels, channels); }

        /// <summary>Once a frame. boat null: nobody hears them. sea: height of the water at a place.</summary>
        public void Tick(Transform boat, bool runs, float throttle, float speed, Transform ear, float loud, float dullHz, Func<float, float, float> sea)
        {
            state.Run = boat != null && runs ? 1 : 0; state.Throttle = throttle; state.Speed = speed; state.DullHz = dullHz; if (boat == null) { state.PortLeft = state.PortRight = state.StarboardLeft = state.StarboardRight = 0; }
            else { (state.PortLeft, state.PortRight, state.WetPort) = Place(0, boat, ear, loud, sea); (state.StarboardLeft, state.StarboardRight, state.WetStarboard) = Place(1, boat, ear, loud, sea); }
            LevOut_Set(state); LevOut_Status(out var r); Now = r;
        }
        static (float Left, float Right, float Wet) Place(int i, Transform boat, Transform ear, float loud, Func<float, float, float> sea)
        {
            Vector3 at = ear.InverseTransformPoint(boat.TransformPoint(Heads[i])), prop = boat.TransformPoint(Props[i]); var (l, r) = EarGain.Of(at.x, at.y, at.z); return (l * loud, r * loud, Mathf.InverseLerp(-.18f, .12f, sea(prop.x, prop.z) - prop.y));
        }
    }
}
