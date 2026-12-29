// Sun cookie for under water: moving, tiling caustic lines. Volumetric light through it breaks into shafts.
Shader "Leviathan/CausticCookie"
{
    Properties { _MainTex("Unused", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _T;
            // Classic tiling water caustic: a few steps of domain-warped sines. Repeats on 0..1.
            float Layer(float2 uv, float t, float s) { float2 p = fmod(uv * 6.2831853 * s, 6.2831853) - 250.0, i = p; float c = 1.0; for (int n = 0; n < 5; n++) { float q = t * (1.0 - 3.5 / (n + 1)); i = p + float2(cos(q - i.x) + sin(q + i.y), sin(q - i.y) + cos(q + i.x)); c += 1.0 / length(float2(p.x / (sin(i.x + q) / 0.005), p.y / (cos(i.y + q) / 0.005))); } c = 1.17 - pow(c / 5.0, 1.4); return pow(abs(c), 8.0); }
            float4 frag(v2f_img v) : SV_Target { float c = Layer(v.uv, _T * 0.55, 2) + 0.55 * Layer(v.uv.yx + 0.37, _T * 0.42 + 9, 3); c = saturate(0.20 + 0.75 * c); return float4(c, c, c, 1); }
            ENDCG
        }
    }
}
