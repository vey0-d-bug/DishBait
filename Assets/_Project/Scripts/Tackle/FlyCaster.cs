using Unity.Mathematics;

namespace Leviathan.Tackle
{
    public enum CastPhase : byte { /** Rod low, line on the water or in the hand. */ Fishing, Lift, Back, BackWait, Forward, Lay }

    /// <summary>
    /// The easy cast, and the AI angler's arms: it moves rod and line hand the way a practised caster does and leaves the rest to FlySim. It only sets where the hands go.
    /// Wind, too little line, or a pause of the wrong length still spoil the cast. PauseError makes it cast badly on purpose.
    /// </summary>
    public sealed class FlyCaster
    {
        // Angles are from straight up, towards the target.
        const double Low = 1.40;
        /// <summary>Where the strokes start and stop, how long they take and how far the hand travels, for a cast of 16 m or more. Found by trying many on this rod and line; see docs/FLY.md.</summary>
        public double LiftTo = 0.60, BackStop = -0.62, ForwardStop = 0.80, Arm = 0.55, BackSeconds = 0.29, ForwardSeconds = 0.24, Haul = 0.36, Release = 0.057, LowerAfter = 0.70, Stop = 0.14;
        /// <summary>Seconds added to the pause behind: below zero starts forward too early.</summary>
        public double PauseError;
        /// <summary>1 = the usual power.</summary>
        public double Power = 1;
        public CastPhase Phase { get; private set; } = CastPhase.Fishing; public bool Busy => Phase != CastPhase.Fishing;
        /// <summary>Rod angle and how far the hand is forward of the shoulder.</summary>
        public double Angle { get; private set; } = Low; public double Reach { get; private set; } = 0.35;
        double near, clock, from, fromReach, unrolled, fastest; double wanted; double3 forward = new double3(0, 0, 1);

        /// <summary>Starts a cast of so many metres, fly to rod tip.</summary>
        public void Cast(double metres, double3 towards) { if (Busy) return; towards.y = 0; forward = math.normalizesafe(towards, new double3(0, 0, 1)); wanted = metres; near = math.saturate((16 - metres) / 7); Go(CastPhase.Lift); }
        // A short cast is a smaller, softer one: less turn, stopped higher, so the leader opens above the water instead of being driven into it.
        double Behind => BackStop * (1 - 0.36 * near); double Ahead => ForwardStop * (1 - 0.42 * near); double Settle => LowerAfter + 0.35 * near;
        void Go(CastPhase p) { Phase = p; clock = 0; from = Angle; fromReach = Reach; unrolled = -1; }

        /// <summary>Line that can be held in the air before the rod is overrun and the loop collapses.</summary>
        public double Carry = 12.8;

        public void Step(double h, FlySim s, double3 shoulder, out double3 butt, out double3 axis, out LineHand hand)
        {
            clock += h; hand = new LineHand { Grip = 1 };
            switch (Phase)
            {
                case CastPhase.Lift: // draw the line tight and off the water before the stroke starts
                    { double t = math.saturate(clock / 0.75), e = t * t * (3 - 2 * t); Angle = math.lerp(from, LiftTo, e); Reach = math.lerp(fromReach, 0.40, e); hand.Strip = s.Out > Carry ? 2.5f : 0; if (t >= 1 && (s.Out <= Carry + 0.3 || clock > 6)) Go(CastPhase.Back); break; }
                case CastPhase.Back: Stroke(h, LiftTo, Behind, 0.40, -0.02, BackSeconds, ref hand); if (Angle == Behind) Go(CastPhase.BackWait); break;
                case CastPhase.BackWait: Shoot(s, math.min(Carry, wanted), ref hand); if (Unrolled(s, -forward, 1.6) && clock >= unrolled + PauseError || PauseError < 0 && clock > 0.055 * s.Out + PauseError) Go(CastPhase.Forward); break;
                case CastPhase.Forward: Stroke(h, Behind, Ahead, -0.02, Arm, ForwardSeconds, ref hand); if (Angle == Ahead) Go(CastPhase.Lay); break;
                case CastPhase.Lay: Shoot(s, wanted, ref hand); { double t = math.saturate((clock - Settle) / 0.9), e = t * t * (3 - 2 * t); Angle = math.lerp(from, Low, e); if (t >= 1) Go(CastPhase.Fishing); } break;
            }
            axis = math.normalize(new double3(0, math.cos(Angle), 0) + forward * math.sin(Angle)); butt = shoulder + forward * Reach;
        }

        /// <summary>Speeds up evenly and stops hard, the hand travelling with the turn. The stop is what throws the loop. In the second half the other hand pulls on the line (a haul), which adds its own speed to the rod's.</summary>
        void Stroke(double h, double a, double b, double r0, double r1, double seconds, ref LineHand hand)
        {
            seconds /= math.max(0.2, Power * (1 - 0.36 * near)); double stop = Stop + 0.11 * near, t = math.saturate(clock / seconds), share = t < 1 - stop ? t * t / (1 - stop) : 1 - (1 - t) * (1 - t) / stop; Angle = t >= 1 ? b : math.lerp(from, b, share); Reach = math.lerp(fromReach, r1, share);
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
