Shader "Hidden/Stabby/GroundOnce"
{
    Properties { _GroundRef ("Ground reference", Float) = 1 }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Stencil { Ref [_GroundRef] ReadMask 7 Comp Equal }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Screen
            #pragma fragment Shade
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_local_fragment _ STABBY_TERRAIN_FAR
            #pragma multi_compile_local_fragment _ STABBY_TERRAIN_BARE STABBY_TERRAIN_ROCKLESS
            #define GROUND_ONCE 1
            float4 _GroundSize;
            #include "Assets/Viewer/Shaders/VertexLitPass.hlsl"
            #include "Assets/Viewer/Shaders/GroundTargets.hlsl"

            float4 Screen(uint id : SV_VertexID, out nointerpolation float3 fog : TEXCOORD0) : SV_POSITION
            {
                fog = StabbyFogColor(_WorldSpaceCameraPos - UNITY_MATRIX_V[2].xyz);
                return float4(float2((id << 1) & 2, id & 2) * float2(2, -2) + float2(-1, 1), 0.5, 1);
            }

            [earlydepthstencil]
            half4 Shade(float4 positionCS : SV_POSITION, nointerpolation float3 fog : TEXCOORD0) : SV_Target { return GroundShade(TakeGround(positionCS, fog)); }
            ENDHLSL
        }
    }
}
