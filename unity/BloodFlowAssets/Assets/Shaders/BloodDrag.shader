// Blood & Gore 1.2.91.6: a drag mark - one piece of the smear a dead body leaves when it is dragged over the floor (Bodies.Follow ->
// Spray.DragMark -> World.PutDrag). Long faint streaks along the way it was dragged (cloth, limbs and gear pull the blood into lines),
// dense and darker where it left its pool, thinning out to a few broken lines as the blood runs out. The streaks are worked out in
// trail coordinates (z = metres along the whole trail), so they run on from one piece into the next.
// See BloodCommon.cginc for the decal box layout.
//   axes: up = floor normal, along = the way it was dragged (piece from a to b)
//   tangent = x time laid, y seed (one per trail), z wetness at a (0-1), w wetness at b
//   uv3     = x trail distance at the piece's middle (m), y strength (opacity x), z trail width (m, full), w overlap at each end (m)
Shader "Atsuko/BloodFlow/Drag"
{
    Properties
    {
        _Fresh ("Fresh colour (thin)", Color) = (0.3, 0.013, 0.009, 1)
        _Dark ("Fresh colour (thick)", Color) = (0.17, 0.007, 0.005, 1)
        _Dry ("Dried colour", Color) = (0.07, 0.013, 0.01, 1)
        _Ambient ("Ambient kept under blood", Color) = (0.6, 0.06, 0.045, 1)
        _Brightness ("Brightness", Float) = 1
        _DryTime ("Seconds to dry", Float) = 150
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "DisableBatching" = "True" }
        Pass
        {
            Cull Back
            ZWrite Off
            ZTest GEqual
            // only on the static world, like the game's own decals (see BloodStamp.shader)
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

            // the streak pattern at x across (m from the trail's middle line), zt along the trail (m)
            // fade1 / fade2: 1 = the fine lines / scratches are drawn, 0 = too small for the pixel (far away): their average instead,
            // so far trails do not flicker or go dotted
            float streaks(float x, float zt, float seed, float fade1, float fade2)
            {
                float s1 = lerp(0.5, vnoise2(float2(x * 110 + seed * 13, zt * 2.2)), fade1);   // fine lines, about 1 cm apart, changing along the way
                float s2 = lerp(0.5, vnoise2(float2(x * 300 + seed * 7, zt * 5.0)), fade2);    // very fine scratches
                float s3 = vnoise2(float2(x * 24 + seed * 3, zt * 0.6));       // broad lanes (legs, arms, folds of cloth)
                return s1 * 0.55 + s2 * 0.3 + s3 * 0.3;
            }

            fo frag(v2f i)
            {
                if (_BloodFlowDebug > 0.5 && _BloodFlowDebug < 1.5) { fo d; d.g0 = half4(1, 0, 1, 1); d.g1 = 0; d.g2 = half4(0.5, 0.5, 0.5, 0); d.g3 = 1; return d; }
                Surf sf = surfacePos(i);
                float landed = i.data.x, seed = frac(i.data.y * 0.137) * 17 + 1, wa = i.data.z, wb = i.data.w;
                float mid = i.d3.x, strength = i.d3.y, hw = max(i.d3.z * 0.5, 0.02), ov = max(i.d3.w, 0.005);
                float halfL = max(i.size.z - ov, 0.01);
                float x = sf.l.x, z = sf.l.z, zt = z + mid;
                float k = saturate((z + halfL) / (2 * halfL));
                float wet = saturate(lerp(wa, wb, k));

                // across: a ragged, wandering edge; the smear narrows as it runs dry
                float wob = (vnoise2(float2(zt * 1.3, seed + 7)) - 0.5) * hw * 0.25;
                float hwz = hw * lerp(0.75, 1.05, vnoise2(float2(zt * 3.0, seed))) * lerp(0.55, 1.0, saturate(wet * 1.5));
                float edge = saturate((hwz - abs(x + wob)) / (hw * 0.1));   // a crisper outer edge
                // the piece's ends fade out over the overlap, so the pieces join without a seam
                float ends = saturate((i.size.z - abs(z)) / (ov * 2));
                // 1.2.91.28: nothing is drawn past the smear's edge: the lines only where they can show
                bool on = edge * ends > 0 && all(abs(sf.l) <= i.size);
                // drier = only the strongest lines are left, with gaps between them
                // the lines wander a little sideways (not ruler straight)
                float xw = x;
                [branch] if (on) xw = x + (vnoise2(float2(zt * 2.2, seed + 3)) - 0.5) * 0.02 + (vnoise2(float2(x * 30 + seed, zt * 6)) - 0.5) * 0.005;   // each line its own small kinks
                float px = max(fwidth(x), fwidth(z));   // metres per pixel here
                float fade1 = saturate(2.0 - px * 110 * 4), fade2 = saturate(2.0 - px * 300 * 4);
                float str = 0;
                [branch] if (on) str = streaks(xw, zt, seed, fade1, fade2);
                float aa = max(fwidth(str) * 2.0, 0.025);
                float cov = 0;
                [branch] if (on)
                {
                // drier: the lines break into dashes and gaps
                float dash = smoothstep(0.3, 0.5, vnoise2(float2(xw * 55 + seed, zt * 3.5)) + wet * 0.35);   // lines start and stop, more so when dry
                float each = lerp(0.4, 1.0, vnoise2(float2(xw * 70 + seed * 5, zt * 0.8)));                // every line its own strength
                float gaps = smoothstep(0.2, 0.55, vnoise2(float2(x * 8 + seed, zt * 1.7)) + wet * 0.6);
                float th = lerp(0.95, 0.38, wet);
                float lines = saturate((str - th) / aa) * dash * each;   // sharp edged (was a soft x4 ramp)
                // a faint wash under the lines where it is still wet (a smear, not only scratches), blotchy
                float wash = saturate(wet * 1.3 - 0.25) * smoothstep(0.3, 0.75, vnoise2(float2(x * 6 + seed * 2, zt * 2.0)))
                           * smoothstep(0.35, 0.65, vnoise2(float2(xw * 24 + seed * 3, zt * 0.6))) * 0.25;   // streaky too, under the lanes
                cov = saturate(max(lines, wash) + lines * wash) * edge * ends * gaps;
                cov *= saturate(0.25 + 0.75 * wet) * strength;
                cov = min(cov, 0.85);
                }
                clip(cov - 0.01);
                bfNormal(sf, i);
                cov *= sf.facing;
                clip(cov - 0.01);

                float thick = saturate(cov * 0.7) * wet;
                float age = _BloodFlowTime - landed;
                float dry = saturate(age / BFDryTime(_DryTime) * lerp(2.0, 0.8, thick));
                bfAge01 = dry; dry *= 1 - _BloodFlowNoDry;
                // a faint ridge along the lines (cheap: across only)
                float e = 0.002;
                float gx = 0;
                [branch] if (cov >= 0.01) gx = (streaks(x + e, zt, seed, fade1, fade2) - streaks(x - e, zt, seed, fade1, fade2)) / (2 * e) * 0.004;
                return bloodOut(i, sf, cov, thick, float2(-gx, 0), 0.2 * (1 - dry), dry);
            }
            ENDCG
        }
    }
    Fallback Off
}
