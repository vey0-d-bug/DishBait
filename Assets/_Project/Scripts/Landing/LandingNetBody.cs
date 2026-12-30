using Leviathan.FishSim;
using Unity.Mathematics;

namespace Leviathan.Landing
{
    /// <summary>A boat's side as the net meets it, in boat space: x to starboard, z to the bow, heights from the boat's own origin. The outline is the one the deck uses (DeckShape.Inside).</summary>
    public struct HullShape
    {
        public float Length, Beam, Gunwale, Keel;
        public float HalfWidth(float z) { float q = math.saturate((z / Length - 0.05f) / 0.45f); return 0.5f * Beam * math.pow(math.max(0f, 1f - math.pow(q, 2.4f)), 0.72f); }
        /// <summary>The shortest way out for a point in the hull or in the well above the deck and below the gunwale. Zero outside.</summary>
        public float3 WayOut(float3 p)
        {
            if (p.y >= Gunwale || p.y <= Keel || math.abs(p.z) >= 0.5f * Length) return default; float side = HalfWidth(p.z) - math.abs(p.x); if (side <= 0f) return default;
            float up = Gunwale - p.y, stern = p.z + 0.5f * Length; if (up < side && up < stern) return new float3(0, up, 0); return stern < side ? new float3(0, 0, -stern) : new float3(p.x < 0 ? -side : side, 0, 0);
        }
    }

    /// <summary>
    /// A long-handled landing net in one hand. The hand pulls it towards where the angler wants it with limited strength, water holds the mesh back, and a fish in it has its weight.
    /// So it lags, it can't be swept through the water at any speed, and a big fish comes up slowly. All sizes and strengths are [E].
    /// </summary>
    public struct LandingNetBody
    {
        public const float Radius = 0.32f, Depth = 0.66f, /* where a fish comes to lie; the bag itself rounds off to 0.75 */ Handle = 2.3f, Arm = 0.7f, Mass = 1.3f; // m, kg
        public const float LeastOut = 0.6f, MostOut = 2.3f, MostSide = 1.4f, Reach = Handle + Arm, GripHeight = 1.1f, RailHeight = 0.75f; // m, heights above the feet
        public const float HandSpeed = 2f; // m/s at the hoop. Two hands 0.8 m apart that move 0.55 m/s swing the end of a 3 m lever this fast; under water the drag of the mesh stops ArmN at 1.9 m/s [E]
        public const float ArmN = 130f;                      // what arm and rail lift at the end of the handle
        const float Stiff = 700f, Damp = 75f, ThroughWater = 38f, AcrossWater = 12f; // N/m, N s/m, N s2/m2 for mesh moving face on and edge on
        const int Steps = 4;

        public float3 Position, Velocity, Grip; public bool Out; public float LoadN; float3 hand; // where the hands have got to, from the feet

        /// <summary>The bag hangs square to the handle: under the hoop when it is held level, back towards the angler when it reaches down into the water.</summary>
        public float3 Axis { get { float3 h = math.normalizesafe(Position - Grip, new float3(0, -1, 0)), down = new float3(0, -1, 0); return math.normalizesafe(down - h * math.dot(down, h), new float3(0, -1, 0)); } }
        public NetHoop Hoop => new NetHoop { Centre = Position, Axis = Axis, Velocity = Velocity, Radius = Radius, Depth = Depth };
        /// <summary>For drawing: x along the hoop's side, y against the bag, z along the handle away from the hand.</summary>
        public quaternion Rotation => quaternion.LookRotationSafe(math.normalizesafe(Position - Grip, new float3(0, 0, 1)), -Axis);

        public void Take(float3 feet, float3 up, float3 ahead, float3 deckVelocity) { Grip = feet + up * GripHeight; Position = Grip + ahead * 1.2f; Velocity = deckVelocity; hand = Position - feet; LoadN = 0; Out = true; }

        /// <summary>The hoop bumps against the hull instead of going through it. Returns how hard, as the speed that was stopped, m/s.</summary>
        public float KeepOff(in HullShape hull, float3 boat, quaternion turn, float3 deckVelocity)
        {
            float hit = 0;
            for (int n = 0; n < 8; n++)
            {
                float3 worst = default; var hoop = Rotation; for (int k = 0; k < 24; k++) { float a = k * math.PI / 12f; float3 rim = Position + Contracts.SpaceFormulas.Turn(hoop, new float3(Radius * math.sin(a), 0, Radius * math.cos(a))), at = Contracts.SpaceFormulas.In(boat, turn, rim), way = hull.WayOut(at); if (n > 3 && math.lengthsq(way) > 0f) way = new float3(0, hull.Gunwale - at.y, 0); /* caught on the corner: over the side */ if (math.lengthsq(way) > math.lengthsq(worst)) worst = way; }
                float far = math.length(worst); if (far < 1e-4f) break; float3 normal = Contracts.SpaceFormulas.Turn(turn, worst / far); Position += normal * (far + 0.002f); float into = math.dot(Velocity - deckVelocity, normal); if (into < 0) { Velocity -= normal * into; hit = math.max(hit, -into); }
            }
            return hit;
        }

        /// <summary>One 60 Hz step. feet, up, right and ahead are the angler in the world, deckVelocity is how the deck moves there, and load is the weight of fish that hangs in the mesh.</summary>
        public void Step(in NetInput want, float3 feet, float3 up, float3 right, float3 ahead, float3 deckVelocity, float surface, float3 flow, float load, float dt)
        {
            float h = dt / Steps; float3 grip = feet + up * GripHeight; float3 rail = feet + up * RailHeight; LoadN = load;
            for (int k = 1; k <= Steps; k++)
            {
                Grip = grip - deckVelocity * (dt - k * h); float3 aim = feet + right * want.Side + ahead * want.Out; float low = surface - 0.6f; aim.y = math.lerp(low, math.max(rail.y, surface + 0.5f), want.Lift);
                float3 arm = aim - Grip; float flat = math.length(arm.xz), most = 0.95f * Reach; if (flat > most) { arm.x *= most / flat; arm.z *= most / flat; flat = most; } float drop = math.sqrt(Reach * Reach - flat * flat); arm.y = math.clamp(arm.y, -drop, drop); aim = Grip + arm; // held further out, the net can't go as deep
                float3 go = aim - feet - hand; float gap = math.length(go); hand += gap > HandSpeed * h ? go * (HandSpeed * h / gap) : go; aim = feet - deckVelocity * (dt - k * h) + hand;
                float3 pull = (aim - Position) * Stiff + (deckVelocity - Velocity) * Damp + new float3(0, Mass * 9.81f + load, 0); float n = math.length(pull); if (n > ArmN) pull *= ArmN / n;
                float wet = math.saturate((surface - Position.y) / 0.3f + 0.5f); float3 axis = Axis, slip = Velocity - flow; float speed = math.length(slip); float face = speed > 1e-3f ? math.abs(math.dot(slip, axis)) / speed : 0f, drag = wet * math.lerp(AcrossWater, ThroughWater, face) * speed;
                float mass = Mass + load / 9.81f + 2.5f * wet; // the water inside the bag comes along
                Velocity = (Velocity + (pull - new float3(0, Mass * 9.81f + load, 0) + flow * drag) * (h / mass)) / (1f + drag * h / mass); Position += Velocity * h;
                float3 from = Position - Grip; float reach = math.length(from); if (reach > Reach) { float3 along = from / reach; Position = Grip + along * Reach; float away = math.dot(Velocity - deckVelocity, along); if (away > 0) Velocity -= along * away; }
            }
        }
    }
}
