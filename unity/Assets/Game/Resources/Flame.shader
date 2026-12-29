Shader "Stabby/Flame"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Assets/Viewer/Shaders/Clock.hlsl"
            #include "Assets/Game/Grass/Wind.hlsl"

            struct Flame { float4 base; float4 color; float4 shape; };
            StructuredBuffer<Flame> _Flames;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation float4 color : TEXCOORD1;
                nointerpolation float3 seed : TEXCOORD2;
                float2 fogEye : TEXCOORD3;
            };

            static const int Layers = 3;
            static const float Rise = 2.6, Below = 0.06, Margin = 1.7, SoftM = 0.06, SlimM = 0.12;

            Varyings vert(uint id : SV_VertexID, uint inst : SV_InstanceID)
            {
                Flame f = _Flames[inst];
                uint c = id % 6, layer = id / 6;
                float2 q = float2(c == 1 || c == 2 || c == 4 ? 1 : -1, c == 2 || c == 4 || c == 5 ? 1 : 0);
                float seed = f.shape.y, turn = 6.2831853 * (seed + layer / (float)Layers);
                float share = layer == 0 ? 1 : 0.62 + 0.28 * frac(seed * 7.31 + layer * 0.37);
                float tall = f.base.w * share, wide = f.shape.x * lerp(1, share, 0.5);
                float3 foot = f.base.xyz + float3(cos(turn), 0, sin(turn)) * (layer == 0 ? 0 : 0.38 * f.shape.x);
                float3 look = foot - _WorldSpaceCameraPos;
                look *= rsqrt(max(dot(look, look), 1e-6));
                float3 up = normalize(float3(0, 1, 0) + UNITY_MATRIX_V[1].xyz * (0.8 * look.y * look.y));
                float3 side = cross(up, look);
                side *= rsqrt(max(dot(side, side), 1e-6));
                float y = lerp(-Below, 1.15, q.y);
                float2 push = WindPush(f.base.xz, StabbyTime, seed) * f.shape.z;
                push *= 0.75 / (1 + length(push));
                float3 wp = foot + up * (y * tall) + side * (q.x * wide * Margin) + float3(push.x, 0, push.y) * (tall * q.y);
                Varyings o;
                o.positionCS = TransformWorldToHClip(wp);
                o.uv = float2(q.x * Margin, y);
                o.color = f.color;
                o.seed = float3(seed * 61.7 + layer * 17.3, tall, max(f.shape.x - SlimM, 0));
                o.fogEye = float2(ComputeFogFactor(o.positionCS.z), o.positionCS.w);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = StabbyTime * Rise / sqrt(max(i.seed.y, 0.1)), s = i.seed.x;
                float y = max(i.uv.y, 0), x = i.uv.x;
                float ragged = WindNoise(float2(x * 3.7 + s * 3.1, t * 0.8 - s)), deep = i.seed.z * (0.3 + 1.2 * ragged) + 0.35 * SoftM;
                float behind = LinearEyeDepth(LoadSceneDepth(uint2(i.positionCS.xy)), _ZBufferParams) - i.fogEye.y + deep;
                clip(behind);
                float lap = saturate(1.1 - behind / deep) * saturate(i.seed.z * 10);
                float curl = WindNoise(float2(x * 1.3 + s, y * 1.9 - t * 0.9)) - 0.5;
                float fine = WindNoise(float2(x * 3.4 - s, y * 3.6 - t * 1.9)) - 0.5;
                x += (0.8 * curl + 0.4 * fine) * smoothstep(0.02, 0.9, y);
                float tongue = WindNoise(float2(x * 2.1 + s * 1.7, t * 0.42 + s));
                float dome = saturate(1 - x * x);
                float top = dome * (0.42 + 0.9 * tongue);
                float heat = 1 - y / max(top, 1e-3);
                float torn = WindNoise(float2(x * 4.6 + s * 2.3, y * 3.2 - t * 1.5));
                heat -= torn * (0.25 + 0.5 * y);
                heat = dome > 0 ? heat : 0;
                float cover = smoothstep(0, 0.32, heat) * smoothstep(-0.06, 0.14, i.uv.y - 0.12 * i.uv.x * i.uv.x - 0.1 * ragged * saturate(i.seed.z * 10));
                cover *= saturate(behind / (deep + 0.65 * SoftM)) * saturate(i.fogEye.y * 2 - 0.4);
                float3 mid = i.color.rgb * float3(1, 0.88, 0.7), tip = mid * mid * float3(0.7, 0.52, 0.35), hot = lerp(i.color.rgb, float3(1, 0.86, 0.55), 0.55);
                float warm = heat - 0.35 * y - 0.6 * lap;
                float3 c = lerp(tip, mid, smoothstep(0, 0.5, warm));
                c = lerp(c, hot * 2, smoothstep(0.42, 0.95, warm));
                float fog = MixFogColor(float3(1, 1, 1), 0, i.fogEye.x).x * saturate(i.color.a);
                return half4(c * (cover * fog * max(i.color.a, 1) * 1.5), cover * fog * 0.92);
            }
            ENDHLSL
        }
    }
}
