Shader "Atsuko/BloodFlow/CutEdge"
{
    Properties
    {
        _Fresh ("Fresh blood", Color) = (0.11, 0.005, 0.003, 1)
        _Dark ("Thick blood", Color) = (0.06, 0.002, 0.0015, 1)
        _Dry ("Dried colour", Color) = (0.03, 0.007, 0.005, 1)
        _RunFresh ("Running blood, thin (1.2.91.18)", Color) = (0.11, 0.005, 0.003, 1)
        _RunDark ("Running blood, thick", Color) = (0.06, 0.002, 0.0015, 1)
        _SoakDim ("Soaked cloth against the running blood (1 = the same)", Float) = 1
        _Skin ("Torn skin", Color) = (0.36, 0.15, 0.12, 1)
        _Fat ("Fat", Color) = (0.50, 0.36, 0.16, 1)
        _Raw ("Raw flesh", Color) = (0.42, 0.045, 0.035, 1)
        _Edge ("Edge band width scale (1.0.29)", Float) = 1.3
        _Brightness ("Brightness", Float) = 1
        _DryTime ("Seconds to dry", Float) = 240
        _Soak ("Soak width (m)", Float) = 0.035
        _RunTime ("Seconds the runs flow", Float) = 7
        _RimOn ("Torn rim picture on (1.2.91.16)", Float) = 0
        _RimTex ("Torn rim, unwrapped round its hole (r shade, g blood, b wet shine, a cover)", 2D) = "black" {}
        _RimFlesh ("Flesh picture for the rim", 2D) = "grey" {}
        _MuscleBoost ("Flesh picture gain (rgb)", Vector) = (1, 1, 1, 0)
        _FleshTint ("Flesh look tint (rgb)", Vector) = (1, 1, 1, 0)
        _RimBright ("Torn rim brightness (1.2.91.19)", Float) = 1
        _RimBurst ("Torn rim burst outward look (0 off .. 1)", Float) = 0
        _RimPhoto ("Photo rims instead of the rim picture (1.2.91.43)", Float) = 0
        _SmallLook ("Small holes: tight dark look (5.4.41)", Float) = 1
        _RimPhotoBig ("Photo rims: strips 12-15 only for big openings (1.2.91.44)", Float) = 1
        _RimPhotoTex ("Photo rims: 16 strips of 64 rows (0-11 normal, 12-15 spiky), x = turn, y = edge .. out; rgb colour, a cover", 2D) = "black" {}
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
            half4 _Skin, _Fat, _Raw, _RunFresh, _RunDark; float _SoakDim;
            float _Soak, _RunTime, _Edge;
            float _RimOn, _RimBurst, _RimBright; float4 _MuscleBoost, _FleshTint;
            sampler2D _RimTex, _RimFlesh, _RimPhotoTex; float _RimPhoto, _RimPhotoBig, _SmallLook;

            float edgeDist(float2 p, v2f i)
            {
                float d = length(p - i.d3.xy) - i.d3.z;
                if (i.d4.z > 0) d = min(d, length(p - i.d4.xy) - i.d4.z);
                if (i.d5.y > 0) d = min(d, length(p - float2(i.d4.w, i.d5.x)) - i.d5.y);
                return d;
            }

            float runs(float2 p, v2f i, float seed, float grow, out float thick)
            {
                thick = 0;
                float2 o = 0; float R = i.d3.z;
                float u = p.x;
                if (abs(u) > R * 1.05) return 0;
                if (p.y < -0.004 || p.y > R + 0.28 * grow * i.data.w + 0.01) return 0;
                float colW = 0.014;
                float k = floor(u / colW);
                float best = 0;
                for (int j = -1; j <= 1; j++)
                {
                    float kk = k + j;
                    float h = hash1(kk * 7.13 + seed);
                    if (h < 0.3) continue;
                    float uc = (kk + 0.5) * colW + (hash1(kk * 3.1 + seed * 2) - 0.5) * colW * 0.6;
                    if (abs(uc) > R * 0.97) continue;
                    float top = o.y + sqrt(max(R * R - uc * uc, 0)) - 0.004;
                    float len = (0.06 + 0.22 * hash1(kk * 1.7 + seed * 3)) * grow * i.data.w;
                    float v = p.y - top;
                    if (v < 0 || v > len + 0.01) continue;
                    float wob = (vnoise(v * 18 + kk * 5 + seed) - 0.5) * 0.009 + (vnoise(v * 60 + kk) - 0.5) * 0.002;
                    float w0 = (0.0025 + 0.004 * hash1(kk * 9.7 + seed)) * lerp(1.4, 0.55, saturate(v / max(len, 0.01)));
                    float tip = saturate((len - v) / 0.008);
                    float drop = saturate(1 - length(float2(u - uc - wob, (v - len) * 0.8)) / (w0 * 1.6)) * step(len - 0.006, v);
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
                bfAge01 = dry; dry *= 1 - _BloodFlowNoDry;
                float grow = 1 - pow(1 - saturate(age / max(_RunTime, 0.1)), 2);

                float2 pr = p - i.d3.xy, pf = bfTurn(pr, i.d3.w);
                float far = max(_Soak * 1.82 + 0.02, 0.06 * max(_Edge, 0.25) / 1.3);
                float slack = i.d5.w < -0.5 ? max(0.03, i.d3.z * 0.45) : 0;
                bool runHere = i.d5.w > 0.5 || i.d5.w < -1.5 || (abs(pr.x) <= i.d3.z * 1.05 && pr.y > -0.02 && pr.y < i.d3.z + 0.28 * i.data.w + 0.03);
                bool act = bfLive(sf, i) && (runHere || edgeDist(p, i) - 0.012 - slack < far);
                float d = edgeDist(p, i), dc = d, left = 0, depth = 0, oldCode = 0;
                [branch] if (act)
                {
                float2 wp = p + (float2(vnoise2(pf * 32 + seed), vnoise2(pf * 32 + seed + 5.1)) - 0.5) * 0.012
                              + (float2(vnoise2(pf * 110 + seed * 1.3), vnoise2(pf * 110 + seed * 2.7)) - 0.5) * 0.004;
                d = edgeDist(wp, i);
                depth = abs(sf.l.y);
                bool drawn = i.d5.w < -0.5;
                oldCode = drawn ? -1 - i.d5.w : i.d5.w;
                dc = d;
                if (drawn)
                {
                    float fd = 1;
                    [branch] if (dc - slack < far) fd = bfHoleField(sf.w, sf.n, 0.06);
                    if (fd < 0.9) d = max(fd, dc - max(0.03, i.d3.z * 0.45));
                    if (fd > 0) { d = max(d, 0); left = saturate((0.004 - dc) / 0.008); }
                    depth = max(0, depth - dot(pr, pr) * 3);
                    if (depth > 0.03) { left = 0; if (dc < -0.01) clip(-1); }
                }
                if (d < 0 && (depth > 0.018 || d < -0.014 * max(_Edge, 1))) clip(-1);
                }
                float E = max(_Edge, 0.25);
                float W = min(0.045 * E / 1.3, max(i.d3.z, 0.01) * 3.2);
                float smallK = _SmallLook * (1 - smoothstep(0.022, 0.045, i.d3.z));
                W = lerp(W, max(i.d3.z, 0.006) * 1.1, smallK);
                float ang = atan2(pf.y, pf.x) / 6.2831853;
                float h1 = hash1(seed * 3.7 + 1.3), h2 = hash1(seed * 5.1 + 2.9), h3 = hash1(seed * 7.9 + 0.7);
                ang = (h2 > 0.5 ? -ang : ang) + h1;
                float k = 1 + floor(h3 * 3);
                ang += 0.05 * sin(6.2831853 * (ang * k + h3));
                float rr = d / W * (1 + 0.18 * (vnoise(ang * 9 + seed) - 0.5));
                float lift = _RimBurst * (1 - saturate(rr));
                rr = rr > 0 ? lerp(rr, rr * rr, 0.35 * _RimBurst * saturate(1 - rr)) : rr;
                float2 ruv = float2(ang, 0.1235 + rr * 0.877);
                float2 gx = ddx(ruv), gy = ddy(ruv);
                gx.x -= round(gx.x); gy.x -= round(gy.x);
                float2 fuv = pf / 0.11 + seed * 0.37, fgx = ddx(fuv), fgy = ddy(fuv);
                float h4 = hash1(seed * 11.3 + 4.1), h5 = hash1(seed * 13.7 + 6.3);
                float strip = _RimPhotoBig < 0.5 ? floor(h4 * 15.999) : (i.d3.z > 0.09 && h5 < 0.4) ? 12 + floor(h4 * 3.999) : floor(h4 * 11.999);
                float2 puv = float2(ang, (strip * 64 + 2 + saturate(rr) * 59) / 1024);
                float2 pgx = float2(gx.x, gx.y / 0.877 * 59 / 1024), pgy = float2(gy.x, gy.y / 0.877 * 59 / 1024);

                float3 col = 0; float cov = 0; float gloss = 0.5;
                float2 bendG = 0;
                [branch] if (act)
                {
                float2 q = pf / 0.03;
                float fib = vnoise2(pf * 300 + seed) * 0.6 + vnoise2(pf * 900 + seed) * 0.4;
                float clot = saturate((vnoise2(q * 2.5 + seed) * 0.7 + vnoise2(q * 7 + seed * 2) * 0.3 - 0.45) * 3);

                float soakW = _Soak * (0.6 + 0.8 * vnoise2(q * 0.9 + seed * 4)) * (0.7 + 0.6 * saturate(i.d3.z / 0.12));
                soakW *= lerp(1, 0.3, smallK);
                float soak = saturate((soakW - d) / 0.012 + (fib - 0.5) * 0.8);
                float wet = saturate(1 - d / max(soakW, 0.01));
                if (soak > 0)
                {
                    col = lerp(_RunFresh.rgb, _RunDark.rgb, wet * 0.8 + clot * 0.2) * _SoakDim;
                    cov = soak * lerp(0.75, 1, wet);
                    gloss = lerp(0.4, 0.85, wet);
                    col *= lerp(1, 0.7, smallK);
                }
                float rt;
                float now2 = i.d5.z < 0 ? 0 : max(now - i.d5.z, 0);
                float growR = 1 - pow(1 - saturate(now2 / max(_RunTime, 0.1)), 2);
                float rc = runs(pr, i, seed, growR, rt);
                if (oldCode > 0.5)
                {
                    float oi = floor(oldCode), rt2;
                    float rc2 = runs(bfTurn(pr, (oi - 1) / 255 * 6.2831853), i, seed, oldCode - oi, rt2);
                    if (rc2 > rc) { rc = rc2; rt = rt2; }
                }
                if (rc > 0)
                {
                    float3 rcol = lerp(_RunFresh.rgb * lerp(1, 1.15, saturate((0.2 - _RunFresh.r) * 20)), _RunDark.rgb, rt);
                    col = lerp(col, rcol, rc * (cov > 0 ? 0.6 : 1));
                    cov = max(cov, rc * 0.95);
                    gloss = lerp(gloss, 0.92, rc);
                }
                if (_RimOn > 0.5)
                {
                    [branch] if (ruv.y < 1.03 + 0.07 * _RimBurst || left > 0 || d < 0)
                    {
                    float2 o = pf;
                    [branch] if (_RimPhoto > 0.5)
                    {
                        float4 ph = rr < 1.02 ? tex2Dgrad(_RimPhotoTex, puv, pgx, pgy) : 0;
                        float tone = lerp(0.8, 1.15, hash1(seed * 17.1 + 2.2));
                        float3 pcol = ph.rgb * 1.1 * tone;
                        float praw = saturate(-d / (0.004 * E));
                        pcol = lerp(pcol, lerp(ph.rgb * 0.6, _RunDark.rgb * 1.1, 0.35 + clot * 0.25), praw);
                        float pa = max(max(ph.a, praw), left);
                        pa = max(pa, saturate((0.12 - rr) * 8) * (1 - 0.7 * smallK));
                        float fray = saturate((vnoise2(pf * 700 + seed * 3) * 0.7 + vnoise2(pf * 2200 + seed * 5) * 0.3 - 0.4) * 3);
                        pa = lerp(pa, pa * lerp(0.25, 1, fray), smallK * saturate(rr * 1.6));
                        pcol = lerp(pcol, pcol * float3(0.62, 0.42, 0.4), smallK);
                        pcol = lerp(pcol, _RunDark.rgb * 0.45, praw * smallK);
                        if (left > 0) pcol = lerp(pcol, ph.rgb * 0.6, left * (1 - ph.a));
                        pcol *= _RimBright;
                        col = lerp(col, pcol, pa); cov = max(cov, pa);
                        gloss = lerp(gloss, lerp(0.55, 0.92, saturate(max(ph.r, ph.g) * 1.4)), pa);
                    }
                    else
                    {
                    float4 rim = (ruv.y > 0 && ruv.y < 1) ? tex2Dgrad(_RimTex, ruv, gx, gy) : 0;
                    float3 fl = tex2Dgrad(_RimFlesh, fuv, fgx, fgy).rgb;
                    float fatK = saturate((fl.g / max(fl.r, 1e-3) - 0.16) / 0.14);
                    fl = lerp(fl, float3(fl.r, fl.r * 0.04, fl.r * 0.035) * 0.6, fatK) * _MuscleBoost.rgb;
                    fl.gb = min(fl.gb, fl.r * float2(0.07, 0.06));
                    float3 rcol = fl * 1.3 * rim.r;
                    float3 bl = lerp(_RunDark.rgb, _RunFresh.rgb * 1.1, rim.b);
                    rcol = lerp(rcol, bl, rim.g);
                    float raw = saturate(-d / (0.004 * E));
                    rcol = lerp(rcol, lerp(fl * 0.75, _RunDark.rgb * 1.1, 0.35 + clot * 0.25), raw);
                    float a = max(max(rim.a, raw), left);
                    a = max(a, saturate((0.4 - d / W) * 5) * (1 - 0.7 * smallK));
                    {
                        float fray = saturate((vnoise2(pf * 700 + seed * 3) * 0.7 + vnoise2(pf * 2200 + seed * 5) * 0.3 - 0.4) * 3);
                        a = lerp(a, a * lerp(0.25, 1, fray), smallK * saturate(d / W * 1.6));
                        rcol = lerp(rcol, rcol * float3(0.62, 0.42, 0.4), smallK);
                        rcol = lerp(rcol, _RunDark.rgb * 0.45, raw * smallK);
                    }
                    if (left > 0) rcol = lerp(rcol, lerp(fl * 0.75, _RunDark.rgb * 1.1, 0.2 + clot * 0.4), left * (1 - rim.a));
                    if (_RimBurst > 0.001)
                    {
                        float2 dir = o / max(length(o), 1e-4), tng = float2(-dir.y, dir.x);
                        float sA = tex2Dgrad(_RimTex, ruv + float2(0.0015, 0), gx, gy).r - tex2Dgrad(_RimTex, ruv - float2(0.0015, 0), gx, gy).r;
                        float sR = tex2Dgrad(_RimTex, ruv + float2(0, 0.006), gx, gy).r - tex2Dgrad(_RimTex, ruv - float2(0, 0.006), gx, gy).r;
                        bendG = (dir * (0.6 * lift) + (tng * sA * 2.0 - dir * sR * 1.0) * _RimBurst) * rim.a;
                        float under = tex2Dgrad(_RimTex, ruv - float2(0, 0.07 * _RimBurst), gx, gy).a;
                        bendG = bfTurn(bendG, -i.d3.w);
                        float shadow = saturate(under - rim.a) * _RimBurst;
                        col *= 1 - 0.4 * shadow; cov = max(cov, shadow * 0.6);
                        rcol *= lerp(1, 0.7 + 0.6 * rim.r, lift * rim.a);
                    }
                    float3 low = _RunFresh.rgb * lerp(0.75, 1.1, rim.r) / max(_FleshTint.rgb, 0.3);
                    rcol += low * saturate(1 - rcol.r / 0.28) * (1 - 0.6 * smallK);
                    rcol *= _RimBright;
                    col = lerp(col, rcol, a); cov = max(cov, a);
                    gloss = lerp(gloss, lerp(0.55, 0.92, max(rim.g, raw)), a);
                    }
                    }
                }
                else
                {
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
                    if (left > 0) { col = lerp(col, lerp(_Raw.rgb * (0.6 + 0.4 * fib), _Dark.rgb * 1.2, clot * 0.5), left); cov = max(cov, left); gloss = lerp(gloss, 0.8, left); }
                }
                }
                if (cov < 0.003) clip(-1);
                col = lerp(col, _Dry.rgb * 1.25, dry * 0.6 * saturate(d / 0.004 + 1)); col = BFLighten(col);
                gloss = lerp(gloss, 0.45, dry);
                col *= _Brightness * _FleshTint.rgb;

                fo o;
                o.g0 = half4(saturate(col), cov);
                o.g1 = half4((0.045).xxx, cov * sqrt(gloss));
                float3 bn = normalize(sf.n + i.r.xyz * bendG.x + i.f.xyz * bendG.y);
                o.g2 = half4(bn * 0.5 + 0.5, cov);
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
