using Unity.Mathematics;

namespace Leviathan.Tackle
{
    /// <summary>
    /// The player's hand on a spool that runs free. On the way down the thumb rests on the spool, so lightly that thumb and brake knob together hold as much as the knob alone does for an AI angler. A click presses harder for a moment,
    /// and the drop slows. A longer press stops it, puts the reel in gear and winds.
    /// Whoever slowed the drop once has the spool in hand and stops it at the first touch. Whoever let the rig fall all the way from the rod notices the touch late. Until then nothing but the loose knob holds the spool. It turns on by its own weight and
    /// throws coils, and TackleSim decides whether they knot. A heavy sinker brings the spool up to more speed, so it tangles sooner.
    /// </summary>
    public sealed class SpoolHand
    {
        /// <summary>All in seconds: how long a click slows the drop at least, how long a press takes to stop it, and how late the touch is noticed after a drop that nobody slowed. [E]</summary>
        public const float Dab = 0.4f, Grab = 0.35f, Late = 0.70f;
        /// <summary>Share of the usual brake that the knob gives. The thumb gives the rest. [E]</summary>
        const float Knob = 0.05f; /** Share of the sinker's weight in water that a pressing thumb holds. The rig then falls about half as fast. [E] */ const double Hold = 0.8;
        float dab, held, late = -1, stop; bool pressing;

        /// <summary>The player slowed or stopped this drop at some point, or it doesn't start at the rod.</summary>
        public bool Slowed { get; private set; } = true;
        /// <summary>The thumb presses harder right now.</summary>
        public bool Slowing => dab > 0 || pressing;
        /// <summary>The spool runs on after the touch, and nobody holds it.</summary>
        public bool RunsOn => late >= 0;

        /// <summary>The spool was just opened. fromRod = the rig hangs at the rod and falls the whole way.</summary>
        public void Open(bool fromRod) { Slowed = !fromRod; dab = held = stop = 0; late = -1; pressing = false; }
        /// <summary>The rig touched the bottom. True: stop the spool now. False: Step says when.</summary>
        public bool Bottom() { if (Slowed) return true; if (late < 0) late = Late; return false; }

        /// <summary>
        /// Once a frame while the spool is free. click = the button went down in this frame, down = it is down. A click counts even when the button is up again by the time a slow frame looks. urgent = a fish has the bait, or the rod goes up: then a press stops the spool at once.
        /// True once, when the reel should go in gear.
        /// </summary>
        public bool Step(bool click, bool down, bool urgent, float dt)
        {
            dt = math.min(dt, 0.1f); dab = math.max(0, dab - dt); if (late >= 0 && (late -= dt) < 0) return true;
            if (click) { if (late >= 0) return true; Slowed = true; dab = Dab; pressing = true; held = 0; } else if (pressing) held += dt;
            if (!down) pressing = false; return click && urgent || pressing && (urgent || held >= Grab);
        }
        /// <summary>The reel went in gear, or the line is gone. Call it from every place that does that.</summary>
        public void Shut() { stop = 0.3f; dab = held = 0; late = -1; pressing = false; Slowed = true; }
        /// <summary>Once a frame while the reel is in gear.</summary>
        public void Rest(float dt) => stop = math.max(0, stop - dt);

        /// <summary>How hard thumb and knob hold a free spool, 0..1 each, as the control record wants them.</summary>
        public (float Thumb, float Brake) Press(TackleSetup s)
        {
            float dial = s.Rig.BrakeDial; if (late >= 0) return (0, dial * Knob); var reel = s.Reel; double ride = dial * (1 - Knob) * reel.BrakeTorque; if (!Slowing) return ((float)(ride / reel.ThumbTorque), dial * Knob);
            double lead = (s.Rig.Head?.Kg ?? s.Rig.SinkerKg) * 9.81 * (1 - 1025 / RigSpec.LeadDensity); return ((float)math.saturate(math.max(ride, Hold * lead * reel.FullRadius) / reel.ThumbTorque), dial * Knob);
        }
        /// <summary>For the drawn hand, 0..1: 0 = off the spool, 0.15 = rests on it, 0.6 = slows it, 1 = stops it.</summary>
        public float Look(bool open) => !open ? stop > 0 ? 1 : 0 : late >= 0 ? 0 : Slowing ? 0.6f : 0.15f;
    }
}
