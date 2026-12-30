using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>The parts of one arm, as ArmForge puts them together. The bones lie flat under the root, in the order of ArmSolver.Pose.</summary>
    public sealed class ArmModel : MonoBehaviour
    {
        public Transform[] Bones; public SkinnedMeshRenderer Hand, Nails, Sleeve;
        /// <summary>Which shape of the hand belongs to a bar, a knob, the belly of a fish, its tail, a flat fish, a jaw, and the handle behind the reel.</summary>
        public int[] HandShapes;
        /// <summary>How the arm lay in each cloth simulation, as in ArmSolver.Lie. The sleeve's shapes are in the same order.</summary>
        public Unity.Mathematics.float3[] SleeveLies;
    }
}
