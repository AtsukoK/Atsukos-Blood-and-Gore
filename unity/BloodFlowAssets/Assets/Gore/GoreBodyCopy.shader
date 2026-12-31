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
        _TintMask ("Tint mask (1.3.4.0: gear on the plain SMap shader)", 2D) = "white" {}
        _GoreCull ("Cull (2 = outside only as the game, 0 = the inside drawn too; 1.2.91.19)", Float) = 2
        _GoreInside ("Inside faces: 0 none, 1 flesh near holes and dark cloth further off, 2 flesh everywhere", Float) = 0
        _BGLayer ("1.3.5.0 layered body: 1 = this copy is the muscle layer under its garment", Float) = 0
        _Temperature ("_Temperature", Vector) = (0.1,0.27,0.4,0)
    }

    CGINCLUDE
    #include "UnityCG.cginc"
    float4 _HoleA[32];
    float4 _HoleB[32];
    float4 _HoleC[32];
    float _HoleCount;
    float4 _SegA[32];
    float4 _SegB[32];
    float4 _CutP[6];
    float4 _CutX[6];
    float4 _CutE[6];
    float _SegCount, _CutCount, _CutMode;
    float4 _RHoleA[32];
    float4 _RHoleB[32];
    float4 _RHoleU[32];
    float4 _RHoleD[32];
    float _SkinPaint;
    void holeFrame(int i, float3 wp, float3 rp, bool hasRest, out float3 p, out float3 a, out float3 ab, out float3 u, out float sc)
    {
        if (_SkinPaint > 0.5 && hasRest && _RHoleA[i].w > 0) { p = rp; a = _RHoleA[i].xyz; ab = _RHoleB[i].xyz - a; u = _RHoleU[i].xyz; sc = _RHoleA[i].w; }
        else { p = wp; a = _HoleA[i].xyz; ab = _HoleB[i].xyz - a; u = _HoleC[i].xyz; sc = 1; }
    }
    bool restOf(float3 rp) { return dot(rp, rp) > 1e-10; }
    sampler3D _VoxTex;
    float4 _VoxMin, _VoxInv;
    float _BGOld;
    float _BGSrcDbg;
    float _GoreInside;
    float _BGMeatTex;
    float _BGCutScale;
    float _BGOpen, _BGOpenHits;
    float voxDmg(float3 rp)
    {
        float3 uvw = (rp - _VoxMin.xyz) * _VoxInv.xyz;
        if (any(uvw < 0) || any(uvw > 1)) return 0;
        return tex3Dlod(_VoxTex, float4(uvw, 0)).b * 16;
    }
    float _VoxOn;

    sampler2D _BGWoundCol, _BGWoundMask, _BGFleshTex, _BGFleshN, _BGBloodMaps;
    float _BGReal, _BGTunnel, _BGSkinMesh, _BGSolid;
    float2 woundUV(float2 q, float R, float seed, float kind, out float inCell)
    {
        float texR = kind < 0.5 ? 0.0525 : 0.1;
        float ang = frac(seed * 0.6180339) * 6.2831853, c = cos(ang), s = sin(ang);
        float2 p = float2(c * q.x - s * q.y, s * q.x + c * q.y) * (texR / max(R, 1e-4));
        inCell = step(abs(p.x), 0.47) * step(abs(p.y), 0.47);
        float cell = floor(frac(seed * 0.381966 + 0.11) * 16);
        float2 cuv = (float2(fmod(cell, 4), floor(cell / 4)) + 0.5 + clamp(p, -0.47, 0.47)) / 4;
        float2 quad = kind < 0.5 ? float2(0, 0.5) : kind < 1.5 ? float2(0.5, 0.5) : float2(0.5, 0);
        return quad + cuv * 0.5;
    }
    float holeKind(int i) { return _BGSkinMesh > 0.5 ? (fmod(_RHoleD[i].w, 2) > 0.5 ? 1 : 0) : 2; }
    float _BGVoxWall, _BGWallDepth;
    float _BGHoleDbg;

    float bcHash(float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7))) * 43758.5453); }
    float bcNoise(float3 p)
    {
        float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
        return lerp(lerp(lerp(bcHash(i), bcHash(i + float3(1, 0, 0)), f.x), lerp(bcHash(i + float3(0, 1, 0)), bcHash(i + float3(1, 1, 0)), f.x), f.y),
                    lerp(lerp(bcHash(i + float3(0, 0, 1)), bcHash(i + float3(1, 0, 1)), f.x), lerp(bcHash(i + float3(0, 1, 1)), bcHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
    }
    float voxEdge(float3 rp, out float rad)
    {
        rad = 0.01;
        float3 uvw = (rp - _VoxMin.xyz) * _VoxInv.xyz;
        if (any(uvw < 0) || any(uvw > 1)) return 1;
        float2 v = tex3Dlod(_VoxTex, float4(uvw, 0)).rg; v = float2((v.r - 0.5) * 0.16, v.g * 0.32);
        rad = max(v.g, 0.003);
        float ks = (_BGOld > 0.5 && rad < 0.03) ? _BGCutScale : 1;
        if (v.r > rad * 0.45 + _VoxInv.w) return v.r + rad * (1 - ks);
        float lobes = bcNoise(rp / max(rad * 0.9, 1e-4) + 3.1), torn = bcNoise(rp / max(rad * 0.25, 1e-4) + 14.2);
        float full = rad * (0.7 + 0.4 * lobes + 0.2 * torn);
        return v.r + rad - max(full * ks, min(full, _VoxInv.w * 0.8));
    }
    void bodyHoles(float3 wp0, float3 rp, out int tun, out float3 tq, bool wall, out int wh, bool back)
    {
        tun = -1; tq = 0; wh = -1;
        bool cut = false; float whBest = 1e9;
        bool plug = wall && _BGSolid < 0.5 && _BGOld > 0.5 && _BGMeatTex > 0.5 && (_GoreInside > 0.5 || _BGSkinMesh > 0.5), cutOpen = false;
        wall = wall && _BGVoxWall > 0.5 && _VoxOn > 0.5;
        bool hasRest = restOf(rp);
        bool nearSmall = false, nearBig = false, nearTight = false;
        for (int i = 0; i < 32; i++)
        {
            if (i >= (int)_HoleCount) break;
            float3 wp, a, ab, u0; float sc;
            holeFrame(i, wp0, rp, hasRest, wp, a, ab, u0, sc);
            float L2 = max(dot(ab, ab), 1e-8);
            float t0 = dot(wp - a, ab) / L2;
            if (t0 > 1.0) continue;
            float t = clamp(t0, -0.08 / max(sc, 1e-5) * rsqrt(L2), 1);
            float3 o = wp - (a + ab * t);
            float s = max(_HoleB[i].w, 1);
            float r = _HoleA[i].w / sc * rsqrt(s);
            float far = 1.32 * r * s;
            if (_BGReal > 0.5) far *= (_HoleA[i].w < 0.03 && _BGTunnel > 0.5) ? 2.2 : 1.25;
            if (dot(o, o) >= far * far) continue;
            float3 w = ab * rsqrt(L2);
            float3 u = u0; u = normalize(u - w * dot(u, w) + 1e-5);
            float3 v = cross(w, u);
            float x = dot(o, u), y = dot(o, v);
            float d = length(float3(x / s, y, dot(o, w)));
            if (_BGReal > 0.5 && _HoleA[i].w < 0.03 && _BGTunnel > 0.5)
            {
                float inC; float2 wuv = woundUV(float2(x, y) * sc, _HoleA[i].w, _HoleC[i].w, holeKind(i), inC);
                if (d < r * 2.2) nearSmall = true;
                if (inC > 0.5 && tex2Dlod(_BGWoundMask, float4(wuv, 0, 1)).r > 0.5)
                {
                    if (_BGTunnel < 0.5) { cut = true; if (wall && hasRest && _RHoleA[i].w > 0 && d / r < whBest) { whBest = d / r; wh = i; } }
                    else if (_BGTunnel > 0.5) { if (tun < 0) { tun = i; tq = float3(x, y, dot(wp - a, w) - _RHoleU[i].w * sqrt(L2)) * sc; } } else clip(-1);
                }
                continue;
            }
            if (_BGOld < 0.5 && _HoleA[i].w < 0.03 && _RHoleD[i].w < 1.5)
            {
                if (d >= r * 1.2) continue;
                nearBig = true; nearTight = true;
                if (wall && hasRest && _RHoleA[i].w > 0 && d / r < whBest) { whBest = d / r; wh = i; }
                float3 q = float3(x, y, dot(wp - a, w));
                float fr = bcNoise(q / max(r * 0.3, 1e-4) + _HoleC[i].w * 1.7 + 11), ff = bcNoise(q / max(r * 0.08, 1e-4) + _HoleC[i].w * 2.3 + 5);
                if (d < r * (0.62 + 0.1 * fr + 0.08 * ff)) cut = true;
                continue;
            }
            if (_BGReal > 0.5)
            {
                if (d >= r * 1.6) continue;
                nearBig = true;
                if (wall && hasRest && _RHoleA[i].w > 0 && d / r < whBest) { whBest = d / r; wh = i; }
                float inB; float2 buv = woundUV(float2(x / s, y) * sc, r * sc, _HoleC[i].w, max(holeKind(i), 1), inB);
                if (inB > 0.5 && tex2Dlod(_BGWoundMask, float4(buv, 0, 1)).r > 0.5) cut = true;
                continue;
            }
            if (d >= r * 1.31) continue;
            bool plain = _HoleA[i].w < 0.03 && _RHoleD[i].w < 1.5;
            if (back && _RHoleD[i].w < 1.5 && _HoleA[i].w < 0.05 && frac(_RHoleD[i].w) < 0.12) continue;
            float ks = (_BGOld > 0.5 && plain) ? _BGCutScale : 1;
            if (wall && hasRest && _RHoleA[i].w > 0 && d / r < whBest) { whBest = d / r; wh = i; }
            bool opens = _RHoleD[i].w > 1.5 || _HoleA[i].w >= 0.05;
            if (d < r * 0.69 * ks) { cut = true; if (opens) cutOpen = true; continue; }
            float3 q = float3(x, y, dot(wp - a, w));
            float seed = _HoleC[i].w;
            float lobes = bcNoise(q / max(r * 0.9, 1e-4) + seed);
            float torn = bcNoise(q / max(r * 0.25, 1e-4) + seed * 1.7 + 11);
            r *= (0.7 + 0.4 * lobes + 0.2 * torn) * ks;
            if (d < r) { cut = true; if (opens) cutOpen = true; }
        }
        if (_VoxOn > 0.5 && hasRest && tun < 0 && !nearSmall) { float vr; float ve = voxEdge(rp, vr); if (!(back && vr < 0.05) && ve < (nearTight ? -0.6 * vr : (_BGReal > 0.5 && nearBig) ? -0.35 * vr : 0)) { cut = true; if (vr >= 0.05) cutOpen = true; } }
        if (!cut && _VoxOn > 0.5 && _BGOpen > 0.5 && hasRest) { float od = voxDmg(rp); if (od > _BGOpenHits - 0.4 + 0.6 * (bcNoise(rp * 160) - 0.5)) cut = true; }
        if (!cut) wh = -1;
        else if (plug && !cutOpen) wh = -3;
        else if (wh < 0) { if (wall && hasRest) wh = -2; else clip(-1); }
    }
    void bodyCuts(float3 wp)
    {
        if (_CutCount < 0.5) return;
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
            if (fmod(floor(mask / exp2((float)j) + 0.001), 2.0) < 0.5) continue;
            if (_CutE[j].w > 0.5) { beyond = true; continue; }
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
            Stencil { Ref 1 WriteMask 3 Comp Always Pass Replace }
            Cull [_GoreCull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 5.0
            #if defined(UNITY_REVERSED_Z)
            #define BG_DEPTH_OUT SV_DepthLessEqual
            #else
            #define BG_DEPTH_OUT SV_DepthGreaterEqual
            #endif
            #pragma exclude_renderers nomrt
            #pragma multi_compile ___ UNITY_HDR_ON

            sampler2D _MainTex, _SpecMap, _BumpMap, _DecalsTex, _TintMask;
            samplerCUBE _Cube;
            float4 _MainTex_ST, _DecalsTex_ST;
            float4 _SpecColor, _Color, _ReflectColor;
            float _Specularness, _Glossness, _DecalPower;
            float3 _SpecVals, _DefVals;
            float _BumpTiling;
            float4 _Temperature;
            float _ThermalVisionOn;
            float _BGLayer, _BGLayerInset;

            sampler2D _BGRimPhoto;
            float _BGSkinPaint, _BGRimPhotoOn, _BGRimPhotoBig, _BGRimBright, _BGEdge, _BGSmallLook, _BGRunScale, _BGSoakDim, _BGSolidBody, _BGSolidDark, _BGSolidRim;
            float4 _BGRunFresh, _BGRunDark, _BGFleshTint;
            float _BloodFlowTime, _BloodFlowNoDry, _BloodFlowDryMul;
            float spH(float n) { return frac(sin(n) * 43758.5453); }
            float spN(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                float a = spH(dot(i, float2(1, 57))), b = spH(dot(i + float2(1, 0), float2(1, 57))), c = spH(dot(i + float2(0, 1), float2(1, 57))), d = spH(dot(i + float2(1, 1), float2(1, 57)));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }
            float2 spTurn(float2 p, float a) { float c = cos(a), s = sin(a); return float2(c * p.x - s * p.y, s * p.x + c * p.y); }
            float spRuns(float2 p, float R, float seed, float grow, out float thick)
            {
                thick = 0;
                float u = p.x;
                if (abs(u) > R * 1.05) return 0;
                if (p.y < -0.004 || p.y > R + 0.28 * grow * _BGRunScale + 0.01) return 0;
                float colW = 0.014, k = floor(u / colW), best = 0;
                for (int j = -1; j <= 1; j++)
                {
                    float kk = k + j, h = spH(kk * 7.13 + seed);
                    if (h < 0.3) continue;
                    float uc = (kk + 0.5) * colW + (spH(kk * 3.1 + seed * 2) - 0.5) * colW * 0.6;
                    if (abs(uc) > R * 0.97) continue;
                    float top = sqrt(max(R * R - uc * uc, 0)) - 0.004;
                    float len = (0.06 + 0.22 * spH(kk * 1.7 + seed * 3)) * grow * _BGRunScale;
                    float v = p.y - top;
                    if (v < 0 || v > len + 0.01) continue;
                    float wob = (spN(float2(v * 18 + kk * 5 + seed, 0.5)) - 0.5) * 0.009 + (spN(float2(v * 60 + kk, 1.5)) - 0.5) * 0.002;
                    float w0 = (0.0025 + 0.004 * spH(kk * 9.7 + seed)) * lerp(1.4, 0.55, saturate(v / max(len, 0.01)));
                    float tip = saturate((len - v) / 0.008);
                    float drop = saturate(1 - length(float2(u - uc - wob, (v - len) * 0.8)) / (w0 * 1.6)) * step(len - 0.006, v);
                    float c = max(saturate((w0 - abs(u - uc - wob)) / 0.0012) * tip, saturate(drop * 3));
                    if (c > best) { best = c; thick = lerp(0.6, 0.25, saturate(v / max(len, 0.01))); }
                }
                return best;
            }
            float skinRim(float3 wp0, float3 rp, out float3 col, out float gloss, out float4 wnd)
            {
                col = 0; gloss = 0.5; wnd = 0;
                float bKind = 2, bWR = 0.01;
                if (_HoleCount < 0.5) return 0;
                bool hasRest = restOf(rp);
                float3 restN = cross(ddx(rp), ddy(rp));
                float bestE = 1e9, nextE = 1e9, bRun = 0, bK = 1, bR = 0.01, bSeed = 0, bBorn = 0, bS = 1;
                float2 bpf = 0, bpr = float2(0, -1);
                float3 bq = 0; float br = 0.01, bsc = 1;
                float runReach = 0.3 * max(_BGRunScale, 0.1) + 0.12;
                for (int i = 0; i < 32; i++)
                {
                    if (i >= (int)_HoleCount) break;
                    float3 p, a, ab, u; float sc;
                    holeFrame(i, wp0, rp, hasRest, p, a, ab, u, sc);
                    float L2 = max(dot(ab, ab), 1e-10);
                    float3 w = ab * rsqrt(L2);
                    float3 S = a + ab * _RHoleU[i].w;
                    float3 o = p - S;
                    float R = _HoleA[i].w / sc, s = max(_HoleB[i].w, 1);
                    float reach = R * sqrt(s) * 1.32 + runReach / sc;
                    if (dot(o, o) > reach * reach) continue;
                    float hgt = dot(o, w);
                    float3 pin = o - w * hgt;
                    if (abs(hgt) * sc > 0.03 + dot(pin, pin) * sc * sc * 3) continue;
                    float3 uu = normalize(u - w * dot(u, w) + 1e-5), vv = cross(w, uu);
                    float x = dot(pin, uu), y = dot(pin, vv);
                    float r = R * rsqrt(s);
                    float d = length(float2(x / s, y));
                    float3 q = float3(x, y, dot(p - a, w));
                    float seed = _HoleC[i].w;
                    float lobes = bcNoise(q / max(r * 0.9, 1e-4) + seed), torn = bcNoise(q / max(r * 0.25, 1e-4) + seed * 1.7 + 11);
                    float ks = (_BGOld > 0.5 && _HoleA[i].w < 0.03 && _RHoleD[i].w < 1.5) ? _BGCutScale : 1;
                    float rn = r * (0.7 + 0.4 * lobes + 0.2 * torn) * ks;
                    if (_BGOld < 0.5 && _HoleA[i].w < 0.03 && _RHoleD[i].w < 1.5)
                        rn = r * (0.62 + 0.1 * bcNoise(q / max(r * 0.3, 1e-4) + seed * 1.7 + 11) + 0.08 * bcNoise(q / max(r * 0.08, 1e-4) + seed * 2.3 + 5));
                    float e = (d - rn) * sc;
                    if (e >= bestE) nextE = min(nextE, e);
                    if (e < bestE)
                    {
                        nextE = bestE;
                        bestE = e; bK = ks; bR = R * sc * ks;
                        bSeed = seed; bBorn = _RHoleB[i].w; bsc = sc; bKind = holeKind(i); if (bKind < 0.5 && (_HoleA[i].w >= 0.03 || _BGTunnel < 0.5)) bKind = 1; bWR = _HoleA[i].w;
                        bpf = float2(x, y) * sc;
                        float3 D = (_SkinPaint > 0.5 && hasRest && _RHoleA[i].w > 0) ? _RHoleD[i].xyz : float3(0, -1, 0);
                        float3 dn = D - w * dot(D, w);
                        bRun = smoothstep(0.35, 0.8, length(dn));
                        dn = dot(dn, dn) > 1e-6 ? normalize(dn) : vv;
                        float3 rt = cross(w, dn);
                        bpr = float2(dot(pin, rt), dot(pin, dn)) * sc;
                    }
                }
                if (_VoxOn > 0.5 && hasRest)
                {
                    float vr, ve = voxEdge(rp, vr);
                    float sc0 = _RHoleA[0].w > 0 ? _RHoleA[0].w : 1;
                    ve *= sc0;
                    if (ve < 0.079 && ve < bestE)
                    {
                        if (bestE > 1e8 || ve < bestE - 0.006) { bK = (_BGOld > 0.5 && vr < 0.03) ? _BGCutScale : 1; bR = vr * sc0 * bK; }
                        bool alone = bestE > 1e8 || ve < bestE - 0.006;
                        if (bestE > 1e8) { bSeed = frac(dot(floor(rp * 25), float3(0.131, 0.217, 0.173))) * 90; bBorn = _BloodFlowTime - 30; bpf = float2(dot(rp, float3(0.8, 0.6, 0)), dot(rp, float3(0, 0.6, 0.8))) * 7; bpr = float2(9, 9); }
                        if (alone && _BGSolidBody * _BGSolidRim > 0.01 && dot(restN, restN) > 1e-20)
                        {
                            float3 N = normalize(restN), uv0 = (rp - _VoxMin.xyz) * _VoxInv.xyz; float hc = _VoxInv.w * 0.5;
                            #define VXD(o) tex3Dlod(_VoxTex, float4(uv0 + (o) * _VoxInv.xyz, 0)).r
                            float3 g = float3(VXD(float3(hc, 0, 0)) - VXD(float3(-hc, 0, 0)), VXD(float3(0, hc, 0)) - VXD(float3(0, -hc, 0)), VXD(float3(0, 0, hc)) - VXD(float3(0, 0, -hc)));
                            g -= N * dot(g, N);
                            if (dot(g, g) > 1e-8)
                            {
                                g = normalize(g); float3 mid = rp - g * max(ve / max(sc0, 1e-4) + vr * bK, 0);
                                float3 U = normalize(cross(N, abs(N.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0))), V = cross(N, U);
                                bSeed = frac(dot(floor(mid * 20 + 0.5), float3(0.131, 0.217, 0.173))) * 90;
                                bpf = float2(dot(g, U), dot(g, V)) * max(ve + bR, 0.001);
                            }
                        }
                        bestE = ve;
                    }
                }
                float found = bestE < 1e8 ? 1 : 0;
                float e = found > 0 ? bestE : 1;
                float seed = bSeed;
                float Rm = max(bR, 0.004);
                float E = max(_BGEdge, 0.25);
                float W = min(0.045 * E / 1.3, max(Rm, 0.01) * 3.2);
                float smallK = _BGSmallLook * (1 - smoothstep(0.022, 0.045, Rm));
                W = lerp(W, max(Rm, 0.006) * 1.1, smallK);
                float flap = _BGSolidBody * _BGSolidRim * smallK * (_BGRimPhotoOn > 0.5 ? 1 : 0);
                W = lerp(W, max(Rm, 0.006) * 1.8, flap);
                float ang = atan2(bpf.y, bpf.x) / 6.2831853;
                float h1 = spH(seed * 3.7 + 1.3), h2 = spH(seed * 5.1 + 2.9), h3 = spH(seed * 7.9 + 0.7);
                ang = (h2 > 0.5 ? -ang : ang) + h1;
                float kq = 1 + floor(h3 * 3);
                ang += 0.05 * sin(6.2831853 * (ang * kq + h3));
                float rr = e / W * (1 + 0.18 * (spN(float2(ang * 9 + seed, 3.3)) - 0.5));
                float h4 = spH(seed * 11.3 + 4.1), h5 = spH(seed * 13.7 + 6.3);
                float strip = _BGRimPhotoBig < 0.5 ? floor(h4 * 15.999) : (Rm > 0.09 && h5 < 0.4) ? 12 + floor(h4 * 3.999) : floor(h4 * 11.999);
                float2 puv = float2(ang, (strip * 64 + 2 + saturate(rr) * 59) / 1024);
                float2 cuv = float2(ang, saturate(rr) * 59 / 1024);
                float2 gx = ddx(cuv), gy = ddy(cuv);
                gx.x -= round(gx.x); gy.x -= round(gy.x);
                float4 ph = 0;
                if (_BGRimPhotoOn > 0.5) ph = tex2Dgrad(_BGRimPhoto, puv, gx, gy);
                if (found < 0.5) return 0;

                float realK = _BGReal;
                if (realK > 0)
                {
                    float inC; float2 wuv = woundUV(bpf, bWR, seed, bKind, inC);
                    float fade = bKind > 1.5 ? 1 - smoothstep(Rm * 0.8, Rm * 2.6, e) : 1;
                    wnd = float4(wuv, realK * inC * fade, bKind);
                }
                float4 bm = tex2D(_BGBloodMaps, bpf / 0.09 + seed * 0.37);
                float now = _BloodFlowTime, age = max(now - bBorn, 0);
                float dry = saturate(age / max(240 * (_BloodFlowDryMul > 0 ? _BloodFlowDryMul : 1), 1)) * (1 - _BloodFlowNoDry);
                float2 qq = bpf / 0.03;
                float fib = spN(bpf * 300 + seed) * 0.6 + spN(bpf * 900 + seed) * 0.4;
                float clot = saturate((spN(qq * 2.5 + seed) * 0.7 + spN(qq * 7 + seed * 2) * 0.3 - 0.45) * 3);
                float3 fresh = _BGRunFresh.rgb, dark = _BGRunDark.rgb;
                float cov = 0;
                float soakW = 0.035 * (0.6 + 0.8 * spN(qq * 0.9 + seed * 4)) * (0.7 + 0.6 * saturate(Rm / 0.12)) * lerp(1, _BGOld > 0.5 ? 0.3 : 0.17, smallK) * lerp(1, bK, 0.75);
                float soak = _BGOld > 0.5 ? saturate((soakW - e) / 0.012 + (fib - 0.5) * 0.8) : saturate((soakW - e) / 0.018 + (fib - 0.5) * 0.3);
                float wet = saturate(1 - e / max(soakW, 0.01));
                if (soak > 0)
                {
                    col = lerp(fresh, dark, wet * 0.8 + clot * 0.2) * _BGSoakDim * lerp(1, 0.7, smallK);
                    cov = soak * lerp(0.75, 1, wet); gloss = _BGOld > 0.5 ? lerp(0.4, 0.85, wet) : lerp(0.25, 0.55, wet);
                    col *= lerp(1, lerp(bm.r * 2, bm.b * 2, dry), 0.55 * _BGReal);
                    col = lerp(col, col * 0.45, bm.a * dry * _BGReal);
                    gloss = lerp(gloss, gloss * (0.55 + 0.9 * bm.g), _BGReal * (1 - dry));
                }
                float wipe = (1 - _BGOld) * smallK * saturate(1 - e / 0.0028) * (0.55 + 0.45 * fib);
                if (wipe > 0) { col = lerp(cov > 0 ? col : float3(0.05, 0.025, 0.02), float3(0.035, 0.016, 0.012), wipe * 0.8); cov = max(cov, wipe * 0.9); }
                float rt;
                float growR = 1 - pow(1 - saturate(age / 7), 2);
                float rc = bRun > 0.05 ? spRuns(float2(bpr.x, bpr.y), Rm, seed, growR * bRun, rt) : 0;
                rc *= saturate((nextE - bestE) / 0.012);
                if (rc > 0)
                {
                    float3 rcol = lerp(fresh * lerp(1, 1.15, saturate((0.2 - fresh.r) * 20)), dark, rt);
                    col = lerp(col, rcol, rc * (cov > 0 ? 0.6 : 1)); cov = max(cov, rc * 0.95); gloss = lerp(gloss, _BGOld > 0.5 ? 0.92 : 0.7, rc);
                }
                float3 pcol; float pa;
                float praw = saturate(-e / (0.004 * E));
                if (_BGRimPhotoOn > 0.5)
                {
                    float4 phc = rr < 1.02 ? ph : 0;
                    float tone = lerp(0.8, 1.15, spH(seed * 17.1 + 2.2));
                    pcol = phc.rgb * 1.1 * tone;
                    pcol = lerp(pcol, lerp(phc.rgb * 0.6, dark * 1.1, 0.35 + clot * 0.25), praw);
                    pa = max(phc.a, praw);
                    pa = max(pa, saturate((0.12 - rr) * 8) * (1 - 0.7 * smallK * (1 - flap)));
                }
                else
                {
                    float skinW = (0.011 + 0.008 * spN(qq * 3 + seed * 6)) * E * lerp(1, 0.5, smallK);
                    float3 skin = float3(0.36, 0.15, 0.12) * (0.75 + 0.35 * spN(qq * 11 + seed));
                    skin = lerp(skin, fresh * 1.5, clot * 0.5);
                    float3 flesh = lerp(float3(0.42, 0.045, 0.035) * (0.75 + 0.5 * fib), dark * 1.2, clot * 0.25);
                    float raw = saturate((0.0035 * E - e) / (0.0015 * E));
                    pcol = lerp(skin, flesh, raw);
                    pa = saturate((skinW - e) / (0.003 * E) + (fib - 0.5) * 1.2);
                }
                float fray = saturate((spN(bpf * 700 + seed * 3) * 0.7 + spN(bpf * 2200 + seed * 5) * 0.3 - 0.4) * 3);
                pa = lerp(pa, pa * lerp(0.25, 1, fray), smallK * (1 - flap) * saturate(rr * 1.6));
                pcol = lerp(pcol, pcol * lerp(float3(0.62, 0.42, 0.4), float3(0.85, 0.68, 0.64), flap), smallK);
                pcol = lerp(pcol, dark * 0.45, praw * smallK);
                pcol *= _BGRimBright;
                pa *= 1 - 0.85 * realK;
                col = lerp(col, pcol, pa); cov = max(cov, pa);
                gloss = lerp(gloss, lerp(0.55, 0.92, saturate(max(ph.r, ph.g) * 1.4)), pa);

                if (_BGSolidBody > 0.5) col = lerp(float3(0.19, 0.014, 0.011) * (0.7 + 0.5 * fib), col, saturate((max(col.r, col.g) - 0.06) / 0.16));
                if (_BGSolidBody > 0.5)
                {
                    float crowd = max(1 - smoothstep(0.004, 0.016, nextE), _VoxOn > 0.5 && hasRest ? smoothstep(1.3, 2.6, voxDmg(rp)) : 0);
                    col = lerp(col, float3(0.24, 0.018, 0.014) * (0.75 + 0.5 * fib), crowd * 0.7);
                    cov *= 1 - 0.6 * crowd;
                    col = lerp(col, float3(0.27, 0.02, 0.015) * (0.8 + 0.4 * fib), rc * 0.7);
                }
                col = lerp(col, _BGSolidBody > 0.5 ? float3(0.1, 0.012, 0.009) : float3(0.03, 0.007, 0.005) * 1.25, dry * 0.6);
                gloss = lerp(gloss, 0.45, dry);
                col *= _BGFleshTint.rgb;
                return saturate(cov);
            }

            float3 fleshTex(float2 uv, out float3 n)
            {
                float3 c = tex2D(_BGFleshTex, uv).rgb;
                float3 t = tex2D(_BGFleshN, uv).rgb * 2 - 1;
                n = normalize(float3(t.x, t.y, max(t.z, 0.2)));
                return float3(pow(c.r, 1.2) * 0.78, pow(c.g, 1.45) * 0.46, pow(c.b, 1.45) * 0.44);
            }

            float nearHole(float3 wp)
            {
                float m = 1e9;
                for (int i = 0; i < 32; i++)
                {
                    if (i >= (int)_HoleCount) break;
                    float3 a = _HoleB[i].xyz, d = normalize(a - _HoleA[i].xyz + 1e-6);
                    float3 o = wp - a; o -= d * clamp(dot(o, d), 0, 0.3);
                    m = min(m, length(o) - _HoleA[i].w);
                }
                for (int j = 0; j < 6; j++) { if (j >= (int)_CutCount) break; m = min(m, length(wp - _CutP[j].xyz) - 0.05); }
                return saturate((0.45 - m) / 0.2);
            }

            struct appdata { float4 vertex : POSITION; float4 tangent : TANGENT; float3 normal : NORMAL; float4 texcoord : TEXCOORD0; float4 texcoord1 : TEXCOORD1; float3 rest : TEXCOORD6; };
            struct v2f
            {
                noperspective centroid float4 pos : SV_POSITION;
                float4 uv : TEXCOORD0;
                float4 t0 : TEXCOORD1;
                float4 t1 : TEXCOORD2;
                float4 t2 : TEXCOORD3;
                float3 viewTS : TEXCOORD4;
                float3 sh : TEXCOORD5;
                float3 rp : TEXCOORD6;
            };

            v2f vert(appdata v)
            {
                v2f o;
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = UnityObjectToClipPos(v.vertex);
                if (_BGLayer > 0.5) { wp -= UnityObjectToWorldNormal(v.normal) * _BGLayerInset; o.pos = mul(UNITY_MATRIX_VP, float4(wp, 1)); }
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
                o.rp = v.rest;
                return o;
            }

            void frag(v2f i, float face : VFACE, out half4 g0 : SV_Target0, out half4 g1 : SV_Target1, out half4 g2 : SV_Target2, out half4 g3 : SV_Target3, out float od : BG_DEPTH_OUT)
            {
                float3 wp = float3(i.t0.w, i.t1.w, i.t2.w);
                float3 dWx = ddx(wp), dWy = ddy(wp), dRx = ddx(i.rp), dRy = ddy(i.rp);
                int tun; float3 tq; int wh;
                od = i.pos.z;
                if (_BGLayer > 0.5)
                {
                    if (!restOf(i.rp) || face < 0) clip(-1);
                    bodyCuts(wp);
                    float best = 1e9, bOpen = 0, bSeed = 0;
                    for (int k = 0; k < 32; k++)
                    {
                        if (k >= (int)_HoleCount) break;
                        if (_RHoleA[k].w <= 0) continue;
                        float3 lp, la, lab, lu; float lsc;
                        holeFrame(k, wp, i.rp, true, lp, la, lab, lu, lsc);
                        float lL2 = max(dot(lab, lab), 1e-10);
                        float lt0 = dot(lp - la, lab) / lL2;
                        if (lt0 > 1.2) continue;
                        float3 lw = lab * rsqrt(lL2), lo = lp - la; lo -= lw * dot(lo, lw);
                        float ldn = length(lo) / max(_HoleA[k].w / max(lsc, 1e-5), 1e-4);
                        if (ldn < best) { best = ldn; bOpen = _RHoleD[k].w > 1.5 ? 1 : 0; bSeed = _HoleC[k].w; }
                    }
                    float lvr = 0.01, lve = _VoxOn > 0.5 ? voxEdge(i.rp, lvr) : 1;
                    float dn = min(best, lve < 0.5 ? 1 + lve / max(lvr, 1e-3) : 9);
                    if (dn > 2.4) clip(-1);
                    float3 lP = i.rp;
                    float lnz = bcNoise(lP * 140 + bSeed);
                    float jag = 0.5 * bcNoise(lP * 90 + bSeed + 21) + 0.3 * bcNoise(lP * 280 + bSeed * 1.3 + 7) + 0.2 * bcNoise(lP * 760 + bSeed * 2.1 + 3);
                    jag = saturate((jag - 0.5) * 1.8 + 0.5);
                    if (bOpen > 0.5 && best < 0.8 * (0.6 + 0.8 * jag)) clip(-1);
                    float lod = (_VoxOn > 0.5 && _BGOpen > 0.5) ? voxDmg(i.rp) : 0;
                    if (lod > _BGOpenHits + 0.8 * (jag - 0.5)) clip(-1);
                    float lopen = saturate((lod - _BGOpenHits * 0.5) / max(_BGOpenHits, 1));
                    float3 wnL = normalize(float3(i.t0.z, i.t1.z, i.t2.z));
                    float3 tw3 = pow(abs(wnL), 3); tw3 /= max(dot(tw3, 1), 1e-4);
                    float3 Q = lP / 0.09 + bSeed, f1, f2, f3;
                    float3 mus = fleshTex(Q.yz, f1) * tw3.x + fleshTex(Q.zx, f2) * tw3.y + fleshTex(Q.xy, f3) * tw3.z;
                    float3 fn = normalize(f1 * tw3.x + f2 * tw3.y + f3 * tw3.z);
                    mus = lerp(mus, float3(0.50, 0.36, 0.33), saturate((bcNoise(lP * float3(90, 260, 90) + bSeed + 5) - 0.72) * 4) * 0.3);
                    float chan = 1 - smoothstep(0.18, 0.55, dn + (lnz - 0.5) * 0.15);
                    float torn = smoothstep(0.35, 0.6, dn) * (1 - smoothstep(0.85, 1.15, dn));
                    float occl = saturate((dn - 0.95) / 0.9);
                    float fib1 = bcNoise(lP * float3(420, 140, 420) + bSeed), fib2 = bcNoise(lP * 900 + bSeed * 2);
                    mus = lerp(dot(mus, float3(0.3, 0.59, 0.11)).xxx, mus, 0.92) * (0.72 + 0.4 * fib1) * (0.85 + 0.3 * fib2);
                    float clotL = saturate((bcNoise(lP * 260 + bSeed + 9) - 0.4) * 2.5) * smoothstep(0.6, 1.0, dn);
                    mus = lerp(mus, float3(0.10, 0.015, 0.012), clotL * 0.6);
                    torn = max(torn, lopen * 0.8);
                    float3 lc = mus * lerp(1, 0.8, torn);
                    lc = lerp(lc, float3(0.16, 0.012, 0.01), lopen * 0.6);
                    lc = lerp(lc, float3(0.045, 0.006, 0.005), chan * (bOpen > 0.5 ? 0.3 : 0.92));
                    float3 nL = normalize(wnL + (fn.x * float3(1, 0, 0) + fn.y * float3(0, 1, 0)) * 0.25);
                    float3 lamb = SHEvalLinearL0L1(half4(nL, 1));
                    lamb = max(0, lamb + i.sh);
                    lamb = max(0, 1.055 * pow(lamb, 0.416667) - 0.055);
                    lamb *= lerp(1.0, 0.18, occl) * lerp(1, 0.35, chan) * lerp(1, 0.7, smoothstep(0.55, 1.0, dn));
                    float3 lalb = _DefVals.x * lc;
                    if (_BGHoleDbg > 0.5) lalb = float3(0.2, 0.4, 1.0);
                    g0 = half4(lalb, 1);
                    g1 = half4(0.045, 0.045, 0.045, lerp(0.55, 0.75, torn) * (1 - 0.5 * occl));
                    g2 = half4(nL * 0.5 + 0.5, 1);
                    float3 le = lamb * lalb;
                    #ifndef UNITY_HDR_ON
                    le = exp2(-le);
                    #endif
                    g3 = half4(le, 1);
                    return;
                }
                bodyHoles(wp, i.rp, tun, tq, face > 0, wh, face < 0);
                bool plugged = wh == -3; if (plugged) wh = -1;
                bodyCuts(wp);
                float3 V = normalize(_WorldSpaceCameraPos - wp);
                float3 vts = normalize(i.viewTS);

                float4 mainC = tex2D(_MainTex, i.uv.xy);
                float4 dec = tex2D(_DecalsTex, i.uv.zw);
                float4 corner = abs(tex2Dlod(_DecalsTex, float4(0, 0, 0, 0)) - float4(0.13, 0.23, 0.93, 0));
                float valid = all(corner < 0.005) ? 1.0 : 0.0;
                float dp = _ThermalVisionOn > 0 ? _DecalPower * 5.0 : _DecalPower;
                float3 alb = lerp(mainC.rgb, dec.rgb, valid * dp * dec.a) * lerp(1, _Color.rgb, tex2D(_TintMask, i.uv.xy).r);
                float specI = mainC.a * _Glossness;
                float smooth = tex2D(_SpecMap, i.uv.xy).r * _Specularness;

                float4 nm = tex2D(_BumpMap, i.uv.xy * _BumpTiling);
                float2 nxy = float2(nm.w * nm.x, nm.y) * 2 - 1;
                float3 n = float3(nxy, sqrt(1 - min(dot(nxy, nxy), 1)));
                float3 nW = float3(dot(i.t0.xyz, n), dot(i.t1.xyz, n), dot(i.t2.xyz, n));

                float insideK = 0;
                if (face < 0 && _GoreInside > 0.5)
                {
                    float k = _GoreInside > 1.5 ? 1 : nearHole(wp);
                    float big = bcNoise(wp * 22), fine = bcNoise(wp * 95);
                    float3 flesh = lerp(float3(0.30, 0.030, 0.022), float3(0.13, 0.010, 0.008), saturate(big * 1.3 - 0.15)) * (0.75 + 0.5 * fine);
                    float3 fn = float3(0, 0, 1);
                    if (_BGReal > 0.5)
                    {
                        float3 P = restOf(i.rp) ? i.rp : wp;
                        float3 gn = abs(float3(i.t0.z, i.t1.z, i.t2.z));
                        float2 fuv = (gn.x > gn.y && gn.x > gn.z ? P.yz : gn.y > gn.z ? P.xz : P.xy) / 0.09;
                        flesh = fleshTex(fuv, fn) * (0.7 + 0.5 * big);
                    }
                    else if (_BGMeatTex > 0.5)
                    {
                        float3 P = restOf(i.rp) ? i.rp : wp;
                        float3 gn = abs(float3(i.t0.z, i.t1.z, i.t2.z));
                        float2 fuv = (gn.x > gn.y && gn.x > gn.z ? P.yz : gn.y > gn.z ? P.xz : P.xy) / 0.09;
                        float3 c = tex2D(_BGFleshTex, fuv).rgb;
                        flesh = float3(pow(c.r, 1.2) * 0.78, pow(c.g, 1.45) * 0.46, pow(c.b, 1.45) * 0.44) * (0.7 + 0.4 * big) * (0.85 + 0.3 * fine);
                    }
                    insideK = k;
                    alb = lerp(mainC.rgb * _Color.rgb * 0.3, flesh, k);
                    mainC.a = lerp(mainC.a * 0.3, 0.25, k); specI = mainC.a * 0.3; smooth = lerp(smooth * 0.5, _BGReal > 0.5 ? 0.72 : 0.55, k);
                    n = _BGReal > 0.5 ? normalize(lerp(float3(0, 0, 1), fn, k)) : normalize(float3(0, 0, 1) + float3(fine - 0.5, big - 0.5, 0) * 0.5 * k);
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
                amb = max(0, 1.055 * pow(amb, 0.416667) - 0.055);

                if (insideK > 0 && _BGMeatTex > 0.5 && _BGReal < 0.5)
                {
                    float3 ao = max(0, SHEvalLinearL0L1(half4(-nN, 1)) + i.sh); ao = max(0, 1.055 * pow(ao, 0.416667) - 0.055);
                    amb = lerp(amb, max(max(amb, ao) * 1.6, 0.05), insideK);
                }

                float rimCov = 0; float3 rimCol = 0; float rimGloss = 0.5; float4 wnd = 0;
                if (_SkinPaint > 0.5 && _BGSkinPaint > 0.5) { rimCov = skinRim(wp, i.rp, rimCol, rimGloss, wnd); if (face < 0) { rimCov = 0; wnd.z = 0; } }
                if (wnd.z > 0.003)
                {
                    if (wnd.w < 1.5) { float4 wc = tex2D(_BGWoundCol, wnd.xy); albF = lerp(albF, albF * wc.rgb * 2, wc.a * wnd.z); }
                    else { float th = tex2D(_BGWoundMask, wnd.xy).g * 2; albF = lerp(albF, albF * lerp(1, min(th, 1.25), 0.7), wnd.z); }
                }
                if (rimCov > 0.003) albF = lerp(albF, rimCol, rimCov);
                if (_BGHoleDbg > 0.5 && rimCov > 0.003) albF = lerp(albF, float3(0, 0.8, 0.8), 0.6 * saturate(rimCov * 2));
                float3 gl1 = specI * _SpecColor.rgb; float gsm = smooth;
                if (rimCov > 0.003) { gl1 = lerp(gl1, 0.045, rimCov); gsm = lerp(gsm, sqrt(rimGloss), rimCov); }

                if (tun >= 0 && face > 0)
                {
                    float3 ta = _HoleA[tun].xyz, tb = _HoleB[tun].xyz, tw = normalize(tb - ta + 1e-6);
                    bool cloth = _BGSkinMesh < 0.5, side = cloth && dot(-V, tw) < 0.25;
                    float tlen = length(tb - ta);
                    float3 S = ta + (tb - ta) * _RHoleU[tun].w;
                    float3 tu = _HoleC[tun].xyz; tu = normalize(tu - tw * dot(tu, tw) + 1e-5); float3 tv = cross(tw, tu);
                    float3 rd = -V;
                    float2 p2 = tq.xy, d2 = float2(dot(rd, tu), dot(rd, tv));
                    float dzr = max(dot(rd, tw), 0.02), z0 = tq.z;
                    float TR = _HoleA[tun].w * 1.2;
                    float A2 = max(dot(d2, d2), 1e-6), B2 = dot(p2, d2), C2 = dot(p2, p2) - TR * TR;
                    float t = C2 >= 0 ? 0 : (-B2 + sqrt(max(B2 * B2 - A2 * C2, 0))) / A2;
                    float depth = z0 + t * dzr, trav = t * dzr;
                    float2 hp = p2 + d2 * t;
                    float ang = atan2(hp.y, hp.x);
                    float cl = _BGSkinMesh > 0.5 ? 0 : 0.0015;
                    float3 wn; float3 mus = fleshTex(float2(ang * TR / 0.05 + _HoleC[tun].w, depth / 0.05), wn);
                    float3 fat = float3(0.60, 0.47, 0.20) * (0.8 + 0.4 * bcNoise(float3(ang * 6, depth * 900, _HoleC[tun].w)));
                    float3 skinL = float3(0.52, 0.30, 0.25);
                    bool rimC = cloth && (trav < cl || side), gap = cloth && depth < 0 && !rimC;
                    depth = max(depth, 0);
                    float3 tc = rimC ? mainC.rgb * _Color.rgb * 0.2 : gap ? lerp(mainC.rgb * _Color.rgb * 0.22, float3(0.13, 0.018, 0.012), 0.55) :
                         depth < 0.002 ? skinL : depth < 0.007 ? fat : mus;
                    float dk = exp(-depth / 0.009);
                    float bottom = saturate((depth - min(tlen, 0.04)) / 0.01);
                    tc = (rimC || gap) ? tc : tc * float3(0.55, 0.42, 0.42);
                    if (gap) dk = max(dk, 0.75);
                    tc = lerp(tc * (0.1 + 0.9 * dk), float3(0.07, 0.01, 0.008), bottom);
                    float ap = saturate(_HoleA[tun].w / 0.025);
                    if (!rimC) tc *= lerp(0.18, 1, ap * ap);
                    albF = (_DefVals.x) * tc; rimCov = 0;
                    float3 wallN = -normalize(tu * hp.x + tv * hp.y + 1e-6);
                    nN = normalize(wallN + tw * 0.15);
                    gl1 = 0.04; gsm = (rimC || gap) ? 0.25 : 0.6;
                    amb *= (0.2 + 0.6 * dk) * lerp(0.35, 1, ap);
                    reflC *= dk * 0.25;
                }

                if (plugged)
                {
                    float3 P = restOf(i.rp) ? i.rp : wp;
                    float3 gn = abs(float3(i.t0.z, i.t1.z, i.t2.z));
                    float2 fuv = (gn.x > gn.y && gn.x > gn.z ? P.yz : gn.y > gn.z ? P.xz : P.xy) / 0.09;
                    float3 c = tex2D(_BGFleshTex, fuv).rgb;
                    float big = bcNoise(P * 60), clot = saturate((bcNoise(P * 170 + 7) - 0.5) * 3);
                    float3 m = float3(pow(c.r, 1.2) * 0.78, pow(c.g, 1.45) * 0.46, pow(c.b, 1.45) * 0.44) * (0.5 + 0.35 * big);
                    if (_BGSolidBody > 0.5) { float st = bcNoise(float3(P.x * 260, P.y * 55, P.z * 260)); m = lerp(m, m * lerp(0.12, 1.1, smoothstep(0.32, 0.68, st * 0.6 + big * 0.4)), 0.4 + 0.6 * _BGSolidDark) * lerp(1, 0.5, _BGSolidDark); clot *= 0.6; }
                    albF = _DefVals.x * lerp(m, float3(0.10, 0.013, 0.011), clot * 0.5); rimCov = 0;
                    gl1 = 0.04; gsm = 0.6; reflC *= 0.15; amb = max(amb, 0.03);
                    float4 bp = mul(UNITY_MATRIX_VP, float4(wp - V * 0.025, 1));
                    od = bp.z / bp.w;
                }
                if (wh != -1)
                {
                    float3 rdW = -V;
                    bool framed = wh >= 0;
                    int whi = max(wh, 0);
                    float sc = 1, cosA = 1; float3 rdR = 0, ww = 0, wu = 0, wv = 0, rw = 0, ru = 0, rv = 0, S = 0;
                    bool opening = false;
                    if (framed)
                    {
                        sc = _RHoleA[whi].w;
                        ww = normalize(_HoleB[whi].xyz - _HoleA[whi].xyz + 1e-6);
                        wu = _HoleC[whi].xyz; wu = normalize(wu - ww * dot(wu, ww) + 1e-5); wv = cross(ww, wu);
                        float3 rA = _RHoleA[whi].xyz, rB = _RHoleB[whi].xyz; rw = normalize(rB - rA + 1e-6);
                        ru = _RHoleU[whi].xyz; ru = normalize(ru - rw * dot(ru, rw) + 1e-5); rv = cross(rw, ru);
                        cosA = dot(rdW, ww);
                        rdR = normalize(dot(rdW, wu) * ru + dot(rdW, wv) * rv + cosA * rw);
                        S = rA + (rB - rA) * _RHoleU[whi].w;
                        opening = _RHoleD[whi].w > 1.5;
                    }
                    else
                    {
                        float3 gW = cross(dWx, dWy), gR = cross(dRx, dRy);
                        float aW = length(gW), aR = length(gR);
                        float xx = dot(dWx, dWx), xy = dot(dWx, dWy), yy = dot(dWy, dWy), det = xx * yy - xy * xy;
                        if (aW < 1e-12 || aR < 1e-14 || abs(det) < 1e-24) clip(-1);
                        float3 nWg = gW / aW, nRg = gR / aR;
                        float c = dot(rdW, nWg);
                        float3 v0 = rdW - nWg * c;
                        float bx = dot(v0, dWx), by = dot(v0, dWy);
                        float a1 = (bx * yy - by * xy) / det, b1 = (by * xx - bx * xy) / det;
                        float3 rdRu = a1 * dRx + b1 * dRy + c * sqrt(aR / aW) * nRg;
                        float L = length(rdRu);
                        if (L < 1e-6) clip(-1);
                        rdR = rdRu / L; sc = 1 / L;
                        ww = c < 0 ? -nWg : nWg; cosA = abs(c);
                        wu = normalize(cross(ww, abs(ww.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0))); wv = cross(ww, wu);
                    }
                    if (cosA < 0.15) clip(-1);
                    float3 p = i.rp; float tr = 0, e = -1, vr;
                    float stepMin = _VoxInv.w * 0.3;
                    float3 hA = _RHoleA[whi].xyz, hAB = _RHoleB[whi].xyz - hA; float hL2 = max(dot(hAB, hAB), 1e-10), hR = framed ? _HoleA[whi].w / max(sc, 1e-5) : 0;
                    [loop] for (int k = 0; k < 40; k++)
                    {
                        e = voxEdge(p, vr);
                        if (framed)
                        {
                            float ht0 = dot(p - hA, hAB) / hL2; float3 ho = p - (hA + hAB * clamp(ht0, -0.08 / max(sc, 1e-5) * rsqrt(hL2), 1));
                            float hd = length(ho) - hR * 1.3;
                            e = min(e, hd);
                        }
                        if (e >= 0) break;
                        float st = max(-e * 0.9, stepMin);
                        p += rdR * st; tr += st;
                        if (tr * sc > 0.16) break;
                    }
                    float dA = framed ? dot(p - S, rw) * sc : tr * sc * cosA - (_BGSkinMesh > 0.5 ? 0 : 0.004);
                    if (e < 0) clip(-1);
                    float cav = opening ? saturate((dA - _BGWallDepth) / 0.01) : 0;
                    float3 uvw = (p - _VoxMin.xyz) * _VoxInv.xyz, du = _VoxInv.w * _VoxInv.xyz;
                    float r0 = tex3Dlod(_VoxTex, float4(uvw, 0)).r;
                    float3 gr = float3(tex3Dlod(_VoxTex, float4(uvw + float3(du.x, 0, 0), 0)).r, tex3Dlod(_VoxTex, float4(uvw + float3(0, du.y, 0), 0)).r,
                                       tex3Dlod(_VoxTex, float4(uvw + float3(0, 0, du.z), 0)).r) - r0;
                    float3 nR = -normalize(gr + 1e-7);
                    if (dot(nR, rdR) > 0) nR = -nR;
                    float3 nWall = framed ? normalize(dot(nR, ru) * wu + dot(nR, rv) * wv + dot(nR, rw) * ww) : normalize(-rdW * 0.6 - ww * 0.4);
                    float bottomK = framed ? saturate((dot(nR, -rw) - 0.6) / 0.3) : saturate((dot(nR, -rdR) - 0.7) / 0.25);
                    float seed = framed ? _HoleC[whi].w : 0.37;
                    float3 P = p * sc;
                    float nz = bcNoise(P * 150 + seed);
                    float fatT = 0.004 + 0.008 * nz;
                    float3 mn = float3(0, 0, 1), mus;
                    if (_BGReal > 0.5)
                    {
                        float3 tw3 = pow(abs(nR), 3); tw3 /= max(dot(tw3, 1), 1e-4);
                        float3 Q = P / 0.09 + seed, n1, n2, n3;
                        mus = fleshTex(Q.yz, n1) * tw3.x + fleshTex(Q.zx, n2) * tw3.y + fleshTex(Q.xy, n3) * tw3.z;
                        mn = normalize(n1 * tw3.x + n2 * tw3.y + n3 * tw3.z);
                    }
                    else mus = lerp(float3(0.30, 0.030, 0.022), float3(0.13, 0.010, 0.008), nz) * (0.75 + 0.5 * bcNoise(P * 400));
                    float fas = saturate((bcNoise(P * float3(90, 260, 90) + seed + 5) - 0.72) * 4) * 0.3;
                    mus = lerp(mus, float3(0.50, 0.36, 0.33), fas);
                    float3 fat = float3(0.60, 0.47, 0.20) * (0.8 + 0.4 * bcNoise(P * 900 + seed));
                    fat = lerp(fat, mus, 0.25 + 0.3 * bcNoise(P * 300 + seed * 2));
                    float3 skinL = float3(0.52, 0.30, 0.25);
                    float dj = dA + (bcNoise(P * 500 + seed * 3) - 0.5) * 0.002;
                    float kSk = smoothstep(-0.0014, -0.0004, dj), kFat = smoothstep(0.0012, 0.0024, dj), kMus = smoothstep(0.002 + fatT - 0.001, 0.002 + fatT + 0.001, dj);
                    float trav = tr * sc;
                    float3 above = lerp(mainC.rgb * _Color.rgb * 0.35, lerp(mainC.rgb * _Color.rgb * 0.22, float3(0.13, 0.018, 0.012), 0.55), smoothstep(0.0015, 0.003, trav));
                    float3 wc = lerp(lerp(lerp(above, skinL, kSk), fat, kFat), mus, kMus);
                    float deep = saturate((dA - 0.008) / 0.05);
                    wc *= lerp(1, 0.6, deep);
                    wc = lerp(wc, float3(0.05, 0.006, 0.005) + mus * 0.15, bottomK * (opening ? 0 : 0.8));
                    wc = lerp(wc, mus * float3(0.42, 0.30, 0.30) + float3(0.035, 0.004, 0.004), cav);
                    albF = (_DefVals.x) * wc; rimCov = 0;
                    if (_BGHoleDbg > 0.5) albF = !framed ? float3(0.9, 0, 0.9) : (tr * sc < 0.003 ? float3(0.9, 0.9, 0) : float3(0, 0.8, 0));
                    nN = normalize(nWall + (wu * mn.x + wv * mn.y) * 0.35);
                    gl1 = 0.04; gsm = lerp(lerp(lerp(0.25, 0.35, kSk), 0.5, kFat), 0.68, kMus);
                    amb *= lerp(lerp(1.6, 0.9, deep), 0.7, cav);
                    gsm = lerp(gsm, 0.8, cav);
                    reflC *= 0.45 * (1 - 0.6 * deep);
                    float4 cp = mul(UNITY_MATRIX_VP, float4(wp + rdW * tr * sc, 1));
                    od = cp.z / cp.w;
                }

                if (face < 0 && _GoreInside > 0.5) albF *= lerp(1, 0.42, _BGSolidDark * _BGSolidBody);
                g0 = half4(albF, 1);
                g1 = half4(gl1, gsm);
                g2 = half4(nN * 0.5 + 0.5, 1);
                float3 e = reflC * specF + amb * albF;
                if (_BGSrcDbg > 0.5 && plugged) { g0 = 0; g1 = 0; e = float3(1, 0.5, 0); }
                if (_BGSrcDbg > 0.5 && face < 0) { g0 = 0; g1 = 0; e = float3(1, 0, 1); }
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
            struct sv2f { V2F_SHADOW_CASTER; float3 wp : TEXCOORD1; float3 rp : TEXCOORD2; };
            struct sapp { float4 vertex : POSITION; float3 normal : NORMAL; float3 rest : TEXCOORD6; };
            sv2f sv(sapp v)
            {
                sv2f o;
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.rp = v.rest;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }
            float4 sf(sv2f i) : SV_Target
            {
                int tun; float3 tq; int wh;
                bodyHoles(i.wp, i.rp, tun, tq, false, wh, false);
                bodyCuts(i.wp);
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
}
