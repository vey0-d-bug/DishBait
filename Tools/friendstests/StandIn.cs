using System;
using Leviathan.Contracts;
// What the reef simulation needs of Unity beyond Tools/coretests/UnityStandIn.cs.
namespace UnityEngine
{
    public sealed class ComputeShader { }
    public sealed class TextAsset { public byte[] bytes; }
    public static class Resources { public static Func<string, object> Find = p => new TextAsset { bytes = System.IO.File.ReadAllBytes(Environment.GetEnvironmentVariable("RESOURCES") + "/" + p + ".bytes") }; public static T Load<T>(string path) where T : class => Find(path) as T; }
}
namespace Leviathan.Electronics
{
    /// <summary>The sonar needs a graphics card and changes nothing for the fish, so it is left out here.</summary>
    public interface ISonarBoats { bool TryGetBoat(uint boatId, out BoatState boat); }
    public sealed class SonarModule : ISonarReadout, IDisposable { public SonarModule(IElectronicsContext c, ISonarBoats b, UnityEngine.ComputeShader s) { } public void Step(SimLoops l, double t, float dt) { } public bool TryGetFrame(SonarView v, out SonarFrameInfo i) { i = default; return false; } public void Dispose() { } }
}
namespace Unity.Mathematics
{
    public partial struct float3 { public static implicit operator UnityEngine.Vector3(float3 v) => new(v.x, v.y, v.z); public static implicit operator float3(UnityEngine.Vector3 v) => new(v.x, v.y, v.z); }
    public partial struct quaternion { public static implicit operator UnityEngine.Quaternion(quaternion q) => new(q.value.x, q.value.y, q.value.z, q.value.w); public static implicit operator quaternion(UnityEngine.Quaternion q) => new(q.x, q.y, q.z, q.w); }
}
