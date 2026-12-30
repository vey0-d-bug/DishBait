using Unity.Mathematics;

namespace Leviathan.FishSim
{
    /// <summary>A landing net as a fish meets it: a hoop with a bag hanging behind it. Axis points from the hoop into the bag.</summary>
    public struct NetHoop { public float3 Centre, Axis, Velocity; public float Radius, Depth; }

    /// <summary>What the net has of one fish. Inside: head, middle and tail.</summary>
    public struct NetHold { public bool Head, Middle, Tail; /** The rim carries it: the middle and one end are in. */ public bool Bagged => Middle && (Head || Tail); public bool Any => Head || Middle || Tail; }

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
        /// before is the hoop as it was at the last step, turned and all: a hoop that tilts passes a point just as one that moves does, and a missed point would count as outside and be thrown out through the mesh.
        /// </summary>
        public static float4 Meet(in NetHoop n, in NetHoop before, float3 was, float3 at, float room, ref bool inside, ref bool touched)
        {
            float3 o = at - n.Centre, from = was - before.Centre; float along = math.dot(o, n.Axis), then = math.dot(from, before.Axis); float3 across = o - n.Axis * along; float r = math.length(across);
            if (inside) { if (along < 0f) inside = false; }
            else if (then <= 0f && along > 0f) { float share = then / math.min(-1e-6f, then - along); float3 through = math.lerp(from, o, share); through -= n.Axis * math.dot(through, n.Axis); inside = math.length(through) < n.Radius; }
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
        /// <summary>The same for a hoop that moved evenly and didn't turn.</summary>
        public static float4 Meet(in NetHoop n, float3 was, float3 at, float dt, float room, ref bool inside, ref bool touched) { var before = n; before.Centre -= n.Velocity * dt; return Meet(n, before, was, at, room, ref inside, ref touched); }
        /// <summary>Whether a point is in the space of the bag.</summary>
        public static bool Within(in NetHoop n, float3 at) { float3 o = at - n.Centre; float along = math.dot(o, n.Axis); return along > 0f && along < n.Depth && math.length(o - n.Axis * along) < Wide(n, along); }
        /// <summary>With the middle of a fish in the bag, whether an end below the hoop has to be in too: it is within the hoop, or the body is too short to hang out over the rim to where it is.</summary>
        public static bool MustBeIn(in NetHoop n, float3 middle, float3 end)
        {
            float3 o = end - n.Centre, m = middle - n.Centre; float along = math.dot(o, n.Axis), deep = math.dot(m, n.Axis); if (along <= 0f || deep <= 0f) return false; float r = math.length(o - n.Axis * along); if (r < n.Radius) return along < n.Depth;
            float inner = n.Radius - math.length(m - n.Axis * deep); return math.sqrt(deep * deep + inner * inner) + along > 1.2f * math.distance(o, m);
        }
        /// <summary>
        /// How hard the hoop knocks on the hook, N: when the rim runs into the line within a metre of the mouth, or into the head itself. A net swept fast at a fish tears the hook out; one held still does nothing.
        /// </summary>
        public static float Knock(in NetHoop n, float3 mouth, float3 mouthVelocity, float3 line, bool headTouched)
        {
            bool hit = headTouched; for (int k = 0; k < 24 && !hit; k++) { float3 o = mouth + line * (0.04f * k) - n.Centre; float along = math.dot(o, n.Axis), r = math.length(o - n.Axis * along) - n.Radius; hit = along * along + r * r < 0.02f * 0.02f; }
            return hit ? math.min(80f, NewtonsPerSpeed * math.length(n.Velocity - mouthVelocity)) : 0f;
        }
        const float NewtonsPerSpeed = 45f; // the mass of net and the water in it, stopped by a hook within a twentieth of a second [E]
        public static readonly float4 None = new float4(0, 0, 0, FarAway);
        static float4 Plane(float3 normal, float3 at, float distance) => new float4(normal.x, normal.y, normal.z, distance - math.dot(normal, at));
        public static float Gap(float4 plane, float3 at) => plane.x * at.x + plane.y * at.y + plane.z * at.z + plane.w;
    }
}
