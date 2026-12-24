Shader "Hidden/Stabby/TerrainBlocks"
{
    Properties { _StitchMask ("Stitch mask", Vector) = (0, 0, 0, 0) }
    HLSLINCLUDE
    #pragma target 5.0
    #include "Assets/Viewer/Shaders/VertexLitPass.hlsl"

    struct BlockVaryings { float4 positionCS : SV_POSITION; float3 wp : TEXCOORD0; nointerpolation uint key : TEXCOORD1; nointerpolation float step : TEXCOORD2; };
    struct BlockPixel { uint id; uint bits; uint at; };

    RWStructuredBuffer<uint> _BlockRuns : register(u4);
    RWStructuredBuffer<BlockPixel> _BlockPixels : register(u5);
    float _StabbyBlockWide;

    BlockVaryings blockVert(Attributes i)
    {
        BlockVaryings o;
        Varyings v = vert(i);
        UNITY_SETUP_INSTANCE_ID(i);
        o.positionCS = v.positionCS;
        o.wp = float3(v.xz.x, v.strata.z, v.xz.y);
        o.step = _StitchMask.w;
        o.key = OrgHashU(asuint(i.positionOS.xyz)) ^ asuint(o.step) * 0x9E3779B9u;
        return o;
    }

    [earlydepthstencil]
    half4 blockFrag(BlockVaryings i, uint prim : SV_PrimitiveID) : SV_Target
    {
        float3 face = cross(ddx(i.wp), ddy(i.wp));
        float2 wa = i.wp.xz + OrgOrigin(_WorldSpaceCameraPos);
        float3 to = normalize(float3(wa.x, i.wp.y, wa.y) - _WorldSpaceCameraPos);
        uint level = i.step < 0.75 ? 15 : (uint)round(log2(i.step));
        uint tilt = (uint)round(255 * saturate(abs(dot(face, to)) / max(length(face), 1e-20)));
        BlockPixel p;
        p.id = OrgHashU(uint3(i.key, prim, 0x51u)) | 1u;
        p.bits = level | tilt << 16;
        p.at = (uint)clamp(wa.x * 4, 0, 65535) | (uint)clamp(wa.y * 4, 0, 65535) << 16;
        InterlockedAdd(_BlockRuns[0], 1u);
        _BlockPixels[(uint)i.positionCS.y * (uint)_StabbyBlockWide + (uint)i.positionCS.x] = p;
        return 0;
    }

    half4 blockDepth(BlockVaryings i) : SV_Target { return 0; }
    ENDHLSL
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            ZTest [_StabbyBlockTest]
            HLSLPROGRAM
            #pragma vertex blockVert
            #pragma fragment blockFrag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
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
            #pragma vertex blockVert
            #pragma fragment blockDepth
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            ENDHLSL
        }
    }
}
