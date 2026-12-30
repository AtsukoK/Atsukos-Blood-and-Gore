Shader "Atsuko/Gore/SolidHead"
{
    Properties
    {
        _Seed ("Seed", Float) = 3
        _AmbientFloor ("Least ambient", Float) = 0.04
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "Deferred" }
            Stencil { Ref 1 WriteMask 3 Comp Always Pass Replace }
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 5.0
            #pragma multi_compile_prepassfinal
            static float3 gSrc = float3(0, 1, 0);
            #define GORE_SRC gSrc
            #include "GoreDeferred.cginc"
            float _Seed, _BGSolidDark; sampler2D _BGFleshTex; float _BGMeatTex;
            struct sv { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 wn : TEXCOORD1; float3 rp : TEXCOORD2; float4 c : TEXCOORD3; };
            sv vert(appdata_full v)
            {
                sv o; o.wp = mul(unity_ObjectToWorld, v.vertex).xyz; o.wn = UnityObjectToWorldNormal(v.normal);
                o.wp -= o.wn * 0.006 * smoothstep(0.004, 0.014, v.color.a);
                o.pos = mul(UNITY_MATRIX_VP, float4(o.wp, 1)); o.rp = v.texcoord1.xyz; o.c = v.color; return o;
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
                float3 rp = v.rp, P = rp + 50; float dep = v.c.r, bone = v.c.g, brain = v.c.b, edge = v.c.a;
                float big = n3(P * 60), mid = n3(P * 210), fine = n3(P * 640), wob = (mid - 0.5) * 0.0026 + (big - 0.5) * 0.002;
                float3 n = normalize(v.wn), an = pow(abs(n), 3); an /= max(dot(an, 1), 1e-4); float3 Q = rp / 0.07 + _Seed;
                float3 t = tex2D(_BGFleshTex, Q.yz).rgb * an.x + tex2D(_BGFleshTex, Q.zx).rgb * an.y + tex2D(_BGFleshTex, Q.xy).rgb * an.z;
                if (_BGMeatTex < 0.5) t = float3(0.62, 0.2, 0.17) * (0.7 + 0.6 * mid);
                float lum = dot(t, float3(0.3, 0.59, 0.11));
                float3 muscle = float3(pow(t.r, 1.3) * 0.56, pow(t.g, 1.5) * 0.22, pow(t.b, 1.5) * 0.23) * (0.72 + 0.5 * fine);
                float3 fat = float3(0.40, 0.19, 0.12) * (0.6 + 0.7 * lum) * (0.8 + 0.4 * mid);
                float smooth = 0.72, h = (mid * 0.6 + fine * 0.4) * 0.0016;
                float3 col = lerp(fat, muscle, smoothstep(0.0028, 0.0042, dep + wob));
                float br = 1 - smoothstep(-0.0008, 0.0008, brain + wob * 0.6);
                float3 g = rp + (float3(n3(P * 38), n3(P * 38 + 7), n3(P * 38 + 13)) - 0.5) * 0.045;
                float fold = abs(sin(g.x * 210 + sin(g.y * 150) * 1.5) * cos(g.z * 190 + g.y * 120)); fold = smoothstep(0.03, 0.5, fold);
                float3 bcol = lerp(float3(0.14, 0.018, 0.016), lerp(float3(0.43, 0.20, 0.17), float3(0.36, 0.11, 0.095), big), fold) * (0.8 + 0.4 * mid);
                col = lerp(col, bcol, br); h = lerp(h, fold * 0.0022 + fine * 0.0003, br); smooth = lerp(smooth, 0.86, br);
                float bk = 1 - smoothstep(-0.0004, 0.0005, bone + (fine - 0.5) * 0.0007);
                float3 bc = lerp(float3(0.58, 0.46, 0.35) * (0.8 + 0.35 * mid), float3(0.34, 0.11, 0.075) * (0.6 + 0.8 * fine), smoothstep(0.0012, 0.0022, -bone) * smoothstep(0.35, 0.6, fine * 0.6 + mid * 0.4));
                col = lerp(col, bc, bk); h = lerp(h, fine * 0.0005, bk); smooth = lerp(smooth, 0.5, bk);
                float wet = saturate((n3(P * 95 + 9) * 0.65 + mid * 0.35 - 0.42) * 3.2) * (1 - 0.6 * bk) * (1 - 0.35 * br);
                col = lerp(col, float3(0.17, 0.011, 0.009) * (0.8 + 0.5 * mid), wet * 0.62); smooth = lerp(smooth, 0.9, wet * 0.8);
                n = bumpFromHeight(v.wp, n, h);
                float pit = smoothstep(0.003, 0.02, dep) * lerp(1, 0.55, smoothstep(0.03, 0.05, dep));
                float shade = lerp(1, lerp(0.42, 0.15, pit), _BGSolidDark); shade = lerp(shade, max(shade, 0.5), max(bk * 0.8, br * 0.55));
                col *= shade; col.gb *= lerp(1, 0.8, pit * _BGSolidDark * (1 - bk) * (1 - br)); smooth = lerp(smooth, smooth * 0.82, _BGSolidDark * pit);
                gFill = lerp(1.15, 0.95, _BGSolidDark); if (br > 0.5 || bk > 0.5) gSrc = float3(1, 1, 0);
                return gpack(col, smooth, n, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
