Shader "Stabby/VertexLit"
{
    Properties { _StitchMask ("Stitch mask", Vector) = (0, 0, 0, 0) }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_instancing
            #pragma shader_feature_fragment _ STABBY_TERRAIN_DEBUG
            #pragma multi_compile_local_fragment _ STABBY_TERRAIN_FAR
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Assets/Viewer/Shaders/VertexLitPass.hlsl"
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Assets/Viewer/Shaders/VertexLitPass.hlsl"
            #include "Assets/Viewer/Shaders/DepthOnly.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "TerrainStitch.hlsl"
            #include "CastProbe.hlsl"

            float3 _LightDirection;

            struct Attributes { float4 positionOS : POSITION; float2 strata : TEXCOORD0; float4 normals : TEXCOORD1; uint4 offset : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID };

            float4 vert(Attributes i) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 stitch = float4(i.positionOS.xyz + f16tof32(i.offset.xyz), i.strata.y);
                float lift = ((uint)stitch.w & 4096u) != 0 ? _StitchMask.w * 0.5 + 20 : 0;
                i.positionOS.y += lift;
                stitch.y += lift;
                float t = StitchT(i.positionOS.xyz, stitch);
                float3 wp = TransformObjectToWorld(lerp(i.positionOS.xyz, stitch.xyz, t));
                float3 wn = TransformObjectToWorldNormal(normalize(lerp(StitchOct(i.normals.xy), StitchOct(i.normals.zw), t)));
                float4 cs = TransformWorldToHClip(ApplyShadowBias(wp, wn, _LightDirection));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return CastProbeOff(0u) ? float4(0, 0, -2, 1) : cs;
            }

            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
