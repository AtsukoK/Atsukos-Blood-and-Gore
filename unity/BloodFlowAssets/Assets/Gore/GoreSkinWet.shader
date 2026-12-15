// Atsuko's Gore 1.2.49: the wet layer over a head's own skin round its wounds (HeadShape.Skin): patchy running blood, raw flesh at the
// torn edge and on the skin's thickness. Lies half a millimetre over the skin; where it is dry nothing is drawn, so the face stays the
// game's. colour r = blood, g = raw flesh; uv1 = the place on the unhurt head (the pattern does not swim when the head changes).
Shader "Atsuko/Gore/SkinWet"
{
    Properties
    {
        _Blood ("Blood", Color) = (0.095, 0.005, 0.004, 1)
        _BloodDark ("Blood, thick", Color) = (0.045, 0.003, 0.002, 1)
        _Raw ("Raw flesh", Color) = (0.21, 0.032, 0.024, 1)
        _RawDark ("Raw flesh, deep", Color) = (0.09, 0.008, 0.006, 1)
        _AmbientFloor ("Least ambient", Float) = 0.04
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+1" }
        Pass
        {
            Tags { "LightMode" = "Deferred" }
            Cull Off
            Offset -1, -1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.0
            #pragma multi_compile_prepassfinal
            #include "GoreDeferred.cginc"
            struct wv { gv2f g; float4 c : TEXCOORD5; float3 rest : TEXCOORD6; };
            fixed4 _Blood, _BloodDark, _Raw, _RawDark;
            wv vert(appdata_full v) { wv o; o.g = gvert(v); o.c = v.color; o.rest = v.texcoord1.xyz; return o; }
            float h3(float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7))) * 43758.5453); }
            float n3(float3 p)
            {
                float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(lerp(h3(i), h3(i + float3(1, 0, 0)), f.x), lerp(h3(i + float3(0, 1, 0)), h3(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(h3(i + float3(0, 0, 1)), h3(i + float3(1, 0, 1)), f.x), lerp(h3(i + float3(0, 1, 1)), h3(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }
            float fbm(float3 p) { return n3(p) * 0.55 + n3(p * 2.03) * 0.3 + n3(p * 4.1) * 0.15; }
            gout frag(wv i, float face : VFACE)
            {
                float3 p = i.rest; float3 n = normalize(i.g.wn); if (face < 0) n = -n;
                float run = fbm(float3(p.x * 170, p.y * 14, p.z * 170)), spl = fbm(p * 110);
                float bl = saturate((i.c.r * 1.5 - lerp(run, spl, 0.45)) * 7);
                float raw = saturate((i.c.g * 1.6 - fbm(p * 260) * 0.9) * 4);
                clip(max(bl, raw) - 0.5);
                float thick = saturate((i.c.r * 1.5 - run - 0.25) * 2.5);
                float3 blood = lerp(_Blood.rgb, _BloodDark.rgb, thick);
                float3 flesh = lerp(_Raw.rgb, _RawDark.rgb, fbm(p * 400));
                float3 col = lerp(lerp(blood, flesh, raw), blood, bl * (1 - raw * 0.5));
                float hgt = raw > 0.5 ? fbm(p * 420) * 0.0006 : thick * 0.0004;
                return gpack(col, lerp(0.62, 0.84, bl), bumpFromHeight(i.g.wp, n, hgt), 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
