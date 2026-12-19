// Blood Flow: one run of blood down a wall (see BloodCommon.cginc for the decal box layout).
//   axes: up = wall normal, along = down the wall; the box starts one width above the start point, ends one width below the end
//   tangent = x start time, y seconds to full length, z seed (negative: the drop leaves the end), w run width (m)
//   uv3 = x tan0, y k, z box shift: a run bent by the drop's speed starts off sideways and turns down: sideways = tan0 k (1 - e^(-s/k))
Shader "Atsuko/BloodFlow/Run"
{
    Properties
    {
        _Fresh ("Fresh colour (thin)", Color) = (0.3, 0.013, 0.009, 1)
        _Dark ("Fresh colour (thick)", Color) = (0.16, 0.007, 0.005, 1)
        _Dry ("Dried colour", Color) = (0.07, 0.013, 0.01, 1)
        _Ambient ("Ambient kept under blood", Color) = (0.6, 0.06, 0.045, 1)
        _Brightness ("Brightness", Float) = 1
        _DryTime ("Seconds to dry", Float) = 120
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "DisableBatching" = "True" }
        Pass
        {
            Cull Back
            ZWrite Off
            ZTest GEqual
            // 1.0.63 (user: blood showed on arms, guns and legs walking over it): only on the static world, like the game's own decals
            // (its decal shader: Stencil Ref [_StencilType] ReadMask 3 Equal; low 2 bits = AmbientHighlight.StencilType: 0 static, 1 characters, 2 hands)
            Stencil { Ref 0 ReadMask 3 Comp Equal }
            Blend 0 SrcAlpha OneMinusSrcAlpha
            Blend 1 SrcAlpha OneMinusSrcAlpha
            Blend 2 SrcAlpha OneMinusSrcAlpha
            Blend 3 DstColor Zero
            ColorMask RGB 0
            ColorMask RGBA 1
            ColorMask RGB 2
            ColorMask RGB 3

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.0
            #include "BloodCommon.cginc"

            static float gTan, gK;
            // 0.14.34 (user reference sheet of wall runs): per run, from its seed - how far it wanders, its head drop, and its style:
            // a single wandering line, a split into two strands, or a line that breaks up into a dotted trail
            static float gAmp, gFreq, gPhase, gHead, gStyle, gSplitAt, gSplitSide, gSplitEnd, gBreakAt, gGap;
            #define M_TOP 1.6   // box margin above the start / below the end, in run widths (World.PutStreak)
            float bendAt(float s) { return gTan * gK * (1 - exp(-max(s, 0) / gK)); }

            void runStyle(float seed)
            {
                float h0 = hash1(seed * 1.31), h1 = hash1(seed * 2.17), h2 = hash1(seed * 3.73), h3 = hash1(seed * 5.11), h4 = hash1(seed * 7.07);
                gAmp = lerp(0.8, 2.4, h0);                  // wander, in widths
                gFreq = lerp(2.5, 6.0, h1);                 // waves per metre
                gPhase = h2 * 40;
                gHead = lerp(0.85, 1.3, h3);               // head drop radius, in widths
                gStyle = h4 < 0.62 ? 0 : h4 < 0.84 ? 1 : 2; // 0 line, 1 split, 2 breaks into dots
                gSplitAt = lerp(0.04, 0.35, h1);
                gSplitSide = h2 < 0.5 ? -1 : 1;
                gSplitEnd = lerp(0.55, 0.95, h0);
                gBreakAt = lerp(0.25, 0.6, h3);
                gGap = lerp(0.07, 0.16, h2);
            }

            float centreAt(float s, float W, float L, float seed)
            {
                float u = saturate(s / max(L, 1e-3));
                // slow waves that grow down the run (two of them, so it never looks like a sine), small jitter on top
                float wave = (vnoise(s * gFreq + gPhase) - 0.5) * 1.4 + (vnoise(s * gFreq * 2.3 + gPhase * 1.7) - 0.5) * 0.5;
                return wave * W * gAmp * (0.15 + 0.85 * sqrt(u)) + (vnoise(s * 30 + seed * 13.1) - 0.5) * W * 0.08 + bendAt(s);
            }

            float beadAt(float x, float s, float cx, float tip, float bead)
            {
                float2 q = float2(x - cx, s - tip);
                q.y *= q.y < 0 ? 0.55 : 1.0;
                return length(q) - bead;
            }

            // signed distance (m) to the blood at (x across, s down from the start)
            float runDist(float x, float s, float W, float L, float tip, float seed, float bead)
            {
                float lenNorm = saturate(s / max(L, 1e-3));
                float c = centreAt(s, W, L, seed);
                float slope = gTan * exp(-max(s, 0) / gK);
                float halfw = 0.5 * W * lerp(0.7, 0.25, sqrt(lenNorm)) * (0.8 + 0.4 * vnoise(s * 30 + seed * 7.7)) * sqrt(1 + slope * slope);
                // a dotted trail: past the break the line is a faint thread with drops along it
                bool dotted = gStyle > 1.5 && s > gBreakAt * L;
                if (dotted) halfw *= 0.12;
                float ds = s > tip || s < 0 ? 1e3 : abs(x - c) - halfw;
                // the head: a round drop where it hit, the run hanging from it
                float dh = length(float2(x - centreAt(0, W, L, seed), s + W * gHead * 0.35)) - W * gHead * 0.6;
                ds = smin(ds, dh, W * 0.35);
                if (dotted)
                {
                    float sb = gBreakAt * L, gap = gGap * L;
                    float k = floor((s - sb) / gap + 0.5);
                    float sk = sb + k * gap;
                    if (sk > sb && sk < tip - gap * 0.3)
                    {
                        float r = W * lerp(0.32, 0.18, saturate(k / 6)) * (0.8 + 0.4 * hash1(k + seed));
                        ds = min(ds, length(float2(x - centreAt(sk, W, L, seed), s - sk)) - r);
                    }
                }
                // a split: a thinner second strand leaves the line and runs beside it, ending a little higher with its own drop
                if (gStyle > 0.5 && gStyle < 1.5)
                {
                    float s0 = gSplitAt * L, s1 = gSplitEnd * L;
                    float t2 = min(tip, s1);
                    if (s > s0 && s < t2)
                    {
                        float v = saturate((s - s0) / max(s1 - s0, 1e-3));
                        float off = gSplitSide * W * (0.9 * smoothstep(0, 0.25, v) + 0.6 * v) + (vnoise(s * gFreq * 1.7 + gPhase + 9) - 0.5) * W * 0.5;
                        float hw2 = halfw * 0.65;
                        ds = smin(ds, abs(x - (c + off)) - hw2, W * 0.2);
                    }
                    if (tip > s0 + W)
                    {
                        float v2 = saturate((t2 - s0) / max(s1 - s0, 1e-3));
                        float off2 = gSplitSide * W * (0.9 * smoothstep(0, 0.25, v2) + 0.6 * v2) + (vnoise(t2 * gFreq * 1.7 + gPhase + 9) - 0.5) * W * 0.5;
                        ds = min(ds, beadAt(x, s, centreAt(t2, W, L, seed) + off2, t2, bead * 0.75));
                    }
                }
                // the bead at the front: a small teardrop, round below, drawn out upwards into the run (a dotted run ends in a drop too)
                float db = beadAt(x, s, centreAt(tip, W, L, seed), tip, dotted && tip > gBreakAt * L ? bead * 0.8 : bead);
                return smin(ds, db, W * 0.15);
            }

            fo frag(v2f i)
            {
                if (_BloodFlowDebug > 0.5 && _BloodFlowDebug < 1.5) { fo o; o.g0 = half4(1, 0, 1, 1); o.g1 = 0; o.g2 = half4(0.5, 0.5, 0.5, 0); o.g3 = 1; return o; }
                Surf sf = surfacePos(i);   // 1.2.83: the normal only where there is blood (below)
                float start = i.data.x, dur = max(i.data.y, 0.01), seed = abs(i.data.z), W = i.data.w;
                bool falls = i.data.z < 0;
                float L = 2 * i.size.z - 2 * M_TOP * W;
                float s = sf.l.z + i.size.z - M_TOP * W;
                runStyle(seed);
                gTan = i.d3.x; gK = max(i.d3.y, 1e-3);
                float x = sf.l.x + i.d3.z;

                float t = saturate((_BloodFlowTime - start) / dur);
                // it moves in fits: quick, a pause, quick again, slowing as it runs out
                float fit = t + 0.06 * sin(t * 18 + seed * 5) * (1 - t);
                float grown = 1 - (1 - saturate(fit)) * (1 - saturate(fit));
                float tip = L * grown;
                float done = step(1, t);
                // the bead: about as wide as the run where it is, a little swollen while it moves
                float tipw = 0.5 * W * lerp(0.7, 0.25, sqrt(grown));
                float bead = lerp(max(tipw * 1.35, W * 0.28), falls ? W * 0.12 : max(tipw * 1.2, W * 0.24), done);

                float dist = runDist(x, s, W, L, tip, seed, bead);
                float aa = max(fwidth(dist), 2e-4);
                float age = max(0, _BloodFlowTime - (start + dur));
                float dry = saturate(age / BFDryTime(_DryTime));
                bfAge01 = dry; dry *= 1 - _BloodFlowNoDry;   // 1.2.57
                float cov = saturate(0.5 - dist / aa) * saturate(0.55 + 0.25 * dry + 0.45 * saturate(-dist / (W * 0.18)));
                clip(cov - 0.002);
                bfNormal(sf, i);
                cov *= sf.facing;
                clip(cov - 0.002);

                float e = 0.002;
                float thick = saturate(-dist / (W * 0.45));
                // 1.2.83: the bump is (1 - thick) x ..., nothing in the thick middle: its 4 extra run shapes only where it shows
                float dx = 0, dz = 0;
                [branch] if (thick < 0.999 && cov > 0.002)   // 1.2.91.27: not for the empty part of the box (most of it)
                {
                    dx = runDist(x + e, s, W, L, tip, seed, bead) - runDist(x - e, s, W, L, tip, seed, bead);
                    dz = runDist(x, s + e, W, L, tip, seed, bead) - runDist(x, s - e, W, L, tip, seed, bead);
                }
                float bump = (1 - thick) * 0.9 * (1 - 0.6 * dry);
                return bloodOut(i, sf, cov, thick, float2(dx, dz) / (2 * e), bump, dry);
            }
            ENDCG
        }
    }
    Fallback Off
}
