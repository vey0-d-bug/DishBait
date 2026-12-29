using System;
using Unity.Mathematics;

// Hand-written, added in version 2. The one set of formulas for turning a RenderView into pixels.
namespace Leviathan.Contracts
{
    public static class ViewFormulas
    {
        /// <summary>Sets the four edges for an ordinary centred picture. fovY in radians.</summary>
        public static void SetSymmetric(ref RenderView v, float fovY)
        {
            float up = (float)Math.Tan(fovY * 0.5f), side = up * v.Width / Math.Max(1, v.Height);
            v.TanLeft = -side; v.TanRight = side; v.TanDown = -up; v.TanUp = up;
        }

        /// <summary>
        /// Clip space for a point in view space (x right, y up, z forward, metres): DirectX, depth 1 at the near plane falling to 0 at infinity.
        /// Divide x, y and z by w. This is what a projection matrix with off-centre terms does.
        /// </summary>
        public static float4 ToClip(in RenderView v, float3 p)
        {
            float w = v.TanRight - v.TanLeft, h = v.TanUp - v.TanDown;
            return new float4((2f * p.x - (v.TanRight + v.TanLeft) * p.z) / w, (2f * p.y - (v.TanUp + v.TanDown) * p.z) / h, v.NearPlane, p.z);
        }

        /// <summary>Direction in view space, not normalized, through a place in the picture: u 0..1 from the left, v 0..1 from the top.</summary>
        public static float3 RayThrough(in RenderView view, float u, float v)
            => new float3(view.TanLeft + (view.TanRight - view.TanLeft) * u, view.TanUp + (view.TanDown - view.TanUp) * v, 1f);

        /// <summary>
        /// Width in metres that covers one pixel, for something this many metres away near the middle of the picture. Fishing line is widened to it.
        /// For a line both eyes must see alike, use the larger answer of the two views at the distance from the head.
        /// </summary>
        public static float PixelSize(in RenderView v, float metres) => Math.Max(0f, metres) * (v.TanUp - v.TanDown) / Math.Max(1, v.Height);

        /// <summary>
        /// One view that covers a headset's two, for work done once per frame: hiding what is out of sight, detail levels, particle placement. Eyes must share a rotation.
        /// It sits between the eyes and is moved back until both eyes' edges are inside it. Never draw a picture with it.
        /// </summary>
        public static RenderView Cover(in RenderView left, in RenderView right)
        {
            var c = left; float dx = right.Position.x - left.Position.x, dy = right.Position.y - left.Position.y, dz = right.Position.z - left.Position.z;
            c.TanLeft = Math.Min(left.TanLeft, right.TanLeft); c.TanRight = Math.Max(left.TanRight, right.TanRight); c.TanDown = Math.Min(left.TanDown, right.TanDown); c.TanUp = Math.Max(left.TanUp, right.TanUp);
            float apart = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz), back = apart / Math.Max(1e-3f, c.TanRight - c.TanLeft) , share = -c.TanLeft / Math.Max(1e-3f, c.TanRight - c.TanLeft);
            float3 f = Forward(left.Rotation);
            c.Position = new float3(left.Position.x + dx * share - f.x * back, left.Position.y + dy * share - f.y * back, left.Position.z + dz * share - f.z * back);
            c.NearPlane = Math.Min(left.NearPlane, right.NearPlane) + back; c.Kind = ViewKind.Screen; c.ViewId = 0; return c;
        }

        /// <summary>Where this rotation points.</summary>
        public static float3 Forward(quaternion q)
        {
            float x = q.value.x, y = q.value.y, z = q.value.z, w = q.value.w;
            return new float3(2f * (x * z + w * y), 2f * (y * z - w * x), 1f - 2f * (x * x + y * y));
        }
    }
}
