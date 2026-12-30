using System;

namespace Leviathan.Feel
{
    /// <summary>What the simulation plays from recordings.</summary>
    public enum Take : byte { DragClick, Splash, BigSplash, FishSplash, FishFlop, Drain, HullKnock, Step, Plop, Count }

    /// <summary>
    /// Short recordings that the simulation plays one by one at the exact sample where the thing happens, and one loop of a turning reel whose speed is the speed of the spool.
    /// The game hands the samples over once, mono at 48000 a second. Without them SoundSynth makes its own sounds.
    /// </summary>
    public sealed class Takes
    {
        struct Voice { public float[] Data; public double At; public float Rate, Left, Right; public int Wait; }
        readonly float[][][] bank = new float[(int)Take.Count][][]; readonly Voice[] v; readonly int[] last = new int[(int)Take.Count]; uint seed = 91; float[] reel; double reelAt; float reelLevel, reelRate = 1;
        public Takes(int voices = 40) { v = new Voice[voices]; }
        public void Set(Take t, params float[][] recordings) => bank[(int)t] = recordings; public bool Has(Take t) => bank[(int)t] is { Length: > 0 };
        /// <summary>A loop without a seam of a reel that turns at a steady speed.</summary>
        public void SetReel(float[] loop) => reel = loop; public bool HasReel => reel is { Length: > 1000 };
        public void Clear() { Array.Clear(v, 0, v.Length); reelLevel = 0; }
        float Random() { seed = seed * 1664525 + 1013904223; return (seed >> 8) / 16777216f; }

        /// <summary>gain 1 plays it as loud as it was stored. spread: how much the pitch may differ from the recording, both ways.</summary>
        public void Play(Take t, float gain, int wait, float left, float right, float rate = 1, float spread = .05f)
        {
            var takes = bank[(int)t]; if (takes == null || takes.Length == 0 || gain < .0005f) return; int k = (int)t, i = Math.Min(takes.Length - 1, (int)(Random() * takes.Length)); if (i == last[k] && takes.Length > 1) i = (i + 1) % takes.Length; last[k] = i;
            // The voice that is nearest its end makes room.
            int at = 0; double least = double.MaxValue; for (int n = 0; n < v.Length; n++) { if (v[n].Data == null) { at = n; break; } double left2 = v[n].Data.Length - v[n].At; if (left2 < least) { least = left2; at = n; } }
            v[at] = new Voice { Data = takes[i], Rate = rate * (1 + (Random() * 2 - 1) * spread), Left = gain * left, Right = gain * right, Wait = Math.Max(0, wait) };
        }

        public void Mix(Span<float> stereo)
        {
            int n = stereo.Length / 2; for (int k = 0; k < v.Length; k++)
            {
                ref var q = ref v[k]; if (q.Data == null) continue; int i = 0; if (q.Wait > 0) { i = Math.Min(n, q.Wait); q.Wait -= i; }
                for (; i < n; i++) { int p = (int)q.At; if (p + 1 >= q.Data.Length) { q.Data = null; break; } float f = (float)(q.At - p), x = q.Data[p] + (q.Data[p + 1] - q.Data[p]) * f; stereo[i * 2] += x * q.Left; stereo[i * 2 + 1] += x * q.Right; q.At += q.Rate; }
            }
        }

        /// <summary>Spool speed at which the recording was made, about: a crank turned at a comfortable pace on a reel that takes in five turns of line for one.</summary>
        public const float ReelRpm = 620;
        /// <summary>The turning spool, added to stereo. rpm below 0 is line coming in. level 0..1 is how loud; it glides, so that a reel never starts or stops with a click.</summary>
        public void Reel(Span<float> stereo, float rpm, float level)
        {
            if (!HasReel) return; int n = stereo.Length / 2; float want = Math.Clamp((float)Math.Pow(Math.Max(1, Math.Abs(rpm)) / ReelRpm, .62), .4f, 2.6f); if (level <= 0 && reelLevel < 1e-4f) { reelLevel = 0; return; } if (level <= 0) want = reelRate; else if (reelLevel < 1e-4f) reelRate = want;
            for (int i = 0; i < n; i++) { reelLevel += (level - reelLevel) * .0012f; reelRate += (want - reelRate) * .002f; int p = (int)reelAt, q = p + 1 == reel.Length ? 0 : p + 1; float f = (float)(reelAt - p), x = (reel[p] + (reel[q] - reel[p]) * f) * reelLevel; stereo[i * 2] += x * .85f; stereo[i * 2 + 1] += x; reelAt += reelRate; if (reelAt >= reel.Length) reelAt -= reel.Length; }
        }
    }
}
