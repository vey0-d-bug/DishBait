using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>Placement of many copies of one plant or stone.</summary>
    public sealed class ScatterData : ScriptableObject { public Vector4[] Items; public Quaternion[] Rotations; }
}
