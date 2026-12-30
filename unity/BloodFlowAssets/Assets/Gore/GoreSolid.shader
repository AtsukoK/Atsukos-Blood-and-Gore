Shader "Atsuko/Gore/Solid"
{
    Properties
    {
        _Seed ("Seed", Float) = 1
        _AmbientFloor ("Least ambient", Float) = 0.04
        _Model ("The rib and organ models stand in the hollow torso (1.3.8.0)", Float) = 0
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
            float _Seed, _Model, _BGSolidDark; sampler2D _BGFleshTex; float _BGMeatTex;
            struct sv { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 wn : TEXCOORD1; float4 a : TEXCOORD2; float4 b : TEXCOORD3; float4 c : TEXCOORD4; };
            sv vert(appdata_full v)
            {
                sv o; o.wp = mul(unity_ObjectToWorld, v.vertex).xyz; o.wn = UnityObjectToWorldNormal(v.normal);
                o.wp -= o.wn * 0.02 * smoothstep(0.012, 0.045, v.texcoord1.w) * (_Model > 0.5 ? smoothstep(0.004, 0.012, abs(v.texcoord1.y)) : 1);
                o.pos = mul(UNITY_MATRIX_VP, float4(o.wp, 1));
                o.a = v.texcoord; o.b = v.texcoord1; o.c = v.texcoord2; return o;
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
                float3 rp = v.a.xyz, P = rp + 50; float dep = v.a.w, bone = v.b.x, cav = v.b.y, edge = v.b.w;
                float big = n3(P * 45), mid = n3(P * 160), fine = n3(P * 520), wob = (mid - 0.5) * 0.004 + (big - 0.5) * 0.004;
                float3 n = normalize(v.wn), an = pow(abs(n), 3); an /= max(dot(an, 1), 1e-4);
                float3 Q = rp / 0.09 + _Seed;
                float3 t = tex2D(_BGFleshTex, Q.yz).rgb * an.x + tex2D(_BGFleshTex, Q.zx).rgb * an.y + tex2D(_BGFleshTex, Q.xy).rgb * an.z;
                if (_BGMeatTex < 0.5) t = float3(0.62, 0.2, 0.17) * (0.7 + 0.6 * mid);
                float lum = dot(t, float3(0.3, 0.59, 0.11));
                float3 muscle = float3(pow(t.r, 1.3) * 0.56, pow(t.g, 1.5) * 0.22, pow(t.b, 1.5) * 0.23) * (0.72 + 0.5 * fine);
                float3 fat = float3(0.44, 0.24, 0.15) * (0.6 + 0.7 * lum) * (0.8 + 0.4 * mid), skin = lerp(float3(0.40, 0.23, 0.17), float3(0.30, 0.09, 0.07), 0.35 + 0.4 * big) * (0.8 + 0.4 * mid);
                float smooth = 0.72, h = (mid * 0.6 + fine * 0.4) * 0.0022;
                float3 col = muscle;
                if (cav + wob < 0 && _Model < 0.5)
                {
                    if (v.b.z + wob * 2 > 0) { col = float3(0.42, 0.16, 0.14) * (0.65 + 0.6 * mid); h = fine * 0.002; }
                    else
                    {
                        float3 g = rp + (float3(n3(P * 22), n3(P * 22 + 7), n3(P * 22 + 13)) - 0.5) * 0.05;
                        float tube = abs(sin(g.x * 95 + sin(g.y * 60) * 1.6) * cos(g.z * 70 + g.y * 85));
                        col = lerp(float3(0.17, 0.035, 0.03), float3(0.50, 0.24, 0.17), smoothstep(0.05, 0.6, tube)) * (0.8 + 0.4 * mid); h = tube * 0.006; smooth = 0.85;
                    }
                    if (v.c.y + wob < 0) { col = float3(0.20, 0.035, 0.022) * (0.8 + 0.4 * big); smooth = 0.86; h = mid * 0.001; }
                    if (v.c.x + wob < 0) { col = lerp(float3(0.30, 0.03, 0.025), float3(0.5, 0.32, 0.14), smoothstep(0.62, 0.75, big)); smooth = 0.86; }
                }
                float fatW = 0.0065 + (big - 0.5) * 0.004;
                col = lerp(col, fat, 1 - smoothstep(fatW - 0.001, fatW + 0.001, dep + wob * 0.4));
                float lining = _Model > 0.5 ? (1 - smoothstep(0.003, 0.007, abs(cav))) * smoothstep(0.0, 0.004, edge) : 0;
                float untouched = smoothstep(0.0, 0.0025, edge) * (1 - lining) * (1 - smoothstep(0.008, 0.014, dep));
                float torn = 1 - smoothstep(0.030, 0.036, edge + (big - 0.5) * 0.022 + (mid - 0.5) * 0.012);
                float scr = n3(float3(P.x * 95, P.y * 26, P.z * 95)); torn = max(torn, 0.8 * smoothstep(0.50, 0.60, scr * 0.55 + big * 0.45));
                float3 raw = lerp(muscle, fat, smoothstep(0.64, 0.76, mid * 0.6 + big * 0.4) * 0.45);
                col = lerp(col, lerp(skin, raw, torn), max(untouched, 1 - smoothstep(0.0012, 0.0022, dep)));
                if (untouched > 0.5) { h = lerp(fine * 0.0003, (mid * 0.6 + big * 0.5 + fine * 0.4) * 0.003, torn); smooth = lerp(0.45, 0.72, torn); }
                if (lining > 0) { col = lerp(col, lerp(float3(0.30, 0.075, 0.065), muscle, 0.5) * (0.7 + 0.5 * mid), lining); h = lerp(h, fine * 0.0008, lining); smooth = lerp(smooth, 0.82, lining); }
                float bk = 1 - smoothstep(-0.0006, 0.0006, bone + (fine - 0.5) * 0.001);
                float3 bc = float3(0.50, 0.38, 0.29) * (0.8 + 0.35 * mid);
                bc = lerp(bc, float3(0.30, 0.06, 0.045) * (0.7 + 0.6 * fine), smoothstep(0.0055, 0.0075, -bone));
                col = lerp(col, bc, bk); h = lerp(h, fine * 0.0006, bk); smooth = lerp(smooth, 0.5, bk);
                float wet = saturate((n3(P * 70 + 9) * 0.65 + mid * 0.35 - 0.42) * 3.2) * (1 - 0.55 * bk);
                float round = untouched * saturate(1.5 - (edge + wob * 3) / 0.045) * lerp(1, 0.45, torn);
                round = max(round, untouched * 0.75 * smoothstep(0.40, 0.62, n3(P * 33 + 21) * 0.6 + scr * 0.4));
                float3 blood = float3(0.17, 0.011, 0.009);
                col = lerp(col, blood * (0.8 + 0.5 * mid), saturate(lerp(wet * 0.62, round * (0.78 + 0.4 * wet), untouched)));
                col *= lerp(1, 0.6, saturate((dep - 0.015) / 0.08));
                smooth = lerp(smooth, 0.9, max(wet * (1 - untouched), round) * 0.8);
                n = bumpFromHeight(v.wp, n, h);
                float pit = smoothstep(0.002, 0.016, dep + wob * 0.6) * lerp(1, 0.75, smoothstep(0.034, 0.05, dep));
                float shade = lerp(1, lerp(0.36, 0.11, pit), _BGSolidDark); shade = lerp(shade, max(shade, 0.42), bk * 0.7);
                col *= shade; col.gb *= lerp(1, 0.75, pit * _BGSolidDark * (1 - bk)); smooth = lerp(smooth, smooth * lerp(0.88, 0.75, pit), _BGSolidDark);
                gFill = lerp(1.15, 0.95, _BGSolidDark); if (untouched > 0.5 && torn < 0.5) gSrc = float3(0, 1, 1);
                return gpack(col, smooth, n, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
