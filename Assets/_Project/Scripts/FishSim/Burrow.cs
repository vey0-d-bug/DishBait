using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.FishSim
{
    /// <summary>
    /// The nearest hole that a hooked fish of the wrecks can get into: a doorway, a window, the space under an edge. It is what the fish remembers of its own wreck: the search goes out from where it took the bait
    /// and from its home, a few directions at each step so that none gets slow. It only asks where steel is, so any wreck works. No dice: the same place gives the same hole.
    /// Lives only while the fish is on the hook. A fish that moves to another PC looks again.
    /// </summary>
    public struct Burrow
    {
        const int Turns = 24, Tilts = 3, Rays = Turns * Tilts, PerStep = 3, Again = 12;      // directions, how many each 240 Hz step, and steps between two looks at the way
        const float Reach = 6f, Roof = 2.6f, Behind = 0.9f;                                  // m: how far it looks, how high a roof still counts, how far past the edge it goes, so that the edge is between it and the angler [E]
        const float BraceN = 34f, BraceSeconds = 14f, SlackSeconds = 1.8f, OutSeconds = 5f, Quiet = 0.4f;    // N per kg^(2/3) that its spread fins and gills hold against the steel, how long it can do that, and what makes it come out [E]
        int ray, tick; bool begun, found, open, under, braced; float best, spent, slack, leaving; float3 from, hole, seenFrom, goal, way;

        /// <summary>It knows a hole and sees a way there.</summary>
        public bool Open => open;
        /// <summary>From the fish to the next point on that way. Zero while it lies still.</summary>
        public float3 Way => slack > Quiet && leaving <= 0f ? default : way;
        /// <summary>Nothing pulls at it any more. In its hole it then lies still, and after a while it swims out without hurry.</summary>
        public bool Calm => slack > Quiet || leaving > 0f;
        public bool Found => found; public float3 Hole => hole;

        /// <summary>
        /// Wedged in its hole, the steel carries part of the pull instead of the fish. Returns how many N. That tires it, so it can be worked out in the end. When the line stays slack it feels safe and swims out by itself,
        /// which is what a patient angler waits for.
        /// </summary>
        public float Brace(in FishCore f, float tension, float dt)
        {
            if (leaving > 0f) { leaving = tension > 6f ? 0f : leaving - dt; return 0f; } // felt again, it turns back
            slack = under && tension < 2f ? slack + dt : 0f; if (slack > SlackSeconds) { leaving = OutSeconds; slack = 0f; under = braced = false; return 0f; }
            if (!braced) return 0f;
            float most = BraceN * math.pow(f.Kg, 2f / 3f) * (1f - spent); spent = math.saturate(spent + dt * math.saturate(tension / math.max(1f, most)) / BraceSeconds); return most;
        }

        /// <summary>One 240 Hz step of looking for a hole and for the way there.</summary>
        public void Look(FishSpecies s, in FishCore f, ISolidField solids, float bed)
        {
            if (!begun) { begun = true; from = f.Pos; best = float.MaxValue; }
            float room = 0.5f * s.DepthShare * f.Length + 0.03f; // half its height, and a little
            for (int k = 0; k < PerStep && ray < 2 * Rays; k++, ray++)
            {
                bool home = ray >= Rays; float3 at = home ? f.Home : from; float walk = home ? math.distance(at, from) : 0f; if (home && (walk > Mind.KnowsHome || walk < 0.3f)) { ray = 2 * Rays; break; }
                if (ray % Rays == 0 && solids.Sample(at).Distance > Reach) { ray += Rays - 1; continue; } // no steel within reach
                int n = ray % Rays; float turn = n / Tilts * 2f * math.PI / Turns, tilt = (n % Tilts - 1) * 0.35f; var d = new float3(math.cos(turn) * math.cos(tilt), math.sin(tilt), math.sin(turn) * math.cos(tilt));
                if (Find(solids, at, d, room, bed, best - walk, out float3 p, out float along)) { best = walk + along; hole = p; seenFrom = at; found = true; }
            }
            if (!found) return; if (tick++ % Again != 0) { if (open && !braced) way = goal - f.Pos; return; }
            under = braced = false; if (leaving > 0f) { open = true; goal = seenFrom; way = goal - f.Pos; return; }
            open = true; if (Clear(solids, f.Pos, hole, room)) goal = hole; else if (Clear(solids, f.Pos, seenFrom, room)) goal = seenFrom; else open = math.distance(f.Pos, hole) < 1f;
            way = goal - f.Pos; if (!open || !Covered(solids, f.Pos)) return;
            under = true; var by = solids.Sample(f.Pos); float low = f.Pos.y - bed; braced = math.min(by.Distance, low) < room + 0.12f; if (math.distance(f.Pos, hole) < 0.45f) way = by.Distance < low ? -by.Normal : new float3(0, -1, 0); // there: it presses itself against the nearest steel or into the sand
        }

        /// <summary>Follows one direction until there is steel overhead, then on behind the edge.</summary>
        static bool Find(ISolidField solids, float3 at, float3 dir, float room, float bed, float most, out float3 hole, out float along)
        {
            hole = default; along = 0; float under = -1, t = 0;
            for (int k = 0; k < 40 && t < math.min(Reach, most); k++)
            {
                float3 p = at + dir * t; if (p.y < bed + room || p.y > -0.5f) break; float d = solids.Sample(p).Distance; if (d < room && t > 0.3f) break;
                if (d < 1.5f && Covered(solids, p)) { if (under < 0) under = t; hole = p; along = t; if (t - under >= Behind) return true; } else if (under >= 0) break;
                t += math.clamp(d - room, 0.12f, under >= 0 ? 0.25f : 0.6f);
            }
            return under >= 0 && along - under > 0.3f * Behind;
        }
        /// <summary>Is there steel overhead?</summary>
        static bool Covered(ISolidField solids, float3 p) { float t = 0; for (int k = 0; k < 12 && t < Roof; k++) { float d = solids.Sample(p + new float3(0, t, 0)).Distance; if (d < 0.06f) return true; t += math.max(d, 0.05f); } return false; }
        /// <summary>Can it swim there in a straight line?</summary>
        static bool Clear(ISolidField solids, float3 a, float3 b, float room) { float3 d = b - a; float l = math.length(d), t = 0; if (l < 0.05f) return true; d /= l; for (int k = 0; k < 40 && t < l; k++) { float g = solids.Sample(a + d * t).Distance; if (g < 0.6f * room && t > 0.3f) return false; t += math.max(g - 0.5f * room, 0.08f); } return t >= l; }
    }
}
