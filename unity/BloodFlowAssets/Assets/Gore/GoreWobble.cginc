// 1.2.48: soft pieces (guts, meat, brain) wobble after a kick. The plugin only sets the kick (Wobble.cs, MaterialPropertyBlock); the
// damped swing is worked out here from its start time, so nothing is done per frame on the CPU for a piece.
//   _WobA / _WobB: the newest kick and the one before: xyz = way and size (world, m), w = when (on the clock _GoreTime)
//   _WobP: x fade (1/s), y speed (rad/s), z waves over the piece (rad/m), w on (0 = no wobble: the piece exactly as before)
#ifndef GORE_WOBBLE_INCLUDED
#define GORE_WOBBLE_INCLUDED
//   _WobO: where the piece sits in the whole set (m, its own axes), so pieces that touch swing as one and no cracks open
float4 _WobA, _WobB, _WobP, _WobO;
float _GoreTime;

// one kick: adds its offset (world) to o and its slope to the normal n
void goreKick(float4 k, float3 q, float3 n0, float3 invs, inout float3 o, inout float3 n)
{
    float t = _GoreTime - k.w;
    if (t <= 0 || t * _WobP.x > 6) return;
    float env = exp(-t * _WobP.x) * smoothstep(0, 0.06, t);
    float wt = t * _WobP.y, z = _WobP.z, am = length(k.xyz);
    float3 k1 = float3(0.35, 0.9, 0.25) * z, k2 = float3(-0.8, 0.45, 0.4) * z * 1.6, k3 = float3(0.5, -0.6, 0.65) * z * 2.3;
    float a = wt - dot(q, k1), b = wt * 1.37 + dot(q, k2), c = wt * 1.83 + dot(q, k3);
    float swing = env * (0.7 * sin(a) + 0.3 * sin(b));
    // the squash: a push along its own wave (not along the normal: that opened cracks where pieces / hard edges meet)
    float3 sq = mul((float3x3)unity_ObjectToWorld, k3 * invs) / max(length(k3), 1e-4) * am * 0.45;
    o += k.xyz * swing + sq * (env * sin(c));
    float3 gs = env * (-0.7 * cos(a) * k1 + 0.3 * cos(b) * k2), gb = env * cos(c) * k3;
    n -= mul((float3x3)unity_ObjectToWorld, (gs * dot(k.xyz, n0) + gb * dot(sq, n0)) * invs);
}

// the vertex in the world (wp, wn) with the wobble on it
void goreWobble(float3 lp, inout float3 wp, inout float3 wn)
{
    if (_WobP.w < 0.5) return;
    float3 s = float3(length(unity_ObjectToWorld._m00_m10_m20), length(unity_ObjectToWorld._m01_m11_m21), length(unity_ObjectToWorld._m02_m12_m22));
    float3 q = lp * s + _WobO.xyz, n0 = wn, o = 0, n = wn, invs = 1 / max(s, 1e-5);
    goreKick(_WobA, q, n0, invs, o, n);
    goreKick(_WobB, q, n0, invs, o, n);
    wp += o; wn = normalize(n);
}
#endif
