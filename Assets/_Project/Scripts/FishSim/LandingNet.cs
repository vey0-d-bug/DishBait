using Unity.Mathematics;

namespace Leviathan.FishSim
{
    /// <summary>A landing net as a fish meets it: a hoop with a bag hanging behind it. Axis points from the hoop into the bag.</summary>
    public struct NetHoop { public float3 Centre, Axis, Velocity; public float Radius, Depth; }

    /// <summary>What the net has of one fish. Inside: head, middle and tail.</summary>
    public struct NetHold { public bool Head, Middle, Tail; public bool Bagged => Head && Middle; public bool Any => Head || Middle || Tail; }

    /// <summary>
    /// The net only does what a net does. A part of the fish that swims in through the hoop is inside, the mesh keeps it there, and it is out again when it leaves through the hoop.
    /// From outside, mesh and hoop push the fish away. Nothing here knows whether the angler did well, and nothing is rolled.
    /// </summary>
    public static class LandingNet
    {
        public const float FarAway = 1e6f;
        /// <summary>The bag narrows to 0.45 of the hoop at its end.</summary>
        static float Wide(in NetHoop n, float along) => n.Radius * math.lerp(1f, 0.45f, math.saturate(along / n.Depth));

        /// <summary>
        /// Follows one point of a fish through the hoop, and returns the mesh nearest to it as a plane: normal and offset, so that dot(normal, point) + offset is the distance to it.
        /// touched is set when the point runs into the hoop or the mesh from outside.
        /// </summary>
        public static float4 Meet(in NetHoop n, float3 was, float3 at, float dt, float room, ref bool inside, ref bool touched)
        {
            float3 o = at - n.Centre, before = was - (n.Centre - n.Velocity * dt); float along = math.dot(o, n.Axis), then = math.dot(before, n.Axis); float3 across = o - n.Axis * along; float r = math.length(across);
            if (inside) { if (along < 0f) inside = false; }
            else if (then <= 0f && along > 0f) { float share = then / math.min(-1e-6f, then - along); float3 through = math.lerp(before, o, share); through -= n.Axis * math.dot(through, n.Axis); inside = math.length(through) < n.Radius; }
            float3 outward = r > 1e-4f ? across / r : math.normalizesafe(math.cross(n.Axis, new float3(0.3f, 0.1f, 1f)));
            if (inside)
            {
                float side = Wide(n, along) - r, end = n.Depth - along; return side < end ? Plane(-outward, at, side) : Plane(-n.Axis, at, end);
            }
            if (along > 0f && along < n.Depth + room)
            {   // beside or behind the bag
                float side = r - Wide(n, along), end = along - n.Depth; bool behind = end > side; float gap = behind ? end : side; if (gap < room) touched = true; return gap < 2f * room ? Plane(behind ? n.Axis : outward, at, gap) : None;
            }
            // the hoop itself, a ring one can bump into from in front
            float3 rim = o - outward * n.Radius; float d = math.length(rim); if (d < 0.5f * room) touched = true; return None;
        }
        public static readonly float4 None = new float4(0, 0, 0, FarAway);
        static float4 Plane(float3 normal, float3 at, float distance) => new float4(normal.x, normal.y, normal.z, distance - math.dot(normal, at));
        public static float Gap(float4 plane, float3 at) => plane.x * at.x + plane.y * at.y + plane.z * at.z + plane.w;
    }
}
