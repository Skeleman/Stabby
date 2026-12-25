Shader "Hidden/Stabby/CloudHalf"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Viewer/Shaders/Clouds.hlsl"

            float4 _HalfRay[3];
            TEXTURE2D(_HalfDepth);
            float4 _HalfDepthAt;
            float _HalfDepthFlip;

            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; float2 uv : TEXCOORD1; };

            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings o;
                o.uv = float2((id << 1) & 2, id & 2);
                o.positionCS = float4(o.uv.x * 2 - 1, 1 - o.uv.y * 2, 0, 1);
                o.dir = _HalfRay[0].xyz + _HalfRay[1].xyz * o.uv.x + _HalfRay[2].xyz * o.uv.y;
                return o;
            }

            bool Hidden(float2 uv)
            {
                uv *= _HalfDepthAt.zw;
                uv.y = _HalfDepthFlip > 0 ? 1 - uv.y : uv.y;
                float2 px = _HalfDepthAt.xy;
                float4 z = min(min(GATHER_RED_TEXTURE2D(_HalfDepth, sampler_PointClamp, uv - px), GATHER_RED_TEXTURE2D(_HalfDepth, sampler_PointClamp, uv + px)),
                    min(GATHER_RED_TEXTURE2D(_HalfDepth, sampler_PointClamp, uv + float2(px.x, -px.y)), GATHER_RED_TEXTURE2D(_HalfDepth, sampler_PointClamp, uv + float2(-px.x, px.y))));
                return min(min(z.x, z.y), min(z.z, z.w)) > 0;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                [branch] if (Hidden(i.uv)) return float4(0, 0, 0, 1);
                return StabbySkyLayers(normalize(i.dir));
            }
            ENDHLSL
        }
    }
}
