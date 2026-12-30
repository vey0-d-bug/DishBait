using System;
using System.Threading;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Feel
{
    /// <summary>Stereo sound on its way from the simulation to a device thread. One writer, one reader, no locks.</summary>
    public sealed class SampleRing
    {
        readonly float[] a; readonly int mask; long written, read; readonly int target, most; bool running; float l, r;
        /// <summary>Times the reader found nothing. For the log.</summary>
        public int Starved { get; private set; }
        public int Waiting => (int)(Volatile.Read(ref written) - Volatile.Read(ref read));
        /// <summary>target = samples to collect before playing, most = where it starts to skip so the delay can't grow.</summary>
        public SampleRing(int target, int most) { int n = 1; while (n < most * 4) n <<= 1; a = new float[n * 2]; mask = n - 1; this.target = target; this.most = most; }
        public void Write(ReadOnlySpan<float> stereo)
        {
            long w = written; int n = stereo.Length / 2; if (w - Volatile.Read(ref read) + n > mask) return;
            for (int i = 0; i < n; i++) { int k = (int)((w + i) & mask) * 2; a[k] = stereo[i * 2]; a[k + 1] = stereo[i * 2 + 1]; } Volatile.Write(ref written, w + n);
        }
        public void Read(Span<float> stereo)
        {
            long at = read, w = Volatile.Read(ref written); int n = stereo.Length / 2; if (w - at > most) at = w - target; if (!running && w - at >= target) running = true;
            for (int i = 0; i < n; i++)
            {
                // Out of samples: the last one fades within a few milliseconds instead of clicking.
                if (running && at < w) { int k = (int)(at++ & mask) * 2; l = a[k]; r = a[k + 1]; } else { if (running) { running = false; Starved++; } l *= .98f; r *= .98f; }
                stereo[i * 2] = l; stereo[i * 2 + 1] = r;
            }
            Volatile.Write(ref read, at);
        }
    }

    /// <summary>A pool of short ringing knocks.</summary>
    public sealed class Knocks
    {
        struct Voice { public float S, C, Ds, Dc, Amp, Fall, Left, Right, Noise; public int Wait; }
        readonly Voice[] v; int next; uint seed = 77; public Knocks(int voices) { v = new Voice[voices]; }
        public void Clear() => Array.Clear(v, 0, v.Length);
        public void Add(float hz, float decay, float amp, int wait, float left = 1, float right = 1, float noise = 0)
        {
            // The quietest voice makes room.
            int at = next; float least = float.MaxValue; for (int i = 0; i < v.Length; i++) { int k = (next + i) % v.Length; if (v[k].Amp < least) { least = v[k].Amp; at = k; if (least <= 0) break; } } next = (at + 1) % v.Length;
            double w = 2 * Math.PI * Math.Min(hz, 20000) / Rate; v[at] = new Voice { S = 0, C = 1, Ds = (float)Math.Sin(w), Dc = (float)Math.Cos(w), Amp = amp, Fall = (float)Math.Exp(-1 / (Math.Max(.0005f, decay) * Rate)), Wait = Math.Max(0, wait), Left = left, Right = right, Noise = noise };
        }
        public const int Rate = 48000;
        public void Mix(Span<float> stereo)
        {
            int n = stereo.Length / 2;
            for (int k = 0; k < v.Length; k++)
            {
                ref var q = ref v[k]; if (q.Amp <= 0) continue; int i = 0; if (q.Wait > 0) { i = Math.Min(n, q.Wait); q.Wait -= i; }
                for (; i < n; i++)
                {
                    float x = q.S; if (q.Noise > 0) { seed = seed * 1664525 + 1013904223; x = x * (1 - q.Noise) + ((int)seed / 2147483648f) * q.Noise; }
                    x *= q.Amp; stereo[i * 2] += x * q.Left; stereo[i * 2 + 1] += x * q.Right; float s = q.S * q.Dc + q.C * q.Ds; q.C = q.C * q.Dc - q.S * q.Ds; q.S = s; q.Amp *= q.Fall;
                }
                if (q.Amp < 1e-5f) q.Amp = 0;
            }
        }
    }

    /// <summary>Noise through a band: rubbing, hiss, spray.</summary>
    public struct Band
    {
        float a, b; uint seed;
        /// <summary>Its own noise, so that two sounds never repeat each other.</summary>
        public Band(uint start) { a = b = 0; seed = start; }
        public float Next(float hz, float q)
        {
            seed = seed * 1664525 + 1013904223; float x = (int)seed / 2147483648f, f = 2 * (float)Math.Sin(Math.PI * Math.Min(hz, 7900) / 48000); b += f * a; float h = x - b - a / q; a += f * h; return a;
        }
    }

    /// <summary>Makes the movement of the two grips, 48000 samples a second: real knocks and vibration, not a rumble preset.</summary>
    public sealed class HapticSynth
    {
        public const int Block = Knocks.Rate / SimRates.MicroHz;
        readonly Knocks knocks = new(24); Band rubL, rubR, sweep, scrape; float up, across, upS, acrossS, rub, bed, hush, wobble, wobbleOn, net, push, along; double hum, wobblePhase;
        public void Clear() { knocks.Clear(); up = across = upS = acrossS = rub = bed = hush = wobbleOn = net = push = along = 0; }

        public void Render(ReadOnlySpan<Cue> cues, in TouchLevels t, in GearFeel gear, Span<float> stereo)
        {
            stereo.Clear(); foreach (var c in cues)
            {
                int at = (int)(c.Offset * Block);
                switch (c.Kind)
                {
                    // Weightless: everything that hums stops, and the tick that follows stands alone.
                    case CueKind.SlackDrop: hush = 1; break;
                    case CueKind.Bite: knocks.Add(c.Hz, c.Decay, c.Strength * .95f, at); break;
                    case CueKind.DragClick: knocks.Add(c.Hz, c.Decay, c.Strength * .45f, at, .35f, 1); break; case CueKind.LooseCoil: case CueKind.TangleTurn: knocks.Add(c.Hz, c.Decay, c.Strength * .8f, at, 1, .35f, .2f); break; // the thumb is on the left trigger
                    // the reel sits nearer one hand
                    case CueKind.NetWater: case CueKind.NetHull: case CueKind.NetKick: case CueKind.NetCreak: knocks.Add(c.Hz, c.Decay, c.Strength * .9f, at, .4f, 1); break; // the right trigger lifts the net
                    default: knocks.Add(c.Hz, c.Decay, c.Strength * .9f, at); break;
                }
            }
            knocks.Mix(stereo); float goUp = t.Up / 30f * gear.Passes, goAcross = t.Across / 30f * gear.Passes, goBed = Math.Clamp(t.TensionN / 40f, 0, 1) * .05f; hush = Math.Max(0, hush - Block / (.12f * Knocks.Rate));
            // One pole at 150 Hz hides the 240 Hz steps of the simulation.
            const float Smooth = .0195f; float loud = 1 - hush; if (t.WobbleHz <= 0) wobbleOn = 0; // a fouled lure stops at once
            else wobbleOn += (Math.Clamp(t.TensionN / 12f, .15f, 1) * .22f * gear.Passes - wobbleOn) * .05f;
            float goNet = t.NetHeld ? NetFeel.Heavy(t.NetLoadN) * .10f : 0, goPush = t.NetHeld ? t.NetPush * .30f : 0, goAlong = t.NetHeld ? t.NetScrape * .25f : 0; bool nets = goNet + goPush + goAlong > 0 || net + push + along > .001f;
            for (int i = 0; i < stereo.Length / 2; i++)
            {
                float k = (i + 1f) / Block, u = up + (goUp - up) * k, a = across + (goAcross - across) * k; upS += (u - upS) * Smooth; acrossS += (a - acrossS) * Smooth; rub += (t.RubStrength - rub) * .002f; bed += (goBed * loud - bed) * (loud < .9f ? .02f : .0005f);
                hum += 55.0 / Knocks.Rate; wobblePhase += t.WobbleHz / (double)Knocks.Rate; wobble = wobbleOn > 0 ? wobbleOn * (.5f + .5f * (float)Math.Sin(2 * Math.PI * wobblePhase)) * (float)Math.Sin(2 * Math.PI * 70 * (hum / 55)) : 0;
                float both = upS + (float)Math.Sin(2 * Math.PI * hum) * bed + wobble * loud, hz = Math.Max(20, t.RubHz), l = 0, r = 0; if (rub > .001f) { l = rubL.Next(hz, 1.4f) * rub * 3; r = rubR.Next(hz * 1.07f, 1.4f) * rub * 3; }
                // Weight is a low hum that grows with it, water a slow rumble, the hull a rough buzz.
                if (nets) { net += (goNet - net) * .0008f; push += (goPush - push) * .001f; along += (goAlong - along) * .003f; float x = (float)Math.Sin(2 * Math.PI * 40 * (hum / 55)) * net + sweep.Next(38, 1.1f) * push * 3 + scrape.Next(210, 1.2f) * along * 3; l += x * .4f; r += x; }
                stereo[i * 2] = Limit(stereo[i * 2] + both + acrossS * .6f + l); stereo[i * 2 + 1] = Limit(stereo[i * 2 + 1] + both - acrossS * .6f + r);
            }
            up = goUp; across = goAcross; if (hum > 1e4) { hum -= 1e4; }
        }
        /// <summary>Straight through up to about half, then it leans over and never passes 1.</summary>
        public static float Limit(float x) { float a = Math.Abs(x); if (a <= .5f) return x; a = .5f + .5f * (float)Math.Tanh((a - .5f) * 2); return x < 0 ? -a : a; }
    }

    /// <summary>The same cues for a pad with two spinning weights. They need about 35 ms to be noticed, so every cue is held that long.</summary>
    public sealed class MotorFeel
    {
        float low, high, lowHold, highHold; public float Low => Show(low); public float High => Show(high);
        public void Clear() => low = high = lowHold = highHold = 0;
        public void Step(ReadOnlySpan<Cue> cues, in TouchLevels t, in GearFeel gear, float dt)
        {
            lowHold -= dt; highHold -= dt; float fall = (float)Math.Exp(-dt / .045f); if (lowHold <= 0) low *= fall; if (highHold <= 0) high *= fall;
            foreach (var c in cues) switch (c.Kind) { case CueKind.SlackDrop: low = high = 0; lowHold = highHold = 0; break; case CueKind.DragClick: Hit(ref high, ref highHold, c.Strength * .45f); break; default: if (c.Hz < 100) Hit(ref low, ref lowHold, c.Strength); else Hit(ref high, ref highHold, c.Strength); break; }
            // A head shake moves the rod itself; that is the heavy motor's work.
            float shake = Math.Min(1, (float)Math.Sqrt(t.Up * t.Up + t.Across * t.Across) / 30f * gear.Passes); if (shake > .08f && shake > low) low = shake;
            if (t.RubStrength > .02f) { if (t.RubHz < 100) low = Math.Max(low, t.RubStrength * .6f); else high = Math.Max(high, t.RubStrength * .5f); }
            if (t.NetHeld) { low = Math.Max(low, Math.Max(.45f * NetFeel.Heavy(t.NetLoadN), .35f * t.NetPush)); high = Math.Max(high, .4f * t.NetScrape); }
        }
        static void Hit(ref float v, ref float hold, float s) { if (s < v) return; v = s; hold = .035f; }
        /// <summary>Under .12 these motors don't turn at all.</summary>
        static float Show(float v) => v < .03f ? 0 : Math.Min(1, .12f + .88f * v);
    }

    /// <summary>For mouse and keyboard: the rod tip trembles as a real one would, a light spring with a 9 Hz beat.</summary>
    public sealed class TipShake
    {
        const float W = 2 * 3.14159265f * 9, Damping = .16f; float x, y, vx, vy;
        /// <summary>Metres across the rod and up, to add to the drawn tip. The simulation never sees it.</summary>
        public float Across => Math.Clamp(x, -.03f, .03f); public float Up => Math.Clamp(y, -.03f, .03f);
        public void Clear() => x = y = vx = vy = 0;
        public void Step(ReadOnlySpan<Cue> cues, in TouchLevels t, float dt)
        {
            foreach (var c in cues) { if (c.OfNet || c.Kind is CueKind.DragClick or CueKind.LooseCoil or CueKind.TangleTurn) continue; float s = c.Strength * (c.Kind == CueKind.SlackDrop ? .35f : c.Kind is CueKind.Bite or CueKind.HeadShake ? -.9f : -.45f); vy += s; vx += s * .25f; }
            vx += (t.Across * .12f - 2 * Damping * W * vx - W * W * x) * dt; vy += (t.Up * .12f - 2 * Damping * W * vy - W * W * y) * dt; x += vx * dt; y += vy * dt;
        }
    }

    /// <summary>The last four seconds on the line, for the optional line meter.</summary>
    public sealed class LineTrace
    {
        public const int Length = 240; readonly float[] top = new float[Length], bottom = new float[Length]; readonly CueKind?[] mark = new CueKind?[Length]; readonly float[] size = new float[Length]; int at, steps; float peak = 5;
        /// <summary>Newtons at the top of the meter.</summary>
        public float FullScale => peak;
        /// <summary>Turns loose on the spool, and turns knotted.</summary>
        public float Loose { get; private set; } public float Tangle { get; private set; } /** Newtons in the landing net, and whether a fish is in it. */ public float NetN { get; private set; } public bool NetFish { get; private set; }
        public void Clear() { Array.Clear(top, 0, Length); Array.Clear(bottom, 0, Length); Array.Clear(mark, 0, Length); at = steps = 0; peak = 5; Loose = Tangle = NetN = 0; NetFish = false; }
        /// <summary>age 0 = now.</summary>
        public void Get(int age, out float low, out float high, out CueKind? cue, out float strength) { int i = ((at - age) % Length + Length) % Length; low = bottom[i]; high = top[i]; cue = mark[i]; strength = size[i]; }
        public void Step(ReadOnlySpan<Cue> cues, in TouchLevels t)
        {
            float tension = t.TensionN; Loose = t.LooseTurns; Tangle = t.TangleTurns; NetN = t.NetLoadN; NetFish = t.NetFish;
            if (steps++ % SimRates.MicroPerMeso == 0) { at = (at + 1) % Length; top[at] = bottom[at] = tension; mark[at] = null; size[at] = 0; }
            top[at] = Math.Max(top[at], tension); bottom[at] = Math.Min(bottom[at], tension); foreach (var c in cues) if (!c.OfNet && c.Kind is not (CueKind.DragClick or CueKind.Grain or CueKind.TangleTurn) && c.Strength > size[at]) { mark[at] = c.Kind; size[at] = c.Strength; }
            peak = Math.Max(5, Math.Max(tension * 1.2f, peak * .9995f));
        }
    }
}
