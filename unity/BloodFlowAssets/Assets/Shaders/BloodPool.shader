Shader "Atsuko/BloodFlow/Pool"
{
    Properties
    {
        _BFStencilRef ("Stencil ref", Float) = 0
        _BFStencilMask ("Stencil read mask", Float) = 3
        _BFStencilComp ("Stencil compare (3 equal, 8 always)", Float) = 3
        _Fresh ("Fresh colour (thin)", Color) = (0.34, 0.016, 0.011, 1)
        _Dark ("Fresh colour (thick)", Color) = (0.18, 0.008, 0.006, 1)
        _Dry ("Dried colour", Color) = (0.07, 0.013, 0.01, 1)
        _Ambient ("Ambient kept under blood", Color) = (0.6, 0.06, 0.045, 1)
        _Brightness ("Brightness", Float) = 1
        _DryTime ("Seconds to dry", Float) = 300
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

            static float gRef;
            float armDist(float2 p, float ang, float len, float shown, float w, float seed)
            {
                if (len <= 0 || shown <= 0) return 1e3;
                float2 d = float2(cos(ang), sin(ang));
                float2 sd = float2(-d.y, d.x);
                float a = dot(p, d), b = dot(p, sd);
                float ac = clamp(a, 0, shown);
                float side = (vnoise(ac * 9 + seed * 3.7) - 0.5) * w * 1.6 * saturate(ac / max(w, 1e-3));
                float hw = w * lerp(1.0, 0.4, saturate(ac / max(len, 1e-3))) * (0.8 + 0.4 * vnoise(ac * 25 + seed));
                float body = a < 0 ? 1e3 : (a > shown ? 1e3 : abs(b - side) - hw);
                float front = length(float2((a - shown) * 1.6, b - (vnoise(shown * 9 + seed * 3.7) - 0.5) * w * 1.6 * saturate(shown / max(w, 1e-3)))) - hw * 0.8;
                return min(body, front);
            }

            float armFar(float2 p, float2 a, float armG)
            {
                if (a.y <= 0 || armG <= 0) return 1e3;
                float2 d = float2(cos(a.x), sin(a.x));
                return length(p - d * clamp(dot(p, d), 0, a.y * armG));
            }

            float poolDist(float2 p, float r, float maxR, float aspect, float4 arms01, float4 arms23, float armG, float w, float seed)
            {
                float fs = 3.0 / max(gRef > 0 ? gRef : maxR, 0.05);
                float2 wp = p + (float2(vnoise2(p * fs + seed * 1.7), vnoise2(p * fs + seed * 2.9 + 5.3)) - 0.5) * r * 0.28
                              + (float2(vnoise2(p * fs * 3.1 + seed), vnoise2(p * fs * 3.1 + seed + 9.1)) - 0.5) * r * 0.07;
                float2 cs = wp / max(length(wp), 1e-4);
                float lump = 1 + 0.14 * (vnoise2(cs * 1.6 + seed) - 0.5) * 2 + 0.05 * (vnoise2(cs * 5 + seed * 2.3) - 0.5) * 2
                               + 0.03 * (vnoise2(cs * 13 + seed * 3.1) - 0.5) * 2;
                float2 q = float2(wp.x, wp.y / max(aspect, 0.3));
                float d = length(q) - r * lump;
                [unroll] for (int k = 0; k < 4; k++)
                {
                    float h = hash1(seed * 7.3 + k * 1.91), h2 = hash1(seed * 3.1 + k * 4.7);
                    float ang = h * 6.2832;
                    float2 c = float2(cos(ang), sin(ang) * aspect) * r * lerp(0.7, 0.95, h2);
                    d = smin(d, length(wp - c) - r * lerp(0.18, 0.34, hash1(seed + k * 2.3)), r * 0.12);
                }
                float km = max(w * 0.8, 0.01);
                [branch] if (armFar(wp, arms01.xy, armG) - 2.3 * w < d + km) d = smin(d, armDist(wp, arms01.x, arms01.y, arms01.y * armG, w, seed + 1), km);
                [branch] if (armFar(wp, arms01.zw, armG) - 2.3 * w < d + km) d = smin(d, armDist(wp, arms01.z, arms01.w, arms01.w * armG, w, seed + 2), km);
                [branch] if (armFar(wp, arms23.xy, armG) - 2.3 * w < d + km) d = smin(d, armDist(wp, arms23.x, arms23.y, arms23.y * armG, w, seed + 3), km);
                [branch] if (armFar(wp, arms23.zw, armG) - 2.3 * w < d + km) d = smin(d, armDist(wp, arms23.z, arms23.w, arms23.w * armG, w, seed + 4), km);
                return d;
            }

            float satDist(float2 p, float maxR, float seed)
            {
                const float N = 30;
                float ang = atan2(p.y, p.x);
                float k = floor((ang + 3.14159) / 6.28318 * N);
                float h1 = hash1(seed * 1.7 + k * 3.3), h2 = hash1(seed * 2.9 + k * 1.1), h3 = hash1(seed * 5.3 + k * 7.9);
                if (h3 > 0.5) return 1e3;
                float a = (k + 0.2 + 0.6 * h1) / N * 6.28318 - 3.14159;
                float2 c = float2(cos(a), sin(a)) * maxR * (1.08 + 0.4 * h2);
                return length(p - c) - lerp(0.0018, 0.0055, hash1(k + seed * 9.1)) * sqrt(max(maxR, 0.05) / 0.3);
            }

            float crackAt(float2 p, float seed)
            {
                float2 ip = floor(p), fp = frac(p);
                float f1 = 8, f2 = 8;
                [unroll] for (int y = -1; y <= 1; y++)
                [unroll] for (int x = -1; x <= 1; x++)
                {
                    float2 o = float2(x, y);
                    float2 h = float2(hash2(ip + o + seed), hash2(ip + o + seed + 17.3));
                    float dd = length(o + h - fp);
                    if (dd < f1) { f2 = f1; f1 = dd; } else if (dd < f2) f2 = dd;
                }
                return 1 - smoothstep(0.02, 0.07, f2 - f1);
            }

            fo frag(v2f i)
            {
                if (_BloodFlowDebug > 0.5 && _BloodFlowDebug < 1.5) { fo d; d.g0 = half4(1, 0, 1, 1); d.g1 = 0; d.g2 = half4(0.5, 0.5, 0.5, 0); d.g3 = 1; return d; }
                Surf sf = surfacePos(i);
                float start = i.data.x, tau = max(i.data.y, 0.1), seed = i.data.z, maxR = i.data.w;
                gRef = i.d5.w;
                float stopAt = i.d5.x, aspect = i.d5.y, armSpeed = max(i.d5.z, 0.05);
                float now = min(_BloodFlowTime, stopAt);
                float t = max(0, now - start);
                float g = 1 - exp(-t / tau);
                float r = max(0.012, maxR * sqrt(g));
                float armG = sqrt(1 - exp(-max(0, t - 0.3) * armSpeed));
                float w = max(0.008, maxR * 0.2) * lerp(0.7, 1.0, g);
                clip(t - 0.001);

                float2 p = sf.l.xz;
                float asp = max(aspect, 1), slop = r * 0.37 + max(w * 0.8, 0.01);
                float nearest = (length(p) - (r * 1.3 * asp + slop)) / asp;
                nearest = min(nearest, armFar(p, i.d3.xy, armG) - 2.3 * w - slop);
                nearest = min(nearest, armFar(p, i.d3.zw, armG) - 2.3 * w - slop);
                nearest = min(nearest, armFar(p, i.d4.xy, armG) - 2.3 * w - slop);
                nearest = min(nearest, armFar(p, i.d4.zw, armG) - 2.3 * w - slop);
                float dist = nearest;
                [branch] if (nearest < 0.002) dist = poolDist(p, r, maxR, aspect, i.d3, i.d4, armG, w, seed);
                {
                    float room = i.size.y * (0.62 + 0.36 * (vnoise2(p * 11 + seed) * 0.65 + vnoise2(p * 37 + seed * 1.7) * 0.35)) - abs(sf.l.y);
                    dist = max(dist, room > 0 ? -room * 25 : -room * 2.5);
                }
                float dSat = g > 0.35 && gRef <= 0 ? satDist(p, maxR, seed) : 1e3;
                float aa = max(fwidth(dist), 3e-4);
                float aaS = clamp(1.2 * max(length(ddx(p)), length(ddy(p))), 3e-4, 0.02);
                float age = max(0, _BloodFlowTime - start - tau * 2);
                float u = saturate(-dist / max(r * 0.3, 0.012));
                float thickS = sqrt(u);
                float dt = age / BFDryTime(_DryTime);
                float dry = saturate((dt - 0.55 * u) / 0.3);
                bfAge01 = dry; dry *= 1 - _BloodFlowNoDry;
                float cov = max(nearest < 0.002 ? saturate(0.5 - dist / aa) : 0, saturate(0.5 - dSat / aaS) * step(abs(sf.l.y), i.size.y * 0.8)) * saturate(0.8 + 0.2 * thickS + 0.2 * dry);
                clip(cov - 0.002);
                bfNormal(sf, i);
                cov *= sf.facing;
                clip(cov - 0.002);

                float e = 0.003;
                float din = -dist;
                float lip = smoothstep(0.0, 0.003, din) * (1 - smoothstep(0.004, 0.012, din));
                float bump = 0.9 * lip * (1 - 0.7 * dry);
                float2 grad = 0;
                [branch] if (bump > 0)
                {
                    float dx = poolDist(p + float2(e, 0), r, maxR, aspect, i.d3, i.d4, armG, w, seed) - poolDist(p - float2(e, 0), r, maxR, aspect, i.d3, i.d4, armG, w, seed);
                    float dz = poolDist(p + float2(0, e), r, maxR, aspect, i.d3, i.d4, armG, w, seed) - poolDist(p - float2(0, e), r, maxR, aspect, i.d3, i.d4, armG, w, seed);
                    grad = float2(dx, dz) / (2 * e) * bump;
                }
                float2 cp = p * 42 + seed * 1.3;
                float cn = vnoise2(cp);
                float clot = smoothstep(0.78, 0.86, cn) * smoothstep(0.5, 0.95, u);
                [branch] if (clot > 0)
                {
                    float2 cg = float2(vnoise2(cp + float2(0.1, 0)) - cn, vnoise2(cp + float2(0, 0.1)) - cn) / 0.1;
                    grad += cg * 0.08 * clot;
                }
                float2 sp = p * 14 + seed;
                float n0 = vnoise2(sp);
                float2 sw = float2(vnoise2(sp + float2(0.15, 0)) - n0, vnoise2(sp + float2(0, 0.15)) - n0) / 0.15;
                grad += sw * 0.025 * u * (1 - dry);
                fo o = bloodOut(i, sf, cov, pow(u, 0.4), grad, 1, dry);
                float ring = exp(-max(din, 0) / 0.01) * saturate(dry * 1.5);
                float crackK = smoothstep(0.75, 1.0, dry) * smoothstep(0.3, 0.6, u);
                float crack = 0;
                [branch] if (crackK > 0) crack = crackAt(p * 18 + seed * 2.1, seed) * crackK;
                float3 col = o.g0.rgb;
                col *= lerp(1.0, 0.78, clot * (1 - dry));
                col *= lerp(1.0, 0.5, ring);
                col = lerp(col, col * 1.3 + 0.005, crack * 0.35);
                o.g0.rgb = saturate(col);
                o.g1.a *= lerp(1.0, 0.75, crack);
                return o;
            }
            ENDCG
        }
    }
    Fallback Off
}
