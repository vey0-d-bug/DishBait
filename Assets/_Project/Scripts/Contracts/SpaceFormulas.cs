using Unity.Mathematics;

// Hand-written, added in version 2. The one way to get from a hand to the world: hand in body space, body in boat space, boat in the world.
namespace Leviathan.Contracts
{
    public static class SpaceFormulas
    {
        /// <summary>Turns a direction by a rotation.</summary>
        public static float3 Turn(quaternion q, float3 v)
        {
            float x = q.value.x, y = q.value.y, z = q.value.z, w = q.value.w;
            float tx = 2f * (y * v.z - z * v.y), ty = 2f * (z * v.x - x * v.z), tz = 2f * (x * v.y - y * v.x);
            return new float3(v.x + w * tx + y * tz - z * ty, v.y + w * ty + z * tx - x * tz, v.z + w * tz + x * ty - y * tx);
        }

        /// <summary>First by inner, then by outer.</summary>
        public static quaternion Turn(quaternion outer, quaternion inner)
        {
            float4 a = outer.value, b = inner.value;
            return new quaternion { value = new float4(a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y, a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
                a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w, a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z) };
        }

        /// <summary>A point given in the space of something at this position and rotation, in the space around it.</summary>
        public static float3 Out(float3 position, quaternion rotation, float3 local)
        {
            float3 t = Turn(rotation, local); return new float3(position.x + t.x, position.y + t.y, position.z + t.z);
        }

        /// <summary>Added in version 6. The turn that undoes this one.</summary>
        public static quaternion Back(quaternion q) => new quaternion { value = new float4(-q.value.x, -q.value.y, -q.value.z, q.value.w) };

        /// <summary>Added in version 6. The other way round from Out: a point in the space around something, as seen from it.</summary>
        public static float3 In(float3 position, quaternion rotation, float3 outer) => Turn(Back(rotation), new float3(outer.x - position.x, outer.y - position.y, outer.z - position.z));

        /// <summary>The body in world space. Give the boat the angler stands on; on foot it isn't used.</summary>
        public static void Body(in AnglerSeat seat, in BoatState boat, out float3 position, out quaternion rotation)
        {
            bool aboard = seat.BoatId != uint.MaxValue;
            position = aboard ? Out(boat.Position, boat.Rotation, seat.BodyPosition) : seat.BodyPosition;
            rotation = aboard ? Turn(boat.Rotation, seat.BodyRotation) : seat.BodyRotation;
        }
    }
}
