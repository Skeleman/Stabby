Shader "Stabby/Glow"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Glow { float4 posSize; float4 color; };
            StructuredBuffer<Glow> _Glows;

            struct Varyings { float4 positionCS : SV_POSITION; float3 uv : TEXCOORD0; float4 color : TEXCOORD1; float fog : TEXCOORD2; float2 ball : TEXCOORD3; };

            static const float Soft = 0.25;

            Varyings vert(uint id : SV_VertexID, uint inst : SV_InstanceID)
            {
                Glow g = _Glows[inst];
                uint c = id % 6;
                float2 q = float2(c == 1 || c == 2 || c == 4 ? 1 : -1, c == 2 || c == 4 || c == 5 ? 1 : -1);
                float3 wp;
                float beam = g.posSize.w < 0 ? 1 : 0, wide = abs(g.posSize.w), haze = g.color.a > 0 ? 1 : 0;
                [branch] if (beam > 0)
                {
                    float len = -g.posSize.w;
                    float3 side = cross(float3(0, 1, 0), g.posSize.xyz - _WorldSpaceCameraPos);
                    side *= rsqrt(max(dot(side, side), 1e-6));
                    wide = len * lerp(0.45, 0.2, q.y * 0.5 + 0.5);
                    wp = g.posSize.xyz + float3(0, q.y * len, 0) + side * (q.x * wide);
                }
                else wp = g.posSize.xyz + (UNITY_MATRIX_V[0].xyz * q.x + UNITY_MATRIX_V[1].xyz * q.y) * g.posSize.w;
                Varyings o;
                o.positionCS = TransformWorldToHClip(wp);
                o.uv = float3(q, beam);
                o.color = float4(g.color.rgb, abs(g.color.a));
                o.fog = ComputeFogFactor(o.positionCS.z);
                o.ball = float2(o.positionCS.w, wide * haze);
                [branch] if (haze > 0 && o.positionCS.w > 0)
                {
                    float4 front = mul(UNITY_MATRIX_P, float4(0, 0, -max(o.positionCS.w - Soft * wide, _ProjectionParams.y * 1.01), 1));
                    o.positionCS.z = front.z / front.w * o.positionCS.w;
                }
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float r = saturate(1 - dot(i.uv.xy, i.uv.xy));
                float w = 1 - i.uv.x * i.uv.x;
                float b = w * w * smoothstep(-1, -0.6, i.uv.y) * smoothstep(1, 0.5, i.uv.y);
                [branch] if (i.ball.y > 0)
                {
                    float deep = i.ball.y * sqrt(max(i.uv.z > 0.5 ? w : r, 1e-4));
                    float behind = LinearEyeDepth(LoadSceneDepth(uint2(i.positionCS.xy)), _ZBufferParams) - i.ball.x;
                    i.color.a *= saturate(behind / (2 * Soft * deep) + 0.5) * saturate(i.ball.x / i.ball.y);
                }
                float3 c = i.color.rgb * (i.color.a * (i.uv.z > 0.5 ? b : r * r * r));
                return half4(MixFogColor(c, 0, i.fog), 0);
            }
            ENDHLSL
        }
    }
}
