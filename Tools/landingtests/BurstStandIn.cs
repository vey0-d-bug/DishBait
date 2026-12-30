// The few Unity.Burst members the rod and fish code uses, so that the tests also run without Unity. Never part of the game.
namespace Unity.Burst
{
    public enum FloatMode { Default, Strict, Deterministic, Fast } public enum FloatPrecision { Standard, High, Medium, Low }
    [System.AttributeUsage(System.AttributeTargets.All)] public sealed class BurstCompileAttribute : System.Attribute { public FloatMode FloatMode; public FloatPrecision FloatPrecision; public bool CompileSynchronously, DisableSafetyChecks; public BurstCompileAttribute() { } public BurstCompileAttribute(FloatPrecision p, FloatMode m) { } }
}
