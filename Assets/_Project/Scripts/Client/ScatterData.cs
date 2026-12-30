using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>Placement of many copies of one plant, stone, shell or small animal. Room: how far an animal may stray before it meets a wreck, metres. Empty for things that lie still.</summary>
    public sealed class ScatterData : ScriptableObject { public Vector4[] Items; public Quaternion[] Rotations; public float[] Room; }
}
