using System;
using System.IO;
using Leviathan.Core;
using UnityEditor;
using UnityEngine;

namespace Leviathan.EditorTools
{
    /// <summary>Synthesizes every sound as 48 kHz 24-bit WAV. Loops are cross-faded so that they have no seam.</summary>
    public static class AudioForge
    {
        const int Sr = 48000; public const string Dir = "Assets/_Project/Generated/Audio";
        sealed class Lp { float y; public float Do(float x, float hz) { y += (x - y) * (1 - Mathf.Exp(-2 * Mathf.PI * hz / Sr)); return y; } }
        sealed class Bp { float a, b; public float Do(float x, float hz, float q) { float f = 2 * Mathf.Sin(Mathf.PI * Mathf.Min(hz, Sr / 6f) / Sr); b += f * a; float h = x - b - a / q; a += f * h; return a; } }

        public static void Build()
        {
            Directory.CreateDirectory(Dir);
            Loop("PineWind", 24, (t, r, s) => { float g = .5f + .3f * Slow(t, .11f, 1) + .2f * Slow(t, .31f, 2); return s.l[0].Do(r, 420 + 500 * g) * 1.6f * g + s.b[0].Do(r, 1900 + 900 * g, 1.6f) * .22f * g * g + s.b[1].Do(r, 560 + 160 * g, 5) * .16f * g; });
            Loop("StormWind", 24, (t, r, s) => { float g = .6f + .28f * Slow(t, .17f, 3) + .2f * Slow(t, .6f, 4); return s.l[0].Do(r, 300 + 500 * g) * 2.1f * g + s.b[0].Do(r, 480 + 380 * g, 9) * .34f * g + s.b[1].Do(r, 880 + 520 * g, 12) * .16f * g * g; });
            Loop("ShoreLap", 20, (t, r, s) => { float w = Mathf.Pow(Mathf.Max(0, Mathf.Sin(t * 2 * Mathf.PI / 4f)), 3) + .6f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(t * 2 * Mathf.PI / 6.667f + 1)), 4); float bub = s.b[1].Do(r > .985f ? r * 20 : 0, 700 + 500 * Slow(t, 3.1f, 5), 18); return s.b[0].Do(r, 900 + 700 * w, .9f) * .30f * w + s.l[0].Do(r, 240) * .25f + bub * .5f * (.25f + w); });
            Loop("RiverRun", 20, (t, r, s) => s.b[0].Do(r, 620 + 160 * Slow(t, .9f, 6), .7f) * .34f + s.b[1].Do(r, 2100, .8f) * .12f + s.l[0].Do(r, 180) * .5f + s.b[2].Do(r > .97f ? r * 10 : 0, 480 + 300 * Slow(t, 5, 7), 14) * .5f);
            Loop("SeaSwell", 24, (t, r, s) => { float w = .5f + .5f * Mathf.Sin(t * 2 * Mathf.PI / 8) * .8f + .2f * Slow(t, .5f, 8); return s.l[0].Do(r, 180 + 420 * w) * 1.7f * w + s.b[0].Do(r, 2600, .7f) * .16f * w * w * w; });
            Loop("RainFiberglass", 16, (t, r, s) => { float drop = r > .9985f ? 26 : r < -.9988f ? -26 : 0; return s.b[0].Do(drop, 1150, 5) * .9f + s.b[1].Do(r > .9993f ? 40 : 0, 420, 7) * .8f + s.b[2].Do(r, 5200, .6f) * .10f + s.l[0].Do(r, 700) * .08f; });
            Loop("RainWater", 16, (t, r, s) => s.b[0].Do(r, 3800, .6f) * .20f + s.b[1].Do(r > .997f ? 14 : 0, 2300, 9) * .5f + s.l[0].Do(r, 900) * .12f);
            Loop("Hydrophone", 24, (t, r, s) => { float g = .6f + .4f * Slow(t, .2f, 9); return s.l[1].Do(s.l[0].Do(r, 130 + 60 * g), 160) * 5f * g + .05f * Mathf.Sin(2 * Mathf.PI * 41.25f * t) * g + s.b[0].Do(r > .9994f ? 40 : 0, 380 + 260 * Slow(t, 2.3f, 10), 5) * .10f; });
            Loop("BoatIdle", 8, (t, r, s) => { float f = 28; float x = 0; for (int k = 1; k < 14; k++) x += Mathf.Sin(2 * Mathf.PI * f * k * t + k * k) / k * (k % 3 == 0 ? 1.4f : .7f); return s.l[0].Do(x * .28f + r * .15f * (.5f + .5f * Mathf.Sin(2 * Mathf.PI * f * t)), 420); });
            Loop("LodgeRoom", 16, (t, r, s) => s.l[0].Do(r, 210) * .3f + s.b[0].Do(r > .9992f ? 30 : 0, 2600, 5) * .45f + s.b[1].Do(r > .9995f ? 40 : 0, 900, 4) * .5f);
            // One click per 1/40 of the loop: pitch then follows line speed.
            Loop("DragClicks", 1, (t, r, s) => { float p = t * 40 % 1f; float e = Mathf.Exp(-p * 26); return (Mathf.Sin(2 * Mathf.PI * 3150 * t) * .5f + Mathf.Sin(2 * Mathf.PI * 5270 * t) * .3f + r * .35f) * e * .8f + Mathf.Sin(2 * Mathf.PI * 1240 * t) * Mathf.Exp(-p * 12) * .25f; }, .01f);
            Loop("ReelTurn", 2, (t, r, s) => { float p = t * 18 % 1f; return s.b[0].Do(r, 2400, 3) * .12f + Mathf.Sin(2 * Mathf.PI * 1850 * t) * Mathf.Exp(-p * 20) * .09f + s.l[0].Do(r, 300) * .2f; }, .02f);
            for (int v = 0; v < 3; v++)
            {
                int q = v; One($"Thunder{v}", 9, (t, r, s) => { float d = .15f + q * .2f; float crack = t < d ? 0 : Mathf.Exp(-(t - d) * (7 - q * 2)) * (q == 0 ? 1 : .5f); float roll = 0; for (int k = 0; k < 6; k++) { float c = d + .3f + k * (.6f + .25f * q) + .2f * Mathf.Sin(k * 7 + q); roll += Mathf.Exp(-Mathf.Pow((t - c) / (.3f + .1f * k), 2)) * (1f - k * .12f); } return s.b[0].Do(r, 1500, .6f) * crack * .9f + s.l[1].Do(s.l[0].Do(r, 95 + 40 * Mathf.Exp(-t)), 160) * 9f * roll; });
                One($"Plop{v}", .7f, (t, r, s) => { float f = Mathf.Lerp(380 + 90 * q, 980 + 150 * q, Mathf.Clamp01(t * 11)); return Mathf.Sin(2 * Mathf.PI * f * t) * Mathf.Exp(-t * 19) * .75f + s.b[0].Do(r, 2900, .8f) * Mathf.Exp(-t * 24) * .6f; });
                One($"Splash{v}", 1.8f, (t, r, s) => { float e = Mathf.Min(1, t * 60) * Mathf.Exp(-t * (3.2f - .4f * q)); return s.b[0].Do(r, 900 + 2400 * Mathf.Exp(-t * 4), .7f) * e * .9f + s.l[0].Do(r, 260) * Mathf.Exp(-t * 7) * 2f + s.b[1].Do(r > .99f ? 9 : 0, 1500, 12) * .7f * Mathf.Exp(-t * 1.6f); });
                One($"Step{v}", .35f, (t, r, s) => s.l[0].Do(r, 300) * Mathf.Exp(-t * 30) * 2.4f + Mathf.Sin(2 * Mathf.PI * (105 + 12 * q) * t) * Mathf.Exp(-t * 24) * .6f + s.b[0].Do(r, 1700, 2) * Mathf.Exp(-t * 60) * .3f);
            }
            One("RodWhoosh", .8f, (t, r, s) => { float e = Mathf.Exp(-Mathf.Pow((t - .24f) / .10f, 2)); return s.b[0].Do(r, 300 + 2100 * e, 2.6f) * e * 1.4f; }); One("LineOut", 2.2f, (t, r, s) => s.b[0].Do(r, 4200 - 1000 * t, 5) * .5f * Mathf.Min(1, t * 20) * Mathf.Exp(-t * 1.4f));
            One("LineSnap", .6f, (t, r, s) => r * Mathf.Exp(-t * 190) + Mathf.Sin(2 * Mathf.PI * (900 - 700 * Mathf.Min(1, t * 6)) * t) * Mathf.Exp(-t * 15) * .6f); One("BaitTick", .25f, (t, r, s) => (Mathf.Sin(2 * Mathf.PI * 1320 * t) + .5f * Mathf.Sin(2 * Mathf.PI * 1980 * t)) * Mathf.Exp(-t * 26) * .35f);
            One("Trophy", 3.2f, (t, r, s) => { float x = 0; float[] f = { 261.63f, 329.63f, 392f, 523.25f, 659.25f }; for (int k = 0; k < 5; k++) { float u = t - k * .12f; if (u > 0) x += (Mathf.Sin(2 * Mathf.PI * f[k] * u) + .35f * Mathf.Sin(4 * Mathf.PI * f[k] * u) + .15f * Mathf.Sin(6 * Mathf.PI * f[k] * u)) * Mathf.Exp(-u * 1.7f) * Mathf.Min(1, u * 90); } return x * .16f; });
            One("UiClick", .09f, (t, r, s) => Mathf.Sin(2 * Mathf.PI * 1700 * t) * Mathf.Exp(-t * 80) * .3f); One("Gull", 1.6f, (t, r, s) => { float x = 0; for (int k = 0; k < 3; k++) { float u = t - k * .5f; if (u > 0 && u < .38f) { float f = 1500 + 500 * Mathf.Sin(u / .38f * Mathf.PI); x += (Mathf.Sin(2 * Mathf.PI * f * u) + .5f * Mathf.Sin(4 * Mathf.PI * f * u)) * Mathf.Sin(u / .38f * Mathf.PI) * .28f; } } return x; });
            int own = Private(); AssetDatabase.Refresh(); Debug.Log($"[LVN] audio: {own} private files taken over"); Debug.Log($"[LVN] audio: {Directory.GetFiles(Dir, "*.wav").Length} WAV files");
        }

        /// <summary>Sounds that may not be in the repository. Any WAV files in GeneratedRaw/audio come in as they are, and without that folder the game plays only what is made here. See docs/WATERSOUNDS.md.</summary>
        public const string Raw = "GeneratedRaw/audio";
        static int Private()
        {
            foreach (var pattern in new[] { "Water_*.wav", "Lever*.wav" }) foreach (var old in Directory.GetFiles(Dir, pattern)) if (!File.Exists($"{Raw}/{Path.GetFileName(old)}")) AssetDatabase.DeleteAsset($"{Dir}/{Path.GetFileName(old)}");
            if (!Directory.Exists(Raw)) return 0; int n = 0; foreach (var f in Directory.GetFiles(Raw, "*.wav")) { File.Copy(f, $"{Dir}/{Path.GetFileName(f)}", true); n++; } return n;
        }

        sealed class St { public Lp[] l = { new(), new(), new() }; public Bp[] b = { new(), new(), new() }; }
        static float Slow(float t, float hz, int seed) => Mathf.PerlinNoise(t * hz * 2, seed * 13.7f) * 2 - 1;
        static void Loop(string n, float sec, Func<float, float, St, float> f, float fade = 1.5f)
        {
            int len = (int)(sec * Sr), fd = (int)(fade * Sr); var a = Render(n, len + fd, f); var o = new float[len * 2]; for (int c = 0; c < 2; c++) for (int i = 0; i < len; i++) { float k = i < fd ? i / (float)fd : 1; o[i * 2 + c] = a[(i) * 2 + c] * Mathf.Sqrt(k) + (i < fd ? a[(len + i) * 2 + c] * Mathf.Sqrt(1 - k) : 0); } Write(n, o);
        }
        static void One(string n, float sec, Func<float, float, St, float> f) { int len = (int)(sec * Sr); var a = Render(n, len, f); for (int i = 0; i < len; i++) { float k = Mathf.Min(1, (len - i) / (Sr * .03f)); a[i * 2] *= k; a[i * 2 + 1] *= k; } Write(n, a); }
        static float[] Render(string n, int len, Func<float, float, St, float> f) { var o = new float[len * 2]; ulong seed = 7; foreach (char c in n) seed = seed * 31 + c; for (int ch = 0; ch < 2; ch++) { var r = new Rng(seed + (ulong)ch * 977); var s = new St(); for (int i = -Sr / 4; i < len; i++) { float v = f(Mathf.Max(0, i) / (float)Sr, r.Value * 2 - 1, s); if (i >= 0) o[i * 2 + ch] = v; } } return o; }
        static void Write(string n, float[] a)
        {
            float peak = 1e-4f; foreach (float v in a) peak = Mathf.Max(peak, Mathf.Abs(v)); float g = .84f / peak; using var w = new BinaryWriter(File.Create($"{Dir}/{n}.wav")); int bytes = a.Length * 3; w.Write(0x46464952); w.Write(36 + bytes); w.Write(0x45564157); w.Write(0x20746d66); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Sr); w.Write(Sr * 6); w.Write((short)6); w.Write((short)24); w.Write(0x61746164); w.Write(bytes);
            foreach (float v in a) { int x = (int)(Mathf.Clamp(v * g, -1, 1) * 8388607); w.Write((byte)x); w.Write((byte)(x >> 8)); w.Write((byte)(x >> 16)); }
        }
    }
}
