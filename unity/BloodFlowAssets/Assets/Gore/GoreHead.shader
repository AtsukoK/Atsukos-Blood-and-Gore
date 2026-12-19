// Atsuko's Gore: the solid head (2026-12-04). Every piece of the broken head core (tools/head_core.py) carries its place in the head
// (uv0 = x, y; uv1.x = z, the model's own space), and the layer there is looked up in a 3D field (_Field, HeadField.cginc):
// R = signed distance to the skull's surface, G = to the brain cavity, B = to the head's outside (negative inside).
//   outside the skull: scalp fat just under the skin, then muscle; inside the skull's bone: dense bone at both faces, red spongy
//   bone between; a thin dark membrane; the brain (grey folded rim, paler inside).
// _Keep[4] (xyz, radius in the same space; _KeepCount < 0 = all of it): only these balls round the openings are drawn on a head
// (the rest stays hidden inside the head, where it could poke through the face). The inside of a cut piece shows as dark flesh.
// Own deferred pass (GoreDeferred.cginc) like the other gore shaders.
Shader "Atsuko/Gore/Head"
{
    Properties
    {
        _Field ("Layer field", 3D) = "" {}
        _Blood ("Blood coat 0..1", Float) = 0.5
        _Seed ("Seed", Float) = 1
        _KeepCount ("Keep balls (-1 = all)", Float) = -1
        _Shell ("Outer shell hidden outside skin cuts (m)", Float) = 0.01
        _BloodCol ("Blood", Color) = (0.12, 0.006, 0.005, 1)
        _BloodDark ("Blood, old / thick", Color) = (0.05, 0.003, 0.002, 1)
        _Bone ("Bone", Color) = (0.74, 0.66, 0.55, 1)
        _Sponge ("Spongy bone", Color) = (0.42, 0.13, 0.10, 1)
        _Muscle ("Muscle", Color) = (0.36, 0.05, 0.045, 1)
        _Fat ("Scalp fat", Color) = (0.62, 0.42, 0.3, 1)
        _AmbientFloor ("Least ambient", Float) = 0.04
        _Bump ("Bump height (m per unit)", Float) = 0.0015
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        CGINCLUDE
        #include "HeadField.cginc"
        sampler3D _Field;
        float4 _Keep[4];
        float4 _SkinCut[8];
        float _KeepCount, _Seed, _SkinCount, _Shell;
        float hh3(float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7)) + _Seed * 17.13) * 43758.5453); }
        float hn3(float3 p)
        {
            float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
            return lerp(lerp(lerp(hh3(i), hh3(i + float3(1, 0, 0)), f.x), lerp(hh3(i + float3(0, 1, 0)), hh3(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(hh3(i + float3(0, 0, 1)), hh3(i + float3(1, 0, 1)), f.x), lerp(hh3(i + float3(0, 1, 1)), hh3(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }
        // only the balls round the openings (a ragged edge)
        void keep(float3 cp)
        {
            if (_KeepCount < 0) return;
            float best = -1, n = 0.9 + 0.2 * hn3(cp * 150);   // 1.2.91.28: once, not per ball
            for (int i = 0; i < 4; i++)
            {
                if (i >= (int)_KeepCount) break;
                float r = _Keep[i].w * n;
                best = max(best, r - length(cp - _Keep[i].xyz));
            }
            clip(best);
        }
        float3 corePos(float2 uv0, float2 uv1) { return float3(uv0.x, uv0.y, uv1.x); }
        ENDCG
        Pass
        {
        Tags { "LightMode" = "Deferred" }
        Cull Off
        CGPROGRAM
        #pragma vertex hvert
        #pragma fragment frag
        #pragma target 4.0
        #pragma multi_compile_prepassfinal
        #include "GoreDeferred.cginc"

        float _Blood, _Bump;
        fixed4 _BloodCol, _BloodDark, _Bone, _Sponge, _Muscle, _Fat;

        struct hv2f { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 wn : TEXCOORD1; float3 cp : TEXCOORD2; };
        hv2f hvert(appdata_full v)
        {
            hv2f o;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
            o.wn = UnityObjectToWorldNormal(v.normal);
            o.cp = corePos(v.texcoord.xy, v.texcoord1.xy);
            return o;
        }
        float fbm(float3 p) { return hn3(p) * 0.55 + hn3(p * 2.03) * 0.3 + hn3(p * 4.1) * 0.15; }
        float pores(float3 p)
        {
            float3 i = floor(p), f = frac(p); float d = 9;
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
            {
                float3 c = float3(x, y, z);
                float3 r = float3(hh3(i + c), hh3(i + c + 7.1), hh3(i + c + 13.7));
                d = min(d, length(c + r - f));
            }
            return d;
        }

        gout frag(hv2f v, float face : VFACE)
        {
            float3 cp = v.cp;
            keep(cp);
            float3 wn = normalize(v.wn);
            float3 q = cp / 0.03;                              // pattern space: 3 cm a unit
            float3 f = tex3D(_Field, (cp - HEAD_FIELD_MIN) / HEAD_FIELD_SIZE).rgb;
            float wob = (fbm(q * 3) - 0.5) * 0.0016;            // ragged layer edges
            float sk = (f.r - 0.5) * HEAD_FIELD_RANGE + wob;
            float cv = (f.g - 0.5) * HEAD_FIELD_RANGE + wob * 0.7;
            float depth = -(f.b - 0.5) * HEAD_FIELD_RANGE;      // under the head's outside, metres
            // (2026-12-05) the head's outer shell (its first _Shell m, every face of the pieces there) only where the skin is cut open: elsewhere it is either under
            // the skin anyway or, where the model's head is smaller than this one, it poked out over the face like a red helmet
            if (_KeepCount >= 0 && depth < _Shell)
            {
                float sb = -1, sn = 0.92 + 0.16 * hn3(cp * 120);
                for (int k = 0; k < 8; k++)
                {
                    if (k >= (int)_SkinCount) break;
                    sb = max(sb, _SkinCut[k].w * sn - length(cp - _SkinCut[k].xyz));
                }
                clip(sb);
            }
            float3 col; float smooth; float hgt;
            float bl = saturate((fbm(q * 0.8) - (0.78 - _Blood * 0.5)) * 5);

            if (face < 0)
            {
                // inside a piece cut by a keep ball: dark wet flesh
                wn = -wn;
                col = _Muscle.rgb * 0.45 * (0.8 + 0.4 * fbm(q * 4));
                smooth = 0.6; hgt = fbm(q * 5) * 0.4; bl = max(bl, 0.5);
            }
            else if (cv < 0)
            {
                // brain: a grey-pink folded rim (sulci dark with blood), paler matter inside, very wet
                float g = saturate(1 + cv / 0.003);              // 1 at the rim, 0 deeper than 3 mm
                float folds = abs(fbm(q * 3.2 + 9) - 0.5);
                float sulcus = saturate((0.07 - folds) * 12) * (0.4 + 0.6 * g);
                float3 grey = float3(0.42, 0.24, 0.24), white = float3(0.56, 0.39, 0.37);
                col = lerp(white, grey, saturate(g + (fbm(q * 3) - 0.5) * 0.6));
                col *= 0.88 + 0.24 * hn3(q * 8);
                col = lerp(col, _BloodCol.rgb * 1.4, sulcus * 0.8);
                float vein = saturate((hn3(float3(q.x * 7, q.y * 2, q.z * 7)) - 0.7) * 6) * g;
                col = lerp(col, _BloodCol.rgb * 1.8, vein * 0.6);
                smooth = 0.68; hgt = fbm(q * 3) * 0.7 - sulcus * 1.2; bl *= 0.4;
            }
            else if (sk < 0)
            {
                // the skull's bone: dense at both faces, spongy red between, fine pores full of blood
                float inner = -sk;                                // in the bone, from its outside / inside face (both are the surface)
                float dense = saturate(1 - inner / 0.0016);
                float pd = pores(q * 28);
                float pit = saturate((0.38 - pd) * 5) * (1 - dense);
                col = lerp(_Sponge.rgb, _Bone.rgb, saturate(dense + (fbm(q * 2 + 11) - 0.5) * 0.5));
                col *= 0.85 + 0.3 * hn3(q * 9);
                col = lerp(col, _BloodCol.rgb, pit * 0.75);
                smooth = lerp(0.35, 0.8, pit); hgt = -pit * 0.3 + fbm(q * 6) * 0.25; bl *= 0.6;
            }
            else if (cv < 0.003)
            {
                // the membrane between bone and brain: dark, glossy, vessels
                col = _Muscle.rgb * 0.7 * (0.8 + 0.4 * fbm(q * 5));
                smooth = 0.8; hgt = fbm(q * 4) * 0.3; bl = max(bl, 0.4);
            }
            else
            {
                // scalp: a yellowish fat layer just under the skin, then muscle with its fibres, wet and bloody
                // (the outside itself, under the skin: raw and bloody, a fat speckle)
                float fat = saturate(1 - abs(depth - 0.0028) / 0.0016) * (0.5 + 0.5 * hn3(q * 10));
                if (depth < 0.001) { fat = saturate((fbm(q * 5) - 0.6) * 4) * 0.5; bl = max(bl, 0.55); }
                float fib = hn3(float3(q.x * 2, q.y * 9, q.z * 2));
                col = _Muscle.rgb * (0.75 + 0.5 * fib);
                col = lerp(col, _Fat.rgb * (0.85 + 0.3 * hn3(q * 14)), fat);
                smooth = lerp(0.55, 0.7, fat); hgt = fib * 0.35 + fbm(q * 6) * 0.2; bl = max(bl * 0.8, 0.15);
            }
            [branch] if (bl > 0)   // 1.2.91.28: the blood's own look only where there is blood
            {
                float thick = saturate((fbm(q * 0.8 + 3.1) - 0.5) * 3);
                float3 blood = lerp(_BloodCol.rgb, _BloodDark.rgb, thick) * (0.8 + 0.4 * hn3(q * 6));
                col = lerp(col, blood, bl);
            }
            smooth = lerp(smooth, 0.88, bl);
            float3 n = bumpFromHeight(v.wp, wn, hgt * _Bump);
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
            struct s2f { V2F_SHADOW_CASTER; float3 cp : TEXCOORD1; };
            s2f sv(appdata_full v) { s2f o; TRANSFER_SHADOW_CASTER_NORMALOFFSET(o) o.cp = corePos(v.texcoord.xy, v.texcoord1.xy); return o; }
            float4 sf(s2f i) : SV_Target
            {
                keep(i.cp);
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
    Fallback Off
}
