using System;
namespace Unity.Burst { public enum FloatMode { Default, Strict, Deterministic, Fast } public enum FloatPrecision { Standard, High, Medium, Low }
 [AttributeUsage(AttributeTargets.All)] public class BurstCompileAttribute : Attribute { public FloatMode FloatMode; public FloatPrecision FloatPrecision; public bool CompileSynchronously; public BurstCompileAttribute() {} public BurstCompileAttribute(FloatPrecision p, FloatMode m) {} } }
namespace UnityEngine { public class PropertyAttribute : System.Attribute {} }
