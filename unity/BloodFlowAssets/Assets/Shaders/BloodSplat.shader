Shader "Atsuko/BloodFlow/Splat"
{
    Properties
    {
        _BFStencilRef ("Stencil ref", Float) = 0
        _BFStencilMask ("Stencil read mask", Float) = 3
        _BFStencilComp ("Stencil compare (3 equal, 8 always)", Float) = 3
        _Fresh ("Fresh colour (thin)", Color) = (0.3, 0.013, 0.009, 1)
        _Dark ("Fresh colour (thick)", Color) = (0.17, 0.007, 0.005, 1)
        _Dry ("Dried colour", Color) = (0.07, 0.013, 0.01, 1)
        _Ambient ("Ambient kept under blood", Color) = (0.6, 0.06, 0.045, 1)
        _Brightness ("Brightness", Float) = 1
        _DryTime ("Seconds to dry", Float) = 90
        _SplatAtlas ("Splat shapes (distance field, SPLAT_GRID cells square)", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "DisableBatching" = "True" }
        Pass
        {
            Cull Back
            ZWrite Off
            ZTest GEqual
            Stencil { Ref [_BFStencilRef] ReadMask [_BFStencilMask] Comp [_BFStencilComp] }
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

            #include "SplatCells.cginc"
            sampler2D _SplatAtlas;

            float cellDist(float2 uv, float cell)
            {
                if (any(uv < 0.004) || any(uv > 0.996)) return 0.25;
                float2 c = float2(fmod(cell, SPLAT_GRID), floor(cell / SPLAT_GRID));
                return (0.5 - tex2Dlod(_SplatAtlas, float4((c + uv) / SPLAT_GRID, 0, 0)).r) * 0.5;
            }

            fo frag(v2f i)
            {
                if (_BloodFlowDebug > 0.5 && _BloodFlowDebug < 1.5) { fo d; d.g0 = half4(1, 0, 1, 1); d.g1 = 0; d.g2 = half4(0.5, 0.5, 0.5, 0); d.g3 = 1; return d; }
                Surf sf = surfacePos(i);
                float landed = i.data.x, R = i.data.w;
                float cell = i.d3.x, turn = i.d3.y;
                float2 p = float2(sf.l.x / (2 * i.size.x), sf.l.z / (2 * i.size.z));
                if (i.d3.z < 0) p.x = -p.x;
                float cs = cos(turn), sn = sin(turn);
                p = float2(p.x * cs - p.y * sn, p.x * sn + p.y * cs);
                float2 uv = p + 0.5;
                float toM = 2 * i.size.x;
                float dist = cellDist(uv, cell) * toM;
                float aa = max(fwidth(dist), 2e-4);
                float thick = saturate(-dist / (R * 0.4));
                float dry = saturate((_BloodFlowTime - landed) / BFDryTime(_DryTime) * lerp(2.0, 0.8, thick));
                bfAge01 = dry; dry *= 1 - _BloodFlowNoDry;
                float cov = saturate(0.5 - dist / aa) * saturate(0.93 + 0.07 * thick + 0.2 * dry);
                clip(cov - 0.002);
                bfNormal(sf, i);
                cov *= sf.facing;
                clip(cov - 0.002);
                float2 grad = 0;
                [branch] if (thick < 0.999 && cov > 0.002)
                {
                    float e = 1.5 / (256.0 * SPLAT_GRID);
                    float dx = cellDist(uv + float2(e, 0), cell) - cellDist(uv - float2(e, 0), cell);
                    float dz = cellDist(uv + float2(0, e), cell) - cellDist(uv - float2(0, e), cell);
                    grad = float2(dx, dz) / (2 * e);
                    grad = float2(grad.x * cs + grad.y * sn, -grad.x * sn + grad.y * cs);
                    if (i.d3.z < 0) grad.x = -grad.x;
                }
                float bump = (1 - thick) * 0.35 * (1 - 0.6 * dry);
                return bloodOut(i, sf, cov, thick, grad, bump, dry);
            }
            ENDCG
        }
    }
    Fallback Off
}
