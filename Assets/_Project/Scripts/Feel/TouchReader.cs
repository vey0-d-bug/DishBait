using System;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Feel
{
    public enum LineKind : byte { Mono, Braid, Fluoro }

    /// <summary>The parts of rod, reel and line that change what reaches the hand. The game fills it from the player's gear.</summary>
    public struct GearFeel
    {
        public LineKind Line; public float LineDiameterMm, LineDensity, StretchPercent;
        /// <summary>0..1, the rod's own.</summary>
        public float RodSensitivity;
        /// <summary>Clicks of the drag in one turn of the spool.</summary>
        public float DragClicksPerTurn;
        /// <summary>Notes of the whine in one turn of the spool, from bearings and brake. 0 for a spinning reel, whose spool stands still. 12 is our own estimate.</summary>
        public int WhinePerTurn;
        /// <summary>The bottom rod of the Jersey reef: 0.20 mm braid.</summary>
        public static GearFeel Default => new() { Line = LineKind.Braid, LineDiameterMm = .20f, LineDensity = .97f, StretchPercent = 3.5f, RodSensitivity = .85f, DragClicksPerTurn = 30, WhinePerTurn = 12 };
        /// <summary>Share of a sharp knock that arrives. Stretch swallows it: braid passes nearly everything, wet mono less than half.</summary>
        public readonly float Passes => Math.Clamp(RodSensitivity, .1f, 1) * (float)Math.Exp(-Math.Max(0, StretchPercent) / 28f);
        /// <summary>Highest frequency that still arrives, Hz.</summary>
        public readonly float TopHz => 1400f * (float)Math.Exp(-Math.Max(0, StretchPercent) / 11f) + 160f;
        /// <summary>Kilograms per metre.</summary>
        public readonly float MassPerMetre => LineDensity * 1000f * (float)Math.PI * .25f * LineDiameterMm * LineDiameterMm * 1e-6f;
    }

    public enum CueKind : byte { Knock, Grain, WeedPop, Bite, SlackDrop, DragClick, LooseCoil, Tangle, TangleTurn, TangleFree, HeadShake, NetWater, NetHull, NetKick, NetCreak, NetDrain }

    /// <summary>
    /// Finds the single blows in a push that never quite stops. A fish on the line pushes in every step; what a hand notices is each swing of it: a clear rise, passed on when it falls again or after 50 ms.
    /// </summary>
    public struct Beat
    {
        float low, peak, age; bool rising;
        public bool Step(float push, float least, float dt, out float blow)
        {
            blow = 0; if (!rising) { low = Math.Min(low, push); if (push < 2 * low + least) return false; rising = true; peak = push; age = 0; return false; }
            peak = Math.Max(peak, push); age += dt; if (push > .6f * peak && age < .05f) return false; blow = peak; low = push; rising = false; return true;
        }
    }

    /// <summary>One thing the hand should notice. Haptics, rumble, sound, rod-tip shake and the line meter are all made from these, so no player gets more than another.</summary>
    public struct Cue
    {
        public CueKind Kind; public SubstrateId Substrate;
        /// <summary>0..1 after the line and rod took their share.</summary>
        public float Strength;
        /// <summary>Where in the micro step it falls, 0..1.</summary>
        public float Offset;
        /// <summary>Hz and seconds of the knock in the grip.</summary>
        public float Hz, Decay;
        public double Time;
        /// <summary>Comes from the landing net, so it is in the other hand and not on the line.</summary>
        public readonly bool OfNet => Kind >= CueKind.NetWater;
    }

    /// <summary>What goes on all the time, between cues.</summary>
    public struct TouchLevels
    {
        public float TensionN, DragLoad, DragRpm, RubStrength, RubHz, WobbleHz, SlackSeconds, SpoolRpm, LooseTurns, TangleTurns;
        /// <summary>The landing net: weight in the mesh, and 0..1 of water pushing on it and of the hoop rubbing along a hull. NetHeld is false while a mate holds it.</summary>
        public float NetLoadN, NetPush, NetScrape; public bool NetHeld, NetFish;
        /// <summary>Rod-tip acceleration without gravity and slow swings, m/s2: across the rod and up.</summary>
        public float Across, Up;
    }

    /// <summary>
    /// Turns the touch signal of workstream 02 into cues, 240 times a second. Everything here is read out of the signal: nothing is scripted,
    /// and nothing says "bite" except the push a mouth really gave the line.
    /// </summary>
    public sealed class TouchReader
    {
        /// <summary>How each bottom feels: lowest and highest Hz and ring time in the grip, and the size of its bumps in metres. Silt to bedrock follow docs/05 section 2.1; timber, weed and steel are our own estimates.</summary>
        public static (float Low, float High, float Decay, float Bump) Feel(SubstrateId s) => s switch
        {
            SubstrateId.Silt => (20, 45, .055f, 0), SubstrateId.Sand => (80, 160, .010f, .0015f), SubstrateId.Gravel => (80, 160, .014f, .015f),
            SubstrateId.Cobble => (180, 350, .012f, .12f), SubstrateId.Bedrock => (180, 350, .009f, .06f), SubstrateId.Timber => (110, 190, .020f, .04f),
            SubstrateId.DenseWeed => (25, 60, .040f, 0), SubstrateId.ArtificialReef => (240, 350, .045f, .09f), _ => (60, 120, .02f, 0),
        };
        /// <summary>An 8 oz sinker landing at 2 m/s, newton-seconds: the strongest knock.</summary>
        public const float FullKnock = .45f;
        /// <summary>A hard take, newton-seconds.</summary>
        public const float FullBite = .15f;
        const float Dt = 1f / SimRates.MicroHz;

        public GearFeel Gear = GearFeel.Default; public TouchLevels Levels;
        readonly Cue[] cues = new Cue[64]; int count; public ReadOnlySpan<Cue> Cues => cues.AsSpan(0, count);
        /// <summary>The fish is on the hook. Its tugs are then a fight and no longer a bite.</summary>
        public bool Hooked; Beat tug; float sinceTouch = 1, mean, clicks, bumps, weedTension, coils, knots; bool slack; SubstrateId last; float3 slow; bool started; uint pattern = 1;

        public void Clear() { count = 0; Levels = default; tug = default; Hooked = false; sinceTouch = 1; mean = clicks = bumps = weedTension = coils = knots = 0; slack = false; last = SubstrateId.None; slow = default; started = false; pattern = 1; }

        /// <summary>Starts a new micro step. Several frames may follow when 02 ran ahead.</summary>
        public void Begin() => count = 0;

        /// <summary>A step without a frame: nothing is in the player's hands.</summary>
        public void Idle() { Levels = default; mean *= .97f; started = false; last = SubstrateId.None; tug = default; }

        /// <summary>lureSpeed in m/s and wobble in Hz come from the lure telemetry. rodRight is the direction across the rod, in the world.</summary>
        public void Step(in TactileTelemetryFrame f, float lureSpeed, float wobbleHz, float3 rodRight)
        {
            Reel(f, !started); float pass = Gear.Passes; sinceTouch += Dt;
            // Below about 20 Hz a grip can't show it, and the rod on screen already does.
            if (!started) { slow = f.RodTipAccel; mean = f.LineTensionN; started = true; } float k = 1 - (float)Math.Exp(-2 * Math.PI * 20 * Dt); slow = new float3(slow.x + (f.RodTipAccel.x - slow.x) * k, slow.y + (f.RodTipAccel.y - slow.y) * k, slow.z + (f.RodTipAccel.z - slow.z) * k);
            float ax = f.RodTipAccel.x - slow.x, ay = f.RodTipAccel.y - slow.y, az = f.RodTipAccel.z - slow.z; Levels.Across = ax * rodRight.x + ay * rodRight.y + az * rodRight.z; Levels.Up = ay;
            Levels.DragLoad = f.DragLoad; Levels.DragRpm = f.DragRpm; Levels.WobbleHz = wobbleHz;

            // A bait taken on the drop goes weightless before anything else: the pull is gone from one moment to the next.
            bool gone = f.LineTensionN < .25f * mean; if (gone && !slack && mean > 1f) Add(CueKind.SlackDrop, SubstrateId.None, Math.Clamp(mean / 10f, .3f, 1) * pass, 0, 0, 0, f.Time);
            slack = gone && (slack || mean > 1f); Levels.SlackSeconds = f.LineTensionN < .2f ? Levels.SlackSeconds + Dt : 0; mean += (f.LineTensionN - mean) * (1 - (float)Math.Exp(-Dt / .2f)); Levels.TensionN = f.LineTensionN;

            if (tug.Step(f.BiteImpulse, .0008f, Dt, out float blow)) { if (Hooked) Add(CueKind.HeadShake, SubstrateId.None, Size(blow, FullBite) * pass, 0, 140, .016f, f.Time); else Add(CueKind.Bite, SubstrateId.None, Size(blow, FullBite) * pass, 0, 260, .009f, f.Time); }
            Bottom(f, lureSpeed, pass);

            float turn = Math.Abs(f.DragRpm) / 60f * Gear.DragClicksPerTurn * Dt; if (turn > 0) { float from = clicks; clicks += turn; for (int i = 1; i <= (int)clicks; i++) Add(CueKind.DragClick, SubstrateId.None, Math.Clamp(.25f + .5f * f.DragLoad, 0, 1), Math.Clamp((i - from) / turn, 0, .999f), 200, .004f, f.Time); clicks -= (int)clicks; }
        }

        /// <summary>
        /// Backlash. Loose coils tick against the frame, one for every half turn more, stronger the more there are; how many the spool stands is not ours to know.
        /// Then the jolt of the knot, a tick for every turn picked out, and the spool coming free. The hand holds the reel itself, so line and rod take no share.
        /// </summary>
        void Reel(in TactileTelemetryFrame f, bool first)
        {
            float loose = Math.Max(0, f.LooseTurns), tangle = Math.Max(0, f.TangleTurns); Levels.SpoolRpm = f.SpoolRpm; Levels.LooseTurns = loose; Levels.TangleTurns = tangle;
            if (first) { coils = (float)Math.Floor(loose * 2); knots = tangle; return; } // it was like this before we looked
            if (tangle > 0 && knots <= 0) Add(CueKind.Tangle, SubstrateId.None, .9f, 0, 48, .030f, f.Time);
            else if (tangle <= 0 && knots > 0) Add(CueKind.TangleFree, SubstrateId.None, .4f, 0, 170, .010f, f.Time);
            else if (Math.Ceiling(tangle) < Math.Ceiling(knots)) Add(CueKind.TangleTurn, SubstrateId.None, .22f, 0, 130, .008f, f.Time);
            knots = tangle; float n = loose * 2;
            if (n >= coils + 1) { coils = (float)Math.Floor(n); if (tangle <= 0) Add(CueKind.LooseCoil, SubstrateId.None, .12f + .7f * Much(loose), 0, 150, .007f, f.Time); }
            else if (n < coils - .5f) coils = (float)Math.Floor(n);
        }
        /// <summary>0..1: more loose line always feels like more, without a point where it is too much. That point belongs to 02.</summary>
        public static float Much(float looseTurns) => 1 - (float)Math.Exp(-Math.Max(0, looseTurns) / 3);

        void Bottom(in TactileTelemetryFrame f, float speed, float pass)
        {
            var s = f.Substrate; bool touch = f.ContactImpulse > 1e-5f && s != SubstrateId.None; Levels.RubStrength = 0;
            if (last == SubstrateId.DenseWeed && !(touch && s == SubstrateId.DenseWeed)) { if (f.LineTensionN < .7f * weedTension) Add(CueKind.WeedPop, SubstrateId.DenseWeed, Math.Clamp(weedTension / 15f, .2f, 1) * pass, 0, 95, .018f, f.Time); weedTension = 0; }
            if (!touch) { last = SubstrateId.None; return; }
            var (low, high, decay, bump) = Feel(s); float size = Size(f.ContactImpulse, FullKnock), soft = s is SubstrateId.Silt or SubstrateId.DenseWeed ? .6f : 1;
            // Harder knocks sound higher, as they do on real stone.
            if (sinceTouch > .03f) Add(CueKind.Knock, s, size * soft * pass, 0, low + (high - low) * size, decay, f.Time);
            else if (speed > .02f)
            {
                float push = Size(f.ContactImpulse * SimRates.MicroHz * .1f, FullKnock) * soft * pass, rate = bump > 0 ? speed / bump : 0;
                if (rate == 0 || rate > 60) { Levels.RubStrength = push * .5f * Math.Clamp(speed / .4f, .2f, 1); Levels.RubHz = (low + high) * .5f; }
                else { bumps += rate * Dt * (.55f + .9f * Next()); if (bumps >= 1) { bumps -= 1; float q = .5f + .5f * Next(); Add(CueKind.Grain, s, push * q, Next(), low + (high - low) * q, decay, f.Time); } }
            }
            if (s == SubstrateId.DenseWeed) weedTension = Math.Max(weedTension * .995f, f.LineTensionN); last = s; sinceTouch = 0;
        }

        /// <summary>The hand feels a push four times as strong as twice as strong.</summary>
        static float Size(float ns, float full) => (float)Math.Sqrt(Math.Clamp(ns / full, 0, 1));
        /// <summary>Uneven spacing of stones. It decides how the bottom feels, and nothing in the world.</summary>
        float Next() { pattern ^= pattern << 13; pattern ^= pattern >> 17; pattern ^= pattern << 5; return (pattern & 0xFFFFFF) / 16777216f; }
        void Add(CueKind kind, SubstrateId s, float strength, float offset, float hz, float decay, double time)
        {
            Add(new Cue { Kind = kind, Substrate = s, Strength = Math.Min(1, strength), Offset = offset, Hz = hz, Decay = decay, Time = time });
        }
        /// <summary>One more cue for this micro step, from outside the touch signal. Call it after the step.</summary>
        public void Add(in Cue c) { if (count < cues.Length && c.Strength > .004f) cues[count++] = c; }
    }
}
