using System;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Feel
{
    /// <summary>Where the ears are. In VR this is the head, on a monitor the camera.</summary>
    public struct Ears { public float3 Position; public quaternion Rotation; public bool UnderWater; }

    /// <summary>
    /// Makes the sounds of line, reel, bottom and water from the simulation itself, 48000 samples a second: the drag clicks when the spool really turns,
    /// and the line hums at the note its pull and thickness give. It plays through the game's own sound, so it is silent while the game is muted.
    /// </summary>
    public sealed class SoundSynth
    {
        const int Rate = Knocks.Rate, Block = HapticSynth.Block;
        struct Burst { public Band Noise; public float Hz, Q, Tone, Gain, Left, Right, Attack, Length, Age; public int Wait; public double Phase; public bool Lasting; }
        readonly Knocks knocks = new(48); readonly Burst[] bursts = new Burst[24]; Band hiss, rub, sweep, along; float sweepLevel, alongLevel;  float hissLevel, rubLevel, humLevel, dull, whine, rpm; double spin; double p1, p2, p3; float l1, r1; uint pieces;
        /// <summary>Recordings to use in place of made-up sounds, or null. Set once, before the first sound.</summary>
        public Takes Takes;
        public void Clear() { Takes?.Clear(); knocks.Clear(); Array.Clear(bursts, 0, bursts.Length); hissLevel = rubLevel = humLevel = whine = rpm = sweepLevel = alongLevel = 0; }

        /// <summary>
        /// The hum of a line in wind. The wind sheds eddies at .2 x speed / thickness, and the line answers with the nearest notes it has as a string,
        /// which rise with the root of pull over weight per metre. Hz of three neighbouring notes and how loud, 0..1.
        /// </summary>
        public static float Hum(in GearFeel g, float tensionN, float airMetres, float windAcross, out float3 notes)
        {
            notes = default; if (tensionN < .5f || airMetres < .5f || windAcross < 1.5f) return 0; float first = (float)Math.Sqrt(tensionN / g.MassPerMetre) / (2 * airMetres), eddies = .2f * windAcross / (g.LineDiameterMm * .001f), n = Math.Max(2, (float)Math.Round(eddies / first));
            notes = new float3(first * (n - 1), first * n, first * (n + 1)); return Math.Clamp((windAcross - 1.5f) / 12f, 0, 1) * Math.Clamp(tensionN / 25f, .1f, 1);
        }

        /// <summary>
        /// The whine of a turning spool: its note follows the spool exactly, WhinePerTurn times a turn. A drop of 2 m/s hums near 220 Hz, a hard cast sings near 3000. Coming in it is quieter, because the handle holds the speed. Loudness 0..1.
        /// </summary>
        public static float Whine(in GearFeel g, float spoolRpm, out float hz) { float n = Math.Min(40000, Math.Abs(spoolRpm)); hz = n / 60 * g.WhinePerTurn; return g.WhinePerTurn <= 0 || n < 120 ? 0 : Math.Min(1, (float)Math.Pow(n / 15000, .6)) * (spoolRpm > 0 ? 1 : .35f); }

        /// <summary>How loud a sound of the water arrives and when. Above the surface only what breaks it can be heard.</summary>
        public static float Arrives(in AcousticImpulseEvent e, in Ears ears, out float seconds)
        {
            float dx = e.Origin.x - ears.Position.x, dy = e.Origin.y - ears.Position.y, dz = e.Origin.z - ears.Position.z, r = Math.Max(1, (float)Math.Sqrt(dx * dx + dy * dy + dz * dz)); seconds = r / (ears.UnderWater ? 1500f : 343f);
            bool surface = e.Type is ImpulseType.Splashdown or ImpulseType.SurfacePop or ImpulseType.FishStrike ? e.Origin.y > -.5f : e.Type is ImpulseType.HullBang or ImpulseType.Footstep or ImpulseType.MotorWhine && e.Origin.y > -1.5f; if (!ears.UnderWater && !surface) return 0;
            // 170 dB at the ear is as loud as the game gets. Above water the same splash is heard through air.
            float g = (float)Math.Pow(10, (e.SplDb - 20 * Math.Log10(r) - (ears.UnderWater ? 170 : 160)) / 20); return Math.Min(.9f, (float)Math.Pow(g, .6f)); // quiet things stay audible
        }

        public void Hear(in AcousticImpulseEvent e, in Ears ears)
        {
            float g = Arrives(e, ears, out float late); if (g < .003f) return; float3 right = SpaceFormulas.Turn(ears.Rotation, new float3(1, 0, 0)); float dx = e.Origin.x - ears.Position.x, dy = e.Origin.y - ears.Position.y, dz = e.Origin.z - ears.Position.z, r = Math.Max(.3f, (float)Math.Sqrt(dx * dx + dy * dy + dz * dz));
            // Sound is so fast in water that ears can barely tell left from right there.
            float pan = (dx * right.x + dy * right.y + dz * right.z) / r * (ears.UnderWater ? .25f : .8f), left = (float)Math.Sqrt((1 - pan) * .5f) * 1.414f, rgt = (float)Math.Sqrt((1 + pan) * .5f) * 1.414f; int wait = (int)(late * Rate);
            float low = Math.Max(20, e.FreqHzBand.x), high = Math.Max(low * 1.05f, e.FreqHzBand.y), mid = (float)Math.Sqrt(low * high), q = Math.Clamp(mid / (high - low), .5f, 12);
            if (Takes != null && Recorded(e, g, wait, left, rgt)) return;
            switch (e.Type)
            {
                case ImpulseType.BottomKnock: knocks.Add(mid, .02f, g * .8f, wait, left, rgt, .15f); knocks.Add(mid * 2.3f, .009f, g * .4f, wait, left, rgt, .2f); return;
                case ImpulseType.Rattle: for (int i = 0; i < 5; i++) knocks.Add(mid * (1 + .13f * i), .006f, g * .4f, wait + i * 310, left, rgt, .3f); return;
                case ImpulseType.HullBang: knocks.Add(low, .16f, g * .8f, wait, left, rgt); knocks.Add(low * 2.7f, .07f, g * .4f, wait, left, rgt, .1f); break;
                case ImpulseType.Footstep: knocks.Add(mid, .03f, g * .6f, wait, left, rgt, .2f); return;
                case ImpulseType.Splashdown: case ImpulseType.SurfacePop: case ImpulseType.FishStrike: for (int i = 0; i < 4; i++) knocks.Add(420 + 230 * i, .02f, g * .22f, wait + 900 + i * 1700, left, rgt); break; // bubbles closing
            }
            bool lasting = e.Type is ImpulseType.MotorWhine or ImpulseType.Cavitation or ImpulseType.LineHum; int at = 0; for (int i = 0; i < bursts.Length; i++) { if (bursts[i].Gain <= 0) { at = i; break; } if (bursts[i].Gain < bursts[at].Gain) at = i; }
            // Lasting sounds are posted every 0.1 s: each piece runs a little into the next, and the tone follows the clock so the pieces join.
            float len = lasting ? .1f : Math.Clamp(e.DurationSeconds, .02f, 3); bursts[at] = new Burst { Noise = new Band(pieces += 0x9E3779B9), Hz = mid, Q = q, Gain = g, Left = left, Right = rgt, Attack = lasting ? .03f : .002f, Length = len, Wait = wait, Lasting = lasting, Tone = e.Type is ImpulseType.MotorWhine or ImpulseType.LineHum ? .7f : 0, Phase = e.Time * mid % 1 };
        }

        /// <summary>The same event from a recording, if there is one. The louder it was made, the bigger the splash that is chosen, not only the volume.</summary>
        bool Recorded(in AcousticImpulseEvent e, float g, int wait, float left, float right)
        {
            switch (e.Type)
            {
                case ImpulseType.FishStrike when Takes.Has(Take.FishSplash): Takes.Play(Take.FishSplash, g * .9f, wait, left, right, e.SplDb > 160 ? .88f : 1); return true;
                case ImpulseType.Splashdown when e.Source == SourceTag.Tackle && Takes.Has(Take.Plop): Takes.Play(Take.Plop, g * .8f, wait, left, right); return true;
                case ImpulseType.Splashdown when Takes.Has(Take.Splash): Takes.Play(e.SplDb > 175 && Takes.Has(Take.BigSplash) ? Take.BigSplash : Take.Splash, g * .8f, wait, left, right, 1.1f); return true;
                case ImpulseType.SurfacePop when e.DurationSeconds > .3f && Takes.Has(Take.Drain): Takes.Play(Take.Drain, g * .8f, wait, left, right); return true;
                case ImpulseType.HullBang when Takes.Has(Take.HullKnock): Takes.Play(Take.HullKnock, g * .8f, wait, left, right, 1.15f); return true;
                case ImpulseType.Footstep when Takes.Has(Take.Step): return true; // the game's own footfalls are heard already
                default: return false;
            }
        }

        /// <summary>The hoop meeting water or hull, and water running out of the mesh. Fish don't get these: this is only for the ears. Levels are our own estimates.</summary>
        public void Hear(in NetSound s, in Ears ears)
        {
            float db = (float)Math.Log10(Math.Max(.01f, s.Speed)); Hear(s.Kind switch
            {
                CueKind.NetHull => new AcousticImpulseEvent { Origin = s.At, Type = ImpulseType.HullBang, FreqHzBand = new float2(230, 900), SplDb = 140 + 25 * db, DurationSeconds = .06f },
                CueKind.NetDrain => new AcousticImpulseEvent { Origin = s.At, Type = ImpulseType.SurfacePop, FreqHzBand = new float2(900, 5000), SplDb = 122 + 20 * db, DurationSeconds = .6f },
                _ => new AcousticImpulseEvent { Origin = s.At, Type = ImpulseType.Splashdown, FreqHzBand = new float2(250, 2500), SplDb = 136 + 30 * db, DurationSeconds = .12f + .1f * Math.Min(3, s.Speed) },
            }, ears);
        }
        /// <summary>What the net's own mesh and handle make heard: a wet slap for a kick, a tick of the handle for weight.</summary>
        public void Net(in Cue c)
        {
            if (c.Kind == CueKind.NetKick && Takes != null && Takes.Has(Take.FishFlop)) Takes.Play(Take.FishFlop, .55f * c.Strength, 0, .8f, 1); else if (c.Kind == CueKind.NetKick) { knocks.Add(240, .016f, .20f * c.Strength, 0, .8f, 1, .75f); knocks.Add(95, .03f, .12f * c.Strength, 0, .8f, 1); } else if (c.Kind == CueKind.NetCreak) knocks.Add(620, .012f, .10f * c.Strength, 0, .8f, 1, .25f);
        }

        /// <summary>airMetres = line between rod tip and water. windAcross = wind across it, m/s. lineSpeed = through the guides, m/s.</summary>
        public void Render(ReadOnlySpan<Cue> cues, in TouchLevels t, in GearFeel gear, float airMetres, float windAcross, float lineSpeed, bool underWater, Span<float> stereo)
        {
            stereo.Clear(); float air = underWater ? .12f : 1; foreach (var c in cues)
            {
                int at = (int)(c.Offset * Block); switch (c.Kind)
                {
                    case CueKind.DragClick when Takes != null && Takes.Has(Take.DragClick): Takes.Play(Take.DragClick, .55f * (.35f + .65f * c.Strength) * air, at, .8f, 1, 1, .02f); break;
                    case CueKind.DragClick: knocks.Add(3150, .0032f, .16f * c.Strength * air, at, .8f, 1, .35f); knocks.Add(1240, .006f, .07f * c.Strength * air, at, .8f, 1); break;
                    case CueKind.Knock: case CueKind.Grain: { bool steel = c.Substrate == SubstrateId.ArtificialReef; float s = c.Strength * (c.Kind == CueKind.Knock ? .16f : .09f); knocks.Add(Math.Min(gear.TopHz, c.Hz * 3), .012f, s, at, 1, 1, .1f); if (steel) knocks.Add(Math.Min(gear.TopHz, 1180), .12f, s * .35f, at); break; }
                    case CueKind.WeedPop: knocks.Add(310, .014f, .14f * c.Strength, at, 1, 1, .3f); break;
                    case CueKind.LooseCoil: case CueKind.TangleTurn: knocks.Add(900, .005f, .13f * c.Strength * air, at, 1, .8f, .55f); break;
                    case CueKind.Tangle: knocks.Add(190, .028f, .22f * c.Strength * air, at, 1, .8f, .25f); knocks.Add(1500, .008f, .12f * c.Strength * air, at, 1, .8f, .5f); break;
                    case CueKind.TangleFree: knocks.Add(700, .010f, .14f * c.Strength * air, at, 1, .8f, .2f); break;
                    case CueKind.HeadShake: knocks.Add(Math.Min(gear.TopHz, 340), .014f, .07f * c.Strength, at, 1, 1, .15f); break;
                    case CueKind.Bite: knocks.Add(Math.Min(gear.TopHz, 620), .010f, .15f * c.Strength, at, 1, 1, .15f); break;
                }
            }
            bool real = Takes != null && Takes.HasReel; if (Takes != null) Takes.Mix(stereo); knocks.Mix(stereo); float goHum = Hum(gear, t.TensionN, airMetres, windAcross, out var notes) * (real ? .018f : .05f) * air, goRub = t.RubStrength * .08f, rough = gear.Line == LineKind.Braid ? 1 : .25f, goHiss = Math.Clamp(lineSpeed / 3f, 0, 1) * Math.Clamp(t.TensionN / 40f, .05f, 1) * .10f * rough * air, hissHz = 2600 + 900 * Math.Clamp(lineSpeed, 0, 4);
            for (int b = 0; b < bursts.Length; b++)
            {
                ref var q = ref bursts[b]; if (q.Gain <= 0) continue; int i = 0; if (q.Wait > 0) { i = Math.Min(Block, q.Wait); q.Wait -= i; }
                for (; i < Block; i++) { q.Age += 1f / Rate; q.Phase += q.Hz / Rate; float e = q.Lasting ? Math.Min(1, q.Age / q.Attack) * Math.Clamp((q.Length + q.Attack - q.Age) / q.Attack, 0, 1) : Math.Min(1, q.Age / q.Attack) * (float)Math.Exp(-q.Age * 4 / q.Length), x = (q.Noise.Next(q.Hz, q.Q) * (1 - q.Tone) * (q.Lasting && e > 0 ? 1 / (float)Math.Sqrt(e) : 1) + (float)Math.Sin(2 * Math.PI * q.Phase) * q.Tone * .5f) * e * q.Gain * .5f; stereo[i * 2] += x * q.Left; stereo[i * 2 + 1] += x * q.Right; }
                if (q.Age > (q.Lasting ? q.Length + q.Attack : q.Length * 2)) q.Gain = 0;
            }
            dull += ((underWater ? .055f : 1) - dull) * .2f; bool sings = goHum > 0 || humLevel > 1e-4f, rubs = goRub > 0 || rubLevel > 1e-4f, hisses = goHiss > 0 || hissLevel > 1e-4f; if (notes.y > 0) last = notes;
            float goWhine = Whine(gear, t.SpoolRpm, out _) * .10f * air, goRpm = Math.Min(40000, Math.Abs(t.SpoolRpm)); if (real) { /* coming in, the gears are what is heard, so it is no quieter than going out */ Takes.Reel(stereo, t.SpoolRpm, Math.Min(1.2f, goWhine / .10f * (t.SpoolRpm < 0 ? 11 : 1.5f))); goWhine = 0; whine = 0; } bool whines = goWhine > 0 || whine > 1e-4f; if (!whines) { whine = 0; rpm = goRpm; } else if (whine <= 1e-4f) rpm = goRpm;
            float goSweep = t.NetPush * .10f, goAlong = t.NetScrape * .09f; bool nets = goSweep + goAlong > 0 || sweepLevel + alongLevel > 1e-4f;
            for (int i = 0; i < Block; i++)
            {
                float x = 0; if (nets) { sweepLevel += (goSweep - sweepLevel) * .0005f; alongLevel += (goAlong - alongLevel) * .002f; x += sweep.Next(420, 1) * sweepLevel * 2 + along.Next(1150, 1.8f) * alongLevel * 2; } if (sings) { humLevel += (goHum - humLevel) * .0004f; p1 += last.x / Rate; p2 += last.y / Rate; p3 += last.z / Rate; x += humLevel * ((float)Math.Sin(2 * Math.PI * p2) + .45f * (float)Math.Sin(2 * Math.PI * p1) + .45f * (float)Math.Sin(2 * Math.PI * p3)); }
                // The note glides between two steps of the simulation. Two tones a little apart in strength once a turn: no spool runs perfectly true.
                if (whines) { whine += (goWhine - whine) * .002f; rpm += (goRpm - rpm) * .004f; spin += rpm / 60 / Rate; double a = 2 * Math.PI * spin; x += whine * (.85f + .15f * (float)Math.Sin(a)) * ((float)Math.Sin(a * gear.WhinePerTurn) + .35f * (float)Math.Sin(2 * a * gear.WhinePerTurn)); }
                if (hisses) { hissLevel += (goHiss - hissLevel) * .001f; x += hiss.Next(hissHz, 2.2f) * hissLevel; } if (rubs) { rubLevel += (goRub - rubLevel) * .002f; x += rub.Next(Math.Max(60, t.RubHz * 3), 1.2f) * rubLevel * 3; }
                l1 += (stereo[i * 2] + x - l1) * dull; r1 += (stereo[i * 2 + 1] + x - r1) * dull; stereo[i * 2] = HapticSynth.Limit(l1); stereo[i * 2 + 1] = HapticSynth.Limit(r1);
            }
            spin %= 1; if (p1 > 1e5) { p1 %= 1; p2 %= 1; p3 %= 1; }
        }
        float3 last;
    }
}
