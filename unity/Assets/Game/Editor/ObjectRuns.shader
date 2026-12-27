Shader "Hidden/Stabby/ObjectRuns"
{
    Properties
    {
        _BaseColor ("Color", Color) = (1, 1, 1, 0)
        _Fade ("Fade", Vector) = (1, 1, 0, 0)
        _ShadowCull ("Shadow cull", Float) = 2
        _ShadowNormal ("Shadow normal bias", Float) = 1
        _ShadowDepth ("Shadow depth bias", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #pragma target 5.0
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Viewer/Shaders/Common.hlsl"

        CBUFFER_START(UnityPerMaterial)
        float4 _BaseColor;
        float4 _Fade;
        float _ShadowCull;
        float _ShadowNormal;
        float _ShadowDepth;
        CBUFFER_END

        #ifdef UNITY_DOTS_INSTANCING_ENABLED
        UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
            UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
            UNITY_DOTS_INSTANCED_PROP(float4, _Fade)
        UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
        #define _BaseColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor)
        #define _Fade UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _Fade)
        #endif

        RWStructuredBuffer<uint> _ObjectRuns : register(u4);

        void CountRun(float3 origin, uint stage)
        {
            uint3 a = (uint3)(int3)round(origin * 8);
            uint h = a.x * 0x9E3779B1u ^ a.y * 0xC2B2AE3Du ^ a.z * 0x85EBCA77u;
            InterlockedAdd(_ObjectRuns[2 * ((h ^ h >> 15) & 0xFFFF) + stage], 1u);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragRuns
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #define STABBY_DEPTH_CLIPS
            #include "Assets/Viewer/Shaders/ObjectPass.hlsl"

            [earlydepthstencil]
            half4 fragRuns(Varyings i) : SV_Target { CountRun(i.origin, 1); return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ZTest [_ObjectRunTest]
            ColorMask R
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragRuns
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #define STABBY_DEPTH_CLIPS
            #include "Assets/Viewer/Shaders/ObjectPass.hlsl"

            [earlydepthstencil]
            half4 fragRuns(Varyings i) : SV_Target { CountRun(i.origin, 0); return 0; }
            ENDHLSL
        }
    }
}
