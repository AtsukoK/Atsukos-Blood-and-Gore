// Blood & Gore 1.0.27: the painted torn edge round a cut-mode opening (Gore's real holes in the torso), and the blood round it.
// From the cut outward: wet dark flesh, a broken yellow fat line, torn raw skin, blood soaked into the cloth (ragged), and runs of
// blood that flow down from the opening over the first seconds. Openings near each other share one edge (union of their circles).
// Only paints near skin level (|l.y| small inside the hole), so the ribs / organs deeper inside are never painted.
//   axes: up = the opening's outward normal, along = down (gravity when it opened, kept on the bone)
//   tangent = x ambient code, y seed, z time it opened, w run length scale
//   uv3 = own opening x, z, R (local m), w how far the opening is turned from the box (1.2.91.18: the box follows the way the blood runs)
//   uv4 = neighbour 1 x, z, R, neighbour 2 x   uv5 = neighbour 2 z, R, z when the running streaks began (-1 = none), w = older streaks
//   (0 none; 1 + turn 0..255 + how far they came 0..0.98), made negative (-1 - it) when a shader hole is drawn here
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
            sampler2D _RimTex, _RimFlesh, _RimPhotoTex; float _RimPhoto, _RimPhotoBig;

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
                float2 o = 0; float R = i.d3.z;                          // 1.2.91.18: p = from the opening's middle, +y the way they run
                float u = p.x;
                if (abs(u) > R * 1.05) return 0;
                if (p.y < -0.004 || p.y > R + 0.28 * grow * i.data.w + 0.01) return 0;   // 1.2.91.28: above the rim or past the longest one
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

                // 1.2.91.18: from the opening's middle: pf as it sits on the body (the rim never turns), pr the way the blood runs now
                float2 pr = p - i.d3.xy, pf = bfTurn(pr, i.d3.w);
                // the torn line wanders off the cut's circle (big and small tears)
                // 1.2.91.26 (VR up close): where nothing can be drawn (outside the box, facing away, past the soak and the rim and beside the
                // runs) the costly parts are skipped; the noise below moves the point 1.2 cm at most
                float far = max(_Soak * 1.82 + 0.02, 0.06 * max(_Edge, 0.25) / 1.3);
                float slack = i.d5.w < -0.5 ? max(0.03, i.d3.z * 0.45) : 0;
                bool runHere = i.d5.w > 0.5 || i.d5.w < -1.5 || (abs(pr.x) <= i.d3.z * 1.05 && pr.y > -0.02 && pr.y < i.d3.z + 0.28 * i.data.w + 0.03);
                bool act = bfLive(sf, i) && (runHere || edgeDist(p, i) - 0.012 - slack < far);
                float d = edgeDist(p, i), dc = d, left = 0, depth = 0, oldCode = 0;   // the plain circle where skipped: the picture's mips next to it stay right
                [branch] if (act)
                {
                float2 wp = p + (float2(vnoise2(pf * 32 + seed), vnoise2(pf * 32 + seed + 5.1)) - 0.5) * 0.012
                              + (float2(vnoise2(pf * 110 + seed * 1.3), vnoise2(pf * 110 + seed * 2.7)) - 0.5) * 0.004;
                d = edgeDist(wp, i);
                depth = abs(sf.l.y);
                bool drawn = i.d5.w < -0.5;
                oldCode = drawn ? -1 - i.d5.w : i.d5.w;
                // the real edge of a shader hole instead of the circle: the rim sits on the cloth's torn edge, and cloth left standing
                // inside the circle is torn flesh, not clean cloth. Past the opening the circle counts again (other holes have their own)
                dc = d;
                if (drawn)
                {
                    // 1.2.91.26: past the soak and the rim d changes nothing (only the runs, which do not use it): no hole field there
                    float fd = 1;
                    [branch] if (dc - slack < far) fd = bfHoleField(sf.w, sf.n, 0.06);
                    if (fd < 0.9) d = max(fd, dc - max(0.03, i.d3.z * 0.45));
                    if (fd > 0) { d = max(d, 0); left = saturate((0.004 - dc) / 0.008); }
                    // curved bodies: the cloth near the ring lies deeper than the middle
                    depth = max(0, depth - dot(pr, pr) * 3);
                    if (depth > 0.03) { left = 0; if (dc < -0.01) clip(-1); }   // something inside, seen past the edge
                }
                // inside the hole only the cut walls right at the skin take paint: deeper is the ribs / organs (their own look)
                if (d < 0 && (depth > 0.018 || d < -0.014 * max(_Edge, 1))) clip(-1);
                }
                // the rim picture's place, outside the branches (its mips need the neighbour pixels)
                float E = max(_Edge, 0.25);
                float W = min(0.045 * E / 1.3, max(i.d3.z, 0.01) * 3.2);   // rim width (m) past the cut
                float ang = atan2(pf.y, pf.x) / 6.2831853;
                float h1 = hash1(seed * 3.7 + 1.3), h2 = hash1(seed * 5.1 + 2.9), h3 = hash1(seed * 7.9 + 0.7);
                ang = (h2 > 0.5 ? -ang : ang) + h1;
                float k = 1 + floor(h3 * 3);                                // 1-3 wobbles round the turn (keeps it seamless)
                ang += 0.05 * sin(6.2831853 * (ang * k + h3));
                float rr = d / W * (1 + 0.18 * (vnoise(ang * 9 + seed) - 0.5));
                // burst look: the flaps pushed out from the hole (the picture read nearer the hole, so it lies further out)
                float lift = _RimBurst * (1 - saturate(rr));
                // 1.2.91.20: squeezed, not shifted: the shift read the empty inside of the picture next to the cut (a bare grey band there)
                rr = rr > 0 ? lerp(rr, rr * rr, 0.35 * _RimBurst * saturate(1 - rr)) : rr;
                float2 ruv = float2(ang, 0.1235 + rr * 0.877);
                float2 gx = ddx(ruv), gy = ddy(ruv);
                gx.x -= round(gx.x); gy.x -= round(gy.x);                   // the turn's seam: no jump in the slopes there
                float2 fuv = pf / 0.11 + seed * 0.37, fgx = ddx(fuv), fgy = ddy(fuv);
                // 1.2.91.43 (user picture of 16 holes): photo rims, one strip per opening, its own turn / mirror / wobble as above.
                // Big openings (over 9 cm) take a spiky one (the torn star row) 4 times in 10
                float h4 = hash1(seed * 11.3 + 4.1), h5 = hash1(seed * 13.7 + 6.3);
                float strip = _RimPhotoBig < 0.5 ? floor(h4 * 15.999) : (i.d3.z > 0.09 && h5 < 0.4) ? 12 + floor(h4 * 3.999) : floor(h4 * 11.999);   // 1.2.91.44: sheets without a big row use all 16
                float2 puv = float2(ang, (strip * 64 + 2 + saturate(rr) * 59) / 1024);
                float2 pgx = float2(gx.x, gx.y / 0.877 * 59 / 1024), pgy = float2(gy.x, gy.y / 0.877 * 59 / 1024);

                float3 col = 0; float cov = 0; float gloss = 0.5;
                float2 bendG = 0;                                              // 1.2.91.16 burst look: normal bend (m per m along right / along)
                [branch] if (act)
                {
                float2 q = pf / 0.03;
                float fib = vnoise2(pf * 300 + seed) * 0.6 + vnoise2(pf * 900 + seed) * 0.4;
                float clot = saturate((vnoise2(q * 2.5 + seed) * 0.7 + vnoise2(q * 7 + seed * 2) * 0.3 - 0.45) * 3);

                // 1: soaked cloth round it, ragged outer edge, darker and wetter towards the tear
                float soakW = _Soak * (0.6 + 0.8 * vnoise2(q * 0.9 + seed * 4)) * (0.7 + 0.6 * saturate(i.d3.z / 0.12));
                float soak = saturate((soakW - d) / 0.012 + (fib - 0.5) * 0.8);
                float wet = saturate(1 - d / max(soakW, 0.01));
                if (soak > 0)
                {
                    col = lerp(_RunFresh.rgb, _RunDark.rgb, wet * 0.8 + clot * 0.2) * _SoakDim;
                    cov = soak * lerp(0.75, 1, wet);
                    gloss = lerp(0.4, 0.85, wet);
                }
                // 2: the runs below it
                float rt;
                float now2 = i.d5.z < 0 ? 0 : max(now - i.d5.z, 0);
                float growR = 1 - pow(1 - saturate(now2 / max(_RunTime, 0.1)), 2);
                float rc = runs(pr, i, seed, growR, rt);
                if (oldCode > 0.5)                                             // older streaks that ran another way before the body fell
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
                // 3: torn raw skin, smeared, a broken fat line, then wet dark flesh at the cut, a little way in
                // 1.0.29 (user: the cut's edge did not show, it read as a blood pool): bands x _Edge wide, the skin less smeared
                // 1.0.56 (user: the edge read as a clean whitish ring): darker bruised skin, a ragged band (finer noise), more blood over it,
                // the fat only in broken bits
                if (_RimOn > 0.5)
                {
                    // 1.2.91.28: past the rim picture and its shadow nothing of this shows: no picture reads there
                    [branch] if (ruv.y < 1.03 + 0.07 * _RimBurst || left > 0 || d < 0)
                    {
                    // 1.2.91.16 (user picture): a torn rim of flesh flaps round the hole - star tears, flaps folded in, frayed strands, blood
                    // in the tears. Its shape and shading come from Textures/RimTorn.png (unwrapped round its hole: x = turn, y = radius),
                    // its colour from the flesh picture of the flesh look. Each opening turns it, mirrors it and wobbles it its own way.
                    float2 o = pf;
                    [branch] if (_RimPhoto > 0.5)
                    {
                        // 1.2.91.43: the photo rim keeps its own colours (meat, fat, bruised skin); only a little per-hit tone, the cut wet
                        float4 ph = rr < 1.02 ? tex2Dgrad(_RimPhotoTex, puv, pgx, pgy) : 0;
                        float tone = lerp(0.8, 1.15, hash1(seed * 17.1 + 2.2));
                        float3 pcol = ph.rgb * 1.1 * tone;
                        float praw = saturate(-d / (0.004 * E));
                        pcol = lerp(pcol, lerp(ph.rgb * 0.6, _RunDark.rgb * 1.1, 0.35 + clot * 0.25), praw);
                        float pa = max(max(ph.a, praw), left);
                        pa = max(pa, saturate((0.12 - rr) * 8));                       // flesh right up to the cut
                        if (left > 0) pcol = lerp(pcol, ph.rgb * 0.6, left * (1 - ph.a));
                        pcol *= _RimBright;
                        col = lerp(col, pcol, pa); cov = max(cov, pa);
                        gloss = lerp(gloss, lerp(0.55, 0.92, saturate(max(ph.r, ph.g) * 1.4)), pa);
                    }
                    else
                    {
                    float4 rim = (ruv.y > 0 && ruv.y < 1) ? tex2Dgrad(_RimTex, ruv, gx, gy) : 0;
                    float3 fl = tex2Dgrad(_RimFlesh, fuv, fgx, fgy).rgb;
                    // 1.2.91.17 (user: the fat bits looked wrong on the rim): the picture's fat (orange / rust, green high against red)
                    // turned to muscle red here; the layered wounds keep their fat
                    float fatK = saturate((fl.g / max(fl.r, 1e-3) - 0.16) / 0.14);
                    fl = lerp(fl, float3(fl.r, fl.r * 0.04, fl.r * 0.035) * 0.6, fatK) * _MuscleBoost.rgb;
                    fl.gb = min(fl.gb, fl.r * float2(0.07, 0.06));                // 1.2.91.20: no orange left
                    // 1.2.91.19 (user: the rim too dark): lit more, its blood in the colour of the running blood (it kept the old dark one, so the
                    // soaked cloth round it was brighter than the torn edge), fresh red flesh at the cut
                    float3 rcol = fl * 1.3 * rim.r;
                    float3 bl = lerp(_RunDark.rgb, _RunFresh.rgb * 1.1, rim.b);
                    rcol = lerp(rcol, bl, rim.g);
                    // at the cut itself (and the walls just in) wet dark flesh, as before
                    float raw = saturate(-d / (0.004 * E));
                    rcol = lerp(rcol, lerp(fl * 0.75, _RunDark.rgb * 1.1, 0.35 + clot * 0.25), raw);
                    float a = max(max(rim.a, raw), left);
                    a = max(a, saturate((0.4 - d / W) * 5));                       // 1.2.91.20: flesh right up to the cut (bare cloth showed in gaps of the picture)
                    if (left > 0) rcol = lerp(rcol, lerp(fl * 0.75, _RunDark.rgb * 1.1, 0.2 + clot * 0.4), left * (1 - rim.a));   // 1.2.91.18 cloth left inside
                    if (_RimBurst > 0.001)
                    {
                        // the flaps stand up at the cut and peel outward: the surface leans out (normal tipped away from the hole),
                        // ridges and folds from the picture's shading, a shadow on the cloth under the flap tips, lit lips at the cut
                        float2 dir = o / max(length(o), 1e-4), tng = float2(-dir.y, dir.x);
                        float sA = tex2Dgrad(_RimTex, ruv + float2(0.0015, 0), gx, gy).r - tex2Dgrad(_RimTex, ruv - float2(0.0015, 0), gx, gy).r;
                        float sR = tex2Dgrad(_RimTex, ruv + float2(0, 0.006), gx, gy).r - tex2Dgrad(_RimTex, ruv - float2(0, 0.006), gx, gy).r;
                        bendG = (dir * (0.6 * lift) + (tng * sA * 2.0 - dir * sR * 1.0) * _RimBurst) * rim.a;   // 1.2.91.20: leans less (the far side turned black)
                        float under = tex2Dgrad(_RimTex, ruv - float2(0, 0.07 * _RimBurst), gx, gy).a;
                        bendG = bfTurn(bendG, -i.d3.w);                            // back to the box's axes
                        float shadow = saturate(under - rim.a) * _RimBurst;
                        col *= 1 - 0.4 * shadow; cov = max(cov, shadow * 0.6);
                        rcol *= lerp(1, 0.7 + 0.6 * rim.r, lift * rim.a);         // lit tops, dark folds
                    }
                    // 1.2.91.20 (user: black looking parts): the deepest folds are deep blood red, never black (the game's contrast crushed
                    // them); kept out of the dark flesh look's dimming
                    float3 low = _RunFresh.rgb * lerp(0.75, 1.1, rim.r) / max(_FleshTint.rgb, 0.3);
                    rcol += low * saturate(1 - rcol.r / 0.28);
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
