Shader "Atsuko/Gore/Meat"
{
    Properties
    {
        _Seed ("Seed", Float) = 1
        _Muscle ("Muscle", Color) = (0.50, 0.060, 0.046, 1)
        _MuscleDark ("Muscle, blood soaked", Color) = (0.24, 0.020, 0.016, 1)
        _Blood ("Blood", Color) = (0.15, 0.008, 0.006, 1)
        _AmbientFloor ("Least ambient", Float) = 0.04
        _Bump ("Bump height (m per unit)", Float) = 0.004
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
            #define GORE_SRC float3(0, 1, 0)
            #include "GoreDeferred.cginc"
            float _Seed, _Bump;
            sampler2D _BGFleshTex; float _BGReal, _BGMeatTex, _BGSolidBody, _BGSolidDark;
            fixed4 _Muscle, _MuscleDark, _Blood;
            gv2f vert(appdata_full v)
            {
                gv2f o = gvert(v);
                o.lp = v.texcoord.xyz; o.uv = v.texcoord.ww;
                return o;
            }
            float h3(float3 p) { p = frac(p * 0.1031 + _Seed * 0.013); p += dot(p, p.yzx + 33.33); return frac((p.x + p.y) * p.z); }
            float n3(float3 p)
            {
                float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(lerp(h3(i), h3(i + float3(1, 0, 0)), f.x), lerp(h3(i + float3(0, 1, 0)), h3(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(h3(i + float3(0, 0, 1)), h3(i + float3(1, 0, 1)), f.x), lerp(h3(i + float3(0, 1, 1)), h3(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }
            gout frag(gv2f v, float face : VFACE)
            {
                float3 q = v.lp * 20 + 50;
                float deep = saturate(v.uv.x);
                float lump = n3(q * 2.5) * 0.65 + n3(q * 6) * 0.35, fib = n3(float3(q.x * 15, q.y * 3, q.z * 15));
                float3 col = lerp(_Muscle.rgb * (0.7 + 0.6 * fib), _MuscleDark.rgb, saturate((0.6 - lump) * 3));
                if (_BGReal > 0.5 || _BGMeatTex > 0.5)
                {
                    float3 an = abs(normalize(v.wn)); float3 tw = pow(an, 3); tw /= max(dot(tw, 1), 1e-4);
                    float3 Q = v.lp / 0.09 + _Seed;
                    float3 c = tex2D(_BGFleshTex, Q.yz).rgb * tw.x + tex2D(_BGFleshTex, Q.zx).rgb * tw.y + tex2D(_BGFleshTex, Q.xy).rgb * tw.z;
                    float3 m = float3(pow(c.r, 1.2) * 0.78, pow(c.g, 1.45) * 0.46, pow(c.b, 1.45) * 0.44);
                    float f1 = n3(v.lp * float3(420, 140, 420)), f2 = n3(v.lp * 900);
                    m = lerp(dot(m, float3(0.3, 0.59, 0.11)).xxx, m, 0.92) * (0.72 + 0.4 * f1) * (0.85 + 0.3 * f2);
                    col = lerp(m, float3(0.10, 0.015, 0.012), saturate((0.5 - lump) * 2.5) * 0.5);
                }
                col *= lerp(0.85, 0.5, deep);
                float pool = saturate((lump - 0.6) * 5) * (0.35 + 0.65 * deep);
                col = lerp(col, _Blood.rgb, pool);
                float3 n = normalize(v.wn) * (face < 0 ? -1 : 1);
                n = bumpFromHeight(v.wp, n, (fib * 0.4 + lump) * _Bump * (1 - pool * 0.7));
                if (face < 0) col *= 0.5;
                col *= lerp(1, 0.42, _BGSolidDark * _BGSolidBody);
                return gpack(col, lerp(0.7, 0.92, pool), n, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
