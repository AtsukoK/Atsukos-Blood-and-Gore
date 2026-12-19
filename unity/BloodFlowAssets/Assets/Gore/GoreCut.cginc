// Atsuko's Gore: shot-away tunnels. Up to 32 capsules per renderer (1.0.75; 1.0.10 8, was 4) (MaterialPropertyBlock, object space): _CutA[i].xyz start,
// .w radius; _CutB[i].xyz end. Nothing is drawn inside them (a ragged edge). Set by Torso.cs on the ribcage, organs and lining.
#ifndef GORE_CUT_INCLUDED
#define GORE_CUT_INCLUDED
float4 _CutA[32];
float4 _CutB[32];
float _CutCount;
// keep balls (the torso lining, 2026-12-04): with _KeepOn > 0.5 only what lies inside one of _Keep[i] (xyz, .w radius, object space)
// is drawn - the lining can be big enough to back every opening without poking out of the body elsewhere
float4 _Keep[32];
float _KeepOn, _KeepCount;

float gcHash(float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7))) * 43758.5453); }
float gcNoise(float3 p)
{
    float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
    return lerp(lerp(lerp(gcHash(i), gcHash(i + float3(1, 0, 0)), f.x), lerp(gcHash(i + float3(0, 1, 0)), gcHash(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(gcHash(i + float3(0, 0, 1)), gcHash(i + float3(1, 0, 1)), f.x), lerp(gcHash(i + float3(0, 1, 1)), gcHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

void goreCuts(float3 lp, float ragged)
{
    if (_KeepOn > 0.5)
    {
        float best = -1;
        for (int k = 0; k < 32; k++)
        {
            if (k >= (int)_KeepCount) break;
            best = max(best, _Keep[k].w - length(lp - _Keep[k].xyz));
        }
        clip(best);
    }
    for (int i = 0; i < 32; i++)
    {
        if (i >= (int)_CutCount) break;
        float3 a = _CutA[i].xyz, ab = _CutB[i].xyz - a;
        float t = saturate(dot(lp - a, ab) / max(dot(ab, ab), 1e-8));
        float d = length(lp - (a + ab * t));
        // 1.2.91.27: the ragged edge lies between 0.8 and 1.2 x the radius: the noise only there (it ran for all 32 on every pixel)
        if (d >= _CutA[i].w * (1 + ragged * 0.21)) continue;
        if (d < _CutA[i].w * (1 - ragged * 0.21)) { clip(-1); break; }
        float r = _CutA[i].w * (1 - ragged * 0.2 + ragged * 0.4 * gcNoise(lp / max(_CutA[i].w * 0.35, 1e-4) + i * 3.7));
        clip(d - r);
    }
}
#endif
