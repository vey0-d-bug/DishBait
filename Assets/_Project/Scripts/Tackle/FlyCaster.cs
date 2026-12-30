using Unity.Mathematics;

namespace Leviathan.Tackle
{
    public enum CastPhase : byte { /** Rod low, line on the water or in the hand. */ Fishing, Lift, Back, BackWait, Forward, Lay, /** Flicking the line on the water up or down the river. */ Mend }

    /// <summary>
    /// The easy cast, and the AI angler's arms: it moves rod and line hand the way a practised caster does and leaves the rest to FlySim. It only sets where the hands go.
    /// Wind, too little line, or a pause of the wrong length still spoil the cast. PauseError makes it cast badly on purpose.
    /// </summary>
    public sealed class FlyCaster
    {
        // Angles are from straight up, towards the target.
        const double Low = 1.40;
        /// <summary>Where the strokes start and stop, how long they take and how far the hand travels, for a cast of 16 to 18 m. Found by trying many on this rod and line; see docs/FLY.md.</summary>
        public double LiftTo = 0.652, BackStop = -0.757, ForwardStop = 0.71, Arm = 0.531, BackSeconds = 0.249, ForwardSeconds = 0.308, Haul = 0.024, Release = 0.082, LowerAfter = 0.81, Stop = 0.165;
        /// <summary>Seconds added to the pause behind: below zero starts forward too early.</summary>
        public double PauseError;
        /// <summary>1 = the usual power.</summary>
        public double Power = 1;
        public CastPhase Phase { get; private set; } = CastPhase.Fishing; public bool Busy => Phase != CastPhase.Fishing;
        /// <summary>Rod angle and how far the hand is forward of the shoulder.</summary>
        public double Angle { get; private set; } = Low; public double Reach { get; private set; } = 0.35;
        double near, far, least, clock, from, fromReach, unrolled, fastest; double wanted; double3 forward = new double3(0, 0, 1);

        /// <summary>Starts a cast that puts the fly so many metres from the angler. In wind a good caster puts full speed into short casts too.</summary>
        public void Cast(double metres, double3 towards, double3 wind = default) { if (Busy) return; towards.y = 0; forward = math.normalizesafe(towards, new double3(0, 0, 1)); wanted = metres; near = math.saturate((16 - metres) / 7) * math.saturate(1.5 - math.length(wind.xz) / 4); least = 10 + math.min(2, 0.5 * math.length(wind.xz)); far = math.saturate((metres - 18) / 2); Go(CastPhase.Lift); }
        // A long cast carries more line in the air and is a little faster. A short cast is a smaller, softer one: less turn, stopped higher, so the leader opens above the water instead of being driven into it.
        double Behind => BackStop * (1 - 0.49 * near); double Ahead => ForwardStop * (1 - 0.23 * near); double InAir => Carry + 1.18 * far; double Settle => LowerAfter + 0.30 * near;
        /// <summary>Which way the rod points across the river, radians from straight ahead towards the caster's right. The rod gets there at the pace of an arm.</summary>
        public double Aim; public double Side { get; private set; } double sideFrom, mend;
        /// <summary>How high the rod goes in a mend, how long it takes, when the hand starts to feed line and how loosely it holds it then. A tighter hand moves more line and drags the fly; a loose one only adds slack.</summary>
        public double MendLift = 0.6, MendSeconds = 0.6, MendFeed = 0.1; public float MendGrip = 0.01f;

        /// <summary>A mend: the rod lifts the near line off the water and lays it over to one side, right above zero. The size is how far the rod swings, in radians; 0.9 is a big one.</summary>
        public void Mend(double size) { if (Busy) return; mend = math.clamp(size, -1.2, 1.2); sideFrom = Side; Go(CastPhase.Mend); }
        void Go(CastPhase p) { Phase = p; clock = 0; from = Angle; fromReach = Reach; unrolled = -1; }

        /// <summary>Line that can be held in the air before the rod is overrun and the loop collapses.</summary>
        public double Carry = 12.82;

        public void Step(double h, FlySim s, double3 shoulder, out double3 butt, out double3 axis, out LineHand hand)
        {
            clock += h; hand = new LineHand { Grip = 1 };
            switch (Phase)
            {
                case CastPhase.Lift: // draw the line tight and off the water before the stroke starts
                    { double t = math.saturate(clock / 0.75), e = t * t * (3 - 2 * t); Angle = math.lerp(from, LiftTo, e); Reach = math.lerp(fromReach, 0.40, e); double air = math.min(InAir, math.max(least, wanted)); hand.Strip = s.Out > air ? 2.5f : 0; if (t >= 1 && (s.Out <= air + 0.3 || clock > 6)) Go(CastPhase.Back); break; }
                case CastPhase.Back: Stroke(h, LiftTo, Behind, 0.40, -0.02, BackSeconds, ref hand); if (Angle == Behind) Go(CastPhase.BackWait); break;
                case CastPhase.BackWait: Shoot(s, math.min(InAir, wanted), ref hand); if (Unrolled(s, -forward, 1.6) && clock >= unrolled + PauseError || PauseError < 0 && clock > 0.055 * s.Out + PauseError) Go(CastPhase.Forward); break;
                case CastPhase.Forward: Stroke(h, Behind, Ahead, -0.02, Arm, ForwardSeconds * (1 - 0.09 * far), ref hand); if (Angle == Ahead) Go(CastPhase.Lay); break;
                case CastPhase.Lay: Shoot(s, wanted, ref hand); { double t = math.saturate((clock - Settle) / 0.9), e = t * t * (3 - 2 * t); Angle = math.lerp(from, Low, e); if (t >= 1) Go(CastPhase.Fishing); } break;
                case CastPhase.Mend:
                    {
                        double t = math.saturate(clock / MendSeconds), over = t * t * (3 - 2 * t); Side = sideFrom + mend * over; Angle = Low - MendLift * math.abs(mend) * math.pow(math.sin(math.PI_DBL * t), 2); hand.Grip = clock > MendFeed && clock < MendSeconds - 0.05 ? MendGrip : 1;
                        if (t >= 1) Go(CastPhase.Fishing); break;
                    }
            }
            if (Phase != CastPhase.Mend) { double to = Busy ? 0 : Aim; Side += math.clamp(to - Side, -0.8 * h, 0.8 * h); }
            double3 right = math.cross(new double3(0, 1, 0), forward), way = forward * math.cos(Side) + right * math.sin(Side);
            axis = math.normalize(new double3(0, math.cos(Angle), 0) + way * math.sin(Angle)); butt = shoulder + forward * Reach;
        }

        /// <summary>Speeds up evenly and stops hard, the hand travelling with the turn. The stop is what throws the loop. In the second half the other hand pulls on the line (a haul), which adds its own speed to the rod's.</summary>
        void Stroke(double h, double a, double b, double r0, double r1, double seconds, ref LineHand hand)
        {
            seconds /= math.max(0.2, Power * (1 - 0.29 * near)); double stop = Stop + 0.14 * near, t = math.saturate(clock / seconds), share = t < 1 - stop ? t * t / (1 - stop) : 1 - (1 - t) * (1 - t) / stop; Angle = t >= 1 ? b : math.lerp(from, b, share); Reach = math.lerp(fromReach, r1, share);
            if (t > 0.45 && t < 1) hand.Strip = (float)(Haul / (0.55 * seconds) * math.sin(math.PI_DBL * (t - 0.45) / 0.55) * math.PI_DBL / 2);
        }

        void Shoot(FlySim s, double upTo, ref LineHand hand) { hand.Grip = clock > Release && s.Out < upTo ? 0 : 1; }

        /// <summary>A caster looks back, or feels it: the line has straightened when the fly has passed the tip by most of a line's length and stops pulling away.</summary>
        bool Unrolled(FlySim s, double3 way, double limit)
        {
            double ahead = math.dot(s.Fly - s.Tip, way), speed = math.dot(s.FlyVelocity, way); fastest = clock < 0.05 ? 0 : math.max(fastest, speed);
            if (unrolled < 0 && (ahead > 0.88 * s.Out || ahead > 0.55 * s.Out && speed < 0.5 * fastest || clock > limit)) unrolled = clock; return unrolled >= 0;
        }
    }
}
