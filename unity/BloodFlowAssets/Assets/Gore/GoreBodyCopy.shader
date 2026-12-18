// 1.1.11 (2026-12-13): a copy of the game's "p0/Reflective/Bumped Specular SMap_Decal" (98 % of the cut tries in the 1.1.10 census:
// skin, heads, clothes, armour, rigs, backpacks), made from its compiled DEFERRED pass (EFT shaders bundle, variant LIGHTPROBE_SH,
// names from its parameter table), plus shader holes: up to 16 capsules in WORLD space (_HoleA[i].xyz start, .w radius; _HoleB[i].xyz
// end), moved with their bones every frame by BodyCopy.cs. Nothing of the body is drawn inside them, in the G-buffer and in shadows.
// The name keeps "_Decal": BodyPaint paints any renderer whose shader name has it.
// Not copied: the forward passes (the game draws characters deferred) and GPU instancing (skinned meshes never instance).
Shader "Atsuko/Gore/BodyCopy SMap_Decal"
{
    Properties
    {
        _StencilType ("_StencilType", Float) = 0
        _Color ("Main Color", Color) = (1,1,1,1)
        _SpecMap ("GlossMap", 2D) = "white" {}
        _SpecColor ("Specular Color", Color) = (0.5,0.5,0.5,1)
        _Glossness ("Specularness", Range(0.01, 10)) = 1
        _Specularness ("Glossness", Range(0.01, 10)) = 0.078125
        _ReflectColor ("Reflection Color", Color) = (1,1,1,0.5)
        _MainTex ("Base (RGB) Specular (A)", 2D) = "white" {}
        _Cube ("Reflection Cubemap", Cube) = "" {}
        _BumpMap ("Normalmap", 2D) = "bump" {}
        _SpecVals ("Specular Vals", Vector) = (1.1,2,0,0)
        _DefVals ("Defuse Vals", Vector) = (0.5,0.7,0,0)
        _BumpTiling ("_BumpTiling", Float) = 1
        _DecalPower ("Decal Power", Range(0, 1)) = 0
        _DecalsTex ("Decals", 2D) = "black" {}
        _GoreCull ("Cull (2 = outside only as the game, 0 = the inside drawn too; 1.2.91.19)", Float) = 2
        _GoreInside ("Inside faces: 0 none, 1 flesh near holes and dark cloth further off, 2 flesh everywhere", Float) = 0
        _Temperature ("_Temperature", Vector) = (0.1,0.27,0.4,0)
    }

    CGINCLUDE
    #include "UnityCG.cginc"
    float4 _HoleA[32];
    float4 _HoleB[32];   // .w: stretch (1 = round, up to ~1.8 = an oval along _HoleC.xyz)
    float4 _HoleC[32];   // 1.1.12: xyz the hole's own sideways axis (world, turns with its bone), w its seed
    float _HoleCount;
    // 1.1.14 limb / neck / head cuts (BodyCopy.cs): the body's bone segments (_SegA xyz start, w thickness; _SegB xyz end, w the bits of
    // the cuts it belongs to); cuts (_CutP xyz point, w limb radius; _CutX xyz along the limb, w seed; _CutE xyz a side axis, w 1 = all of
    // it, a head); _CutMode 1 = the body (leave the limb side out), 2 = a falling piece (draw only the limb side)
    float4 _SegA[32];
    float4 _SegB[32];
    float4 _CutP[6];
    float4 _CutX[6];
    float4 _CutE[6];
    float _SegCount, _CutCount, _CutMode;

    float bcHash(float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7))) * 43758.5453); }
    float bcNoise(float3 p)
    {
        float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
        return lerp(lerp(lerp(bcHash(i), bcHash(i + float3(1, 0, 0)), f.x), lerp(bcHash(i + float3(0, 1, 0)), bcHash(i + float3(1, 1, 0)), f.x), f.y),
                    lerp(lerp(bcHash(i + float3(0, 0, 1)), bcHash(i + float3(1, 0, 1)), f.x), lerp(bcHash(i + float3(0, 1, 1)), bcHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
    }
    // nothing drawn inside a hole. 1.1.12 (user: vary the shapes): each hole is measured in its own frame (along the shot w, its
    // sideways axis u, v across), so its shape turns with the body; an oval (stretch along u, same area), big lobes + a fine torn edge
    void bodyHoles(float3 wp)
    {
        for (int i = 0; i < 32; i++)   // 1.2.91.18: was 16 (a jacket asked for 29)
        {
            if (i >= (int)_HoleCount) break;
            float3 a = _HoleA[i].xyz, ab = _HoleB[i].xyz - a;
            float L2 = max(dot(ab, ab), 1e-8);
            // 1.2.88 (user: bodies see-through, heads empty after blasts): flat bottom. The capsule's round inner end reached r past the
            // hole's end, so big holes went through the body (back, sides, the neck and head). Past the inner end nothing is left out.
            float t0 = dot(wp - a, ab) / L2;
            if (t0 > 1.0) continue;
            float t = saturate(t0);
            float3 o = wp - (a + ab * t);
            float s = max(_HoleB[i].w, 1);
            float r = _HoleA[i].w * rsqrt(s);
            // 1.2.91.14 (no change to the look): most pixels lie far from a hole. d (below) is at least |o| / s, so past
            // 1.31 r s = 1.31 R sqrt(s) from the hole's line nothing can be left out: skip before the frame and the noise
            float far = 1.32 * r * s;   // 1.32: a hair of slack over the 1.31 test below
            if (dot(o, o) >= far * far) continue;
            float3 w = ab * rsqrt(L2);
            float3 u = _HoleC[i].xyz; u = normalize(u - w * dot(u, w) + 1e-5);
            float3 v = cross(w, u);
            float x = dot(o, u), y = dot(o, v);
            float d = length(float3(x / s, y, dot(o, w)));
            // 1.2.81 (user: VR far heavier up close): the torn edge moves the rim between 0.7 and 1.3 x r, so the two noises are only
            // needed in that band: past it nothing to leave out, inside it always left out (same look, most pixels skip the noise)
            if (d >= r * 1.31) continue;
            if (d < r * 0.69) { clip(-1); continue; }
            float3 q = float3(x, y, dot(wp - a, w));
            float seed = _HoleC[i].w;
            float lobes = bcNoise(q / max(r * 0.9, 1e-4) + seed);          // a few big bites out of the edge
            float torn = bcNoise(q / max(r * 0.25, 1e-4) + seed * 1.7 + 11); // the fine torn rim
            r *= 0.7 + 0.4 * lobes + 0.2 * torn;   // 0.7-1.3, about 1 on average (the painted torn ring sits at 1)
            clip(d - r);
        }
    }
    void bodyCuts(float3 wp)
    {
        if (_CutCount < 0.5) return;
        // which part of the body this pixel belongs to: the nearest segment, measured in its own thickness
        float best = 1e9, mask = 0;
        for (int k = 0; k < 32; k++)
        {
            if (k >= (int)_SegCount) break;
            float3 a = _SegA[k].xyz, ab = _SegB[k].xyz - a;
            float t = saturate(dot(wp - a, ab) / max(dot(ab, ab), 1e-8));
            float d = length(wp - (a + ab * t)) / max(_SegA[k].w, 1e-3);
            if (d < best) { best = d; mask = _SegB[k].w; }
        }
        bool beyond = false;
        for (int j = 0; j < 6; j++)
        {
            if (j >= (int)_CutCount) break;
            if (fmod(floor(mask / exp2((float)j) + 0.001), 2.0) < 0.5) continue;   // not on this cut's limb
            if (_CutE[j].w > 0.5) { beyond = true; continue; }                       // a head: all of it
            float3 d = wp - _CutP[j].xyz, ax = _CutX[j].xyz, e1 = _CutE[j].xyz, e2 = cross(ax, e1);
            float az = atan2(dot(d, e2), dot(d, e1)), sd = _CutX[j].w;
            float rag = _CutP[j].w * (0.25 * sin(2 * az + sd) + 0.15 * sin(3 * az + 1.7 * sd) + 0.1 * sin(5 * az + 2.3 * sd) + 0.06 * sin(9 * az + 3.1 * sd));
            if (dot(d, ax) > rag) beyond = true;
        }
        if (_CutMode < 1.5) { if (beyond) clip(-1); }
        else if (!beyond) clip(-1);
    }
    ENDCG

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 400

        Pass
        {
            Name "DEFERRED"
            Tags { "LightMode" = "Deferred" }
            Cull [_GoreCull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.0
            #pragma exclude_renderers nomrt
            #pragma multi_compile ___ UNITY_HDR_ON

            sampler2D _MainTex, _SpecMap, _BumpMap, _DecalsTex;
            samplerCUBE _Cube;
            float4 _MainTex_ST, _DecalsTex_ST;
            float4 _SpecColor, _Color, _ReflectColor;
            float _Specularness, _Glossness, _DecalPower;
            float3 _SpecVals, _DefVals;
            float _BumpTiling;
            float4 _Temperature;
            float _ThermalVisionOn;   // game global
            float _GoreInside;

            // 1.2.91.19 (user: opened bodies look transparent in many places): the inside of skin and clothes, seen through an opening. Only
            // the outside was drawn, so past the meat you looked out through the far side. 1 = right by a hole or cut .. 0 = 45 cm off
            float nearHole(float3 wp)
            {
                float m = 1e9;
                for (int i = 0; i < 32; i++)
                {
                    if (i >= (int)_HoleCount) break;
                    float3 a = _HoleB[i].xyz, d = normalize(a - _HoleA[i].xyz + 1e-6);
                    float3 o = wp - a; o -= d * clamp(dot(o, d), 0, 0.3);      // from the hole, along its way in
                    m = min(m, length(o) - _HoleA[i].w);
                }
                for (int j = 0; j < 6; j++) { if (j >= (int)_CutCount) break; m = min(m, length(wp - _CutP[j].xyz) - 0.05); }
                return saturate((0.45 - m) / 0.2);
            }

            struct appdata { float4 vertex : POSITION; float4 tangent : TANGENT; float3 normal : NORMAL; float4 texcoord : TEXCOORD0; float4 texcoord1 : TEXCOORD1; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 uv : TEXCOORD0;       // xy main, zw blood layer (second uv set)
                float4 t0 : TEXCOORD1;       // tangent-to-world rows, world position in w
                float4 t1 : TEXCOORD2;
                float4 t2 : TEXCOORD3;
                float3 viewTS : TEXCOORD4;   // to the camera, tangent space, not normalised
                float3 sh : TEXCOORD5;       // vertex L2 light probe part
            };

            v2f vert(appdata v)
            {
                v2f o;
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv.xy = v.texcoord.xy * _MainTex_ST.xy + _MainTex_ST.zw;
                o.uv.zw = v.texcoord1.xy * _DecalsTex_ST.xy + _DecalsTex_ST.zw;
                float3 wt = normalize(mul((float3x3)unity_ObjectToWorld, v.tangent.xyz));
                float3 wn = UnityObjectToWorldNormal(v.normal);
                float3 wb = cross(wn, wt) * (v.tangent.w * unity_WorldTransformParams.w);
                o.t0 = float4(wt.x, wb.x, wn.x, wp.x);
                o.t1 = float4(wt.y, wb.y, wn.y, wp.y);
                o.t2 = float4(wt.z, wb.z, wn.z, wp.z);
                float3 toCam = _WorldSpaceCameraPos - wp;
                o.viewTS = float3(dot(toCam, wt), dot(toCam, wb), dot(toCam, wn));
                o.sh = SHEvalLinearL2(half4(wn, 1));
                return o;
            }

            void frag(v2f i, float face : VFACE, out half4 g0 : SV_Target0, out half4 g1 : SV_Target1, out half4 g2 : SV_Target2, out half4 g3 : SV_Target3)
            {
                float3 wp = float3(i.t0.w, i.t1.w, i.t2.w);
                bodyHoles(wp);
                bodyCuts(wp);
                float3 V = normalize(_WorldSpaceCameraPos - wp);
                float3 vts = normalize(i.viewTS);

                float4 mainC = tex2D(_MainTex, i.uv.xy);
                float4 dec = tex2D(_DecalsTex, i.uv.zw);
                // the game's blood layer counts only when its corner pixel holds the marker colour (0.13, 0.23, 0.93, 0)
                float4 corner = abs(tex2Dlod(_DecalsTex, float4(0, 0, 0, 0)) - float4(0.13, 0.23, 0.93, 0));
                float valid = all(corner < 0.005) ? 1.0 : 0.0;
                float dp = _ThermalVisionOn > 0 ? _DecalPower * 5.0 : _DecalPower;
                float3 alb = lerp(mainC.rgb, dec.rgb, valid * dp * dec.a) * _Color.rgb;
                float specI = mainC.a * _Glossness;
                float smooth = tex2D(_SpecMap, i.uv.xy).r * _Specularness;

                float4 nm = tex2D(_BumpMap, i.uv.xy * _BumpTiling);
                float2 nxy = float2(nm.w * nm.x, nm.y) * 2 - 1;
                float3 n = float3(nxy, sqrt(1 - min(dot(nxy, nxy), 1)));
                float3 nW = float3(dot(i.t0.xyz, n), dot(i.t1.xyz, n), dot(i.t2.xyz, n));

                if (face < 0 && _GoreInside > 0.5)
                {
                    float k = _GoreInside > 1.5 ? 1 : nearHole(wp);
                    float big = bcNoise(wp * 22), fine = bcNoise(wp * 95);
                    float3 flesh = lerp(float3(0.30, 0.030, 0.022), float3(0.13, 0.010, 0.008), saturate(big * 1.3 - 0.15)) * (0.75 + 0.5 * fine);
                    alb = lerp(mainC.rgb * _Color.rgb * 0.3, flesh, k);
                    mainC.a = lerp(mainC.a * 0.3, 0.25, k); specI = mainC.a * 0.3; smooth = lerp(smooth * 0.5, 0.55, k);
                    n = normalize(float3(0, 0, 1) + float3(fine - 0.5, big - 0.5, 0) * 0.5 * k);
                    nW = -float3(dot(i.t0.xyz, n), dot(i.t1.xyz, n), dot(i.t2.xyz, n));
                    vts.z = -vts.z;
                }

                float3 refl = reflect(-V, nW);
                float3 reflC = mainC.a * texCUBE(_Cube, refl).rgb * _ReflectColor.rgb * (face < 0 && _GoreInside > 0.5 ? 0.3 : 1);

                float fr = 1 - dot(vts, n); fr = fr * fr * 0.5;
                float specF = (_SpecVals.y * fr + _SpecVals.x) * 0.5;
                float3 albF = (_DefVals.y * fr + _DefVals.x) * alb;
                specI *= specF;
                if (_ThermalVisionOn > 0) albF = clamp(albF * _Temperature.z, _Temperature.x, _Temperature.y) + _Temperature.w;

                float3 nN = normalize(nW);
                float3 amb;
                #if UNITY_LIGHT_PROBE_PROXY_VOLUME
                if (unity_ProbeVolumeParams.x == 1.0) amb = SHEvalLinearL0L1_SampleProbeVolume(half4(nN, 1), wp);
                else amb = SHEvalLinearL0L1(half4(nN, 1));
                #else
                amb = SHEvalLinearL0L1(half4(nN, 1));
                #endif
                amb = max(0, amb + i.sh);
                amb = max(0, 1.055 * pow(amb, 0.416667) - 0.055);   // the game works in gamma space

                g0 = half4(albF, 1);
                g1 = half4(specI * _SpecColor.rgb, smooth);
                g2 = half4(nN * 0.5 + 0.5, 1);
                float3 e = reflC * specF + amb * albF;
                #ifndef UNITY_HDR_ON
                e = exp2(-e);
                #endif
                g3 = half4(e, 1);
            }
            ENDCG
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            CGPROGRAM
            #pragma vertex sv
            #pragma fragment sf
            #pragma target 4.0
            #pragma multi_compile_shadowcaster
            struct sv2f { V2F_SHADOW_CASTER; float3 wp : TEXCOORD1; };
            sv2f sv(appdata_base v)
            {
                sv2f o;
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }
            float4 sf(sv2f i) : SV_Target
            {
                bodyHoles(i.wp);
                bodyCuts(i.wp);
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
}
