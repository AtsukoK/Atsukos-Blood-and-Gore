#ifndef GORE_DEFERRED_INCLUDED
#define GORE_DEFERRED_INCLUDED
#include "UnityCG.cginc"

float _LightBuffer, _AmbientFloor;
float _BGSrcDbg;
#ifndef GORE_SRC
#define GORE_SRC float3(0, 0, 1)
#endif

struct gv2f
{
    float4 pos : SV_POSITION;
    float3 wp : TEXCOORD0;
    float3 wn : TEXCOORD1;
    float4 wt : TEXCOORD2;
    float3 lp : TEXCOORD3;
    float2 uv : TEXCOORD4;
};

gv2f gvert(appdata_full v)
{
    gv2f o;
    o.pos = UnityObjectToClipPos(v.vertex);
    o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
    o.wn = UnityObjectToWorldNormal(v.normal);
    o.wt = float4(UnityObjectToWorldDir(v.tangent.xyz), v.tangent.w * unity_WorldTransformParams.w);
    o.lp = v.vertex.xyz;
    o.uv = v.texcoord.xy;
    return o;
}

struct gout
{
    half4 g0 : SV_Target0;
    half4 g1 : SV_Target1;
    half4 g2 : SV_Target2;
    half4 g3 : SV_Target3;
};

float3 bumpFromHeight(float3 wp, float3 n, float h)
{
    float3 dpx = ddx(wp), dpy = ddy(wp);
    float hx = ddx(h), hy = ddy(h);
    float3 r1 = cross(dpy, n), r2 = cross(n, dpx);
    float det = dot(dpx, r1);
    float3 g = sign(det) * (hx * r1 + hy * r2);
    return normalize(abs(det) * n - g);
}

static float gFill = 0;
gout gpack(float3 albedo, float smooth, float3 n, float occl)
{
    gout o;
    o.g0 = half4(saturate(albedo), occl);
    o.g1 = half4(0.045, 0.045, 0.045, saturate(smooth));
    o.g2 = half4(n * 0.5 + 0.5, 1);
    float3 amb = max(ShadeSH9(float4(n, 1)), _AmbientFloor.xxx);
    if (gFill > 0) amb = max(amb, ShadeSH9(float4(-n, 1))) * gFill;
    amb *= albedo * occl;
    if (_BGSrcDbg > 0.5) { o.g0 = 0; o.g1 = 0; amb = GORE_SRC; }
    bool ldr = _LightBuffer > 1.5;
#ifndef UNITY_HDR_ON
    if (_LightBuffer < 0.5) ldr = true;
#endif
    o.g3 = half4(ldr ? exp2(-amb) : amb, 1);
    return o;
}
#endif
