using UnityEngine;
using UnityEngine.InputSystem;

namespace Leviathan.Feel
{
    /// <summary>The player's choices. Kept in the game's preferences.</summary>
    public static class FeelSettings
    {
        static float F(string k, float d) => PlayerPrefs.GetFloat("feel." + k, d); static bool B(string k, bool d) => PlayerPrefs.GetInt("feel." + k, d ? 1 : 0) == 1; static void B(string k, bool v, bool _) => PlayerPrefs.SetInt("feel." + k, v ? 1 : 0);
        /// <summary>0..1 for all vibration.</summary>
        public static float Strength { get => F("strength", .8f); set => PlayerPrefs.SetFloat("feel.strength", Mathf.Clamp01(value)); }
        public static float Volume { get => F("volume", .8f); set => PlayerPrefs.SetFloat("feel.volume", Mathf.Clamp01(value)); }
        public static float TipShake { get => F("tip", 1); set => PlayerPrefs.SetFloat("feel.tip", Mathf.Clamp01(value)); }
        public static bool Triggers { get => B("triggers", true); set => B("triggers", value, true); }
        /// <summary>Off unless the player turns it on: the message it uses is undocumented.</summary>
        public static bool BluetoothExperiment { get => B("bt", false); set => B("bt", value, true); }
        public static bool LineMeter { get => B("meter", false); set => B("meter", value, true); }
        public static bool Feet { get => B("feet", true); set => B("feet", value, true); }
    }

    /// <summary>
    /// Connects the feel to the real world: a DualSense through our plugin, any other pad through Unity, and the game's sound. Everything stops by itself when the game is paused,
    /// loses the window or quits. The sound goes through the game's listener, so a muted game stays silent; vibration isn't sound and goes on.
    /// </summary>
    public sealed class FeelDevices : MonoBehaviour
    {
        public FeelModule Module { get; private set; } public PadDevice DualSense { get; } = new();
        /// <summary>The pad the player holds, or null with mouse and keyboard. Set by the one place that reads devices.</summary>
        public Gamepad Pad;
        AudioSource source; float[] hands; long steps = -1; float moved = -9, volume, strength; Gamepad shaken; volatile bool sounding; int outRate = 48000; double phase; readonly float[] pair = new float[2]; float l0, r0, l1, r1;

        public static FeelDevices Create(FeelModule m)
        {
            var d = new GameObject("Feel").AddComponent<FeelDevices>(); DontDestroyOnLoad(d.gameObject); d.Module = m; d.hands = new float[HapticSynth.Block * 2]; d.source = d.gameObject.AddComponent<AudioSource>(); d.source.playOnAwake = false; d.source.spatialBlend = 0; d.source.priority = 16; d.outRate = AudioSettings.outputSampleRate;
            // Unity only calls OnAudioFilterRead on a source that plays something, so it plays a silent second for ever.
            d.source.clip = AudioClip.Create("Feel", d.outRate, 2, d.outRate, false); d.source.loop = true; d.source.Play(); d.DualSense.Start(); d.sounding = true; return d;
        }

        bool HoldsDualSense => Pad != null && Pad.GetType().Name.StartsWith("DualSense");

        void Update()
        {
            if (Module == null) return; volume = AudioListener.volume <= 0 ? 0 : FeelSettings.Volume; /* sound computed here comes through even with the listener at zero */ if (Module.Steps != steps) { steps = Module.Steps; moved = Time.unscaledTime; } bool live = Time.unscaledTime - moved < .1f && Application.isFocused; strength = live ? FeelSettings.Strength : 0;
            DualSense.Setup(true, FeelSettings.BluetoothExperiment); DualSense.Look(); bool sony = HoldsDualSense && DualSense.Connected; Module.ToHands = sony && DualSense.Fine && strength > 0 ? Play : null; var none = TriggerEffect.None; bool triggers = sony && live && FeelSettings.Triggers;
            if (DualSense.Connected) DualSense.Set(triggers ? Module.Triggers.Right : none, triggers ? Module.Triggers.Left : none, sony ? Module.Motors.Low * strength : 0, sony ? Module.Motors.High * strength : 0);
            // Unity's own rumble switches a DualSense's fine haptics off, and by Bluetooth it does nothing, so a DualSense never gets it.
            var other = Pad != null && !HoldsDualSense ? Pad : null; if (shaken != null && shaken != other) { shaken.ResetHaptics(); shaken = null; } if (other != null) { other.SetMotorSpeeds(Module.Motors.Low * strength, Module.Motors.High * strength); shaken = other; }
        }
        void Play(float[] block) { float k = strength * 1.25f; /* may run on the simulation's thread, so no preferences here */ for (int i = 0; i < block.Length; i++) hands[i] = HapticSynth.Limit(block[i] * k); DualSense.Play(hands); }

        void OnApplicationFocus(bool on) { if (!on) Quiet(); }
        void OnDisable() { Quiet(); sounding = false; } void OnEnable() => sounding = Module != null;
        void OnDestroy() { if (Module != null) Module.ToHands = null; DualSense.Dispose(); }
        void Quiet() { if (shaken != null) { shaken.ResetHaptics(); shaken = null; } if (DualSense.Connected) DualSense.Set(TriggerEffect.None, TriggerEffect.None, 0, 0); }

        /// <summary>Runs on the sound thread. The simulation makes 48000 samples a second; other output rates are met by drawing a line between samples.</summary>
        void OnAudioFilterRead(float[] data, int channels)
        {
            if (!sounding) return; double step = 48000.0 / outRate; int n = data.Length / channels;
            for (int i = 0; i < n; i++)
            {
                phase += step; while (phase >= 1) { phase -= 1; l0 = l1; r0 = r1; Module.ToEars.Read(pair); l1 = pair[0]; r1 = pair[1]; } float k = (float)phase, l = (l0 + (l1 - l0) * k) * volume, r = (r0 + (r1 - r0) * k) * volume;
                if (channels == 1) data[i] += (l + r) * .5f; else { data[i * channels] += l; data[i * channels + 1] += r; }
            }
        }
    }

    /// <summary>
    /// A gamepad's part of the reel, for the place that fills the player's controls. Right trigger: reel, as fast as it is pressed. Left trigger: thumb on the spool. Left shoulder: let line run.
    /// D-pad up and down: drag.
    /// </summary>
    public static class GamepadReel
    {
        public static ReelHands Read(Gamepad p) { if (p == null) return default; return new ReelHands { Crank = p.rightTrigger.ReadValue(), Thumb = p.leftTrigger.ReadValue(), FreeSpool = p.leftShoulder.isPressed, DragClicks = (p.dpad.up.wasPressedThisFrame ? 1 : 0) - (p.dpad.down.wasPressedThisFrame ? 1 : 0) }; }
    }
}
