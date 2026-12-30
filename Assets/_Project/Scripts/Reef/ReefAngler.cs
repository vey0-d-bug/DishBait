using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.Feel;
using Leviathan.Tackle;
using Unity.Mathematics;

namespace Leviathan.Reef
{
    /// <summary>
    /// An AI angler on the reef. It has the same rod and the same line as a player, and only two hands: one raises and lowers the rod, the other winds or lets
    /// line go. A mate holds the net. It notices a bite late, as people do, and gives up a rig that stays stuck.
    /// </summary>
    public sealed class ReefAngler
    {
        public const float Drag = .3f, Pace = 70, HardPull = 25; // hands of the patient angler of the landing tests: wind only while the pull stays under this many newtons
        enum Doing { Resting, Dropping, Drifting, Striking, Winding, Fighting }
        readonly Rng rng; Doing doing; float left, sinceJig, stuck, raise = 30, notice = -1, hop; bool bitten;

        public ReefAngler(ulong seed) { rng = new Rng(seed); left = rng.Range(1f, 9f); }
        /// <summary>Degrees of the rod above level.</summary>
        public float Raise => raise;
        public ReelHands Reel { get; private set; }
        /// <summary>For the tests and the log.</summary>
        public string Now => doing.ToString();

        /// <summary>After a landed fish: a while of talking and rebaiting.</summary>
        public void Rest(float seconds) { doing = Doing.Resting; left = seconds; bitten = false; notice = -1; Reel = default; }

        public void Step(TackleSim rod, float mouthHeight, float dt)
        {
            left -= dt; var fish = rod.Fight.Fish.Contact; bool on = rod.State == RigState.Out && fish == HookContact.Hooked; float want = 30, speed = 40; bool wind = false, open = false;
            if (rod.State == RigState.Lost && doing != Doing.Resting) { rod.ResetLine(); Rest(rng.Range(8f, 20f)); }
            if (on && doing != Doing.Fighting) { doing = Doing.Fighting; left = 600; } else if (!on && doing == Doing.Fighting) { doing = Doing.Winding; left = 60; }
            // Snagged, or a sinker gone: shake it, then break off and start again.
            stuck = rod.Snagged && !on ? stuck + dt : math.max(0, stuck - dt); if (stuck > 25 || rod.RodBroken) { rod.ResetLine(); stuck = 0; Rest(rng.Range(8f, 20f)); }
            switch (doing)
            {
                case Doing.Resting: if (left <= 0) { doing = Doing.Dropping; left = 40; } break;
                case Doing.Dropping: open = true; want = 20; if (rod.State == RigState.Out && rod.OnBottom || left <= 0) { doing = Doing.Drifting; left = rng.Range(70f, 200f); sinceJig = rng.Range(3f, 8f); open = false; } break;
                case Doing.Drifting:
                    // A lazy lift every few seconds hops the bait along.
                    sinceJig -= dt; if (sinceJig <= 0) { hop = .9f; sinceJig = rng.Range(4f, 11f); } hop -= dt; want = hop > 0 || stuck > 1 && math.frac(stuck) < .5f ? 55 : 28; speed = 70;
                    if (fish == HookContact.Mouthed) { if (!bitten) { bitten = true; notice = rng.Range(.5f, 1.8f); } hop = 0; want = 24; notice -= dt; if (notice <= 0) { doing = Doing.Striking; left = .7f; } } else bitten = false;
                    if (left <= 0 && fish != HookContact.Mouthed || rod.SinkerGone) { doing = Doing.Winding; left = 90; } break;
                case Doing.Striking: want = 75; speed = 260; wind = true; if (left <= 0) { doing = Doing.Winding; left = 60; bitten = false; } break;
                case Doing.Winding: want = 35; wind = rod.TensionN < 40; if (rod.State == RigState.AtRod) Rest(rng.Range(6f, 16f)); else if (left <= 0) { rod.ResetLine(); Rest(10); } break;
                case Doing.Fighting:
                    if (left <= 0) { rod.ResetLine(); Rest(15); break; } bool close = rod.LineOut < 3.5 && mouthHeight > -.9f;
                    // Beside the boat the rod leads the head to the surface, low enough that the water still carries the fish.
                    if (rod.LineOut < 3.5) { want = mouthHeight > .05f ? 15 : mouthHeight < -.25f ? 75 : raise; speed = 30; wind = !close && rod.TensionN <= HardPull || rod.LineOut > 2.2 && rod.TensionN <= HardPull; } else { want = 45; wind = rod.TensionN <= HardPull; } break;
            }
            raise = want > raise ? math.min(want, raise + speed * dt) : math.max(want, raise - speed * dt); Reel = new ReelHands { Crank = wind ? 1 : 0, FreeSpool = open };
        }
    }
}
