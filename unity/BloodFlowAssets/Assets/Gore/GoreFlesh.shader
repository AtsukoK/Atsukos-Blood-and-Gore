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
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
        Tags { "LightMode" = "Deferred" }
        Cull Off
        CGPROGRAM
        #pragma vertex gvert
        #pragma fragment frag
        #pragma target 4.0
        #pragma multi_compile_prepassfinal
        #include "GoreDeferred.cginc"
        #include "GoreCut.cginc"

        float _Kind, _BoneR, _Seed, _Scale, _Bump, _InnerOnly;
        fixed4 _Muscle, _MuscleDark, _Fat, _Bone, _Marrow, _Blood;

        float h3(float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7)) + _Seed * 17.13) * 43758.5453); }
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

        gout frag(gv2f v, float face : VFACE)
        {
            // 1.0.13: the torso lining is seen only from inside (through an opening); its outside pokes out of the body (a big
            // black egg on a body's back, user screenshot) and is never drawn
            if (_InnerOnly > 0.5 && face > 0) discard;
            goreCuts(v.lp, 1);
            float3 q = v.lp / max(_Scale, 1e-3);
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
                col = lerp(col, _Blood.rgb, seep * (1 - bone));
                gloss = lerp(0.72, 0.5, bone);
                gloss = lerp(gloss, 0.88, seep);
                hgt = lerp(hgt, 0.2, bone);
            }
            float3 n = normalize(v.wn) * (face < 0 ? -1 : 1);
            n = bumpFromHeight(v.wp, n, hgt * _Bump);
            // 1.0.25: the torso lining (inside faces only) is a dark flesh red, not near black (0.2)
            if (face < 0) { col *= (_InnerOnly > 0.5 ? 0.55 : 0.2); gloss *= (_InnerOnly > 0.5 ? 0.7 : 0.3); }
            return gpack(col, gloss, n, 1);
        }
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
