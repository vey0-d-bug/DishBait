// Last step of a frame: lens rain, frosted glass behind HUD panels, then the HUD itself.
Shader "Leviathan/FinalComposite"
{
    Properties { _MainTex("Scene", 2D) = "black" {} _Hud("HUD", 2D) = "black" {} _Blur("Blur", 2D) = "black" {} _Pip("Lure", 2D) = "black" {} }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex, _Hud, _Blur, _Pip; float4 _PipRect; float _PipOn; float4 _MainTex_TexelSize; float _Rain, _T, _HudOn, _Fade, _Under; float2 _Dir;
    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
    v2f vert(appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord; return o; }
    float h11(float n) { return frac(sin(n * 127.1) * 43758.5453); }
    float2 h22(float2 p) { return frac(sin(float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)))) * 43758.5453); }
    // Returns a refraction offset and the drop thickness.
    float3 Drops(float2 uv, float t, float amount)
    {
        float asp = _MainTex_TexelSize.z * _MainTex_TexelSize.y; float3 r = 0;
        for (int L = 0; L < 2; L++)
        {
            float2 g = float2(17 + 13 * L, 5.0 + 3 * L); float2 p = uv * float2(asp, 1) * g; float col = floor(p.x); float sp = 0.10 + 0.22 * h11(col + L * 31); p.y += t * sp + h11(col * 3.7) * 9; float2 id = floor(p), f = frac(p) - 0.5; float2 rn = h22(id + L * 17); if (rn.x > amount * 0.38) continue; float2 c = float2((rn.y - 0.5) * 0.5, -0.12 + 0.2 * h11(rn.x * 91)); float2 q = (f - c) * float2(1, g.x / g.y); float d = length(q * float2(1, 0.85)); float rad = 0.06 + 0.07 * h11(rn.y * 57); float m = smoothstep(rad, rad * 0.55, d); r += float3(q * m * 0.55, m); float tr = smoothstep(0.05, 0.0, abs(f.x - c.x)) * step(c.y, f.y) * smoothstep(0.5, c.y, f.y) * 0.4; r += float3((f.x - c.x) * tr * 0.3, 0, tr * 0.3);
        }
        for (int S = 0; S < 2; S++) { float2 p = uv * float2(asp, 1) * (46 + 40 * S); float2 id = floor(p), f = frac(p) - 0.5; float2 rn = h22(id + 7 * S); float life = frac(t * 0.12 + rn.x * 7); if (rn.y > amount * 0.30) continue; float2 q = f - (h22(id * 1.7) - 0.5) * 0.6; float rad = 0.22 * (1 - life); float m = smoothstep(rad, rad * 0.4, length(q)); r += float3(q * m * 0.12, m * 0.8); }
        return r;
    }
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass // 0: separable blur
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target { float4 c = 0; float w = 0; for (int k = -8; k <= 8; k++) { float g = exp(-k * k / 26.0); c += tex2Dlod(_MainTex, float4(i.uv + _Dir * k * _MainTex_TexelSize.xy, 0, 0)) * g; w += g; } return c / w; }
            ENDCG
        }
        Pass // 1: composite
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(v2f i) : SV_Target
            {
                float2 uv = i.uv; float3 d = _Rain > 0.01 ? Drops(uv, _T, _Rain) : 0; float2 su = clamp(uv - d.xy * 0.16, 0.001, 0.999); float3 c = tex2D(_MainTex, su).rgb; c = lerp(c, tex2D(_Blur, su).rgb * 1.12, saturate(d.z) * 0.30); c *= _Fade;
                if (_PipOn > 0) { float2 q = (uv - _PipRect.xy) / _PipRect.zw; if (all(q > 0) && all(q < 1)) c = lerp(c, tex2D(_Pip, q).rgb, _PipOn); } // the lure, in a corner
                if (_HudOn > 0.5) { float4 h = tex2D(_Hud, uv); float g = smoothstep(0.08, 0.42, h.a); float3 b = tex2D(_Blur, uv).rgb; b = lerp(b, dot(b, 0.333), 0.25) * 0.85; c = lerp(c, b, g); c = c * (1 - h.a) + h.rgb; }
                return float4(c, 1);
            }
            ENDCG
        }
    }
}
