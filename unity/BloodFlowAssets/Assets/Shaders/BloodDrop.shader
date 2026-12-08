// Blood Flow: a drop of blood in the air (Airborne.cs draws them instanced: thousands in a few calls). A small stretched ball, dark red and
// wet, lit by the scene (the same own deferred G-buffer pass as Atsuko's Gore's shaders: Tarkov's light buffer encoding, _LightBuffer).
Shader "Atsuko/BloodFlow/Drop"
{
    Properties
    {
        _Color ("Blood", Color) = (0.16, 0.006, 0.004, 1)
        _Smooth ("Wetness", Float) = 0.93
        _AmbientFloor ("Least ambient", Float) = 0.03
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "Deferred" }
            Cull Back
            CGPROGRAM
            #pragma vertex dv
            #pragma fragment df
            #pragma target 4.0
            #pragma multi_compile_instancing
            #pragma multi_compile_prepassfinal
            #include "../Gore/GoreDeferred.cginc"
            fixed4 _Color; float _Smooth;
            struct da { float4 vertex : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct dvo { float4 pos : SV_POSITION; float3 wn : TEXCOORD0; float3 lp : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            dvo dv(da i)
            {
                dvo o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.wn = UnityObjectToWorldNormal(i.normal);
                o.lp = i.vertex.xyz;
                return o;
            }
            gout df(dvo i)
            {
                float3 n = normalize(i.wn);
                // a little darker at the tail (thicker blood trails behind)
                float3 c = _Color.rgb * lerp(0.7, 1.15, saturate(i.lp.z + 0.5));
                return gpack(c, _Smooth, n, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
