Shader "Atsuko/BloodFlow/Rill"
{
    Properties
    {
        _BFStencilRef ("Stencil ref", Float) = 0
        _BFStencilMask ("Stencil read mask", Float) = 3
        _BFStencilComp ("Stencil compare (3 equal, 8 always)", Float) = 3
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

            #define M_RILL 0.012
            float rillDist(float x, float s, float L, float tip, float wa, float wb, float seed, float bead)
            {
                float u = saturate(s / max(L, 1e-3));
                float c = (vnoise(s * 14 + seed * 3.1) - 0.5) * wa * 1.6 * saturate(min(s, L - s) / 0.02);
                float hw = 0.5 * lerp(wa, wb, u) * (0.8 + 0.4 * vnoise(s * 34 + seed * 7.7));
                float sc = clamp(s, 0, tip);
                float d = length(float2(x - c, s - sc)) - hw;
                return smin(d, length(float2(x - c, (s - tip) * 0.8)) - bead, wa * 0.3);
            }

            float spillDist(float x, float s, v2f i, float T, out float feed)
            {
                float tau = max(i.data.y, 0.1), seed = i.data.z, H = i.data.w;
                float D = i.d4.x, v = i.d4.y, far = i.d4.z, cell = 0.024 * i.d4.w;
                float g = 1 - exp(-T / tau);
                float x0 = i.d5.x - i.size.x, x1 = i.d5.x + i.size.x;
                float d = 1e3; feed = 0;
                float k0 = floor(x / cell);
                [unroll] for (int j = -2; j <= 2; j++)
                {
                    float k = k0 + j;
                    float h1 = hash1(k * 1.37 + seed), h2 = hash1(k * 2.71 + seed * 1.9), h3 = hash1(k * 4.13 + seed * 0.7);
                    float c = (k + 0.5 + (h1 - 0.5) * 0.7) * cell;
                    float q = max((i.d3.x * c + i.d3.y) * c + i.d3.z, 0.01);
                    if (c < x0 + 0.004 || c > x1 - 0.004 || q >= 0.995 || q >= g) continue;
                    float tt = T + tau * log(1 - q);
                    float h5 = hash1(k * 7.19 + seed * 1.1);
                    tt -= h5 < 0.35 ? 0 : tau * lerp(0.12, 0.6, (h5 - 0.35) / 0.65);
                    if (tt <= 0) continue;
                    float over = D * (sqrt(g / q) - 1);
                    float overEnd = D * (sqrt(1 / q) - 1);
                    float low = vnoise(c * 7 + seed * 3.3) * 0.65 + vnoise(c * 19 + seed * 6.1) * 0.35;
                    low = lerp(0.15, 1.7, low); over *= low; overEnd *= low;
                    float lead = 0.75 + 0.5 * vnoise(k * 0.31 + seed * 5.3);
                    float reach = over * 17 * far * (0.55 + 0.9 * h2) * lead;
                    float tip = reach * (1 - exp(-v * (0.7 + 0.6 * h3) * lead * tt / max(reach, 1e-3)));
                    float full = smoothstep(0.02, 0.10, over), fullEnd = smoothstep(0.02, 0.10, overEnd);
                    float h4 = hash1(k * 5.77 + seed * 2.3);
                    if (fullEnd < 0.35 && h4 < 0.6) continue;
                    reach *= lerp(0.25 + 1.5 * h4 * h4, 1, fullEnd);
                    full *= smoothstep(0.15, 1, tt / (tau * 0.75));
                    float hw = cell * lerp(lerp(0.05, 0.24, h2 * h2), 1.0, full);
                    float u = saturate(s / max(tip, 0.02));
                    hw *= lerp(1.25, lerp(0.6, 0.95, full), sqrt(u)) * (0.88 + 0.24 * vnoise(s * 26 + k * 3.7 + seed));
                    float cx = c + (vnoise(s * 8 + k * 7.1 + seed) - 0.5) * cell * 0.7 * saturate(s / 0.03);
                    cx -= sign(2 * i.d3.x * c + i.d3.y) * (1 - full) * lerp(0.1, 0.9, h1) * cell * saturate(s / 0.15);
                    hw *= 1 - 0.35 * (1 - full) * saturate(s / 0.12);
                    float ends = max(0, s - tip);
                    float dk = length(float2(x - cx, ends * lerp(1.0, 1.5, full))) - hw * lerp(1 + 0.35 * exp(-abs(s - tip) / 0.004), sqrt(saturate((tip - s) / 0.02 + 0.35)), full);
                    dk = ends > 0.03 ? 1e3 : dk;
                    feed = max(feed, full * saturate(1 - (abs(x - c) / cell - 0.5)));
                    d = smin(d, dk, cell * 0.3);
                }
                return d;
            }

            fo frag(v2f i)
            {
                if (_BloodFlowDebug > 0.5 && _BloodFlowDebug < 1.5) { fo o; o.g0 = half4(1, 0, 1, 1); o.g1 = 0; o.g2 = half4(0.5, 0.5, 0.5, 0); o.g3 = 1; return o; }
                Surf sf = surfacePos(i);
                float seed = i.data.z, e = 0.0015;
                float dist, thick, age, soft, bumpy, dx = 0, dz = 0;
                [branch] if (i.d3.w < 0.5)
                {
                    float L = i.data.w, wa = i.d3.x, wb = i.d3.y;
                    float x = sf.l.x, s = sf.l.z + i.size.z - M_RILL;
                    float t = saturate((_BloodFlowTime - i.data.x) / max(i.data.y, 0.01));
                    clip(_BloodFlowTime - i.data.x);
                    float grown = i.d3.z > 0.5 ? 1 - (1 - t) * (1 - t) : t;
                    float tip = L * grown;
                    float bead = 0.5 * lerp(wa, wb, grown) * (t < 1 ? 1.35 : i.d3.z > 0.5 ? 1.25 : 1.0);
                    dist = rillDist(x, s, L, tip, wa, wb, seed, bead);
                    thick = saturate(-dist / (wa * 0.4)); soft = wa * 0.16; bumpy = 0.9;
                    age = _BloodFlowTime - (i.data.x + i.data.y);
                    [branch] if (dist < 0 && thick < 0.999)
                    {
                        dx = rillDist(x + e, s, L, tip, wa, wb, seed, bead) - rillDist(x - e, s, L, tip, wa, wb, seed, bead);
                        dz = rillDist(x, s + e, L, tip, wa, wb, seed, bead) - rillDist(x, s - e, L, tip, wa, wb, seed, bead);
                    }
                }
                else
                {
                    float x = sf.l.x + i.d5.x, s = sf.l.z + i.size.z - M_RILL;
                    float T = min(_BloodFlowTime, i.d5.z) - i.data.x, feed, f2;
                    clip(T);
                    dist = spillDist(x, s, i, T, feed);
                    clip(0.003 - dist);
                    float H = i.data.w, drain = saturate((T / max(i.data.y, 0.1) - 1.2) / 3);
                    float2 fp = float2(x * 17 + (vnoise2(float2(x * 9, s * 7) + seed) - 0.5) * 1.6, s * 3.5);
                    float run = vnoise2(fp + seed * 1.3) * 0.7 + vnoise2(fp * float2(2.3, 1.7) + seed * 2.9) * 0.3;
                    float foot = i.d5.y < 0.5 ? exp(-max(H - s, 0) / 0.012) : 0.6 * exp(-max(H - s, 0) / 0.006);
                    float body = lerp(1, saturate(0.42 + 0.34 * (run - 0.5) * 2 * (1 - 0.4 * drain) - 0.12 * drain + 0.25 * foot), feed);
                    thick = saturate(-dist / 0.005) * body; soft = 0.0012; bumpy = 0.8;
                    age = T - i.data.y * 3;
                    [branch] if (dist < 0 && dist > -0.006)
                    {
                        dx = spillDist(x + e, s, i, T, f2) - spillDist(x - e, s, i, T, f2);
                        dz = spillDist(x, s + e, i, T, f2) - spillDist(x, s - e, i, T, f2);
                    }
                    float k = saturate(-dist / 0.006);
                    dx *= 1 - k; dz *= 1 - k;
                    float e2 = 0.004;
                    float2 fx = fp + float2(e2 * 17, 0);
                    float slope = (vnoise2(fx + seed * 1.3) - vnoise2(fp + seed * 1.3)) / e2 * 0.004;
                    dx -= slope * 2 * e * k * feed;
                    dz -= 2 * e * k * (0.9 * exp(-max(s, 0) / 0.007) + (i.d5.y < 0.5 ? 0.7 * exp(-max(H - s, 0) / 0.008) : 0));
                }
                float aa = clamp(fwidth(dist), 2e-4, 0.02);
                float dry = saturate(max(age, 0) / BFDryTime(_DryTime));
                bfAge01 = dry; dry *= 1 - _BloodFlowNoDry;
                float cov = saturate(0.5 - dist / aa) * saturate(0.55 + 0.25 * dry + 0.45 * saturate(-dist / soft));
                clip(cov - 0.002);
                bfNormal(sf, i);
                cov *= sf.facing;
                clip(cov - 0.002);
                return bloodOut(i, sf, cov, thick, float2(dx, dz) / (2 * e), bumpy * (1 - 0.6 * dry) * (i.d3.w < 0.5 ? 1 - thick : 1), dry);
            }
            ENDCG
        }
    }
    Fallback Off
}
