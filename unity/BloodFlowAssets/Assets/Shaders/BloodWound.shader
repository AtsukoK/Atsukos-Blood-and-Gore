// Blood Flow: a bullet wound on a body (see BloodCommon.cginc for the decal box layout). Moved with the bone every frame.
// A dark torn hole (bigger and ragged for an exit), blood soaking round it that spreads while it bleeds, and up to 3 trickles
// running down from it (down = along the axis: the way down now; older trickles that ran another way stay); everything dries after the bleeding stops.
//   axes: up = the wound's normal, along = down over the body; the wound centre is at local z = -(half z) + 1.8 R
//   tangent = x time of the hit, y wound radius R (m), z seed (negative: exit wound), w time the bleeding stops
//   uv3 = x longest trickle (m), y trickle speed (1/s), z how far the wound itself is turned from the box (1.2.91.18: the box follows
//         the way the blood runs now), w when the running trickles began (-1 = none run)
//   uv4 = xy the wound's place in the box, z the way of older trickles (from the running ones), w how long those ran (s; 0 = none)
Shader "Atsuko/BloodFlow/Wound"
{
    Properties
    {
        _Fresh ("Fresh colour (thin)", Color) = (0.11, 0.005, 0.003, 1)
        _Dark ("Fresh colour (thick)", Color) = (0.06, 0.002, 0.0015, 1)
        _Dry ("Dried colour", Color) = (0.03, 0.007, 0.005, 1)
        _Ambient ("Ambient kept under blood", Color) = (0.35, 0.03, 0.025, 1)
        _Brightness ("Brightness", Float) = 1
        _DryTime ("Seconds to dry", Float) = 240
        _SoakDim ("Soaked cloth against the running blood (1 = the same)", Float) = 1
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
            float _SoakDim;

            float trickle(float2 p, float x0, float len, float w, float seed)
            {
                if (len <= 0.002) return 1e3;
                float s = p.y;
                float c = x0 + (vnoise(s * 18 + seed) - 0.5) * w * 1.4 * saturate(s / 0.03);
                float hw = 0.5 * w * lerp(1.0, 0.45, saturate(s / max(len, 1e-3)));
                float body = s > len ? 1e3 : (s < 0 ? length(float2(p.x - x0, s)) - hw : abs(p.x - c) - hw);
                float ct = x0 + (vnoise(len * 18 + seed) - 0.5) * w * 1.4 * saturate(len / 0.03);
                float2 q = float2(p.x - ct, (s - len) * (s < len ? 0.6 : 1.0));
                return min(body, length(q) - hw * 1.25);
            }

            // the soak in the cloth round the wound (p: x across, y down from the wound centre, m); runs a little further down than up
            float soakDist(float2 p, float soakR, float seed)
            {
                float2 cs = p / max(length(p), 1e-4);
                float lump = 1 + 0.22 * (vnoise2(cs * 2.2 + seed) - 0.5) * 2 + 0.08 * (vnoise2(cs * 6 + seed * 1.9) - 0.5) * 2;
                float2 q = float2(p.x, p.y > 0 ? p.y * 0.8 : p.y * 1.15);
                return length(q) - soakR * lump;
            }

            // the trickles: liquid running down over it
            float trickDist(float2 p, float R, float3 lens, float seed, bool exitW)
            {
                float w = R * (exitW ? 0.5 : 0.42);
                float d = trickle(p, (hash1(seed * 1.3) - 0.5) * R * 0.6, lens.x, w, seed + 1);
                d = min(d, trickle(p, (hash1(seed * 2.9) - 0.5) * R * 1.6, lens.y, w * 0.8, seed + 2));
                d = min(d, trickle(p, (hash1(seed * 4.1) - 0.5) * R * 2.2, lens.z, w * 0.65, seed + 3));
                return d;
            }

            fo frag(v2f i)
            {
                if (_BloodFlowDebug > 0.5 && _BloodFlowDebug < 1.5) { fo d; d.g0 = half4(1, 0, 1, 1); d.g1 = 0; d.g2 = half4(0.5, 0.5, 0.5, 0); d.g3 = 1; return d; }
                Surf sf = surface(i);
                if (_BloodFlowDebug > 2.5 && _BloodFlowDebug < 3.5) { fo d; d.g0 = half4(0, frac(sf.l.z * 20), sf.facing, 1); d.g1 = 0; d.g2 = half4(0.5, 0.5, 0.5, 0); d.g3 = 1; return d; }
                float hitAt = i.data.x, R = i.data.y, seed = abs(i.data.z), bleedEnd = i.data.w;
                bool exitW = i.data.z < 0;
                float maxTrail = i.d3.x, speed = max(i.d3.y, 0.01);
                float now = _BloodFlowTime;
                float t = max(0, min(now, bleedEnd) - hitAt);      // it only spreads while it bleeds
                float2 p = sf.l.xz - i.d4.xy;                     // from the wound, along = the way it runs now
                float2 pf = bfTurn(p, i.d3.z);                     // from the wound, as it sits on the body (hole, soak)
                float tr = i.d3.w < 0 ? 0 : max(0, min(now, bleedEnd) - i.d3.w);

                float soakR = R * lerp(0.9, exitW ? 2.0 : 1.7, 1 - exp(-t / 20));
                float3 lens = maxTrail * float3(1, 0.65, 0.4) * float3(
                    1 - exp(-max(0, tr - 0.8) * speed),
                    1 - exp(-max(0, tr - 3.0) * speed * 0.8),
                    1 - exp(-max(0, tr - 6.0) * speed * 0.6));
                bool live = bfLive(sf, i);   // 1.2.91.28: outside the box / facing away: no noise
                float ds = 1;
                [branch] if (live) ds = soakDist(pf, soakR, seed);
                float dt = trickDist(p, R, lens, seed, exitW);
                bool oldOne = false; float2 po = 0; float3 lensO = 0;
                if (i.d4.w > 0)                                    // older trickles that ran another way before the body fell
                {
                    float to = i.d4.w;
                    po = bfTurn(p, i.d4.z);
                    lensO = maxTrail * float3(1, 0.65, 0.4) * float3(1 - exp(-max(0, to - 0.8) * speed), 1 - exp(-max(0, to - 3.0) * speed * 0.8), 1 - exp(-max(0, to - 6.0) * speed * 0.6));
                    float dto = trickDist(po, R, lensO, seed, exitW);
                    if (dto < dt) { dt = dto; oldOne = true; }
                }

                // the hole: dark, its edge torn (an exit is bigger and opens outward)
                float ang = atan2(pf.x, pf.y);
                float2 ca = float2(cos(ang), sin(ang));
                float hn = 0.5;
                [branch] if (live) hn = vnoise2(ca * 4 + seed);
                float holeR = R * (exitW ? 0.42 : 0.2) * (1 + (exitW ? 0.45 : 0.2) * (hn - 0.5) * 2);
                float hole = length(p) - holeR;
                float ring = length(p) - holeR * 2.0;

                float aa = clamp(fwidth(dt), 2e-4, 2e-3);
                float dry = saturate((now - bleedEnd) / BFDryTime(_DryTime));
                bfAge01 = dry; dry *= 1 - _BloodFlowNoDry;   // 1.2.57
                // the soak: a soft, fibrous edge (blood wicking into the weave), no raised rim
                float2 fp = pf / max(R, 1e-4) * 9 + seed;
                float fib = 0;
                [branch] if (live) fib = vnoise2(fp) * 0.6 + vnoise2(fp * 3.1) * 0.4;
                float soakCov = saturate(-ds / (R * 0.35) + (fib - 0.5) * 0.9 + 0.35);
                float trickCov = saturate(0.5 - dt / aa);
                float thickT = saturate(-dt / (R * 0.2));
                float thick = max(saturate(-ds / (R * 0.6)), thickT);
                float cov = max(soakCov * 0.97, trickCov) * sf.facing;
                cov = max(cov, saturate(0.5 - hole / aa) * sf.facing);
                [branch] if (cov >= 0.002 && live) bfOpenings(sf.w, sf.n);   // 1.1.12; 1.2.91.26: only where there is blood
                clip(cov - 0.002);

                // only the liquid trickles stand up a little; the soak lies flat in the cloth
                float2 grad = 0;
                float stand = (1 - thickT) * 0.6 * trickCov * (1 - soakCov * 0.7);
                [branch] if (stand > 0 && live)   // 1.2.91.28: 12 more trickle shapes, now only on a trickle's sides
                {
                float e = max(R * 0.06, 4e-4);
                float2 pt = oldOne ? po : p; float3 lt = oldOne ? lensO : lens;
                float dx = trickDist(pt + float2(e, 0), R, lt, seed, exitW) - trickDist(pt - float2(e, 0), R, lt, seed, exitW);
                float dz = trickDist(pt + float2(0, e), R, lt, seed, exitW) - trickDist(pt - float2(0, e), R, lt, seed, exitW);
                if (oldOne) { float2 gb = bfTurn(float2(dx, dz), -i.d4.z); dx = gb.x; dz = gb.y; }
                grad = float2(dx, dz) / (2 * e) * stand;
                }
                // the torn rim round the hole: rough, raised
                float inRing = saturate(-ring / max(holeR, 1e-4)) * saturate(hole / max(holeR * 0.4, 1e-4));
                [branch] if (inRing > 0)
                {
                float2 rp = p / max(R, 1e-4) * 6 + seed;
                float r0 = vnoise2(rp);
                grad += float2(vnoise2(rp + float2(0.2, 0)) - r0, vnoise2(rp + float2(0, 0.2)) - r0) / 0.2 * 0.25 * inRing;
                grad += (p / max(length(p), 1e-4)) * 0.6 * inRing;
                }

                fo o = bloodOut(i, sf, cov, max(thick, inRing), grad, 1, dry);

                // 1.2.91.18: soaked cloth a little darker than the blood running over it
                float sd = lerp(_SoakDim, 1, trickCov);
                o.g0.rgb *= sd; o.g3.rgb = lerp(o.g3.rgb, o.g3.rgb * sd, cov);

                // the hole itself: nearly black, wet
                float inHole = saturate(0.5 - hole / aa);
                o.g0.rgb = lerp(o.g0.rgb, half3(0.012, 0.0005, 0.0005), inHole);
                o.g0.rgb *= lerp(1, 0.55, inRing);
                o.g3.rgb = lerp(o.g3.rgb, half3(0.05, 0.003, 0.003), inHole * cov);
                // shine only on the liquid trickles: soaked cloth and the hole are dull
                o.g1.rgb *= lerp(1, 0.25, saturate(soakCov * (1 - trickCov) + inRing));
                o.g1 = lerp(o.g1, half4(0, 0, 0, cov), saturate(inHole * 1.5));
                o.g2.rgb = lerp(o.g2.rgb, sf.n * 0.5 + 0.5, saturate(inHole * 1.5));
                return o;
            }
            ENDCG
        }
    }
    Fallback Off
}
