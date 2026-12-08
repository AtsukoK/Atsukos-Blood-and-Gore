// Blood Flow 0.14.0: the burst of blood at a wound in its first half second (in place of HollywoodFX's squib flipbooks).
// One splat shape from the stamp atlas (Textures/StampAtlas.png, its alpha = how thick the blood is) on a quad that Squib.cs builds
// every frame (world space, facing the camera or lying along the burst). The shape grows (the quad), then tears apart: the thin parts
// go first, the thick core last, so it breaks into strands and drops the way the baked liquid flipbooks do. Wet, red, bumpy by thickness.
// uv = 0..1 on the quad; uv2 = the cell's corner in the atlas; uv3 = (age 0..1, seed, cell size, 0).
// Same own deferred G-buffer pass as the other Blood Flow / Gore shaders (Tarkov's light buffer encoding, _LightBuffer).
Shader "Atsuko/BloodFlow/Squib"
{
    Properties
    {
        _StampAtlas ("Stamp atlas", 2D) = "black" {}
        _Color ("Blood", Color) = (0.17, 0.007, 0.005, 1)
        _Thin ("Blood, thin", Color) = (0.30, 0.013, 0.009, 1)
        _Smooth ("Wetness", Float) = 0.92
        _Glow ("Edge glow", Float) = 0.12
        _AmbientFloor ("Least ambient", Float) = 0.07
        _Bulge ("Thickness bump (m)", Float) = 0.004
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "Deferred" }
            Cull Off
            CGPROGRAM
            #pragma vertex sv
            #pragma fragment sf
            #pragma target 4.0
            #pragma multi_compile_prepassfinal
            #include "../Gore/GoreDeferred.cginc"
            sampler2D _StampAtlas;
            fixed4 _Color, _Thin; float _Smooth, _Glow, _Bulge;
            struct sa { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float2 cell : TEXCOORD1; float4 info : TEXCOORD2; };
            struct so { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 wn : TEXCOORD1; float2 uv : TEXCOORD2; float2 cell : TEXCOORD3; float4 info : TEXCOORD4; UNITY_VERTEX_OUTPUT_STEREO };
            float h1(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float n1(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(h1(i), h1(i + float2(1, 0)), f.x), lerp(h1(i + float2(0, 1)), h1(i + float2(1, 1)), f.x), f.y);
            }
            so sv(sa i)
            {
                so o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);   // world-space mesh (identity matrix)
                o.wp = mul(unity_ObjectToWorld, i.vertex).xyz;
                o.wn = UnityObjectToWorldNormal(i.normal);
                o.uv = i.uv; o.cell = i.cell; o.info = i.info;
                return o;
            }
            gout sf(so i, fixed facing : VFACE)
            {
                float t = i.info.x, seed = i.info.y, cs = i.info.z;
                float2 uv = saturate(i.uv);
                float2 auv = i.cell + (uv * 0.96 + 0.02) * cs;
                float a = tex2D(_StampAtlas, auv).a;
                float b = tex2Dbias(_StampAtlas, float4(auv, 0, 2.5)).a;     // the same shape blurred: thick cores stay together longer
                float nz = n1(uv * 7 + seed * 13.1) * 0.6 + n1(uv * 19 + seed * 5.7) * 0.4;
                float tear = n1(uv * 9 + seed * 3.3) * 0.5 + n1(uv * 21 + seed * 9.1) * 0.35 + n1(uv * 47 + seed * 1.7) * 0.15;   // where the sheet of blood rips first
                // tearing: the bar rises with age; early on everything that has blood shows, then holes open in the thick middle too
                // (by the tear noise) until only drops and strands are left
                float v = (a * 0.6 + b * 0.4) * (0.45 + tear * 1.0 + (nz - 0.5) * 0.12);   // nothing where there is no blood
                float bar = lerp(0.05, 1.3, pow(saturate(t), 0.9));
                clip(v - bar);
                float3 n = normalize(i.wn) * (facing > 0 ? 1 : -1);
                n = bumpFromHeight(i.wp, n, (sqrt(saturate((v - bar) / 0.25)) + nz * 0.15) * _Bulge);
                float thin = saturate(1 - a);
                float3 col = lerp(_Color.rgb, _Thin.rgb, thin * 0.7);
                col *= 0.9 + 0.2 * nz;
                gout o = gpack(col, _Smooth, n, 1);
                // light through thin blood at the edges: so it reads red, not black, in a dark room
                float3 vd = normalize(_WorldSpaceCameraPos - i.wp);
                float rim = pow(1 - saturate(abs(dot(n, vd))), 2);
                float edge = saturate(1 - (v - bar) / 0.12);
                float3 add = _Thin.rgb * _Glow * (0.3 + rim + edge * 0.6);
                bool ldr = _LightBuffer > 1.5;
            #ifndef UNITY_HDR_ON
                if (_LightBuffer < 0.5) ldr = true;
            #endif
                if (ldr) o.g3.rgb = o.g3.rgb * exp2(-add); else o.g3.rgb += add;
                return o;
            }
            ENDCG
        }
    }
    Fallback Off
}
