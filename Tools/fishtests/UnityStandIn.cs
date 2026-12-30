// Stand-in for the few Unity.Mathematics and Unity.Burst members the fish code uses, so that its tests also run without Unity. Never part of the game.
using System;
namespace Unity.Burst { [AttributeUsage(AttributeTargets.All)] public sealed class BurstCompileAttribute : Attribute { } }
namespace Unity.Mathematics
{
    public struct float2 { public float x, y; public float2(float x, float y) { this.x = x; this.y = y; }
        public static float2 operator +(float2 a, float2 b) => new float2(a.x + b.x, a.y + b.y); public static float2 operator -(float2 a, float2 b) => new float2(a.x - b.x, a.y - b.y); public static float2 operator *(float2 a, float b) => new float2(a.x * b, a.y * b); public static float2 operator /(float2 a, float b) => new float2(a.x / b, a.y / b); }
    public struct float3 { public float x, y, z; public float3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } public float2 xz => new float2(x, z);
        public static float3 operator +(float3 a, float3 b) => new float3(a.x + b.x, a.y + b.y, a.z + b.z); public static float3 operator -(float3 a, float3 b) => new float3(a.x - b.x, a.y - b.y, a.z - b.z); public static float3 operator -(float3 a) => new float3(-a.x, -a.y, -a.z);
        public static float3 operator *(float3 a, float3 b) => new float3(a.x * b.x, a.y * b.y, a.z * b.z); public static float3 operator *(float3 a, float b) => new float3(a.x * b, a.y * b, a.z * b); public static float3 operator *(float b, float3 a) => a * b;
        public static float3 operator /(float3 a, float3 b) => new float3(a.x / b.x, a.y / b.y, a.z / b.z); public static float3 operator /(float3 a, float b) => new float3(a.x / b, a.y / b, a.z / b); public static float3 operator +(float3 a, float b) => new float3(a.x + b, a.y + b, a.z + b); }
    public struct float4 { public float x, y, z, w; public float4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; } }
    public struct double2 { public double x, y; public double2(double x, double y) { this.x = x; this.y = y; } }
    public struct double3 { public double x, y, z; public double3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; } public static implicit operator double3(float3 a) => new double3(a.x, a.y, a.z); public static explicit operator float3(double3 a) => new float3((float)a.x, (float)a.y, (float)a.z);
        public static double3 operator +(double3 a, double3 b) => new double3(a.x + b.x, a.y + b.y, a.z + b.z); public static double3 operator -(double3 a, double3 b) => new double3(a.x - b.x, a.y - b.y, a.z - b.z); public static double3 operator -(double3 a) => new double3(-a.x, -a.y, -a.z); public static double3 operator *(double3 a, double b) => new double3(a.x * b, a.y * b, a.z * b); public static double3 operator /(double3 a, double b) => new double3(a.x / b, a.y / b, a.z / b); }
    public struct float3x3 { public float3 c0, c1, c2; public float3x3(quaternion q) { float x = q.value.x, y = q.value.y, z = q.value.z, w = q.value.w; c0 = new float3(1 - 2 * (y * y + z * z), 2 * (x * y + z * w), 2 * (x * z - y * w)); c1 = new float3(2 * (x * y - z * w), 1 - 2 * (x * x + z * z), 2 * (y * z + x * w)); c2 = new float3(2 * (x * z + y * w), 2 * (y * z - x * w), 1 - 2 * (x * x + y * y)); } }
    public struct float3x4 { public float3 c0, c1, c2, c3; public float3x4(float3 a, float3 b, float3 c, float3 d) { c0 = a; c1 = b; c2 = c; c3 = d; } }
    public struct quaternion
    {
        public float4 value; public static quaternion identity => new quaternion { value = new float4(0, 0, 0, 1) };
        public static quaternion LookRotationSafe(float3 f, float3 u)
        {
            float3 z = math.normalizesafe(f), x = math.normalizesafe(math.cross(u, z)); if (math.lengthsq(z) < .5f || math.lengthsq(x) < .5f) return identity; float3 y = math.cross(z, x); float t = x.x + y.y + z.z; float4 q;
            if (t > 0) { float s = MathF.Sqrt(t + 1) * 2; q = new float4((y.z - z.y) / s, (z.x - x.z) / s, (x.y - y.x) / s, s / 4); } else if (x.x > y.y && x.x > z.z) { float s = MathF.Sqrt(1 + x.x - y.y - z.z) * 2; q = new float4(s / 4, (y.x + x.y) / s, (z.x + x.z) / s, (y.z - z.y) / s); }
            else if (y.y > z.z) { float s = MathF.Sqrt(1 + y.y - x.x - z.z) * 2; q = new float4((y.x + x.y) / s, s / 4, (z.y + y.z) / s, (z.x - x.z) / s); } else { float s = MathF.Sqrt(1 + z.z - x.x - y.y) * 2; q = new float4((z.x + x.z) / s, (z.y + y.z) / s, s / 4, (x.y - y.x) / s); }
            return new quaternion { value = q };
        }
    }
    public static class math
    {
        public const float PI = MathF.PI; public static float min(float a, float b) => a < b ? a : b; public static float max(float a, float b) => a > b ? a : b; public static double max(double a, double b) => a > b ? a : b; public static double min(double a, double b) => a < b ? a : b; public static int min(int a, int b) => a < b ? a : b; public static int max(int a, int b) => a > b ? a : b;
        public static float clamp(float x, float a, float b) => max(a, min(b, x)); public static double clamp(double x, double a, double b) => max(a, min(b, x)); public static float saturate(float x) => clamp(x, 0, 1); public static float3 abs(float3 v) => new float3(abs(v.x), abs(v.y), abs(v.z)); public static float3 max(float3 a, float3 b) => new float3(max(a.x, b.x), max(a.y, b.y), max(a.z, b.z));
        public static float abs(float a) => MathF.Abs(a); public static float sqrt(float a) => MathF.Sqrt(a); public static float pow(float a, float b) => MathF.Pow(a, b); public static float exp(float a) => MathF.Exp(a); public static float log(float a) => MathF.Log(a); public static float log2(float a) => MathF.Log2(a); public static float log10(float a) => MathF.Log10(a);
        public static float sin(float a) => MathF.Sin(a); public static float cos(float a) => MathF.Cos(a); public static float acos(float a) => MathF.Acos(a); public static float fmod(float a, float b) => a % b; public static float radians(float a) => a * (PI / 180f); public static bool isfinite(float a) => float.IsFinite(a); public static float lerp(float a, float b, float t) => a + t * (b - a); public static float3 lerp(float3 a, float3 b, float t) => a + t * (b - a);
        public static float csum(float3 a) => a.x + a.y + a.z; public static float dot(float2 a, float2 b) => a.x * b.x + a.y * b.y; public static float dot(float3 a, float3 b) => a.x * b.x + a.y * b.y + a.z * b.z; public static double dot(double3 a, double3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static float lengthsq(float3 a) => dot(a, a); public static float length(float2 a) => sqrt(dot(a, a)); public static float length(float3 a) => sqrt(dot(a, a)); public static double length(double3 a) => Math.Sqrt(dot(a, a)); public static float distance(float2 a, float2 b) => length(a - b); public static float distance(float3 a, float3 b) => length(a - b); public static float distancesq(float2 a, float2 b) => dot(a - b, a - b); public static float distancesq(float3 a, float3 b) => lengthsq(a - b);
        public static float3 cross(float3 a, float3 b) => new float3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x); public static double3 cross(double3 a, double3 b) => new double3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float3 normalize(float3 a) => a / length(a); public static float3 normalizesafe(float3 a, float3 d = default) { float l = lengthsq(a); return l > 1.175494351e-38f ? a / sqrt(l) : d; }
    }
}
