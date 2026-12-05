Shader "Stabby/Foliage"
{
    Properties
    {
        _BaseColor ("Bark", Color) = (1, 1, 1, 3)
        _Leaf ("Leaf", Vector) = (0.2, 0.3, 0.1, 2)
        _Fade ("Fade", Vector) = (1, 1, 0, 1)
        _LeafAtlas ("Leaf atlas", 2D) = "white" {}
        _Imp ("Impostor blend", Float) = 0
        _Thin ("Thin", Float) = 0
        _A2M ("Alpha to mask", Float) = 1
        _ImpGrid ("Impostor grid", Vector) = (1, 1, 8, 0)
        _ImpA ("Impostor albedo", 2D) = "black" {}
        _ImpB ("Impostor normal", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Game/Grass/Wind.hlsl"
        #include "Assets/Viewer/Shaders/Clock.hlsl"

        CBUFFER_START(UnityPerMaterial)
        float4 _BaseColor;
        float4 _Leaf;
        float4 _Fade;
        float4 _ImpGrid;
        float _Imp;
        float _Thin;
        CBUFFER_END

        #ifdef UNITY_DOTS_INSTANCING_ENABLED
        UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
            UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
            UNITY_DOTS_INSTANCED_PROP(float4, _Leaf)
            UNITY_DOTS_INSTANCED_PROP(float4, _Fade)
            UNITY_DOTS_INSTANCED_PROP(float, _Imp)
            UNITY_DOTS_INSTANCED_PROP(float, _Thin)
        UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
        #define _BaseColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor)
        #define _Leaf UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _Leaf)
        #define _Fade UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _Fade)
        #define _Imp UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Imp)
        #define _Thin UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Thin)
        #endif

        float _StabbyFoliageOff, _StabbyImpostorOff, _StabbyFoliageWindOff, _StabbyFoliageLimbOff, _StabbyFoliageShadowOff, _StabbyFoliageShadowClipOff, _StabbyFoliageBarkOff, _StabbyFoliageMossOff, _StabbyFoliageLichenOff, _StabbyFoliageLeafDetailOff, _StabbyFoliageLeafOff;
        TEXTURE2D(_LeafAtlas);
        SAMPLER(sampler_LeafAtlas);
        TEXTURE2D(_ImpA);
        TEXTURE2D(_ImpB);
        SAMPLER(sampler_ImpA);

        float Bayer(float2 p)
        {
            uint2 q = (uint2)p & 3u;
            static const float m[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
            return (m[(q.x << 2) | q.y] + 0.5) / 16.0;
        }

        float LeafCut(float ao, float j)
        {
            return 0.5 + 0.2 * saturate((ao - 0.72) * 3.6) * (0.55 + 0.45 * j);
        }

        float3 LeafTint(float hue)
        {
            return _Leaf.rgb * (1 + hue * float3(0.34, 0.24, -0.1));
        }

        struct FoliageIn
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 uv : TEXCOORD0;
            float4 wind : TEXCOORD1;
            float4 pivot : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        float3 ImpDir(float2 g, float n)
        {
            float2 o = g / (n - 1) * 2 - 1;
            float2 h = float2(o.x + o.y, o.x - o.y) * 0.5;
            return normalize(float3(h.x, 1 - abs(h.x) - abs(h.y), h.y));
        }

        void ImpBasis(float3 d, out float3 r, out float3 u)
        {
            r = cross(d, float3(0, 1, 0));
            r = dot(r, r) > 1e-6 ? normalize(r) : float3(-1, 0, 0);
            u = cross(r, d);
        }

        float2 ImpFrame(float3 p, float3 d, float2 g, float s, float n)
        {
            float3 dk = ImpDir(g, n), rk, uk;
            ImpBasis(dk, rk, uk);
            float3 q = p - d * dot(p, dk) / max(dot(d, dk), 0.05);
            return float2(dot(q, rk), dot(q, uk)) * 2 / s;
        }

        float3 ImpostorVertex(FoliageIn i, out float4 xy01, out float4 xy2w, out float3 cells)
        {
            float3 c = i.wind.xyz;
            float s = i.wind.w;
            float n = _ImpGrid.z;
            float3 d = TransformWorldToObject(_WorldSpaceCameraPos) - c;
            d = dot(d, d) > 1e-6 ? normalize(d) : float3(0, 1, 0);
            float3 dv = d;
            d.y = max(d.y, 0);
            float3 e = d / (abs(d.x) + d.y + abs(d.z) + 1e-6);
            float2 g = clamp((float2(e.x + e.z, e.x - e.z) * 0.5 + 0.5) * (n - 1), 0, n - 1);
            float2 b = min(floor(g), n - 2), f = g - b;
            bool lower = f.x + f.y < 1;
            float2 g0 = lower ? b : b + 1, g1 = b + float2(1, 0), g2 = b + float2(0, 1);
            float3 w = lower ? float3(1 - f.x - f.y, f.x, f.y) : float3(f.x + f.y - 1, 1 - f.y, 1 - f.x);
            float3 vr = normalize(TransformWorldToObjectDir(UNITY_MATRIX_V[0].xyz)), vu = normalize(TransformWorldToObjectDir(UNITY_MATRIX_V[1].xyz));
            float3 p = (vr * i.uv.x + vu * i.uv.y) * 0.5 * s;
            xy01 = float4(ImpFrame(p, dv, g0, s, n), ImpFrame(p, dv, g1, s, n));
            xy2w = float4(ImpFrame(p, dv, g2, s, n), w.xy);
            float base = i.uv.z * n * n;
            cells = base + float3(g0.y * n + g0.x, g1.y * n + g1.x, g2.y * n + g2.x);
            return TransformObjectToWorld(c + p);
        }

        float4 ImpUv(float cell, float2 xy)
        {
            float cols = _ImpGrid.x;
            float2 at = float2(fmod(cell, cols), floor(cell / cols));
            return float4((at + 0.5 + 0.5 * _ImpGrid.y * clamp(xy, -1, 1)) / cols, all(abs(xy) <= 1), 0);
        }

        float3 FoliageThin(FoliageIn i)
        {
            float th = _Thin;
            [branch] if (th <= 0) return i.positionOS.xyz;
            float s = i.pivot.w;
            float k = s >= 1 ? lerp(1, s, th) : saturate((s * 0.8 + 0.2 - th) * 5);
            return i.pivot.xyz + k * (i.positionOS.xyz - i.pivot.xyz);
        }

        float3 FoliageWind(FoliageIn i, out float3 normalWS)
        {
            i.positionOS.xyz = FoliageThin(i);
            float3 wp = TransformObjectToWorld(i.positionOS.xyz);
            normalWS = TransformObjectToWorldNormal(i.normalOS);
            float w = _Leaf.w;
            float sway = saturate(w), flutter = saturate(w - 1);
            [branch] if (sway <= 0 || _StabbyFoliageWindOff > 0) return wp;
            float3 root = UNITY_MATRIX_M._m03_m13_m23;
            float size = max(_Fade.w, 0.1);
            float seed = frac(dot(root.xz, float2(0.1373, 0.2719)));
            float t = StabbyTime;
            float hz = _StabbyWind.w * rsqrt(max(size, 0.5)) * 1.6;
            float gust = WindGust(root.xz, t);
            float2 push = _StabbyWind.xy * (_StabbyWind.z * (1 + 0.25 * sin(6.2831853 * (_StabbyWind.w * t + seed))) + _StabbyGust.z * gust);
            float slow = sin(6.2831853 * (hz * t + seed));
            float h = saturate(i.positionOS.y);
            float2 trunk = push * (0.75 + 0.25 * slow) * (h * h) * size * 0.05;
            float3 off = float3(trunk.x, -0.5 * dot(trunk, trunk) / max(size, 0.1), trunk.y) * sway;
            [branch] if (_StabbyFoliageLimbOff <= 0)
            {
                float2 dir = _StabbyWind.xy;
                float2 side = float2(-dir.y, dir.x);
                float bend = i.wind.x;
                float bph = 6.2831853 * (hz * 2.3 * t + i.wind.z);
                float amp = size * (0.012 + 0.03 * (_StabbyWind.z + _StabbyGust.z * gust));
                float2 limb = (dir * (0.6 + 0.4 * sin(bph)) + side * 0.5 * sin(bph * 0.73 + 1.7)) * bend * amp;
                float bob = sin(bph * 1.1 + 0.6) * bend * amp * 0.35;
                off += float3(limb.x, bob, limb.y) * sway;
                [branch] if (flutter > 0 && i.uv.w > 0.5 && i.uv.w < 1.5)
                {
                    float fph = 6.2831853 * (t * (3.1 + 1.7 * i.wind.w) + i.wind.w * 11.0);
                    float fl = i.wind.y * flutter * size * (0.004 + 0.012 * gust) * (sin(fph) + 0.5 * sin(fph * 2.37 + 1.3));
                    off += normalWS * fl;
                }
            }
            return wp + off;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            AlphaToMask [_A2M]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float4 _StabbySky, _StabbyGround, _StabbySand, _StabbyFieldUV, _StabbyIce;
            TEXTURE2D(_StabbyBiome);
            SAMPLER(sampler_StabbyBiome);
            TEXTURE2D(_StabbyBed);
            SAMPLER(sampler_StabbyBed);
            float _StabbyStrataPeriod;
            TEXTURE2D(_StabbyStrata);
            SAMPLER(sampler_StabbyStrata);

            float3 ToLinear(float3 c) { return c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4); }

            #include "Assets/Viewer/Shaders/TerrainMaterials.hlsl"
            #include "Assets/Viewer/Shaders/Contact.hlsl"
            #include "Assets/Viewer/Shaders/Bark.hlsl"
            #include "Assets/Viewer/Shaders/LocalLights.hlsl"
            #include "Assets/Viewer/Shaders/CaveSky.hlsl"
            #include "Assets/Viewer/Shaders/Clouds.hlsl"
            #include "Assets/Viewer/Shaders/FarShade.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float4 uv : TEXCOORD2;
                float fog : TEXCOORD3;
                float4 imp0 : TEXCOORD4;
                float4 imp1 : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(FoliageIn i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                float3 n = 0;
                float3 wp;
                o.uv = i.uv;
                o.imp0 = 0;
                o.imp1 = 0;
                [branch] if (i.uv.w > 1.5) wp = ImpostorVertex(i, o.imp0, o.imp1, n);
                else wp = FoliageWind(i, n);
                o.positionWS = wp;
                o.positionCS = _StabbyFoliageOff > 0 || (_StabbyImpostorOff > 0 && i.uv.w > 1.5) || (_StabbyFoliageLeafOff > 0 && i.uv.w > 0.5 && i.uv.w < 1.5) ? float4(0, 0, -2, 1) : TransformWorldToHClip(wp);
                o.normalWS = n;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 fade = _Fade;
                float dither = Bayer(i.positionCS.xy);
                clip(fade.x - dither);
                float size = max(fade.w, 0.1);
                float3 wp = i.positionWS;
                bool imp = i.uv.w > 1.5;
                clip(imp ? _Imp - dither : dither - _Imp);
                bool leaf = i.uv.w > 0.5;
                float4 la = 0;
                float j = (i.uv.w - 1) * 3.333;
                [branch] if (leaf && !imp)
                {
                    la = SAMPLE_TEXTURE2D(_LeafAtlas, sampler_LeafAtlas, i.uv.xy);
                    clip(la.a - LeafCut(i.uv.z, j));
                }
                float3 n = imp ? 0 : normalize(i.normalWS);
                float3 v = normalize(_WorldSpaceCameraPos - wp);
                float3 albedo;
                float trans = 0, ao = 1;
                float alpha = 1;
                float2 m = i.uv.xy * size, dm1 = ddx(m), dm2 = ddy(m);
                float3 dp1 = ddx(wp), dp2 = ddy(wp);
                Light l = GetMainLight(TransformWorldToShadowCoord(wp), wp, half4(1, 1, 1, 1));
                l.shadowAttenuation = FarShade(wp, l.shadowAttenuation);
                float sky = CaveSky(wp);
                l.color *= sky;
                float above = max(wp.y - fade.z, 0);
                [branch] if (imp)
                {
                    float3 cells = round(i.normalWS);
                    float3 w = float3(i.imp1.zw, 1 - i.imp1.z - i.imp1.w);
                    float4 u0 = ImpUv(cells.x, i.imp0.xy), u1 = ImpUv(cells.y, i.imp0.zw), u2 = ImpUv(cells.z, i.imp1.xy);
                    w *= float3(u0.z, u1.z, u2.z);
                    float4 a = w.x * SAMPLE_TEXTURE2D(_ImpA, sampler_ImpA, u0.xy) + w.y * SAMPLE_TEXTURE2D(_ImpA, sampler_ImpA, u1.xy) + w.z * SAMPLE_TEXTURE2D(_ImpA, sampler_ImpA, u2.xy);
                    clip(a.a - 0.4);
                    float4 b = (w.x * SAMPLE_TEXTURE2D(_ImpB, sampler_ImpA, u0.xy) + w.y * SAMPLE_TEXTURE2D(_ImpB, sampler_ImpA, u1.xy) + w.z * SAMPLE_TEXTURE2D(_ImpB, sampler_ImpA, u2.xy)) / a.a;
                    a.rgb /= a.a;
                    n = normalize(TransformObjectToWorldNormal(b.rgb * 2 - 1));
                    float shade = a.r * 1.5;
                    float3 leafColor = LeafTint(a.g - 0.5);
                    albedo = lerp(leafColor, _BaseColor.rgb * 1.3, a.b) * shade;
                    trans = 1 - a.b;
                    ao = b.a;
                }
                else if (leaf)
                {
                    float4 a = la;
                    alpha = a.a;
                    float shade = a.r * 1.5 * (1 + 0.16 * j);
                    float3 leafColor = LeafTint(a.g - 0.5 + 0.3 * j);
                    albedo = lerp(leafColor * shade, _BaseColor.rgb * shade * 1.3, a.b);
                    trans = 1 - a.b;
                    [branch] if (_StabbyFoliageLeafDetailOff > 0) { albedo = _Leaf.rgb; trans = 1; }
                    ao = i.uv.z;
                }
                else
                {
                    float fp = max(length(dm1), length(dm2));
                    bool spruce = i.uv.w > 0.125;
                    float tone = 0.5, fresh = 0;
                    float3 b = 0;
                    [branch] if (_StabbyFoliageBarkOff <= 0) b = spruce ? SpruceBark(m, fp, tone, fresh) : OakBark(m, fp, tone);
                    float3 lw = float3(0.2126, 0.7152, 0.0722);
                    albedo = _BaseColor.rgb * (spruce ? 0.62 + 0.5 * tone : 0.5 + 0.6 * tone);
                    albedo = spruce ? lerp(albedo, albedo * float3(1.35, 0.95, 0.75), fresh) : lerp(albedo, dot(albedo, lw) * float3(1.04, 1, 0.94), 0.4 * saturate(tone));
                    float moss = 0;
                    [branch] if (above < 2.6 && _StabbyFoliageMossOff <= 0)
                    {
                        float3 sideN = normalize(float3(n.x, 0, n.z) + 1e-4), ld = normalize(float3(l.direction.x, 0, l.direction.z) + 1e-4);
                        float shadeSide = 0.5 - 0.5 * dot(sideN, ld);
                        float4 mn = OrgRP3(wp, OrgF(0), 0, 0), mf = OrgRP3(wp, OrgF(1), 17.3, 1);
                        float reach = lerp(0.25, 1.6, shadeSide) + 0.45 * mn.x;
                        moss = saturate((reach - above) * 3 + 0.5 * mf.x) * smoothstep(0.15, 0.6, shadeSide + 0.35 * mn.x) * (spruce ? 0.8 : lerp(1.3, 0.7, saturate(tone)));
                        moss = saturate(moss);
                        albedo = lerp(albedo, float3(0.15, 0.19, 0.065) * (0.85 + 0.3 * mf.x), moss);
                    }
                    [branch] if (_StabbyFoliageLichenOff <= 0)
                    {
                        float4 lc = OrgRP3(wp, OrgF(1), 31.1, 1);
                        float lic = smoothstep(0.42, 0.62, lc.x) * (spruce ? 0.35 : 0.55) * (1 - moss) * BarkFade(4.7, fp);
                        albedo = lerp(albedo, dot(albedo, lw) * float3(0.9, 1.03, 0.78) * (2.1 + 0.3 * lc.y), 0.6 * lic);
                    }
                    [branch] if (_StabbyFieldUV.x > 0 && above < 1) albedo = ContactObject(albedo, wp, fade.z + ContactBed(wp.xz) - ContactBed(UNITY_MATRIX_M._m03_m13_m23.xz), size);
                    float3 dp2perp = cross(dp2, n), dp1perp = cross(n, dp1);
                    float3 T = dp2perp * dm1.x + dp1perp * dm2.x, B = dp2perp * dm1.y + dp1perp * dm2.y;
                    float inv = rsqrt(max(max(dot(T, T), dot(B, B)), 1e-12));
                    float depth = (spruce ? 0.012 : 0.01) * (1 - 0.6 * moss);
                    n = normalize(n - depth * inv * (T * b.y + B * b.z));
                    ao = i.uv.z * (spruce ? 0.8 + 0.2 * tone : 0.7 + 0.3 * saturate(tone));
                }
                float groundAo = lerp(0.6, 1, smoothstep(0, min(1.2, 0.5 * size), above));
                ao *= groundAo;
                float ndl = dot(n, l.direction);
                float diffuse = lerp(saturate(ndl), saturate((ndl + 0.6) / 1.6), imp ? trans : leaf ? 1 : 0);
                float3 ambient = (_StabbySky.a > 0 || _StabbyGround.a > 0 ? lerp(_StabbyGround.rgb, _StabbySky.rgb, n.y * 0.5 + 0.5) : lerp(float3(0.25, 0.24, 0.22), float3(0.45, 0.5, 0.58), n.y * 0.5 + 0.5)) * sky;
                float vl = saturate(dot(-v, l.direction));
                float back = vl * vl * vl * 0.8 + saturate(-ndl) * 0.35;
                float self = imp ? lerp(0.45, 1, ao * ao) : 1;
                float3 direct = l.color * l.shadowAttenuation * self;
                float3 glow = l.color * lerp(0.25, 1, l.shadowAttenuation) * lerp(0.4, 1, ao) * self * self;
                float leafy = imp ? trans : leaf ? 1 : 0;
                float3 sun = lerp(1, float3(1.1, 1.04, 0.86), leafy * saturate(ndl) * (imp ? 0.35 : 1)), cool = lerp(1, lerp(float3(0.84, 0.93, 1.06), 1, ao * ao), leafy);
                float3 c = albedo * (direct * diffuse * lerp(0.6, 1, ao) * sun + (ambient * cool + LocalLights(wp, n, i.positionCS)) * (leaf && !imp ? lerp(0.3, 1.15, ao) : ao)) + albedo * float3(1.1, 1.2, 0.55) * 1.35 * glow * back * trans;
                return half4(StabbyDeckMix(MixFogColor(c, unity_FogColor.rgb * sky, i.fog), i.positionWS, sky), alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(FoliageIn i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                float3 wn;
                float3 wp;
                [branch] if (_Fade.y > 0.875) wp = FoliageWind(i, wn);
                else
                {
                    wp = TransformObjectToWorld(FoliageThin(i));
                    wn = TransformObjectToWorldNormal(i.normalOS);
                }
                float4 cs = TransformWorldToHClip(ApplyShadowBias(wp, wn, _LightDirection));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = _StabbyFoliageOff > 0 || _StabbyFoliageShadowOff > 0 || i.uv.w > 1.5 || _Fade.y < 0.5 ? float4(0, 0, -2, 1) : cs;
                o.uv = i.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 fade = _Fade;
                clip(min(fade.y - 0.5, fade.x - Bayer(i.positionCS.xy)));
                [branch] if (i.uv.w > 0.5 && i.uv.w < 1.5 && (_StabbyFoliageShadowClipOff <= 0 || fade.y > 0.875)) clip(SAMPLE_TEXTURE2D(_LeafAtlas, sampler_LeafAtlas, i.uv.xy).a - LeafCut(i.uv.z, (i.uv.w - 1) * 3.333));
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Bake"
            Tags { "LightMode" = "StabbyBake" }
            ZWrite On
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 _StabbyBakeCenter, _StabbyBakeFrame, _StabbyBakeGrid;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalOS : TEXCOORD0;
                float4 uv : TEXCOORD1;
            };

            struct BakeOut
            {
                half4 a : SV_Target0;
                half4 b : SV_Target1;
            };

            Varyings vert(FoliageIn i)
            {
                Varyings o;
                float s = _StabbyBakeCenter.w;
                float3 q = i.positionOS.xyz - _StabbyBakeCenter.xyz;
                float3 d = ImpDir(_StabbyBakeFrame.xy, _StabbyBakeGrid.z), r, u;
                ImpBasis(d, r, u);
                float2 xy = float2(dot(q, r), dot(q, u)) * 2 / s;
                float t = dot(q, d) / s;
                float2 uv = (_StabbyBakeFrame.zw + 0.5 + 0.5 * _StabbyBakeGrid.y * clamp(xy, -1, 1)) / _StabbyBakeGrid.x;
                float2 cs = uv * 2 - 1;
                #if UNITY_UV_STARTS_AT_TOP
                cs.y = -cs.y;
                #endif
                #if UNITY_REVERSED_Z
                float z = clamp(0.5 + t, 0.01, 0.99);
                #else
                float z = clamp(0.5 - t, 0.01, 0.99);
                #endif
                o.positionCS = float4(cs, z, 1);
                o.normalOS = i.normalOS;
                o.uv = i.uv;
                return o;
            }

            BakeOut frag(Varyings i)
            {
                BakeOut o;
                half4 a = half4(0.436, 0.5, 1, 1);
                [branch] if (i.uv.w > 0.5)
                {
                    float4 t = SAMPLE_TEXTURE2D_LOD(_LeafAtlas, sampler_LeafAtlas, i.uv.xy, 0);
                    float j = (i.uv.w - 1) * 3.333;
                    clip(t.a - LeafCut(i.uv.z, j));
                    a = half4(saturate(t.r * (1 + 0.16 * j)), saturate(t.g + 0.3 * j), t.b, 1);
                }
                o.a = a;
                o.b = half4(normalize(i.normalOS) * 0.5 + 0.5, i.uv.z);
                return o;
            }
            ENDHLSL
        }
    }
}
