// Atsuko's Gore: flesh for wound bowls (_Kind 0) and limb cut faces (_Kind 1); meshes from GoreMesh.Bowl / Cap (uv.x = depth / radius).
// Own deferred G-buffer pass (GoreDeferred.cginc), both eyes; a shadow caster pass.
Shader "Atsuko/Gore/Flesh"
{
    Properties
    {
        _Kind ("0 wound bowl, 1 cut face, 2 body inside", Float) = 0
        _BoneR ("Bone radius (share of the cut face)", Float) = 0.24
        _Seed ("Seed", Float) = 1
        _Scale ("Size (m, for the pattern)", Float) = 0.06
        _Muscle ("Muscle", Color) = (0.40, 0.05, 0.04, 1)
        _MuscleDark ("Muscle, blood soaked", Color) = (0.16, 0.012, 0.01, 1)
        _Fat ("Fat", Color) = (0.55, 0.38, 0.15, 1)
        _Bone ("Bone", Color) = (0.62, 0.56, 0.46, 1)
        _Marrow ("Marrow", Color) = (0.25, 0.04, 0.03, 1)
        _Blood ("Blood", Color) = (0.12, 0.006, 0.005, 1)
        _AmbientFloor ("Least ambient", Float) = 0.04
        _Bump ("Bump height (m per unit)", Float) = 0.004
        _InnerOnly ("Inside faces only (torso lining)", Float) = 0
        _Torn ("Torn stump (uv.y = light that gets in, 1.2.91.21)", Float) = 0
        _MusOn ("Muscle picture on", Float) = 0
        _MusTex ("Muscle picture", 2D) = "gray" {}
        _MusGain ("Muscle picture gain", Vector) = (1, 1, 1, 0)
        _LookTint ("Flesh look tint", Vector) = (1, 1, 1, 0)
        _Rest ("Merged pieces (1.2.91.37): place in uv1.xyz, seed uv1.w, own normal uv2.xyz, size uv2.w", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
        Tags { "LightMode" = "Deferred" }
        Cull Off
        CGPROGRAM
        #pragma vertex gvertf
        #pragma fragment frag
        #pragma target 5.0
        #pragma multi_compile_prepassfinal
        #include "GoreDeferred.cginc"
        #include "GoreCut.cginc"

        float _Kind, _BoneR, _Seed, _Scale, _Bump, _InnerOnly;
        fixed4 _Muscle, _MuscleDark, _Fat, _Bone, _Marrow, _Blood;

        float _Torn, _MusOn; float4 _MusGain, _LookTint; sampler2D _MusTex;
        // 1.2.91.37 (perf: stumps and cut faces of still bodies merged into a few meshes, PieceMerge.cs): each piece keeps its own
        // place, seed, size and normal in the merged mesh (_Rest), so it looks exactly as before. gSeed is the seed of this pixel.
        float _Rest;
        static float gSeed;
        struct gv2fR
        {
            float4 pos : SV_POSITION;
            float3 wp : TEXCOORD0;
            float3 wn : TEXCOORD1;
            float4 wt : TEXCOORD2;   // _Rest: w = the piece's size (_Scale); the flesh never reads the tangent
            float3 lp : TEXCOORD3;
            float2 uv : TEXCOORD4;
            float4 ex : TEXCOORD5;   // _Rest: xyz the piece's own normal, w its seed
        };
        gv2fR gvertf(appdata_full v)
        {
            gv2f b = gvert(v); gv2fR o;
            o.pos = b.pos; o.wp = b.wp; o.wn = b.wn; o.wt = b.wt; o.lp = b.lp; o.uv = b.uv; o.ex = float4(0, 0, 0, _Seed);
            if (_Rest > 0.5) { o.lp = v.texcoord1.xyz; o.wt.w = v.texcoord2.w; o.ex = float4(v.texcoord2.xyz, v.texcoord1.w); }
            return o;
        }
        float h3(float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7)) + gSeed * 17.13) * 43758.5453); }
        float n3(float3 p)
        {
            float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
            return lerp(lerp(lerp(h3(i), h3(i + float3(1, 0, 0)), f.x), lerp(h3(i + float3(0, 1, 0)), h3(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(h3(i + float3(0, 0, 1)), h3(i + float3(1, 0, 1)), f.x), lerp(h3(i + float3(0, 1, 1)), h3(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }
        float fbm(float3 p) { return n3(p) * 0.55 + n3(p * 2.03) * 0.3 + n3(p * 4.1) * 0.15; }

        // muscle: fibres (stretched noise) with lumps; returns albedo, height for the normal
        float3 muscle(float3 q, out float hgt, out float wet)
        {
            float fib = n3(float3(q.x * 2.5, q.y * 2.5, q.z * 0.4) * 6) * 0.6 + n3(q * 14) * 0.4;
            float lump = fbm(q * 3);
            hgt = fib * 0.5 + lump * 0.8;
            wet = 0.6 + 0.4 * lump;
            float soak = saturate((0.55 - lump) * 3);
            return lerp(_Muscle.rgb * (0.75 + 0.5 * fib), _MuscleDark.rgb, soak);
        }

        // 1.2.77 SOLID INSIDES (experimental, keyword GORE_FILL, user: "fill the emptiness of the arms / body / legs, but light"):
        // the meat shell is ONE closed surface (torso: an egg, limb: a tube; outside faces only). Everything inside it counts as solid
        // meat, minus the wound tunnels (_CutA/_CutB capsules). A pixel of its outside that lies in a tunnel walks along the view ray
        // to where the ray leaves the tunnels and draws the tunnel wall THERE (own depth): thick torn walls, a dug bowl at the end;
        // ribs, guts and bone show where they reach into the tunnel and are hidden by the meat everywhere else. No meshes are rebuilt.
        // Outside the tunnels the shell is drawn only in a ring round them (the flesh under the skin hole, the torn rim).
        #pragma multi_compile_local __ GORE_FILL
        float4 _FillR, _FillA, _FillB;   // _FillShape 1: egg of radii _FillR.xyz at 0; 2: tube _FillA -> _FillB, radius _FillR.x
        float _FillShape, _FillRing;
        float _GoreFillDebug;   // global: 1 = debug colours (green wall, yellow band, magenta = wall thrown away as past the meat)

        float segD(float3 p, float3 a, float3 b)
        {
            float3 ab = b - a; float t = saturate(dot(p - a, ab) / max(dot(ab, ab), 1e-10));
            return length(p - (a + ab * t));
        }
        // where a ray from outside first enters capsule a-b of radius r (1e9 = misses)
        float capIn(float3 ro, float3 rd, float3 pa, float3 pb, float ra)
        {
            float3 ba = pb - pa, oa = ro - pa;
            float baba = dot(ba, ba), bard = dot(ba, rd), baoa = dot(ba, oa), rdoa = dot(rd, oa), oaoa = dot(oa, oa);
            float best = 1e9;
            float a = baba - bard * bard;
            if (a > 1e-10)
            {
                float b = baba * rdoa - baoa * bard, c = baba * oaoa - baoa * baoa - ra * ra * baba, h = b * b - a * c;
                if (h >= 0) { float t = (-b - sqrt(h)) / a; float y = baoa + t * bard; if (y > 0 && y < baba) best = t; }
            }
            float3 oc = oa; float bb = dot(rd, oc), cc = dot(oc, oc) - ra * ra, hh = bb * bb - cc;
            if (hh > 0) { float t = -bb - sqrt(hh); if (baoa + t * bard <= 0) best = min(best, t); }
            oc = ro - pb; bb = dot(rd, oc); cc = dot(oc, oc) - ra * ra; hh = bb * bb - cc;
            if (hh > 0) { float t = -bb - sqrt(hh); if (baoa + t * bard >= baba) best = min(best, t); }
            return best;
        }
        // from a point inside the capsule: how far along rd until it leaves (a convex shape: enter it backwards from far away)
        float capOut(float3 p, float3 rd, float3 pa, float3 pb, float ra)
        {
            float L = 2 * (length(p - pa) + length(pb - pa) + ra) + 0.01;
            float te = capIn(p + rd * L, -rd, pa, pb, ra);
            return te < 1e8 ? max(0, L - te) : 0;
        }

        gout fillFrag(gv2f v, float face, out float outDepth)
        {
            gSeed = _Seed;
            outDepth = v.pos.z;
            if (face < 0 && _GoreFillDebug > 0.5) return gpack(float3(0, 0.8, 0.9), 0.3, -normalize(v.wn), 1);   // debug: cyan = its inside seen
            if (face < 0) discard;   // only the outside of the closed shell: it is the meat's surface
            if (_KeepOn > 0.5)
            {
                float best = -1;
                [loop] for (int k = 0; k < 32; k++) { if (k >= (int)_KeepCount) break; best = max(best, _Keep[k].w - length(v.lp - _Keep[k].xyz)); }
                clip(best);
            }
            float3 lp = v.lp;
            // the view ray from the view matrix itself (VR rigs may set their own eye matrices: _WorldSpaceCameraPos can be off)
            float3 vp = mul(UNITY_MATRIX_V, float4(v.wp, 1)).xyz;
            float3 wd = normalize(mul(vp, (float3x3)UNITY_MATRIX_V));
            float3 rd = normalize(mul((float3x3)unity_WorldToObject, wd));
            // walk out of the tunnels (a hit on one may lie inside the next: up to 4 steps)
            float t = 0; int last = -1; float ring = 1e9;
            [loop] for (int it = 0; it < 4; it++)
            {
                float3 p = lp + rd * t; float tn = t;
                [loop] for (int i = 0; i < 32; i++)
                {
                    if (i >= (int)_CutCount) break;
                    float3 a = _CutA[i].xyz, b = _CutB[i].xyz; float r = _CutA[i].w;
                    float d = segD(p, a, b);
                    if (it == 0) ring = min(ring, d / max(r, 1e-4));
                    if (d < r) { float e = t + capOut(p, rd, a, b, r); if (e > tn) { tn = e; last = i; } }
                }
                if (tn <= t + 1e-6) break;
                t = tn + 1e-5;
            }
            float3 q = lp / max(_Scale, 1e-3);
            float hgt, wet;
            if (last < 0)
            {
                // not in a tunnel: the meat under the skin hole, only in a ring round the tunnels (it would poke out of the body elsewhere);
                // a dark wet torn band right at the tunnel's edge
                if (ring > _FillRing && _GoreFillDebug > 0.5) return gpack(float3(0.1, 0.2, 0.9), 0.3, normalize(v.wn), 1);   // debug: blue = the shell away from wounds
                if (ring > _FillRing) discard;
                float3 col = muscle(q, hgt, wet);
                float torn = saturate((1.35 - ring) / 0.35) * (0.6 + 0.4 * n3(q * 12));
                col = lerp(col, lerp(_Muscle.rgb, _Blood.rgb, 0.75) * (0.55 + 0.8 * n3(q * 20)), torn);
                float3 n0 = bumpFromHeight(v.wp, normalize(v.wn), hgt * _Bump * (1 + torn));
                if (_GoreFillDebug > 0.5) return gpack(float3(0.9, 0.8, 0), 0.3, n0, 1);
                return gpack(col * 0.6, lerp(0.75, 0.9, torn), n0, 1);
            }
            float3 X = lp + rd * t;
            {   // torn, not a smooth pipe: the wall pushed in / out by noise (moved along the ray by the radius change over the slant)
                float3 a1 = _CutA[last].xyz, b1 = _CutB[last].xyz, ab1 = b1 - a1;
                float3 ax = a1 + ab1 * saturate(dot(X - a1, ab1) / max(dot(ab1, ab1), 1e-10));
                float3 out1 = X - ax; float ol = length(out1);
                if (ol > 1e-5)
                {
                    float r1 = _CutA[last].w;
                    float dn = (n3(X / max(r1 * 0.55, 1e-4) + 5.1) - 0.5) * 0.55 + (n3(X / max(r1 * 0.2, 1e-4)) - 0.5) * 0.2;
                    float slant = max(dot(rd, out1 / ol), 0.25);
                    X += rd * clamp(dn * r1 / slant, -t * 0.6, r1 * 0.8);
                }
            }
            // past the meat (the tunnel came out of the body): nothing here, the far side shows
            bool past = _FillShape < 1.5 ? dot(X / max(_FillR.xyz, 1e-4), X / max(_FillR.xyz, 1e-4)) > 1.0 : segD(X, _FillA.xyz, _FillB.xyz) > _FillR.x;
            if (past && _GoreFillDebug > 0.5) return gpack(float3(1, 0, 1), 0.3, normalize(v.wn), 1);
            if (past) discard;
            float3 xw = mul(unity_ObjectToWorld, float4(X, 1)).xyz;
            float4 cp = mul(UNITY_MATRIX_VP, float4(xw, 1));
            outDepth = cp.z / cp.w;
            // the tunnel wall: its normal points back into the tunnel (towards the axis)
            float3 a0 = _CutA[last].xyz, b0 = _CutB[last].xyz, ab = b0 - a0;
            float s = saturate(dot(X - a0, ab) / max(dot(ab, ab), 1e-10));
            float3 nn = a0 + ab * s - X;
            float3 nw = length(nn) > 1e-6 ? normalize(mul((float3x3)unity_ObjectToWorld, nn)) : -wd;
            if (dot(nw, -wd) < 0) nw = -nw;
            // the lumps' own slope (the wall was moved by the noise): the normal from the screen slope of the wall point
            float3 ng = cross(ddy(xw), ddx(xw));
            if (dot(ng, ng) > 1e-14) { ng = normalize(ng); if (dot(ng, -wd) < 0) ng = -ng; nw = normalize(lerp(nw, ng, 0.75)); }
            float deep = saturate(dot(X - a0, normalize(ab + 1e-6)) / 0.12);   // 0 at the skin .. 1 at 12 cm
            float3 qx = X / max(_Scale, 1e-3);
            float3 col = muscle(qx, hgt, wet);
            // torn and wet: dark blood-soaked shreds near the skin, darker and wetter deeper (little light gets in), blood pooled
            float torn = saturate((0.25 - deep) / 0.2) * (0.5 + 0.5 * n3(qx * 16));
            col = lerp(col, lerp(_Muscle.rgb, _Blood.rgb, 0.7) * (0.6 + 0.8 * n3(qx * 22)), torn);
            col *= lerp(0.78, 0.35, sqrt(deep));
            float pool = saturate((fbm(qx * 2) - 0.55) * 3) * deep;
            col = lerp(col, _Blood.rgb * 0.8, pool);
            float3 n1 = bumpFromHeight(xw, nw, (hgt + n3(qx * 7) * 0.8) * _Bump * 1.6);
            if (_GoreFillDebug > 0.5) col = float3(0.1, 0.8, 0.15) * (1 - deep * 0.7);
            return gpack(col, lerp(0.8, 0.93, max(pool, torn)), n1, 1);
        }

#ifdef GORE_FILL
        // 1.2.80 (user: fps drop close to a body): plain SV_Depth turns the early depth test off, so every hidden pixel of the meat
        // shell (under the clothes) ran the whole shader. The wall is always FURTHER than the shell's own pixel, so a conservative
        // depth keeps the early test: hidden pixels are skipped again
        // (a conservative depth needs the pixel position read at the centroid)
        struct gv2fC { centroid float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 wn : TEXCOORD1; float4 wt : TEXCOORD2; float3 lp : TEXCOORD3; float2 uv : TEXCOORD4; };
#if defined(UNITY_REVERSED_Z)
        gout frag(gv2fC i, float face : VFACE, out float outDepth : SV_DepthLessEqual)
#else
        gout frag(gv2fC i, float face : VFACE, out float outDepth : SV_DepthGreaterEqual)
#endif
        {
            gv2f v; v.pos = i.pos; v.wp = i.wp; v.wn = i.wn; v.wt = i.wt; v.lp = i.lp; v.uv = i.uv;
            return fillFrag(v, face, outDepth);
        }
#else
        gout frag(gv2fR fr, float face : VFACE)
        {
            gv2f v; v.pos = fr.pos; v.wp = fr.wp; v.wn = fr.wn; v.wt = fr.wt; v.lp = fr.lp; v.uv = fr.uv;
            gSeed = fr.ex.w;
            float scl = _Rest > 0.5 ? fr.wt.w : _Scale;
            // 1.0.13: the torso lining is seen only from inside (through an opening); its outside pokes out of the body (a big
            // black egg on a body's back, user screenshot) and is never drawn
            if (_InnerOnly > 0.5 && face > 0) discard;
            goreCuts(v.lp, 1);
            float3 q = v.lp / max(scl, 1e-3);
            float hgt, wet;
            float3 col = muscle(q, hgt, wet);
            float t = v.uv.x;
            float gloss = 0.72;
            // 1.0.16 _Kind 2: the inside of a cut body (Cutter.Inside, the body's own skinned mesh drawn again): only its back faces,
            // which show only through holes, painted as wet flesh instead of nothing (the body was see-through from inside)
            if (_Kind > 1.5)
            {
                if (face > 0) discard;
                float soak = saturate((fbm(q * 1.5) - 0.45) * 2.5);
                float3 ic = lerp(col, _Blood.rgb * 1.6, soak * 0.6) * 0.75;
                float3 inn = bumpFromHeight(v.wp, -normalize(v.wn), hgt * _Bump);
                return gpack(ic, lerp(0.75, 0.9, soak), inn, 1);
            }
            if (_Kind < 0.5)
            {
                // the bowl: outer edge = blood soaked into the torn cloth / skin, fading out; the lip dark and wet; inside the
                // flesh gets dark fast with depth (little light gets in); blood pooled at the bottom
                float edge = saturate(t / 0.1);                       // 0 outer edge .. 1 at the lip
                float lip = saturate((t - 0.08) / 0.12) * saturate((0.3 - t) / 0.1);
                float deep = saturate((t - 0.2) / 0.8);
                col *= lerp(1.0, 0.4, sqrt(deep));
                float pool = saturate((t - 0.55) * 4 + (fbm(q * 2) - 0.5) * 2.5);
                col = lerp(col, _Blood.rgb * 0.6, pool);
                float3 torn = lerp(_Muscle.rgb, _Blood.rgb, 0.8) * (0.6 + 0.9 * n3(q * 20));
                col = lerp(col, torn, lip * 0.9);
                if (t < 0.1) col = torn;
                gloss = lerp(0.72, 0.92, max(pool, lip));
                hgt *= (1 - pool) * (1 - lip * 0.5);
                // the outer edge fades into the cloth: ragged, dithered out (opaque shader: clip by noise)
                clip(edge + (n3(q * 9) - 0.5) * 0.6 - 0.1);
            }
            else
            {
                // the cut face: bone (ring) with marrow in the middle, muscle, a fat ring, the skin edge
                float r = t;
                float br = _BoneR * (0.9 + 0.2 * n3(q * 3));
                float marrow = saturate((br * 0.55 - r) * 60);
                float bone = saturate((br - r) * 60) * (1 - marrow);
                float fat = saturate((r - 0.84) * 30) * saturate((0.94 - r) * 30);
                float skin = saturate((r - 0.94) * 30);
                col = lerp(col, _Fat.rgb * (0.8 + 0.4 * n3(q * 18)), fat);
                col = lerp(col, _Blood.rgb * (0.8 + 0.5 * n3(q * 22)), skin);
                col = lerp(col, _Bone.rgb * (0.85 + 0.25 * n3(q * 25)), bone);
                col = lerp(col, _Marrow.rgb * (0.7 + 0.6 * n3(q * 30)), marrow);
                // blood seeping over the face from the edge and the marrow
                float seep = saturate((fbm(q * 2.5) - 0.62) * 5);
                if (_Torn > 0.5)
                {
                    // 1.2.91.21: the flesh picture from three sides, the fat bloody and uneven, the splits deep red (not black)
                    float3 lit = v.uv.y;
                    // the blood soaked edge over the cloth / skin outside frays out (uv.x 0.985 .. 1 = the last bit)
                    float out1 = saturate((t - 0.985) / 0.015);
                    clip(1.02 - out1 - (n3(q * 3.3) * 0.5 + n3(q * 8) * 0.3 + n3(q * 19) * 0.2) * 1.15 * saturate(out1 * 8));
                    if (_MusOn > 0.5)
                    {
                        float3 on = abs(normalize(_Rest > 0.5 ? fr.ex.xyz : mul((float3x3)unity_WorldToObject, v.wn))); on = on * on * on; on /= dot(on, 1);
                        float3 p = v.lp * 6.5;
                        float3 pic = tex2D(_MusTex, p.yz).rgb * on.x + tex2D(_MusTex, p.zx + 0.37).rgb * on.y + tex2D(_MusTex, p.xy + 0.71).rgb * on.z;
                        pic *= _MusGain.rgb;
                        col = lerp(col * 1.25, pic, 0.8 * (1 - fat) * (1 - skin));
                        hgt = hgt * 0.4 + dot(pic, 0.12) * (1 - fat);
                        // blood over the meat: the pale and orange parts of the picture go red
                        pic = float3(pic.r * 0.68, min(pic.gb * 0.75, pic.r * float2(0.17, 0.14)));
                        pic = lerp(pic, pic.r * float3(0.75, 0.05, 0.04), smoothstep(0.3, 0.62, fbm(q * 2.2 + 3.7)));
                    }
                    col = lerp(col, _Muscle.rgb * 0.9, fat * (0.25 + 0.75 * saturate((n3(q * 9) - 0.3) * 2.4)));
                    col = lerp(col, _Muscle.rgb * (0.35 + 0.5 * n3(q * 16)), skin * 0.75);
                    hgt *= lerp(1, 0.5, skin); gloss = 0.64;
                    float3 deep = float3(0.16, 0.009, 0.007);
                    col = lerp(deep, col, smoothstep(0.1, 0.75, lit.x)) * lerp(0.6, 1, lit.x) * _LookTint.rgb;
                    seep *= 0.6;
                }
                col = lerp(col, _Blood.rgb, seep * (1 - bone));
                gloss = lerp(0.72, 0.5, bone);
                gloss = lerp(gloss, 0.88, seep);
                hgt = lerp(hgt, 0.2, bone);
            }
            float3 n = normalize(v.wn) * (face < 0 ? -1 : 1);
            n = bumpFromHeight(v.wp, n, hgt * _Bump);
            // 1.0.25: the torso lining (inside faces only) is a dark flesh red, not near black (0.2)
            if (face < 0) { col *= (_InnerOnly > 0.5 ? 0.55 : 0.2); gloss *= (_InnerOnly > 0.5 ? 0.7 : 0.3); }
            return gpack(col, gloss, n, _Torn > 0.5 ? lerp(0.35, 1, saturate(v.uv.y)) : 1);
        }
#endif
        ENDCG
        }
        Pass
        {
            Tags { "LightMode" = "ShadowCaster" }
            Cull Off
            CGPROGRAM
            #pragma vertex sv
            #pragma fragment sf
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"
            #include "GoreCut.cginc"
            struct s2f { V2F_SHADOW_CASTER; float3 lp : TEXCOORD1; };
            s2f sv(appdata_base v) { s2f o; TRANSFER_SHADOW_CASTER_NORMALOFFSET(o) o.lp = v.vertex.xyz; return o; }
            float4 sf(s2f i) : SV_Target { goreCuts(i.lp, 0); SHADOW_CASTER_FRAGMENT(i) }
            ENDCG
        }
    }
    Fallback Off
}
