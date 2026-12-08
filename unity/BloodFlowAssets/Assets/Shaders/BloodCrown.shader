// Blood Flow 0.14.6: the splash where a heavy drop lands (Crown.cs builds the mesh each frame, world space).
// Crown mode (info.w = 0): a thin ring wall of blood rising round the hit point, leaning out; its rim is torn into points, holes open
// in it as it sinks back (k = age 0..1), so it breaks into strands and is gone in a quarter of a second.
// Ripple mode (info.w = 1): a flat ring spreading over a pool of our own: only tips the surface's normal (a wave you see in the
// light), in the pool's colour, and fades as it spreads.
// uv = (round the ring 0..1, up the wall / across the ring 0..1); info = (k, seed, points round the rim, mode).
// Same own deferred G-buffer pass as the wound bursts (BloodSquib.shader).
Shader "Atsuko/BloodFlow/Crown"
{
    Properties
    {
        _Color ("Blood", Color) = (0.17, 0.007, 0.005, 1)
        _Thin ("Blood, thin", Color) = (0.30, 0.013, 0.009, 1)
        _Smooth ("Wetness", Float) = 0.93
        _Glow ("Edge glow", Float) = 0.12
        _AmbientFloor ("Least ambient", Float) = 0.07
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "Deferred" }
            Cull Off
            CGPROGRAM
            #pragma vertex sv
            #pragma fragment sf
            #pragma target 4.0
            #pragma multi_compile_prepassfinal
            #include "../Gore/GoreDeferred.cginc"
            fixed4 _Color, _Thin; float _Smooth, _Glow;
            struct sa { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float4 info : TEXCOORD1; float3 rad : TEXCOORD2; };
            struct so { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 wn : TEXCOORD1; float2 uv : TEXCOORD2; float4 info : TEXCOORD3; float3 rad : TEXCOORD4; UNITY_VERTEX_OUTPUT_STEREO };
            float h1(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float n1(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(h1(i), h1(i + float2(1, 0)), f.x), lerp(h1(i + float2(0, 1)), h1(i + float2(1, 1)), f.x), f.y);
            }
            so sv(sa i)
            {
                so o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.wp = mul(unity_ObjectToWorld, i.vertex).xyz;
                o.wn = UnityObjectToWorldNormal(i.normal);
                o.uv = i.uv; o.info = i.info; o.rad = i.rad;
                return o;
            }
            void glow(inout gout o, float3 n, float3 wp, float edge, float k)
            {
                float3 vd = normalize(_WorldSpaceCameraPos - wp);
                float rim = pow(1 - saturate(abs(dot(n, vd))), 2);
                float3 add = _Thin.rgb * _Glow * k * (0.3 + rim + edge * 0.6);
                bool ldr = _LightBuffer > 1.5;
            #ifndef UNITY_HDR_ON
                if (_LightBuffer < 0.5) ldr = true;
            #endif
                if (ldr) o.g3.rgb = o.g3.rgb * exp2(-add); else o.g3.rgb += add;
            }
            gout sf(so i, fixed facing : VFACE)
            {
                float k = i.info.x, seed = i.info.y, pts = i.info.z;
                float u = i.uv.x, v = i.uv.y;
                if (i.info.w > 0.5)
                {
                    // ripple: a band, darkest wave in the middle; breaks up and fades as it spreads
                    float band = sin(saturate(v) * 3.14159);
                    float nz = n1(float2(u * 40, seed));
                    clip(band * (1 - k) * (0.7 + 0.6 * nz) - 0.25);
                    float3 up = normalize(i.wn);
                    float3 n = normalize(up + i.rad * cos(v * 3.14159) * 0.55 * (1 - k));
                    gout o = gpack(_Color.rgb * 0.95, 0.95, n, 1);
                    return o;
                }
                // the rim: points round the ring (each a tooth of its own height), the sheet thinnest at the top
                float x = u * pts + seed;
                float tooth = abs(frac(x) - 0.5) * 2;                 // 0 at a point, 1 between two
                float tall = 0.7 + 0.3 * h1(float2(floor(x), seed));  // some points higher than others
                float top = tall * (1 - 0.42 * pow(tooth, 1.4)) - 0.12 * n1(float2(u * 31, seed * 3.1));
                clip(top - v);
                // tearing: holes open low in the wall first (the sheet drains), then everywhere; tips stay longest
                float tear = n1(float2(u * 17, v * 5 + seed)) * 0.6 + n1(float2(u * 41, v * 11 + seed * 2.3)) * 0.4;
                float bar = saturate((k - 0.4) / 0.5) * 1.15;
                clip(tear + (v / max(top, 0.05)) * 0.35 - bar);
                float3 n = normalize(i.wn) * (facing > 0 ? 1 : -1);
                float3 col = lerp(_Color.rgb, _Thin.rgb, saturate(v * 0.8));
                gout o = gpack(col, _Smooth, n, 1);
                glow(o, n, i.wp, saturate(1 - (top - v) / 0.15), 1);
                return o;
            }
            ENDCG
        }
    }
    Fallback Off
}
