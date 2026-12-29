// Include this one. Sonar and radar shaders must write #define LVN_ELECTRONICS first: it removes everything that could tell them what is a fish.
#ifndef LEVIATHAN_CONTRACTS
#define LEVIATHAN_CONTRACTS
#include "LeviathanContracts.g.hlsl"
#include "LeviathanFormulas.hlsl"

// Producer 01. The same files are loaded into memory for the CPU side.
Texture2D<float>  _LvnBedHeight;   // metres, negative under water
Texture2D<uint>   _LvnSubstrate;   // SubstrateId
Texture3D<float4> _LvnFlowFlood;   // xyz m/s at full spring flood, w turbulence
Texture3D<float4> _LvnFlowEbb;     // the same at full spring ebb
SamplerState      sampler_LvnLinearClamp;

// Producer 04. One finished picture per SonarView. Every boat screen and the HUD panel show these.
Texture2D<float4> _LvnSonarChirp2D;
Texture2D<float4> _LvnSonarDownScan;
Texture2D<float4> _LvnSonarLiveDown;
Texture2D<float4> _LvnSonarLiveForward;
Texture2D<float4> _LvnSonarLivePerspective;
Texture2D<float4> _LvnSonarSideScan;

// Shared ray-tracing scene: maps an instance to its entry in _LvnAcousticProxies. 0xFFFFFFFF = makes no echo.
StructuredBuffer<uint> _LvnAcousticIndex;

float4 LvnFlow(float3 worldPos)
{
    float3 uvw = (worldPos - _LvnFlowOrigin) / _LvnFlowSize;
    float4 f = _LvnFlowScale >= 0.0 ? _LvnFlowFlood.SampleLevel(sampler_LvnLinearClamp, uvw, 0)
                                    : _LvnFlowEbb.SampleLevel(sampler_LvnLinearClamp, uvw, 0);
    return float4(LvnCurrent(f.xyz, _LvnFlowScale, _LvnSurfaceDrift.x, _LvnSurfaceDrift.y, _LvnSurfaceDriftDepth, worldPos.y), f.w * abs(_LvnFlowScale));
}

#ifndef LVN_ELECTRONICS
// Previous-frame vertex positions for rod, fish and weed. RenderInstance.PrevVertexOffset points in here.
StructuredBuffer<float3> _LvnPrevVertices;
#endif
#endif
