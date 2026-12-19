// Shared by Blood Flow's decal shaders. They are drawn by the game's DeferredDecalRenderer (built-in deferred, BeforeLighting,
// targets GBuffer0-2 + emission/HDR, _NormalsCopy = copy of GBuffer2), one box per decal, mesh in world space (identity matrix).
// The game's decal boxes face INWARDS (DeferredDecalMeshHelper), so a pass uses Cull Back + ZTest GEqual: the far sides.
//   vertex      = box corner
//   normal      = half size of the box: x across, y depth (along the surface normal), z along
//   uv0/uv1/uv2 = xyz the box's right / up (surface normal) / along axes, w = box centre x / y / z
//   tangent     = per kind (see each shader); uv3..uv5 = more per-kind data
#ifndef BLOODFLOW_COMMON
#define BLOODFLOW_COMMON
#include "UnityCG.cginc"

UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
sampler2D _NormalsCopy;
float _BloodFlowTime, _BloodFlowDebug;
// 1.0.65: 1 = blood never dries or darkens (setting "Blood dries and darkens" off); set as a global by the plugin
float _BloodFlowNoDry;
// 1.2.57: "Blood drying time" (x the seconds each kind takes to dry; 0 = unset = 1) and "Old blood turns lighter" (0-1), globals set by
// the plugin. bfAge01 = how far along drying is (0-1) BEFORE the darkening switch: lightening follows the same clock even with darkening off.
float _BloodFlowDryMul, _BloodFlowLighten;
static float bfAge01 = 0;
float BFDryTime(float t) { return max(t * (_BloodFlowDryMul > 0 ? _BloodFlowDryMul : 1), 1); }
half3 BFLighten(half3 c)
{
    half3 l = c * 1.9 + 0.035;
    l = lerp(l, dot(l, half3(0.3, 0.59, 0.11)).xxx, 0.3);   // paler and a little washed out, like old thin blood
    return lerp(c, l, saturate(bfAge01 * _BloodFlowLighten));
}
float _Brightness, _DryTime;
half4 _Fresh, _Dark, _Dry, _Ambient;

struct appdata
{
    float4 vertex : POSITION;
    float3 normal : NORMAL;
    float4 tangent : TANGENT;
    float4 uv0 : TEXCOORD0;
    float4 uv1 : TEXCOORD1;
    float4 uv2 : TEXCOORD2;
    float4 uv3 : TEXCOORD3;
    float4 uv4 : TEXCOORD4;
    float4 uv5 : TEXCOORD5;
};

struct v2f
{
    float4 pos : SV_POSITION;
    float4 screen : TEXCOORD0;
    float3 ray : TEXCOORD1;
    nointerpolation float4 r : TEXCOORD2;
    nointerpolation float4 u : TEXCOORD3;
    nointerpolation float4 f : TEXCOORD4;
    nointerpolation float3 size : TEXCOORD5;
    nointerpolation float4 data : TEXCOORD6;
    nointerpolation float4 d3 : TEXCOORD7;
    nointerpolation float4 d4 : TEXCOORD8;
    nointerpolation float4 d5 : TEXCOORD9;
};

v2f vert(appdata v)
{
    v2f o;
    o.pos = UnityObjectToClipPos(v.vertex);
    o.screen = ComputeScreenPos(o.pos);
    o.ray = mul(unity_ObjectToWorld, v.vertex).xyz - _WorldSpaceCameraPos;
    o.r = v.uv0; o.u = v.uv1; o.f = v.uv2;
    o.size = v.normal;
    o.data = v.tangent;
    o.d3 = v.uv3; o.d4 = v.uv4; o.d5 = v.uv5;
    return o;
}

float hash1(float n) { return frac(sin(n) * 43758.5453); }
float vnoise(float x)
{
    float i = floor(x), t = frac(x);
    t = t * t * (3 - 2 * t);
    return lerp(hash1(i), hash1(i + 1), t);
}
float hash2(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
float vnoise2(float2 p)
{
    float2 i = floor(p), t = frac(p);
    t = t * t * (3 - 2 * t);
    return lerp(lerp(hash2(i), hash2(i + float2(1, 0)), t.x), lerp(hash2(i + float2(0, 1)), hash2(i + float2(1, 1)), t.x), t.y);
}
// a point of the box frame (x across, y along) in a frame turned by a (1.2.91.18 streaks apart from their wound)
float2 bfTurn(float2 p, float a) { float s, c; sincos(a, s, c); return float2(p.x * c - p.y * s, p.x * s + p.y * c); }
float smin(float a, float b, float k)
{
    float h = saturate(0.5 + 0.5 * (b - a) / k);
    return lerp(b, a, h) - k * h * (1 - h);
}

// the surface point behind this pixel, in the decal's own frame (x across, y off the surface, z along), metres
struct Surf
{
    float3 l;      // local position
    float3 n;      // the surface's own normal (from the G-buffer)
    float2 uv;
    float facing;  // 1 = the surface faces the way the decal does
    float3 w;      // world position (1.1.12)
};

// 1.1.12: Gore's openings into the body (tubes, world space; Bodies.PushOpenings): flesh / wound paint is left out inside them so
// the ribs and organs seen through an opening stay clean, while the paint round the opening stays
float4 _BFOpenA[32];
float4 _BFOpenB[32];
float _BFOpenCount;
// 1.2.91.18: the shader holes as the clothes draw them (Gore/GoreBodyCopy.shader bodyHoles: the same ovals, the same edge noise; keep the
// two alike). bfHoleField = how far this point is from the nearest hole's torn edge (m): < 0 = the cloth is gone here (or this is
// something deeper, seen through the hole); 1 = no hole near. far = how far round a hole the edge is worked out; n = the surface's
// normal: a surface facing the way the hole goes in is the other side of the body, not something inside
float4 _BFHoleA[40];
float4 _BFHoleB[40];
float4 _BFHoleC[40];
float _BFHoleCount, _BFHolePaint;
float bfHash3(float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7))) * 43758.5453); }
float bfNoise3(float3 p)
{
    float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
    return lerp(lerp(lerp(bfHash3(i), bfHash3(i + float3(1, 0, 0)), f.x), lerp(bfHash3(i + float3(0, 1, 0)), bfHash3(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(bfHash3(i + float3(0, 0, 1)), bfHash3(i + float3(1, 0, 1)), f.x), lerp(bfHash3(i + float3(0, 1, 1)), bfHash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
}
float bfHoleField(float3 wp, float3 n, float around)
{
    float best = 1;
    for (int i = 0; i < 40; i++)
    {
        if (i >= (int)_BFHoleCount) break;
        float3 a = _BFHoleA[i].xyz, ab = _BFHoleB[i].xyz - a;
        float L2 = max(dot(ab, ab), 1e-8);
        float t0 = dot(wp - a, ab) / L2;
        float len = sqrt(L2);
        if (t0 < -0.5 || t0 * len > 0.45) continue;
        float s = max(_BFHoleB[i].w, 1);
        float r = _BFHoleA[i].w * rsqrt(s);
        float3 o = wp - (a + ab * max(t0, 0));
        float far = 1.32 * r * s + around;
        if (dot(o, o) >= far * far) continue;
        float3 w = ab / len;
        if (t0 > 1 && dot(n, w) > 0.2) continue;
        float3 u = _BFHoleC[i].xyz; u = normalize(u - w * dot(u, w) + 1e-5);
        float3 v = cross(w, u);
        float x = dot(o, u), y = dot(o, v);
        float d = max(length(float3(x / s, y, dot(o, w))), 1e-5);
        float m = length(float2(x, y)) / d;                 // oval measure -> metres along the line from the middle
        if (d < r * 0.69) { best = min(best, (d - r * 0.7) * m); continue; }
        if ((d - r * 1.31) * m >= best) continue;           // 1.2.91.26: a nearer edge is known already: no noise needed (same result)
        // the edge noise read at this point near the edge (exactly what the cloth does), past it at the edge on the same line
        float3 q = float3(float2(x, y) * min(1, r * 1.31 / d), dot(wp - a, w));
        float seed = _BFHoleC[i].w;
        float e = r * (0.7 + 0.4 * bfNoise3(q / max(r * 0.9, 1e-4) + seed) + 0.2 * bfNoise3(q / max(r * 0.25, 1e-4) + seed * 1.7 + 11));
        best = min(best, (d - e) * m);
    }
    return best;
}
// 1.2.91.28: the same answer as bfHoleField(wp, n, 0) < 0, but it stops at the first hole this point is in and works out no distances
bool bfInHole(float3 wp, float3 n)
{
    bool hit = false;
    for (int i = 0; i < 40; i++)
    {
        if (hit || i >= (int)_BFHoleCount) break;
        float3 a = _BFHoleA[i].xyz, ab = _BFHoleB[i].xyz - a;
        float L2 = max(dot(ab, ab), 1e-8);
        float t0 = dot(wp - a, ab) / L2;
        float len = sqrt(L2);
        if (t0 < -0.5 || t0 * len > 0.45) continue;
        float s = max(_BFHoleB[i].w, 1);
        float r = _BFHoleA[i].w * rsqrt(s);
        float3 o = wp - (a + ab * max(t0, 0));
        float far = 1.32 * r * s;
        if (dot(o, o) >= far * far) continue;
        float3 w = ab / len;
        if (t0 > 1 && dot(n, w) > 0.2) continue;
        float3 u = _BFHoleC[i].xyz; u = normalize(u - w * dot(u, w) + 1e-5);
        float3 v = cross(w, u);
        float x = dot(o, u), y = dot(o, v);
        float d = max(length(float3(x / s, y, dot(o, w))), 1e-5);
        if (d >= r * 1.31) continue;
        if (d < r * 0.69) { hit = true; continue; }
        float3 q = float3(float2(x, y) * min(1, r * 1.31 / d), dot(wp - a, w));
        float seed = _BFHoleC[i].w;
        float e = r * (0.7 + 0.4 * bfNoise3(q / max(r * 0.9, 1e-4) + seed) + 0.2 * bfNoise3(q / max(r * 0.25, 1e-4) + seed * 1.7 + 11));
        if (d < e) hit = true;
    }
    return hit;
}
// 1.2.91.26 (user, VR: one shredded body up close costs 20-30 fps): the hole field was worked out again for EVERY opening this point lies
// in (up to 32 x 40 holes with noise, for each decal on the pixel). It does not depend on the opening: once is enough, same result
void bfOpenings(float3 wp, float3 n)
{
    bool paint = _BFHolePaint > 0.5, inExact = false, gone = false;
    for (int i = 0; i < 32; i++)
    {
        if (i >= (int)_BFOpenCount) break;
        float3 a = _BFOpenA[i].xyz, ab = _BFOpenB[i].xyz - a;
        float t = saturate(dot(wp - a, ab) / max(dot(ab, ab), 1e-8));
        float3 q = wp - (a + ab * t);
        if (dot(q, q) >= _BFOpenA[i].w * _BFOpenA[i].w) continue;
        // 1.2.91.18: shader holes (w 1): only where the cloth is gone, so cloth left in the opening keeps its blood
        if (_BFOpenB[i].w < 0.5) { gone = true; break; }
        inExact = true;
    }
    [branch] if (!gone && (paint || inExact)) gone = bfInHole(wp, n);
    if (gone) clip(-1);
}

// 1.2.83: surfacePos = the depth read and the box test only; bfNormal reads the G-buffer normal and the facing. A shader that calls them
// apart does its own (cheap) picture test in between, so empty parts of the box never read the normal. surface() = both, as before.
Surf surfacePos(v2f i)
{
    Surf s;
    s.uv = i.screen.xy / i.screen.w;
    float3 fwd = -UNITY_MATRIX_V[2].xyz;
    float eyeDepth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, s.uv));
    float3 wpos = _WorldSpaceCameraPos + i.ray * (eyeDepth / dot(i.ray, fwd));
    s.w = wpos;
    float3 d = wpos - float3(i.r.w, i.u.w, i.f.w);
    s.l = float3(dot(d, i.r.xyz), dot(d, i.u.xyz), dot(d, i.f.xyz));
    clip(i.size - abs(s.l));
    s.n = float3(0, 1, 0); s.facing = 1;
    return s;
}
void bfNormal(inout Surf s, v2f i)
{
    s.n = normalize(tex2D(_NormalsCopy, s.uv).xyz * 2 - 1);
    s.facing = saturate((dot(s.n, i.u.xyz) - 0.25) * 4);
    clip(s.facing - 0.01);
}
Surf surface(v2f i)
{
    Surf s = surfacePos(i);
    bfNormal(s, i);
    return s;
}

// 1.2.91.26: clip() only drops the result, the rest of the shader still runs. Up close most pixels of a box are outside it or face away:
// the shaders ask this before their costly parts
bool bfLive(Surf s, v2f i) { return all(abs(s.l) <= i.size) && s.facing > 0.01; }

struct fo
{
    half4 g0 : SV_Target0;
    half4 g1 : SV_Target1;
    half4 g2 : SV_Target2;
    half4 g3 : SV_Target3;
};

// cov = how much blood covers the pixel (0-1), thick = how deep it is (0-1), grad = d(thickness-ish)/d(x,z) for the bump,
// bump = how strongly that tips the normal, dry = 0 fresh .. 1 dried
fo bloodOut(v2f i, Surf s, float cov, float thick, float2 grad, float bump, float dry)
{
    half3 col = lerp(_Fresh.rgb, _Dark.rgb, saturate(thick * 1.2));
    col = lerp(col, _Dry.rgb * lerp(1.2, 0.8, thick), dry);
    col = BFLighten(col) * _Brightness;   // 1.2.57
    float3 bn = normalize(s.n + (i.r.xyz * grad.x + i.f.xyz * grad.y) * bump);
    float gloss = lerp(lerp(0.78, 0.95, saturate(thick * 2)), 0.4, dry);
    fo o;
    o.g0 = half4(saturate(col), cov);
    o.g1 = half4((0.045 * (1 - dry) * (1 - dry)).xxx, cov * sqrt(gloss));
    o.g2 = half4(bn * 0.5 + 0.5, cov * 0.9);
    o.g3 = half4(lerp(1.0.xxx, _Ambient.rgb * lerp(1.0, 0.5, dry) * lerp(1.0, 0.6, thick) * _Brightness, cov), 1);
    if (_BloodFlowDebug > 19.5 && _BloodFlowDebug < 20.5) o.g1 = half4(0, 0, 0, cov);
    if (_BloodFlowDebug > 20.5 && _BloodFlowDebug < 21.5) o.g3 = half4(0, 0, 0, 1);
    if (_BloodFlowDebug > 21.5 && _BloodFlowDebug < 22.5) o.g2 = half4(s.n * 0.5 + 0.5, cov);
    return o;
}

#endif
