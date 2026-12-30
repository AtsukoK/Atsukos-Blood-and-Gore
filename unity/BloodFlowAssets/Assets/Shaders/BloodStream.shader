Shader "Atsuko/BloodFlow/Stream"
{
    Properties
    {
        _Color ("Blood", Color) = (0.17, 0.007, 0.005, 1)
        _Thin ("Blood, thin", Color) = (0.30, 0.013, 0.009, 1)
        _Smooth ("Wetness", Float) = 0.95
        _Glow ("Edge glow", Float) = 0.12
        _AmbientFloor ("Least ambient", Float) = 0.06
        _Ripple ("Ripple height (m)", Float) = 0.0006
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "Deferred" }
            Cull Back
            CGPROGRAM
            #pragma vertex sv
            #pragma fragment sf
            #pragma target 4.0
            #pragma multi_compile_prepassfinal
            #include "../Gore/GoreDeferred.cginc"
            fixed4 _Color, _Thin; float _Smooth, _Glow, _Ripple;
            struct sa { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct so { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 wn : TEXCOORD1; float2 uv : TEXCOORD2; float2 info : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };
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
                o.uv = i.uv; o.info = i.uv2;
                return o;
            }
            gout sf(so i)
            {
                float3 n = normalize(i.wn);
                float r = i.info.y;
                float along = i.uv.y / max(r * 4, 0.004);
                float h = n1(float2(along * 1.3, i.uv.x * 6)) * 0.6 + n1(float2(along * 3.1 + 7, i.uv.x * 12)) * 0.4;
                n = bumpFromHeight(i.wp, n, (h - 0.5) * _Ripple);
                float thin = saturate(1 - r / 0.008);
                float3 col = lerp(_Color.rgb, _Thin.rgb, thin * 0.8);
                col *= 0.9 + 0.2 * n1(float2(along * 0.5, i.uv.x * 3));
                gout o = gpack(col, _Smooth, n, 1);
                float3 v = normalize(_WorldSpaceCameraPos - i.wp);
                float rim = pow(1 - saturate(abs(dot(n, v))), 2.5);
                float3 add = _Thin.rgb * _Glow * (0.35 + rim) * (0.6 + 0.4 * thin);
                bool ldr = _LightBuffer > 1.5;
            #ifndef UNITY_HDR_ON
                if (_LightBuffer < 0.5) ldr = true;
            #endif
                if (ldr) o.g3.rgb = o.g3.rgb * exp2(-add); else o.g3.rgb += add;
                return o;
            }
            ENDCG
        }
    }
    Fallback Off
}
