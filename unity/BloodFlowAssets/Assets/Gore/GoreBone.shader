// Atsuko's Gore: bone pieces (skull shards, broken bones). One material per part of the fractured model:
//   _Part 0 outer surface (the model's textures), 1 inner wall (brain side), 2 break faces (spongy bone, blood in the pores),
//   3 a torn soft tissue face (brain: grey rim over white matter, wet, streaked with blood).
// GoreCut.cginc: shot-away tunnels (the ribcage / organs under a wound) are not drawn; the inside of a cut piece shows as
// broken bone (bone) or torn tissue (organs).
// _Blood 0..1: how much blood coats it. Own deferred pass (GoreDeferred.cginc) like GoreFlesh.
Shader "Atsuko/Gore/Bone"
{
    Properties
    {
        _MainTex ("Base colour", 2D) = "white" {}
        _BumpMap ("Normal map", 2D) = "bump" {}
        _RoughMap ("Roughness", 2D) = "gray" {}
        _Part ("0 outer, 1 inner wall, 2 bone break, 3 soft tissue break (brain)", Float) = 0
        _Blood ("Blood coat 0..1", Float) = 0.5
        _Film ("Blood as a thin see-through film 0..1 (1.2.91.20, ribs)", Float) = 0
        _Rest ("Pattern by the place at rest in uv1 (1.2.91.23, skinned guts)", Float) = 0
        _Seed ("Seed", Float) = 1
        _Scale ("Pattern size (m)", Float) = 0.03
        _Tint ("Bone tint", Color) = (0.72, 0.64, 0.54, 1)
        _BloodCol ("Blood", Color) = (0.12, 0.006, 0.005, 1)
        _BloodDark ("Blood, old / thick", Color) = (0.05, 0.003, 0.002, 1)
        _Sponge ("Spongy bone", Color) = (0.42, 0.13, 0.10, 1)
        _AmbientFloor ("Least ambient", Float) = 0.04
        _Bump ("Bump height (m per unit)", Float) = 0.002
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
        Tags { "LightMode" = "Deferred" }
        Cull Off
        CGPROGRAM
        #pragma vertex gvertw
        #pragma fragment frag
        #pragma target 4.0
        #pragma multi_compile_prepassfinal
        #include "GoreDeferred.cginc"
        #include "GoreCut.cginc"

        #include "GoreWobble.cginc"
        float _Rest;
        gv2f gvertw(appdata_full v)
        {
            gv2f o = gvert(v);
            if (_Rest > 0.5) o.lp = v.texcoord1.xyz;
            if (_WobP.w > 0.5) { goreWobble(v.vertex.xyz, o.wp, o.wn); o.pos = mul(UNITY_MATRIX_VP, float4(o.wp, 1)); }
            return o;
        }

        sampler2D _MainTex, _BumpMap, _RoughMap;
        float _Part, _Film, _Blood, _Seed, _Scale, _Bump;
        fixed4 _Tint, _BloodCol, _BloodDark, _Sponge;

        float h3(float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7)) + _Seed * 17.13) * 43758.5453); }
        float n3(float3 p)
        {
            float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
            return lerp(lerp(lerp(h3(i), h3(i + float3(1, 0, 0)), f.x), lerp(h3(i + float3(0, 1, 0)), h3(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(h3(i + float3(0, 0, 1)), h3(i + float3(1, 0, 1)), f.x), lerp(h3(i + float3(0, 1, 1)), h3(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }
        float fbm(float3 p) { return n3(p) * 0.55 + n3(p * 2.03) * 0.3 + n3(p * 4.1) * 0.15; }
        // pores: distance to the nearest random point in a cell grid (small round pits)
        float pores(float3 p)
        {
            float3 i = floor(p), f = frac(p); float d = 9;
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
            {
                float3 c = float3(x, y, z);
                float3 r = float3(h3(i + c), h3(i + c + 7.1), h3(i + c + 13.7));
                d = min(d, length(c + r - f));
            }
            return d;
        }

        gout frag(gv2f v, float face : VFACE)
        {
            goreCuts(v.lp, 1);
            float3 q = v.lp / max(_Scale, 1e-3);
            float3 wn = normalize(v.wn);
            float part = _Part;
            // the inside of a piece (seen through a cut): broken bone, facing the eye
            if (face < 0) { wn = -wn; part = _Part > 2.5 ? 3 : 2; }
            float3 nTex = wn;
            float3 col; float smooth; float hgt = 0;
            // blood: patches over everything, thicker where the noise is low; wet and glossy
            float bl = saturate((fbm(q * 0.8) - (0.78 - _Blood * 0.5)) * 5);

            if (part < 0.5)
            {
                col = tex2D(_MainTex, v.uv).rgb * _Tint.rgb;
                smooth = 1 - tex2D(_RoughMap, v.uv).r;
                float3 tn = UnpackNormal(tex2D(_BumpMap, v.uv));
                float3 wt = normalize(v.wt.xyz - wn * dot(wn, v.wt.xyz));
                float3 wb = cross(wn, wt) * v.wt.w;
                nTex = normalize(tn.x * wt + tn.y * wb + tn.z * wn);
            }
            else if (part < 1.5)
            {
                // the brain side: grooves of the vessels, torn membrane, mostly bloody
                col = _Tint.rgb * 0.55 * (0.7 + 0.4 * fbm(q * 3));
                col = lerp(col, _Sponge.rgb * 0.6, saturate((fbm(q * 2 + 5) - 0.45) * 3));
                bl = max(bl, 0.35 + _Blood * 0.5);
                smooth = 0.35;
                hgt = fbm(q * 4) * 0.5;
            }
            else if (part > 2.5)
            {
                // torn brain: a grey-pink rim (grey matter) folding into paler matter, very wet, blood streaks and small clots
                float layer = fbm(q * 1.6 + 4);
                float3 grey = float3(0.46, 0.32, 0.32), white = float3(0.66, 0.55, 0.52);
                col = lerp(grey, white, saturate((layer - 0.45) * 3));
                col *= 0.85 + 0.3 * n3(q * 7);
                float streak = saturate((n3(float3(q.x * 6, q.y * 1.5, q.z * 6)) - 0.62) * 5);
                col = lerp(col, _BloodCol.rgb * 1.6, streak);
                smooth = 0.82;
                hgt = fbm(q * 3) * 0.6;
                bl *= 0.4;
            }
            else
            {
                // the break: dense bone at both skins, a spongy red layer between them; fine pores full of blood, wet
                float pd = pores(q * 32);
                float pit = saturate((0.38 - pd) * 5);
                float layer = fbm(q * 1.2 + 11);
                col = lerp(_Tint.rgb * 0.8, _Sponge.rgb, saturate((layer - 0.3) * 2.5));
                col *= 0.85 + 0.3 * n3(q * 9);
                col = lerp(col, _BloodCol.rgb, pit * 0.7);
                smooth = lerp(0.35, 0.8, pit);
                hgt = -pit * 0.3 + fbm(q * 6) * 0.3;
                bl *= 0.7;
            }
            // 1.2.91.20 (user: the ribs too red to see): a thin film: the bone's own colour and shading through light red, darker only in
            // small clots where the blood is thick
            [branch] if (bl > 0)   // 1.2.91.28: the blood's own look only where there is blood
            {
            float thick = saturate((fbm(q * 0.8 + 3.1) - 0.5) * 3);
            float3 blood = lerp(_BloodCol.rgb, _BloodDark.rgb, thick) * (0.8 + 0.4 * n3(q * 6));
            if (_Film > 0.001)
            {
                float clot = saturate((thick - 0.4) * 2.2) * saturate((n3(q * 3.1) - 0.38) * 4);
                float3 film = col * lerp(float3(0.96, 0.46, 0.42), float3(0.84, 0.13, 0.11), saturate(thick * 0.8 + n3(q * 5) * 0.4 - 0.1));
                film = lerp(film, _BloodCol.rgb * 1.8, clot * 0.75);
                blood = lerp(blood, film, _Film);
            }
            col = lerp(col, blood, bl);
            }
            smooth = lerp(smooth, 0.88, bl);
            float3 n = hgt != 0 ? bumpFromHeight(v.wp, wn, hgt * _Bump) : nTex;
            return gpack(col, smooth, n, 1);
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
            #include "GoreWobble.cginc"
            struct s2f { V2F_SHADOW_CASTER; float3 lp : TEXCOORD1; };
            s2f sv(appdata_base v)
            {
                s2f o; o.lp = v.vertex.xyz;
                if (_WobP.w > 0.5) { float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz, wn = UnityObjectToWorldNormal(v.normal); goreWobble(v.vertex.xyz, wp, wn); v.vertex = mul(unity_WorldToObject, float4(wp, 1)); }
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }
            float4 sf(s2f i) : SV_Target
            {
                goreCuts(i.lp, 0);
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
    Fallback Off
}
