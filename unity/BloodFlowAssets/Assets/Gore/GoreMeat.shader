// 1.2.91.19: the shaped meat (MeatMesh.cs): a plain skinned mesh. uv = rest pose point (m) + how deep (0 surface .. 1), so the pattern
// stays on the meat while the body moves. No tunnels, no depth output, no shadow.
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
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 5.0
            #pragma multi_compile_prepassfinal
            #include "GoreDeferred.cginc"
            float _Seed, _Bump;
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
                col *= lerp(0.85, 0.5, deep);
                float pool = saturate((lump - 0.6) * 5) * (0.35 + 0.65 * deep);
                col = lerp(col, _Blood.rgb, pool);
                float3 n = normalize(v.wn) * (face < 0 ? -1 : 1);
                n = bumpFromHeight(v.wp, n, (fib * 0.4 + lump) * _Bump * (1 - pool * 0.7));
                if (face < 0) col *= 0.5;
                return gpack(col, lerp(0.7, 0.92, pool), n, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
