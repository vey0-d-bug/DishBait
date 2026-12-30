// Stand-in for the few Unity.Mathematics types used here, with the same memory layout.
namespace Unity.Mathematics
{
    public struct float2 { public float x, y; public float2(float x, float y) { this.x = x; this.y = y; } }
    public struct float3 { public float x, y, z; public float3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } }
    public struct float4 { public float x, y, z, w; public float4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; } }
    public struct quaternion { public float4 value; public quaternion(float x, float y, float z, float w) { value = new float4(x, y, z, w); } public static readonly quaternion identity = new quaternion(0, 0, 0, 1); }
}
