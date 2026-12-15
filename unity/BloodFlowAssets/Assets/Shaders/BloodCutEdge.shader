// Blood & Gore 1.0.27: the painted torn edge round a cut-mode opening (Gore's real holes in the torso), and the blood round it.
// From the cut outward: wet dark flesh, a broken yellow fat line, torn raw skin, blood soaked into the cloth (ragged), and runs of
// blood that flow down from the opening over the first seconds. Openings near each other share one edge (union of their circles).
// Only paints near skin level (|l.y| small inside the hole), so the ribs / organs deeper inside are never painted.
//   axes: up = the opening's outward normal, along = down (gravity when it opened, kept on the bone)
//   tangent = x ambient code, y seed, z time it opened, w run length scale
//   uv3 = own opening x, z, R, 0 (local m)  uv4 = neighbour 1 x, z, R, neighbour 2 x   uv5 = neighbour 2 z, R, 0, 0
Shader "Atsuko/BloodFlow/CutEdge"
{
    Properties
    {
        _Fresh ("Fresh blood", Color) = (0.11, 0.005, 0.003, 1)
        _Dark ("Thick blood", Color) = (0.06, 0.002, 0.0015, 1)
        _Dry ("Dried colour", Color) = (0.03, 0.007, 0.005, 1)
        _Skin ("Torn skin", Color) = (0.36, 0.15, 0.12, 1)
        _Fat ("Fat", Color) = (0.50, 0.36, 0.16, 1)
        _Raw ("Raw flesh", Color) = (0.42, 0.045, 0.035, 1)
        _Edge ("Edge band width scale (1.0.29)", Float) = 1.3
        _Brightness ("Brightness", Float) = 1
        _DryTime ("Seconds to dry", Float) = 240
        _Soak ("Soak width (m)", Float) = 0.035
        _RunTime ("Seconds the runs flow", Float) = 7
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "DisableBatching" = "True" }
        Pass
        {
            Cull Back
            ZWrite Off
            ZTest GEqual
            Blend 0 SrcAlpha OneMinusSrcAlpha
            Blend 1 SrcAlpha OneMinusSrcAlpha
            Blend 2 SrcAlpha OneMinusSrcAlpha
            Blend 3 SrcAlpha OneMinusSrcAlpha
            ColorMask RGB 0
            ColorMask RGBA 1
            ColorMask RGB 2
            ColorMask RGB 3

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.0
            #include "BloodCommon.cginc"
            half4 _Skin, _Fat, _Raw;
            float _Soak, _RunTime, _Edge;

            // signed distance to the union of the openings (m): < 0 inside one
            float edgeDist(float2 p, v2f i)
            {
                float d = length(p - i.d3.xy) - i.d3.z;
                if (i.d4.z > 0) d = min(d, length(p - i.d4.xy) - i.d4.z);
                if (i.d5.y > 0) d = min(d, length(p - float2(i.d4.w, i.d5.x)) - i.d5.y);
                return d;
            }

            // the runs of blood below the own opening: thin wobbling lines down (+z), longer as time goes on; returns cover 0..1
            float runs(float2 p, v2f i, float seed, float grow, out float thick)
            {
                thick = 0;
                float2 o = i.d3.xy; float R = i.d3.z;
                float u = p.x - o.x;
                if (abs(u) > R * 1.05) return 0;
                float colW = 0.014;
                float k = floor(u / colW);
                float best = 0;
                for (int j = -1; j <= 1; j++)
                {
                    float kk = k + j;
                    float h = hash1(kk * 7.13 + seed);
                    if (h < 0.3) continue;                                    // not every column runs
                    float uc = (kk + 0.5) * colW + (hash1(kk * 3.1 + seed * 2) - 0.5) * colW * 0.6;
                    if (abs(uc) > R * 0.97) continue;
                    float top = o.y + sqrt(max(R * R - uc * uc, 0)) - 0.004;  // where the rim is at that column (z down)
                    float len = (0.06 + 0.22 * hash1(kk * 1.7 + seed * 3)) * grow * i.data.w;
                    float v = p.y - top;
                    if (v < 0 || v > len + 0.01) continue;
                    float wob = (vnoise(v * 18 + kk * 5 + seed) - 0.5) * 0.009 + (vnoise(v * 60 + kk) - 0.5) * 0.002;
                    float w0 = (0.0025 + 0.004 * hash1(kk * 9.7 + seed)) * lerp(1.4, 0.55, saturate(v / max(len, 0.01)));
                    float tip = saturate((len - v) / 0.008);
                    float drop = saturate(1 - length(float2(u - uc - wob, (v - len) * 0.8)) / (w0 * 1.6)) * step(len - 0.006, v);  // a bead at the end
                    float c = saturate((w0 - abs(u - uc - wob)) / 0.0012) * tip;
                    c = max(c, saturate(drop * 3));
                    if (c > best) { best = c; thick = lerp(0.6, 0.25, saturate(v / max(len, 0.01))); }
                }
                return best;
            }

            fo frag(v2f i)
            {
                Surf sf = surface(i);
                float seed = i.data.y;
                float2 p = sf.l.xz;
                float now = _BloodFlowTime;
                float age = max(now - i.data.z, 0);
                float dry = saturate(age / BFDryTime(_DryTime));
                bfAge01 = dry; dry *= 1 - _BloodFlowNoDry;   // 1.2.57
                float grow = 1 - pow(1 - saturate(age / max(_RunTime, 0.1)), 2);

                // the torn line wanders off the cut's circle (big and small tears)
                float2 wp = p + (float2(vnoise2(p * 32 + seed), vnoise2(p * 32 + seed + 5.1)) - 0.5) * 0.012
                              + (float2(vnoise2(p * 110 + seed * 1.3), vnoise2(p * 110 + seed * 2.7)) - 0.5) * 0.004;
                float d = edgeDist(wp, i);
                float depth = abs(sf.l.y);
                // inside the hole only the cut walls right at the skin take paint: deeper is the ribs / organs (their own look)
                if (d < 0 && (depth > 0.018 || d < -0.014 * max(_Edge, 1))) clip(-1);

                float3 col = 0; float cov = 0; float gloss = 0.5;
                float2 q = p / 0.03;
                float fib = vnoise2(p * 300 + seed) * 0.6 + vnoise2(p * 900 + seed) * 0.4;
                float clot = saturate((vnoise2(q * 2.5 + seed) * 0.7 + vnoise2(q * 7 + seed * 2) * 0.3 - 0.45) * 3);

                // 1: soaked cloth round it, ragged outer edge, darker and wetter towards the tear
                float soakW = _Soak * (0.6 + 0.8 * vnoise2(q * 0.9 + seed * 4)) * (0.7 + 0.6 * saturate(i.d3.z / 0.12));
                float soak = saturate((soakW - d) / 0.012 + (fib - 0.5) * 0.8);
                float wet = saturate(1 - d / max(soakW, 0.01));
                if (soak > 0)
                {
                    col = lerp(_Fresh.rgb, _Dark.rgb, wet * 0.8 + clot * 0.2);
                    cov = soak * lerp(0.75, 1, wet);
                    gloss = lerp(0.4, 0.85, wet);
                }
                // 2: the runs below it
                float rt;
                float rc = runs(p, i, seed, grow, rt);
                if (rc > 0)
                {
                    float3 rcol = lerp(_Fresh.rgb * 1.15, _Dark.rgb, rt);
                    col = lerp(col, rcol, rc * (cov > 0 ? 0.6 : 1));
                    cov = max(cov, rc * 0.95);
                    gloss = lerp(gloss, 0.92, rc);
                }
                // 3: torn raw skin, smeared, a broken fat line, then wet dark flesh at the cut, a little way in
                // 1.0.29 (user: the cut's edge did not show, it read as a blood pool): bands x _Edge wide, the skin less smeared
                float E = max(_Edge, 0.25);
                // 1.0.56 (user: the edge read as a clean whitish ring): darker bruised skin, a ragged band (finer noise), more blood over it,
                // the fat only in broken bits
                float skinW = (0.011 + 0.008 * vnoise2(q * 3 + seed * 6) + 0.007 * (vnoise2(q * 9 + seed * 4) - 0.5)) * E;
                if (d < skinW)
                {
                    float sm = saturate((vnoise2(q * 4 + seed * 3) - 0.3) * 2.2);
                    float3 skin = _Skin.rgb * (0.75 + 0.35 * vnoise2(q * 11 + seed));
                    skin = lerp(skin, _Fresh.rgb * 1.5, max(sm * 0.7, clot * 0.5));
                    float a = saturate((skinW - d) / (0.003 * E) + (fib - 0.5) * 1.2);
                    col = lerp(col, skin, a); cov = max(cov, a);
                    gloss = lerp(gloss, lerp(0.3, 0.75, sm), a);

                    float fatAt = (0.0045 + 0.002 * vnoise2(q * 5 + seed * 8)) * E;
                    float fat = saturate((0.0018 * E - abs(d - fatAt)) / (0.0008 * E)) * saturate((vnoise2(q * 6 + seed * 9) - 0.45) * 4);
                    col = lerp(col, _Fat.rgb * (0.85 + 0.3 * fib), fat * 0.55);
                    gloss = lerp(gloss, 0.7, fat);

                    float raw = saturate((0.0035 * E - d) / (0.0015 * E));
                    float3 flesh = lerp(_Raw.rgb * (0.75 + 0.5 * fib), _Dark.rgb * 1.2, saturate(-d / (0.012 * E)) * 0.6 + clot * 0.25);
                    col = lerp(col, flesh, raw);
                    gloss = lerp(gloss, 0.9, raw);
                    cov = max(cov, raw);
                }
                if (cov < 0.003) clip(-1);
                col = lerp(col, _Dry.rgb * 1.25, dry * 0.6 * saturate(d / 0.004 + 1)); col = BFLighten(col);
                gloss = lerp(gloss, 0.45, dry);
                col *= _Brightness;

                fo o;
                o.g0 = half4(saturate(col), cov);
                o.g1 = half4((0.045).xxx, cov * sqrt(gloss));
                o.g2 = half4(sf.n * 0.5 + 0.5, cov);
                float code = i.data.x;
                float3 lightAmb;
                if (code >= 1)
                {
                    float x = round(code - 1);
                    float3 e = float3(fmod(x, 256), fmod(floor(x / 256 + 0.001), 256), floor(x / 65536 + 0.001)) / 255;
                    lightAmb = e * e * 4;
                }
                else lightAmb = 0.35.xxx;
                o.g3 = half4(lightAmb * col, cov);
                return o;
            }
            ENDCG
        }
    }
    Fallback Off
}
