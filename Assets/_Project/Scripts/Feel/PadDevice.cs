using System;
using System.Runtime.InteropServices;

namespace Leviathan.Feel
{
    /// <summary>What a DualSense can do right now, as the plugin found it.</summary>
    public enum PadHaptics { Off = 0, FineByCable = 1, TooFewChannels = 2, NoSoundOutput = 3, FineByBluetooth = 4, OutputRefused = 5 }

    /// <summary>LeviathanPad.dll, our own plugin (source in Native/LeviathanPad). When it is missing, a DualSense simply isn't found and everything else goes on.</summary>
    public sealed class PadDevice : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] public struct Status { public int Size, Connected; public PadHaptics Haptics; public int Edge; public uint Sent, Failed, Starved; public int Waiting; }
        const string Dll = "LeviathanPad";
        [DllImport(Dll)] static extern int LevPad_Start(); [DllImport(Dll)] static extern void LevPad_Stop(); [DllImport(Dll)] static extern void LevPad_Setup(int fine, int bluetoothExperiment); [DllImport(Dll)] static extern void LevPad_State(byte[] right, byte[] left, int motors, byte low, byte high); [DllImport(Dll)] static extern void LevPad_Haptics(float[] stereo, int frames); [DllImport(Dll)] static extern void LevPad_Status(out Status s);

        readonly byte[] right = new byte[11], left = new byte[11]; public bool Running { get; private set; } /** Why there is no plugin. Empty when there is one. */ public string Trouble { get; private set; } = "";
        public Status Now { get; private set; } public bool Connected => Running && Now.Connected != 0; public bool Bluetooth => Now.Connected == 2; public bool Fine => Connected && Now.Haptics is PadHaptics.FineByCable or PadHaptics.FineByBluetooth;

        public void Start()
        {
            if (Running) return; try { Running = LevPad_Start() != 0; Trouble = Running ? "" : "the plugin didn't start"; } catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { Trouble = e.Message; }
        }
        public void Look() { if (!Running) return; LevPad_Status(out var s); Now = s; }
        public void Setup(bool fine, bool bluetoothExperiment) { if (Running) LevPad_Setup(fine ? 1 : 0, bluetoothExperiment ? 1 : 0); }
        /// <summary>low and high, 0..1, are used only while fine haptics can't play. They can't run together.</summary>
        public void Set(in TriggerEffect r, in TriggerEffect l, float low, float high) { if (!Running) return; r.Write(right); l.Write(left); LevPad_State(right, left, Fine ? 0 : 1, (byte)(255 * Math.Clamp(low, 0, 1)), (byte)(255 * Math.Clamp(high, 0, 1))); }
        public void Play(float[] stereo) { if (Running) LevPad_Haptics(stereo, stereo.Length / 2); }
        public void Dispose() { if (!Running) return; Running = false; LevPad_Stop(); Now = default; }

        /// <summary>One line for the settings.</summary>
        public string Say(bool experiment) => Trouble != "" ? "DualSense support is missing: " + Trouble : !Connected ? "No DualSense found" : (Bluetooth ? "DualSense by Bluetooth: " : "DualSense by cable: ") + Now.Haptics switch
        {
            PadHaptics.FineByCable => "fine vibration and triggers", PadHaptics.FineByBluetooth => "fine vibration and triggers (experimental)", PadHaptics.TooFewChannels => "plain rumble. Set the controller to four channels (quadraphonic) in the Windows sound settings for fine vibration",
            PadHaptics.NoSoundOutput => "plain rumble. Its sound output is switched off in Windows", PadHaptics.OutputRefused => "plain rumble. Another program holds its sound output", _ => Bluetooth && !experiment ? "plain rumble" : "plain rumble for now",
        };
    }
}
