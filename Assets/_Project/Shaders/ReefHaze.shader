// Haze of coastal water. HDRP's own water ties how far one sees to how dark it gets with depth, so murky water would leave the bottom black. This one only
// depends on the way the light has travelled to the eye. _LvnHaze: x = metres after which 2 % of a thing is left, y = height of the water at the eye.
Shader "Leviathan/ReefHaze"
{
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        Pass
        {
            Name "Haze" ZWrite Off ZTest Always Cull Off Blend SrcAlpha OneMinusSrcAlpha ColorMask RGB
            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"
            float4 _LvnHaze, _LvnHazeColor;
            float4 Frag(Varyings v) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v); float depth = LoadCameraDepth(v.positionCS.xy); PositionInputs p = GetPositionInput(v.positionCS.xy, _ScreenSize.zw, depth, UNITY_MATRIX_I_VP, UNITY_MATRIX_V);
                float far = length(p.positionWS); float3 dir = p.positionWS / max(far, 1e-4); if (depth == UNITY_RAW_FAR_CLIP_VALUE) far = 1e4;
                float below = _LvnHaze.y - GetAbsolutePositionWS(float3(0, 0, 0)).y; if (dir.y > 1e-3) far = min(far, max(below, 0) / dir.y); // looking up, the water ends at the surface
                // Clear close up, so bait and fish stay easy to see, then things fade softly into the green.
                float a = saturate(below / .06) * (1 - exp(-3.9 * pow(far / _LvnHaze.x, 1.7))), up = saturate(dir.y * .5 + .5);
                return float4(_LvnHazeColor.rgb * (lerp(.6, 1.6, up * up) * GetCurrentExposureMultiplier()), a * _LvnHaze.z);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
