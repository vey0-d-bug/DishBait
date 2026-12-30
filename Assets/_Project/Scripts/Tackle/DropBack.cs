namespace Leviathan.Tackle
{
    /// <summary>
    /// When to let the rig down again by itself after a fish let go of the bait. Striking winds the bait up off the sand, and up there no flounder comes back for it.
    /// A sinker rig goes down as soon as the hands are still. A jig is worked with the rod, and between two strokes the hands are still as well, so it waits longer than a stroke. A jig that touches the bottom in the meantime is back already.
    /// </summary>
    public sealed class DropBack
    {
        /// <summary>Seconds of still hands before a jig is let down, longer than anybody waits between two strokes. [E]</summary>
        public const float JigRest = 2.5f; /** Higher up than this the angler is winding in, m. */ public const float Highest = 6;
        bool bit; float still;
        /// <summary>The spool was opened by this rule and not by the player.</summary>
        public bool Dropping { get; private set; }

        /// <summary>Call once a frame. busy = the player winds, or raises or lowers the rod. True once, when the spool should open.</summary>
        public bool Step(TackleSim rod, bool mouthed, bool hooked, bool busy, bool can, float height, float dt)
        {
            bool jig = rod.Setup.Rig.IsJig; if (rod.OnBottom || hooked || rod.State != RigState.Out) Dropping = false; if (mouthed) { bit = true; still = 0; return false; } if (hooked || rod.State != RigState.Out || jig && rod.OnBottom) bit = false; if (!bit) return false;
            still = busy ? 0 : still + dt; if (busy || jig && still < JigRest) return false; bit = false; return Dropping = can && !rod.OnBottom && height < Highest;
        }
        /// <summary>The player starts to work the jig while it is being let down: back in gear, or the rod would only pull line off the spool.</summary>
        public bool Stop(TackleSim rod, bool raising) { if (!Dropping || !raising || !rod.Setup.Rig.IsJig) return false; Dropping = false; return true; }
        /// <summary>The player took over with a click.</summary>
        public void Forget() { Dropping = false; }
    }
}
