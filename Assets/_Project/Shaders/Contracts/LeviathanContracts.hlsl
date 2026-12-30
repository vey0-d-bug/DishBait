// Include this one. Sonar and radar shaders must write #define LVN_ELECTRONICS first: it removes everything that could tell them what is a fish.
#ifndef LEVIATHAN_CONTRACTS
#define LEVIATHAN_CONTRACTS
#include "LeviathanContracts.g.hlsl"
#include "LeviathanFormulas.hlsl"

// Producer 01. The same files are loaded into memory for the CPU side.
Texture2D<float>  _LvnBedHeight;   // y of the ground in metres, whether water stands on it or not
Texture2D<float>  _LvnSubstrate;   // SubstrateId as an R8_UNorm texture, because Unity 7 makes no whole-number textures. Read it with LvnSubstrateAt and nothing else
Texture3D<float4> _LvnFlowFlood;   // xyz m/s at full spring flood, w turbulence
Texture3D<float4> _LvnFlowEbb;     // the same at full spring ebb
SamplerState      sampler_LvnLinearClamp;

// Added in version 7. Only set on a map with a river. A river's own shaders write #define LVN_RIVER before they include this; no other shader gets them. The falls themselves are _LvnFallStrips.
#ifdef LVN_RIVER
Texture2D<float>  _LvnRiverSurface;    // y of the water's surface without waves, -1000 = dry. Don't blend across a dry cell or across the falls: use Load
float4            _LvnRiverSurfaceMap; // xy = world x and z of its south-west corner, zw = 1 / its width and length in metres
#endif

// Producer 04. One finished picture per SonarView. Every boat screen and the HUD panel show these.
Texture2D<float4> _LvnSonarChirp2D;
Texture2D<float4> _LvnSonarDownScan;
Texture2D<float4> _LvnSonarLiveDown;
Texture2D<float4> _LvnSonarLiveForward;
Texture2D<float4> _LvnSonarLivePerspective;
Texture2D<float4> _LvnSonarSideScan;

// Shared ray-tracing scene: maps an instance to its entry in _LvnAcousticProxies. 0xFFFFFFFF = makes no echo.
StructuredBuffer<uint> _LvnAcousticIndex;

// SubstrateId of one cell of the map. Never sample or blend this map: halfway between sand and wreck lies some other bottom.
uint LvnSubstrateAt(int2 cell) { return (uint)(_LvnSubstrate.Load(int3(cell, 0)) * 255.0 + 0.5); }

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
