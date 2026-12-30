using Leviathan.FishSim;
using Unity.Mathematics;

namespace Leviathan.Landing
{
    /// <summary>
    /// A long-handled landing net in one hand. The hand pulls it towards where the angler wants it with limited strength, water holds the mesh back, and a fish in it has its weight.
    /// So it lags, it can't be swept through the water at any speed, and a big fish comes up slowly. All sizes and strengths are [E].
    /// </summary>
    public struct LandingNetBody
    {
        public const float Radius = 0.32f, Depth = 0.75f, Handle = 2.3f, Arm = 0.7f, Mass = 1.3f; // m, kg
        public const float LeastOut = 0.6f, MostOut = 2.4f, MostSide = 1.4f, Reach = Handle + Arm, GripHeight = 1.1f, RailHeight = 0.75f; // m, heights above the feet
        public const float ArmN = 130f;                      // what arm and rail lift at the end of the handle
        const float Stiff = 700f, Damp = 75f, ThroughWater = 38f, AcrossWater = 12f; // N/m, N s/m, N s2/m2 for mesh moving face on and edge on
        const int Steps = 4;

        public float3 Position, Velocity, Grip; public bool Out; public float LoadN;

        /// <summary>The bag hangs square to the handle: under the hoop when it is held level, back towards the angler when it reaches down into the water.</summary>
        public float3 Axis { get { float3 h = math.normalizesafe(Position - Grip, new float3(0, -1, 0)), down = new float3(0, -1, 0); return math.normalizesafe(down - h * math.dot(down, h), new float3(0, -1, 0)); } }
        public NetHoop Hoop => new NetHoop { Centre = Position, Axis = Axis, Velocity = Velocity, Radius = Radius, Depth = Depth };
        /// <summary>For drawing: x along the hoop's side, y against the bag, z along the handle away from the hand.</summary>
        public quaternion Rotation => quaternion.LookRotationSafe(math.normalizesafe(Position - Grip, new float3(0, 0, 1)), -Axis);

        public void Take(float3 feet, float3 up, float3 ahead, float3 deckVelocity) { Grip = feet + up * GripHeight; Position = Grip + ahead * 1.2f; Velocity = deckVelocity; LoadN = 0; Out = true; }

        /// <summary>One 60 Hz step. feet, up, right and ahead are the angler in the world, deckVelocity is how the deck moves there, and load is the weight of fish that hangs in the mesh.</summary>
        public void Step(in NetInput want, float3 feet, float3 up, float3 right, float3 ahead, float3 deckVelocity, float surface, float3 flow, float load, float dt)
        {
            float h = dt / Steps; float3 grip = feet + up * GripHeight; float3 rail = feet + up * RailHeight; LoadN = load;
            for (int k = 1; k <= Steps; k++)
            {
                Grip = grip - deckVelocity * (dt - k * h); float3 aim = feet + right * want.Side + ahead * want.Out; float low = surface - 0.6f; aim.y = math.lerp(low, math.max(rail.y, surface + 0.5f), want.Lift);
                float3 arm = aim - Grip; float far = math.length(arm); if (far > Reach) { float flat = math.length(arm.xz), drop = math.min(math.abs(arm.y), Reach); flat = math.min(flat, math.max(LeastOut, math.sqrt(math.max(0f, Reach * Reach - drop * drop)))); float2 way = arm.xz / math.max(1e-4f, math.length(arm.xz)) * flat; float down = math.sqrt(math.max(0f, Reach * Reach - flat * flat)); arm = new float3(way.x, arm.y < 0 ? -math.min(down, drop) : math.min(down, drop), way.y); aim = Grip + arm; }
                float3 pull = (aim - Position) * Stiff + (deckVelocity - Velocity) * Damp + new float3(0, Mass * 9.81f + load, 0); float n = math.length(pull); if (n > ArmN) pull *= ArmN / n;
                float wet = math.saturate((surface - Position.y) / 0.3f + 0.5f); float3 axis = Axis, slip = Velocity - flow; float speed = math.length(slip); float face = speed > 1e-3f ? math.abs(math.dot(slip, axis)) / speed : 0f, drag = wet * math.lerp(AcrossWater, ThroughWater, face) * speed;
                float mass = Mass + load / 9.81f + 2.5f * wet; // the water inside the bag comes along
                Velocity = (Velocity + (pull - new float3(0, Mass * 9.81f + load, 0) + flow * drag) * (h / mass)) / (1f + drag * h / mass); Position += Velocity * h;
                float3 from = Position - Grip; float reach = math.length(from); if (reach > Reach) { float3 along = from / reach; Position = Grip + along * Reach; float away = math.dot(Velocity - deckVelocity, along); if (away > 0) Velocity -= along * away; }
            }
        }
    }
}
