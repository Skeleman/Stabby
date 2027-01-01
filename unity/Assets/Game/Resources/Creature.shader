Shader "Stabby/Creature"
{
    Properties
    {
        _Fade ("Fade", Vector) = (1, 1, 0, 0)
        _FurBase ("Fur Base", Color) = (0.25, 0.12, 0.05, 1)
        _FurAccent ("Fur Accent", Color) = (0.8, 0.7, 0.56, 1)
        _FurDark ("Fur Dark", Color) = (0.02, 0.015, 0.012, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Viewer/Shaders/Common.hlsl"

        CBUFFER_START(UnityPerMaterial)
        float4 _Fade;
        float4 _FurBase;
        float4 _FurAccent;
        float4 _FurDark;
        CBUFFER_END

        #ifdef UNITY_DOTS_INSTANCING_ENABLED
        UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
            UNITY_DOTS_INSTANCED_PROP(float4, _Fade)
            UNITY_DOTS_INSTANCED_PROP(float4, _FurBase)
            UNITY_DOTS_INSTANCED_PROP(float4, _FurAccent)
            UNITY_DOTS_INSTANCED_PROP(float4, _FurDark)
        UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
        #define _Fade UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _Fade)
        #define _FurBase UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _FurBase)
        #define _FurAccent UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _FurAccent)
        #define _FurDark UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _FurDark)
        #endif

        #ifdef STABBY_CREATURE_BUFFER
        struct CreaturePart { float4 fade; uint bone, fur, group, skin; };
        StructuredBuffer<CreaturePart> _Creatures;
        ByteAddressBuffer _CreatureBones;
        StructuredBuffer<float4> _CreatureFur;
        int _CreatureStart;
        int _CreatureBench;
        CreaturePart CreatureAt(uint id) { return _Creatures[_CreatureStart + id]; }
        float4x4 CreatureBone(uint index)
        {
            uint o = index * 48;
            float4 p1 = asfloat(_CreatureBones.Load4(o)), p2 = asfloat(_CreatureBones.Load4(o + 16)), p3 = asfloat(_CreatureBones.Load4(o + 32));
            return float4x4(p1.x, p1.w, p2.z, p3.y, p1.y, p2.x, p2.w, p3.z, p1.z, p2.y, p3.x, p3.w, 0, 0, 0, 1);
        }
        float4x4 CreatureMatrix(CreaturePart c) { return CreatureBone(c.bone); }
        float4x4 CreatureSkinned(CreaturePart c, float2 w)
        {
            float4x4 m = CreatureBone(c.bone);
            uint s = c.skin & 0x3fffffff;
            [branch] if (s != 0 && w.x + w.y > 0 && (_CreatureBench & 1) == 0) m = (1 - w.x - w.y) * m + w.x * CreatureBone(s) + w.y * CreatureBone(s + 1);
            return m;
        }
        float3 CreatureSkinPoint(CreaturePart c, float3 p, float3 w)
        {
            uint s = c.skin & 0x3fffffff;
            if (s == 0) return p;
            if ((c.skin >> 30) == 0 || p.z < w.z) p.z = w.z;
            float t = w.x + w.y;
            [branch] if (t > 0)
            {
                float3 a = normalize(CreatureBone(c.bone)._m02_m12_m22), b = normalize(CreatureBone(w.x > w.y ? s : s + 1)._m02_m12_m22);
                float ch = sqrt(saturate(0.5 + 0.5 * dot(a, b)));
                p.xy *= 1 + 2 * t * (min(1.0 / max(ch, 0.1), 1.4) - 1);
            }
            return p;
        }
        float3 CreatureNormal(float4x4 m, float3 n)
        {
            float3 s2 = float3(dot(m._m00_m10_m20, m._m00_m10_m20), dot(m._m01_m11_m21, m._m01_m11_m21), dot(m._m02_m12_m22, m._m02_m12_m22));
            return normalize(mul((float3x3)m, n / max(s2, 1e-8)));
        }
        #define CREATURE_INPUT uint creatureId : SV_InstanceID;
        #define CREATURE_VARY(n) nointerpolation uint creatureId : TEXCOORD##n;
        #else
        #define CREATURE_INPUT UNITY_VERTEX_INPUT_INSTANCE_ID
        #define CREATURE_VARY(n) UNITY_VERTEX_INPUT_INSTANCE_ID
        #endif

        float Dither(float f, float2 p)
        {
            float d = Bayer(p);
            return f < 0 ? d - (1 + f) : f - d;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ STABBY_CREATURE_BUFFER
            #pragma target 4.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma shader_feature_fragment _ STABBY_TERRAIN_DEBUG
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Assets/Viewer/Shaders/CreaturePass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ STABBY_CREATURE_BUFFER
            #pragma target 4.5 STABBY_CREATURE_BUFFER
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #define STABBY_DEPTH_CLIPS
            #include "Assets/Viewer/Shaders/CreaturePass.hlsl"
            #include "Assets/Viewer/Shaders/DepthOnly.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ STABBY_CREATURE_BUFFER
            #pragma target 4.5 STABBY_CREATURE_BUFFER
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "Assets/Viewer/Shaders/CastBias.hlsl"
            #include "Assets/Viewer/Shaders/CastProbe.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float3 skin : TEXCOORD1; CREATURE_INPUT };
            struct Varyings { float4 positionCS : SV_POSITION; CREATURE_VARY(0) };

            Varyings vert(Attributes i)
            {
                Varyings o;
                #ifdef STABBY_CREATURE_BUFFER
                o.creatureId = i.creatureId;
                CreaturePart ci = CreatureAt(i.creatureId);
                float4x4 m = CreatureSkinned(ci, i.skin.xy);
                float3 wp = mul(m, float4(CreatureSkinPoint(ci, i.positionOS.xyz, i.skin), 1)).xyz;
                float3 wn = CreatureNormal(m, i.normalOS);
                #else
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                float3 wp = TransformObjectToWorld(i.positionOS.xyz);
                float3 wn = TransformObjectToWorldNormal(i.normalOS);
                #endif
                float4 cs = TransformWorldToHClip(CastBias(wp, wn, 1));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = CastProbeOff(2u) ? float4(0, 0, -2, 1) : cs;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                #ifdef STABBY_CREATURE_BUFFER
                float4 fade = CreatureAt(i.creatureId).fade;
                #else
                UNITY_SETUP_INSTANCE_ID(i);
                float4 fade = _Fade;
                #endif
                clip(min(FadeCode(fade.y).x - 0.5, Dither(fade.x, i.positionCS.xy)));
                return 0;
            }
            ENDHLSL
        }
    }
}
