Shader "Atsuko/Gore/SolidIn"
{
    Properties
    {
        _MainTex ("Base colour", 2D) = "white" {}
        _BumpMap ("Normal map", 2D) = "bump" {}
        _RoughMap ("Roughness", 2D) = "gray" {}
        _Tint ("Tint", Color) = (0.7, 0.6, 0.5, 1)
        _Organ ("0 bone, 1 organs", Float) = 0
        _Seed ("Seed", Float) = 1
        _AmbientFloor ("Least ambient", Float) = 0.04
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "Deferred" }
            Stencil { Ref 1 WriteMask 3 Comp Always Pass Replace }
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 5.0
            #pragma multi_compile_prepassfinal
            #define GORE_SRC float3(1, 1, 0)
            #include "GoreDeferred.cginc"
            sampler2D _MainTex, _BumpMap, _RoughMap; float _Seed, _Organ, _BGSolidDark; fixed4 _Tint;
            struct sv { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 wn : TEXCOORD1; float4 wt : TEXCOORD2; float2 uv : TEXCOORD3; float4 r : TEXCOORD4; };
            sv vert(appdata_full v)
            {
                sv o; o.pos = UnityObjectToClipPos(v.vertex); o.wp = mul(unity_ObjectToWorld, v.vertex).xyz; o.wn = UnityObjectToWorldNormal(v.normal);
                o.wt = float4(UnityObjectToWorldDir(v.tangent.xyz), v.tangent.w * unity_WorldTransformParams.w); o.uv = v.texcoord.xy; o.r = v.texcoord1; return o;
            }
            float h3(float3 p) { p = frac(p * 0.1031 + _Seed * 0.013); p += dot(p, p.yzx + 33.33); return frac((p.x + p.y) * p.z); }
            float n3(float3 p)
            {
                float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(lerp(h3(i), h3(i + float3(1, 0, 0)), f.x), lerp(h3(i + float3(0, 1, 0)), h3(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(h3(i + float3(0, 0, 1)), h3(i + float3(1, 0, 1)), f.x), lerp(h3(i + float3(0, 1, 1)), h3(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }
            gout frag(sv v)
            {
                float3 P = v.r.xyz + 50; float big = n3(P * 45), mid = n3(P * 160), fine = n3(P * 520);
                float edge = v.r.w + (_Organ > 0.5 ? 0.006 : 0.016) + (mid - 0.5) * (_Organ > 0.5 ? 0.012 : 0.007) + (fine - 0.5) * 0.004;
                clip(edge);
                float3 V = normalize(_WorldSpaceCameraPos - v.wp), wn = normalize(v.wn); bool back = dot(wn, V) < 0;
                float3 tn = UnpackNormal(tex2D(_BumpMap, v.uv)); tn = normalize(float3(tn.xy * (_Organ > 0.5 ? 0.6 : 0.8), tn.z)); float3 wt = normalize(v.wt.xyz - wn * dot(wn, v.wt.xyz)), wb = cross(wn, wt) * v.wt.w;
                float3 n = normalize(tn.x * wt + tn.y * wb + tn.z * wn); if (back) n = -n;
                if (_Organ > 0.5) n = bumpFromHeight(v.wp, n, (big * 0.0035 + mid * 0.0014 + fine * 0.0003));
                float3 col = tex2D(_MainTex, v.uv).rgb * _Tint.rgb; float smooth = 1 - tex2D(_RoughMap, v.uv).r;
                if (back) { col = _Organ > 0.5 ? float3(0.24, 0.035, 0.03) * (0.7 + 0.6 * mid) : float3(0.34, 0.12, 0.09) * (0.7 + 0.6 * fine); smooth = 0.7; }
                float near = saturate(1 - edge / 0.02), thick = saturate((big * 0.6 + mid * 0.4 - 0.62 + near * 0.12) * 5);
                float3 film = col * lerp(float3(1.0, 0.90, 0.86), float3(0.88, 0.45, 0.40), saturate(big * 1.1 - 0.35 + near * 0.35));
                col = lerp(film, float3(0.17, 0.011, 0.009) * (0.8 + 0.5 * mid), thick * (_Organ > 0.5 ? 0.5 : 0.6));
                float brk = 1 - smoothstep(0.0, 0.0035, edge); col = lerp(col, _Organ > 0.5 ? float3(0.20, 0.012, 0.010) : float3(0.30, 0.07, 0.05), brk * 0.8);
                smooth = lerp(smooth, 0.88, max(thick, _Organ * 0.5));
                col *= lerp(1, _Organ > 0.5 ? 0.25 : 0.4, _BGSolidDark); col.gb *= lerp(1, 0.75, _BGSolidDark);
                gFill = 1.0;
                return gpack(col, smooth, n, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
