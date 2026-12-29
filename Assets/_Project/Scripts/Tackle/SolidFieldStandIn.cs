using System;
using Leviathan.Contracts;
using Unity.Mathematics;

// Stands in for a part of contracts version 4. Delete this file when the real one arrives in Leviathan.Contracts: the names are the same.
namespace Leviathan.Tackle
{
    public struct SolidSample
    {
        /// <summary>Metres to the nearest solid thing on the bottom, negative inside it. Never more than the true distance; may stop at 10.</summary>
        public float Distance;
        /// <summary>Points away from that surface.</summary>
        public float3 Normal;
        public SubstrateId Substrate;
    }
    /// <summary>The wrecks as they are drawn, openings included. The sea floor itself is WaterColumnSample.Depth.</summary>
    public interface ISolidField { SolidSample Sample(float3 pos); void Sample(ReadOnlySpan<float3> pos, Span<SolidSample> into); }
}
