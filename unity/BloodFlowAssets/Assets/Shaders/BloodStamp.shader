// Blood Flow 0.14.6: a splat picture from the sheets, drawn by this mod's own decal shader (was the game's drip decal, 0.14.0-0.14.5)
// so it can SPREAD like a liquid: the blood runs out from where it hit over its first ~0.1 s (thick parts first, thin spines and the
// loose satellite drops last), lands wet and glossy and dries like the other splats (thin edges first).
// See BloodCommon.cginc for the decal box layout.
//   axes: up = surface normal, along = the way the blood went (the picture's tail, +v)
//   tangent = x time it landed, y seconds to spread (0 = at once), z seed, w half size (m)
//   uv3 = x cell (0-63, 8 x 8, rows from the bottom), y atlas (0 = StampAtlas: alpha = blood, hardened; 1 = ImpactAtlas: raw
//         thickness; 2 = DripAtlas: 4 x 4 wall splats with painted drips, r thickness, g when that part shows), z where in the cell
//         it hit (v; 0.5 = the middle, 0.22 = the heavy end of an angled impact), w (drips) seconds the drips take to run down
// 0.14.23: atlas 2, wall splats with their drips painted in (sheet9): the splash spreads in as the others, then the drips show top
//          to bottom over d3.w seconds (g = 0 at the body, 1 at a drip's tip), quick at first and slowing down as they run out
Shader "Atsuko/BloodFlow/Stamp"
{
    Properties
    {
        _Fresh ("Fresh colour (thin)", Color) = (0.3, 0.013, 0.009, 1)
        _Dark ("Fresh colour (thick)", Color) = (0.17, 0.007, 0.005, 1)
        _Dry ("Dried colour", Color) = (0.07, 0.013, 0.01, 1)
        _Ambient ("Ambient kept under blood", Color) = (0.6, 0.06, 0.045, 1)
        _Brightness ("Brightness", Float) = 1
        _DryTime ("Seconds to dry", Float) = 120
        _StampAtlas ("Splat sheets (alpha)", 2D) = "black" {}
        _ImpactAtlas ("Impact splats (thickness)", 2D) = "black" {}
        _DripAtlas ("Wall drips (r thickness, g reveal)", 2D) = "black" {}
        _BootAtlas ("Boot prints (1.2.91.18: 8 x 2 cells, toe up, right foot)", 2D) = "black" {}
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

            sampler2D _StampAtlas, _ImpactAtlas, _DripAtlas, _BootAtlas;

            float blood(float2 auv, float2 dx, float2 dy, float atlas)
            {
                return atlas > 2.5 ? tex2Dgrad(_BootAtlas, auv, dx, dy).r : atlas > 1.5 ? tex2Dgrad(_DripAtlas, auv, dx, dy).r : atlas > 0.5 ? tex2Dgrad(_ImpactAtlas, auv, dx, dy).r : tex2Dgrad(_StampAtlas, auv, dx, dy).a;
            }

            fo frag(v2f i)
            {
                if (_BloodFlowDebug > 0.5 && _BloodFlowDebug < 1.5) { fo d; d.g0 = half4(1, 0, 1, 1); d.g1 = 0; d.g2 = half4(0.5, 0.5, 0.5, 0); d.g3 = 1; return d; }
                Surf sf = surfacePos(i);   // 1.2.83: the normal only where there is blood (below)
                float landed = i.data.x, spread = i.data.y, seed = i.data.z;
                float cell = i.d3.x, atlas = i.d3.y, hitV = i.d3.z;
                float2 uv = float2(sf.l.x / (2 * i.size.x), sf.l.z / (2 * i.size.z)) + 0.5;
                uv = lerp(i.d4.xy, 1 - i.d4.zw, uv);   // 1.2.83 tight box: d4 = its margins in the cell (0 = the whole cell)
                // 0.14.26: every atlas 8 x 8 cells (drips: 48 used = sheet9 + sheet10 walls, sheet11-13 floors; was 8 x 4 in 0.14.24-25)
                float2 grid = atlas > 2.5 ? float2(8, 2) : float2(8, 8);   // 1.2.91.18: 3 = boot prints
                float2 c = float2(fmod(cell, grid.x), floor(cell / grid.x));
                float2 raw = (c + uv) / grid;
                float2 dx = ddx(raw), dy = ddy(raw);
                float2 auv = (c + clamp(uv, 0.003, 0.997)) / grid;
                float b = blood(auv, dx, dy, atlas);
                float cov, thick;
                if (atlas > 0.5) { cov = smoothstep(0.08, 0.26, b); thick = saturate((b - 0.15) / 0.75); }
                else { cov = b; thick = b; }
                if (atlas > 1.5 && i.d3.w > 0.001)     // 0.14.25: d3.w 0 = a floor impact from the same atlas (cells 24-31): no drips
                {
                    // the drips: shown top to bottom once the splash has mostly spread; moves in small fits, slows as it runs out
                    float g = tex2Dgrad(_DripAtlas, auv, dx, dy).g;
                    float dur = max(i.d3.w, 0.05);
                    float t = saturate((_BloodFlowTime - landed - spread * 0.7) / dur);
                    float fit = t + 0.05 * sin(t * 16 + seed * 3) * (1 - t);
                    float run = 1 - (1 - saturate(fit)) * (1 - saturate(fit));
                    cov *= saturate((run * 1.03 - g) / 0.025);
                }
                // spreading: a front runs out from the hit point; thick blood is reached sooner (it is where the drop's body went),
                // the thin spines and loose drops last; a little noise so the edge is not a perfect circle
                float age = _BloodFlowTime - landed;
                if (spread > 0.001 && age < spread * 1.5)
                {
                    float k = saturate(age / spread);
                    float far = atlas > 1.5 ? (i.d3.w > 0.001 ? 0.45 : 0.85) : hitV < 0.4 ? 0.82 : 0.6;   // drips: only the splash spreads, the drips run after
                    float front = (1 - (1 - k) * (1 - k) * (1 - k)) * far * 1.08;
                    float rho = length(uv - float2(0.5, hitV)) * (1.15 - 0.4 * thick);
                    rho += (vnoise2(uv * 23 + seed) - 0.5) * 0.05;
                    cov *= saturate((front - rho) / 0.035);
                    thick = lerp(thick, 1, (1 - k) * 0.4);      // still moving: wetter, fuller
                }
                clip(cov - 0.01);
                bfNormal(sf, i);
                cov *= sf.facing;
                clip(cov - 0.01);
                // the bump: from the blood's own thickness (a rim where it ends, ridges where thin and thick meet)
                float e = atlas > 1.5 ? 1.0 / 2048.0 : 1.0 / 2048.0;
                // 1.2.83: one-sided (2 reads, was 4 centred), x2 for the same slope; half a texel of a 4096 sheet off, not visible
                float bx = (blood(auv + float2(e, 0), dx, dy, atlas) - b) * 2;
                float bz = (blood(auv + float2(0, e), dx, dy, atlas) - b) * 2;
                float2 grad = -float2(bx, bz) * 3.0;
                float gl = length(grad); if (gl > 1.5) grad *= 1.5 / gl;
                float dry = saturate(age / BFDryTime(_DryTime) * lerp(2.0, 0.8, thick));
                bfAge01 = dry; dry *= 1 - _BloodFlowNoDry;   // 1.2.57
                float bump = (0.25 + 0.3 * (1 - thick)) * (1 - 0.6 * dry);
                return bloodOut(i, sf, cov, thick, grad, bump, dry);
            }
            ENDCG
        }
    }
    Fallback Off
}
