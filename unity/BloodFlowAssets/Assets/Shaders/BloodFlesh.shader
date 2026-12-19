// Blood Flow: a layered flesh wound on a body (Dead Island 2 style, 2026-12-04): nothing is cut, the damage is drawn ON the body in
// layers that open wider and deeper with every hit in the same place: blood soaked into the cloth round it, torn pale skin, red
// muscle, and deepest the ribs (chest), loops of gut (belly) or bone (arms, legs). A fake depth (parallax + shading) makes the
// layers look sunk in. Never see-through. See BloodCommon.cginc for the box layout; the box follows its bone (Flesh.cs).
//   axes: up = the surface normal, along = down the body (the spine / the limb), right x up = along
//   tangent = x time of the first hit, y kind (0 limb, 1 chest, 2 belly), z seed, w time of the last hit
//   uv3 = blob 0 xz, blob 1 xz; uv4 = blob 2 xz, blob 3 xz (local metres, round the box centre); uv5 = blob strengths 0..3 (0 = none)
// A blob of strength s reaches s x 2.2 cm; every 2.2 cm in from its edge is one layer deeper.
Shader "Atsuko/BloodFlow/Flesh"
{
    Properties
    {
        _RunFresh ("Soaked cloth, thin (1.2.91.18)", Color) = (0.11, 0.005, 0.003, 1)
        _RunDark ("Soaked cloth, thick", Color) = (0.06, 0.002, 0.0015, 1)
        _SoakDim ("Soaked cloth against the running blood (1 = the same)", Float) = 1
        _Fresh ("Fresh blood", Color) = (0.11, 0.005, 0.003, 1)
        _Dark ("Thick blood", Color) = (0.06, 0.002, 0.0015, 1)
        _Dry ("Dried colour", Color) = (0.03, 0.007, 0.005, 1)
        _Ambient ("Ambient kept under blood", Color) = (0.35, 0.03, 0.025, 1)
        _Skin ("Torn skin", Color) = (0.5, 0.33, 0.29, 1)
        _Muscle ("Muscle", Color) = (0.3, 0.035, 0.028, 1)
        _Deep ("Deep tissue", Color) = (0.14, 0.012, 0.01, 1)
        _BoneCol ("Bone", Color) = (0.74, 0.64, 0.52, 1)
        _Gut ("Gut", Color) = (0.62, 0.3, 0.28, 1)
        _Brightness ("Brightness", Float) = 1
        _MuscleBoost ("Muscle picture gain (rgb, 1.2.91.16)", Vector) = (1, 1, 1, 0)
        _FleshTint ("Flesh look tint (rgb, 1.2.91.16)", Vector) = (1, 1, 1, 0)
        _DryTime ("Seconds to dry", Float) = 240
        _Unit ("Layer step (m)", Float) = 0.022
        _GutTex ("Gut (rgb) + height (a), tiling", 2D) = "grey" {}
        _GutScale ("Gut picture size (m)", Float) = 0.2
        _GutBump ("Gut bump height (m)", Float) = 0.0012
        _MuscleTex ("Muscle picture", 2D) = "grey" {}
        _RibTex ("Ribs picture (ribs across x)", 2D) = "grey" {}
        _LungTex ("Lung / deep tissue picture", 2D) = "grey" {}
        _MuscleOn ("Muscle picture on", Float) = 0
        _RibsOn ("Ribs picture on", Float) = 0
        _LungOn ("Lung picture on", Float) = 0
        _MuscleScale ("Muscle picture size (m)", Float) = 0.16
        _RibScale ("Ribs picture size (m)", Float) = 0.16
        _LungScale ("Lung picture size (m)", Float) = 0.2
        _PicBump ("Picture bump height (m)", Float) = 0.001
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
            half4 _Skin, _Muscle, _Deep, _BoneCol, _Gut;
            float _FleshHeadBrain;   // 1.2.41 global (Flesh.cs): 1 = heads show no skull layer, the brain right under the scalp
            float _Unit, _GutScale, _GutBump; half4 _RunFresh, _RunDark; float _SoakDim;
            float _BFMaxLevel;                                        // global, 1.0.31
            sampler2D _GutTex, _MuscleTex, _RibTex, _LungTex;
            float4 _GutTex_TexelSize, _MuscleTex_TexelSize, _RibTex_TexelSize, _LungTex_TexelSize;
            float4 _MuscleBoost, _FleshTint;   // 1.2.91.16 flesh look
            float _MuscleOn, _RibsOn, _LungOn, _MuscleScale, _RibScale, _LungScale, _PicBump;
            static float2 dpx, dpy;                                   // screen slopes of the pattern position (mips in branches)

            // a picture (rgb + height in a, tiling) at p (m, box axes), turned by an, size m a repeat, moved by off; g = its height's slope
            // (per m) along the box axes
            float4 pic(sampler2D t, float4 ts, float2 p, float an, float size, float2 off, out float2 g)
            {
                float2x2 R = float2x2(cos(an), -sin(an), sin(an), cos(an));
                float2 u = mul(R, p) / size + off;
                float2 gx = mul(R, dpx) / size, gy = mul(R, dpy) / size;
                float4 c = tex2Dgrad(t, u, gx, gy);
                float2 tx = float2(ts.x * 2, 0), ty = float2(0, ts.y * 2);
                float2 d = float2(tex2Dgrad(t, u + tx, gx, gy).a - tex2Dgrad(t, u - tx, gx, gy).a, tex2Dgrad(t, u + ty, gx, gy).a - tex2Dgrad(t, u - ty, gx, gy).a)
                           / (4 * ts.x * size);
                g = mul(transpose(R), d);
                return c;
            }

            float smax(float a, float b, float k) { return -smin(-a, -b, k); }

            // the damage level at p (local xz, m): < 0 untouched, 0 the skin's torn edge, 1 muscle, ~1.6+ the deepest layer
            float field(float2 p, v2f i, float seed)
            {
                float2 w = p + (float2(vnoise2(p * 28 + seed), vnoise2(p * 28 + seed + 7.3)) - 0.5) * 0.03
                             + (float2(vnoise2(p * 90 + seed * 2.1), vnoise2(p * 90 + seed * 3.7)) - 0.5) * 0.008;
                float2 c[4] = { i.d3.xy, i.d3.zw, i.d4.xy, i.d4.zw };
                float s[4] = { i.d5.x, i.d5.y, i.d5.z, i.d5.w };
                float F = -9;
                for (int k = 0; k < 4; k++)
                {
                    if (s[k] <= 0) continue;
                    F = smax(F, s[k] - length(w - c[k]) / _Unit, 0.5);
                }
                // 1.0.31 (Gore Paint then cut): the paint stops at torn muscle, the real cut shows what is deeper (0 = no cap); a soft cap
                // 1.1.5 (user: the skull hid the brain): heads (kind 4) and necks (kind 3) are never cut open, so the cap would hide their
                // deepest layers (brain, spine) for good; only arms, legs, chest and belly stop at torn muscle
                if (_BFMaxLevel > 0 && i.data.y < 2.5) F = F - max(0, F - _BFMaxLevel) * 0.92;
                return F;
            }

            // how far below the surface the layer at level F looks (m, positive down)
            float sink(float F) { return 0.004 * saturate(F / 0.35) + 0.006 * saturate((F - 0.35) / 0.85) + 0.007 * saturate((F - 1.2) / 0.8) + 0.009 * saturate((F - 2.4) / 1.4); }

            fo frag(v2f i)
            {
                Surf sf = surface(i);
                bool live = bfLive(sf, i);   // 1.2.91.26
                float seed = i.data.z, kind = i.data.y, lastHit = i.data.w;
                float2 p = sf.l.xz;
                // parallax: the eye looks down into the sunk layers (one step)
                float3 v = normalize(-i.ray);
                float3 vl = float3(dot(v, i.r.xyz), dot(v, i.u.xyz), dot(v, i.f.xyz));
                // 1.2.91.26: the most the field can be here without its noise (the noise moves the point 2.7 cm at most, the soft joins add
                // under 0.4): below the cut-off nothing is drawn, so the noise and the hole tests are skipped. Same picture
                float most = -9;
                if (i.d5.x > 0) most = max(most, i.d5.x - max(0, length(p - i.d3.xy) - 0.028) / _Unit);
                if (i.d5.y > 0) most = max(most, i.d5.y - max(0, length(p - i.d3.zw) - 0.028) / _Unit);
                if (i.d5.z > 0) most = max(most, i.d5.z - max(0, length(p - i.d4.xy) - 0.028) / _Unit);
                if (i.d5.w > 0) most = max(most, i.d5.w - max(0, length(p - i.d4.zw) - 0.028) / _Unit);
                float F0 = -9;
                [branch] if (live && most + 0.4 >= -1.7) F0 = field(p, i, seed);
                [branch] if (F0 >= -1.7) bfOpenings(sf.w, sf.n);   // 1.1.12
                if (F0 < -1.7) { clip(-1); }
                float2 pp = p - vl.xz / max(vl.y, 0.35) * sink(max(F0, 0));
                float F = F0;
                [branch] if (F0 > 0) F = field(pp, i, seed);

                float now = _BloodFlowTime;
                float dry = saturate((now - lastHit) / BFDryTime(_DryTime));
                bfAge01 = dry; dry *= 1 - _BloodFlowNoDry;   // 1.2.57
                float2 q = pp / 0.03;                                  // pattern space: 3 cm a unit
                float2 tgrad = 0;                                      // extra bump from a picture (m per m along right / along)
                dpx = ddx(pp); dpy = ddy(pp);
                float3 col; float gloss; float hgt = -sink(max(F, 0)); float cov;
                float ao = 1;

                if (F < 0)
                {
                    // round the wound: blood soaked into the cloth, a fibrous edge, darker towards the tear
                    float2 fp = p * 300 + seed;
                    float fib = vnoise2(fp) * 0.6 + vnoise2(fp * 3.1) * 0.4;
                    cov = saturate((F + 1.6) / 0.6 + (fib - 0.5) * 0.9);
                    float thick = saturate((F + 0.8) / 0.8);
                    col = lerp(_RunFresh.rgb, _RunDark.rgb, thick) * _SoakDim;
                    gloss = lerp(0.35, 0.7, thick);
                    hgt = 0;
                }
                else
                {
                    cov = 1;
                    float3 muscle = 0;
                    float2 mg = 0;
                    // 1.2.91.28: not read where something else covers it fully (torn skin; ribs, gut and torn limb muscle deeper down)
                    [branch] if (_MuscleOn < 0.5)
                    {
                        float fib = vnoise2(float2(q.x * 7, q.y * 1.6) + seed);
                        muscle = _Muscle.rgb * (0.7 + 0.55 * fib) * (0.85 + 0.3 * vnoise2(q * 5 + seed));
                    }
                    else if (F >= 0.22 && (F < 1.71 || kind > 3.5)) muscle = pic(_MuscleTex, _MuscleTex_TexelSize, pp, seed * 1.7, _MuscleScale, float2(seed * 0.23, seed * 0.61), mg).rgb;
                    muscle *= _MuscleBoost.rgb;
                    // clotted blood lying in the wound: dark wet patches over every layer
                    float clot = saturate((vnoise2(q * 2.5 + seed * 1.7) * 0.65 + vnoise2(q * 7 + seed) * 0.35 - 0.45) * 4);
                    if (F < 0.22)
                    {
                        // the torn skin: pale, ragged, smeared with blood; a dark line where it drops into the muscle
                        float sm = saturate((vnoise2(q * 4 + seed * 3) - 0.35) * 2.5);
                        col = lerp(_Skin.rgb * (0.75 + 0.3 * vnoise2(q * 11)), _Fresh.rgb * 1.4, max(sm * 0.8, clot * 0.6));
                        col *= lerp(1, 0.45, saturate((F - 0.12) / 0.1));
                        gloss = lerp(0.25, 0.7, sm);
                    }
                    else
                    {
                        float deep = saturate((F - 1.2) / 0.5);
                        col = lerp(muscle, _Deep.rgb, saturate((F - 0.9) / 0.5) * 0.7);
                        col = lerp(col, _Dark.rgb * 1.4, clot * 0.7);
                        gloss = 0.82;
                        tgrad = mg * _PicBump * (1 - saturate((F - 0.9) / 0.5) * 0.5);
                        // past the ribs / gut / bone (2026-12-05): the inside of the body, dark and wet
                        float cav = saturate((F - 2.6) / 0.7);
                        if (kind > 3.5)
                        {
                            // a head (kind 4, 2026-12-05: heads are no longer cut open): torn scalp, then the skull (pale dense bone,
                            // red spongy pits, cracks), broken through to the brain (grey-pink folds, dark sulci), deepest dark and bloody
                            float noSkull = step(0.5, _FleshHeadBrain);   // 1.2.41 (user: the bone layer is too overpowering on heads)
                            float sk = saturate((F - 0.9) / 0.3) * (1 - noSkull);
                            float pd = vnoise2(q * 22 + seed) * 0.6 + vnoise2(q * 55) * 0.4;
                            float pit = saturate((0.42 - pd) * 5);
                            float crack = saturate((0.05 - abs(vnoise2(q * 2.6 + seed * 3) - 0.5)) * 16) * saturate((F - 1.3) / 0.4) * (1 - noSkull);
                            float3 bone = lerp(_BoneCol.rgb * (0.82 + 0.25 * vnoise2(q * 9 + 2)), float3(0.42, 0.11, 0.08), pit * 0.6);
                            bone = lerp(bone, _Fresh.rgb * 1.5, saturate((vnoise2(q * 4 + seed * 5) - 0.5) * 3) * 0.55);
                            bone = lerp(bone, float3(0.12, 0.01, 0.01), crack);
                            col = lerp(col, bone, sk);
                            gloss = lerp(gloss, lerp(0.45, 0.8, pit), sk);
                            hgt += sk * 0.002 - crack * 0.002;
                            float br = saturate((F - lerp(1.9, 0.95, noSkull) + (vnoise2(q * 2.2 + seed) - 0.5) * 0.7) / 0.2);
                            float folds = abs(vnoise2(q * 5 + seed * 2) * 0.65 + vnoise2(q * 11 + seed) * 0.35 - 0.5);
                            float sulcus = saturate((0.08 - folds) * 12);
                            float3 brain = lerp(float3(0.5, 0.32, 0.31), float3(0.38, 0.2, 0.2), vnoise2(q * 3 + seed));
                            brain *= 0.85 + 0.25 * vnoise2(q * 14);
                            brain = lerp(brain, _Fresh.rgb * 1.3, sulcus * 0.8);
                            brain = lerp(brain, _Deep.rgb * 1.6, cav * 0.6);
                            col = lerp(col, brain, br);
                            gloss = lerp(gloss, 0.8, br);
                            hgt += br * (folds * 0.004 - sulcus * 0.002);
                        }
                        else if (deep > 0)
                        {
                            if (kind > 0.5 && kind < 1.5)
                            {
                                float2 lg = 0;
                                float3 lung = 0;
                                // 1.2.91.28: only where the body is open deep enough to show it
                                [branch] if (cav <= 0) lung = 0;
                                else if (_LungOn < 0.5)
                                {
                                    float pore = vnoise2(q * 14 + seed) * 0.6 + vnoise2(q * 40) * 0.4;
                                    lung = float3(0.36, 0.12, 0.12) * (0.55 + 0.7 * pore);
                                }
                                else lung = pic(_LungTex, _LungTex_TexelSize, pp, seed * 2.1, _LungScale, float2(seed * 0.41, seed * 0.19), lg).rgb;
                                float broke = saturate((vnoise2(q * 1.7 + seed * 5) - 0.3) * 3);
                                if (_RibsOn > 0.5)
                                {
                                    // the ribs picture (ribs run across it: across the body), its tissue between them; deeper, the lung shows
                                    // through the gaps and where ribs are shot away
                                    float2 rg;
                                    float4 rt = pic(_RibTex, _RibTex_TexelSize, pp, 0, _RibScale, float2(seed * 0.37, seed * 0.11), rg);
                                    float gapm = saturate((0.55 - rt.a) * 4);
                                    float lm = cav * max(gapm, broke * 0.8);
                                    col = lerp(col, lerp(rt.rgb, lung, lm), deep);
                                    tgrad = lerp(tgrad, lerp(rg, lg, lm) * _PicBump, deep);
                                    hgt += (lerp(rt.a, 0.3, lm) - 0.5) * _PicBump * deep;
                                    gloss = lerp(gloss, 0.85, deep);
                                }
                                else
                                {
                                // ribs: bars across the body, one every ~2.8 cm down it, sunk tissue between
                                float ph = frac(pp.y / 0.028 + (vnoise2(float2(pp.x * 25, seed)) - 0.5) * 0.35);
                                float bar = saturate((0.3 - abs(ph - 0.5)) / 0.08);
                                // deeper still the ribs are shot through (broken ends) and the lung shows between them
                                bar *= 1 - cav * broke;
                                float3 bone = _BoneCol.rgb * (0.8 + 0.3 * vnoise2(q * 9 + 4));
                                bone = lerp(bone, _Fresh.rgb * 1.5, saturate((vnoise2(q * 6 + 2) - 0.45) * 3) * 0.75);
                                float3 gap = lerp(_Deep.rgb * 0.6, lung, cav);
                                col = lerp(col, lerp(gap, bone, bar), deep);
                                tgrad = lerp(tgrad, lg * _PicBump * cav * (1 - bar), deep);
                                hgt += bar * deep * 0.006;
                                gloss = lerp(gloss, lerp(0.9, 0.55, bar), deep);
                                }
                            }
                            else if (kind > 1.5 && kind < 2.5)
                            {
                                // the belly: the gut picture (Textures/FleshGut.png, from the user's photo, 2026-12-05), turned and moved
                                // per wound so no two look alike; its height bends the normal
                                float2 gg;
                                float4 gt = pic(_GutTex, _GutTex_TexelSize, pp, seed * 2.39, _GutScale, seed * 0.371, gg);
                                float show = saturate(deep * 1.5);
                                float3 gut = gt.rgb * (1 - cav * 0.35);
                                col = lerp(col, gut, show);
                                tgrad = lerp(tgrad, gg * _GutBump, show);
                                hgt += (gt.a - 0.5) * _GutBump * show;
                                gloss = lerp(gloss, 0.8 + 0.15 * gt.a, show);
                            }
                            else
                            {
                                // an arm or leg (2026-12-05: was a wide flat bone colour that read grey): torn red muscle all over the
                                // deep part, the bone only a narrow ragged strip down the limb, stained with blood; shot through, red marrow
                                float b2 = saturate((F - 1.8) / 0.3);
                                float2 tg2 = 0;
                                float3 torn = muscle * 0.75;
                                if (_MuscleOn > 0.5) torn = pic(_MuscleTex, _MuscleTex_TexelSize, pp, seed * 3.3 + 1.1, _MuscleScale * 0.8, float2(seed * 0.53, seed * 0.29), tg2).rgb * 0.8 * _MuscleBoost.rgb;
                                torn = lerp(torn, _Fresh.rgb * 1.2, saturate((vnoise2(q * 3 + seed * 2) - 0.5) * 3) * 0.6);
                                col = lerp(col, torn, deep);
                                tgrad = lerp(tgrad, tg2 * _PicBump, deep);
                                // the neck (kind 3, 2026-12-05): the spine, wider, a little sooner, in rings (vertebrae with dark discs between)
                                float isNeck = step(2.5, kind);
                                b2 = lerp(b2, saturate((F - 1.6) / 0.3), isNeck);
                                float edge = lerp(0.009, 0.013, isNeck) + 0.004 * vnoise2(float2(pp.y * 60, seed));
                                float band = saturate((edge - abs(pp.x - (vnoise2(float2(seed, 3)) - 0.5) * 0.01)) / 0.003) * b2;
                                float ring = frac(pp.y / 0.021 + seed);
                                float disc = saturate((0.12 - abs(ring - 0.5)) / 0.05) * isNeck;
                                float knob = (1 - abs(pp.x) / max(edge, 1e-3)) * isNeck;
                                float crack = saturate((0.06 - abs(vnoise2(q * 3 + seed) - 0.5)) * 14) * cav;
                                float stain = saturate((vnoise2(q * 5 + seed * 4) - 0.35) * 2.5);
                                float3 bcol = _BoneCol.rgb * (0.75 + 0.3 * vnoise2(q * 9));
                                bcol = lerp(bcol, _Fresh.rgb * 1.6, stain * 0.65);
                                bcol = lerp(bcol, float3(0.3, 0.035, 0.03), max(crack, cav * 0.6));
                                bcol = lerp(bcol, float3(0.16, 0.02, 0.018), disc * 0.85);
                                col = lerp(col, bcol, band);
                                gloss = lerp(gloss, lerp(0.6, 0.85, disc), band);
                                hgt += band * (0.003 + 0.002 * saturate(knob) - 0.003 * disc);
                            }
                        }
                        // shade the walls of each step: the deeper, the darker (it looks sunk in)
                        ao = lerp(1, 0.6, saturate((F - 0.35) / 1.2)) * lerp(1, 0.75, cav);
                        ao *= 1 - 0.35 * exp(-abs(F - 0.4) * 10) - 0.25 * exp(-abs(F - 1.25) * 10);
                    }
                    col *= ao;
                    gloss = lerp(gloss, 0.95, clot * 0.5);
                    col = lerp(col, _Dry.rgb * 1.3, dry * 0.6); col = BFLighten(col);
                    gloss = lerp(gloss, 0.45, dry);
                }

                // the bump from the layer heights (screen-space slopes of hgt along the box's axes)
                float e = 0.002;
                float2 grad = 0;
                [branch] if (F > 0)   // 1.2.91.26: was worked out for every pixel
                {
                float hx = -sink(max(field(pp + float2(e, 0), i, seed), 0)) + sink(max(field(pp - float2(e, 0), i, seed), 0));
                float hz = -sink(max(field(pp + float2(0, e), i, seed), 0)) + sink(max(field(pp - float2(0, e), i, seed), 0));
                grad = -float2(hx, hz) / (2 * e) * 0.6 - tgrad;
                }
                float3 bn = normalize(sf.n + (i.r.xyz * grad.x + i.f.xyz * grad.y));

                col *= _Brightness * _FleshTint.rgb;
                fo o;
                o.g0 = half4(saturate(col), cov);
                o.g1 = half4((0.045).xxx, cov * sqrt(gloss));
                o.g2 = half4(bn * 0.5 + 0.5, cov);
                // the light buffer holds ambient x the cloth's colour: turn it towards ambient x the flesh's (cloth taken as ~0.4)
                // 0.14.40: the light buffer is covered, not multiplied (multiplying kept the face's pattern under the wound):
                // ambient light from the scene's light probes, sent by the mod in data.x, times the wound's own colour
                float code = i.data.x;
                float3 lightAmb;
                if (code >= 1)
                {
                    float x = round(code - 1);
                    float3 e = float3(fmod(x, 256), fmod(floor(x / 256 + 0.001), 256), floor(x / 65536 + 0.001)) / 255;
                    lightAmb = e * e * 4;
                }
                else lightAmb = 0.35.xxx;                       // preview / setting 0: a plain grey ambient
                o.g3 = half4(lightAmb * col * ao, cov);
                return o;
            }
            ENDCG
        }
    }
    Fallback Off
}
