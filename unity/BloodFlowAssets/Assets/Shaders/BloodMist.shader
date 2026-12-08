// Blood Flow 0.14.2 (0.14.4: directional plume, red jet -> pale haze): the cloud of blood mist a hit leaves hanging in the air for a second or two (what HollywoodFX's red "Puff_Blood"
// smoke flipbooks gave). Mist.cs builds camera-facing quads every frame (world space); this draws each as a soft billowing cloud: a round
// falloff broken up by moving noise (it churns and spreads as it ages), dark red, thinner at the edges. Transparent (after lighting),
// so it cannot be lit per light: lit by _MistLight (set from the plugin) and its own colour. Soft against walls and floors (depth fade).
// uv = 0..1 on the quad; uv2 = (age 0..1, seed, density, 0).
Shader "Atsuko/BloodFlow/Mist"
{
    Properties
    {
        _Color ("Mist", Color) = (0.17, 0.007, 0.005, 1)
        _Edge ("Mist, thin", Color) = (0.30, 0.013, 0.009, 1)
        _Pale ("Mist, old (lingering haze)", Color) = (0.40, 0.27, 0.26, 1)
        _Soft ("Depth fade (m)", Float) = 0.25
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex sv
            #pragma fragment sf
            #pragma target 4.0
            #include "UnityCG.cginc"
            fixed4 _Color, _Edge, _Pale; float _Soft;
            float4 _MistLight;      // rgb = light on the mist (plugin), a unused
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            struct sa { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 info : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct so { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 info : TEXCOORD1; float4 sp : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            float h1(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float n1(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(h1(i), h1(i + float2(1, 0)), f.x), lerp(h1(i + float2(0, 1)), h1(i + float2(1, 1)), f.x), f.y);
            }
            float fbm(float2 p) { return n1(p) * 0.5 + n1(p * 2.03 + 7.1) * 0.27 + n1(p * 4.1 + 3.3) * 0.15 + n1(p * 8.3 + 1.7) * 0.08; }
            so sv(sa i)
            {
                so o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.uv = i.uv; o.info = i.info;
                o.sp = ComputeScreenPos(o.pos);
                o.sp.z = -UnityObjectToViewPos(i.vertex).z;
                return o;
            }
            fixed4 sf(so i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float t = saturate(i.info.x), seed = i.info.y, dens = i.info.z;
                float2 c = i.uv * 2 - 1;
                float r = length(c);
                // 0.14.4 (user's HFX clip): young = a dense streaky jet along the plume (uv.y = along the blood's way: the noise is
                // stretched along it), old = a soft pale haze that lingers
                float young = 1 - smoothstep(0.0, 0.3, t);
                float2 q = float2(c.x * (1.0 + 2.2 * young), c.y) * (1.4 - 0.4 * t) + float2(seed, seed * 1.7) + c * t * 0.5;
                float n = fbm(q * 1.8 + t * 0.35);
                float lumps = fbm(q * 4.2 - t * 0.5 + 11.0);
                float shape = saturate(1 - r * (0.9 + 0.7 * (1 - n)));          // round, its edge pushed in and out by the noise
                float d = smoothstep(0, 0.55, shape) * (0.55 + 0.8 * n) * (0.7 + 0.6 * lumps);
                // in fast; the dense part goes quickly, a thin haze stays long
                float fade = saturate(t / 0.04) * (0.5 + 0.5 * young) * pow(1 - t, 1.1);
                float a = saturate(d * dens * fade * 1.4);
                // soft where it meets a wall or the floor
                float scene = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(i.sp)));
                a *= saturate((scene - i.sp.z) / _Soft);
                clip(a - 0.003);
                float3 col = lerp(_Edge.rgb, _Color.rgb, saturate(d * 1.4));
                col = lerp(col, _Pale.rgb, smoothstep(0.12, 0.55, t));       // red at first, a lighter pinkish haze as it thins
                float3 light = _MistLight.r + _MistLight.g + _MistLight.b > 0.001 ? _MistLight.rgb : float3(1, 1, 1);
                return fixed4(col * light, a);
            }
            ENDCG
        }
    }
    Fallback Off
}
