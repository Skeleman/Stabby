Shader "Stabby/Water"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Viewer/Shaders/Common.hlsl"
        #include "Assets/Viewer/Shaders/Liquid.hlsl"
        #include "Assets/Viewer/Shaders/Clock.hlsl"

        float4 _StabbyShadowPx;
        float4 _StabbyCurtainPx;
        float4 _StabbySwellPx;
        float4 _StabbyShadowEye;


        struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 chan : TEXCOORD0; float4 reach : TEXCOORD1; float4 fall : TEXCOORD2; float4 tint : TEXCOORD3; float4 curt : TEXCOORD4; UNITY_VERTEX_INPUT_INSTANCE_ID };
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Viewer/Shaders/LocalLights.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Assets/Viewer/Shaders/Look.hlsl"
            #include "Assets/Viewer/Shaders/Sky.hlsl"
            #include "Assets/Viewer/Shaders/CaveSky.hlsl"
            #include "Assets/Viewer/Shaders/AirLiquid.hlsl"
            #include "Assets/Viewer/Shaders/NoiseTex.hlsl"

            #define Noise NtNoiseUnit

            float4 _StabbyFieldUV;
            float4 _StabbyTintSlot;
            TEXTURE2D(_StabbySlope);
            SAMPLER(sampler_StabbySlope);
            TEXTURE2D(_StabbyBed);
            SAMPLER(sampler_StabbyBed);
            #include "Assets/Viewer/Shaders/TileField.hlsl"
            SAMPLER(sampler_StabbyPlumeAtlas);

            static const float2x2 Veer = float2x2(0.96, -0.28, 0.28, 0.96);
            static const float BroadFlowMix = 0.3, SkyHorizon = 1.15, SpecAA = 0.25, SpecAAMax = 0.3;
            static const float3 SkyZenith = float3(0.7, 0.82, 1.0);
            static const float ChannelWaves = 1.5, ChurnLo = 0.3, ChurnHi = 1.3;
            static const float MudFeather = 4, PoolFeather = 0.5, PoolShore = 1.2;
            static const float CurtainPath = 6, CurtainBend = 0.05, CurtainSpill = 1.5, CurtainFlutter = 0.07, CurtainRipple = 0.06, CurtainBulge = 0.05, CurtainSink = 0.5, CurtainFroth = 0.7, CurtainDrown = 0.3, StrandLong = 0.13, StrandFlow = 1.2;
            static const float SwWayMip = 5, SwWayFloor = 0.002;
            static const float WakeTilt = 0.25, WakeCrest = 0.45;
            static const float SwLeanPx = 14, SwLean = 0.425, SwLeanWarp = 4, SwFarCut = 0.5, SeaSnap = 2, CrestShare = 0.06, CrestPxLo = 1, CrestPxHi = 3;
            static const float2x2 Spin = float2x2(-0.737, -0.675, 0.675, -0.737);
            static const int ChopOctaves = 4;
            static const float ChopLacunarity = 1.93, ChopGain = 0.78, ChopPxLo = 2.5, ChopPxHi = 6, ChopWarp = 0.35, ChopStrength = 0.5, ChopBroad = 0.45, ChopFloorA2 = 0.0015, ChopLostBlur = 0.15;
            static const float SetBase = 1.25, SetGain = 2.2, SetQ = 0.55, SetSteepSum = 1.64, GlitPx = 2, GlitExp = 300, GlitGain = 4, GlitRate = 0.7, GlitTilt = 0.08, GlitJit = 0.5, GlitRound = 3, GlitTiltMax = 0.35, LocalSpecMax = 300, GlitFacetLo = 0.03, GlitFacetHi = 0.08, RippleLit = 0.9, GrazeFlat = 0.2;
            static const float FarPx = 6, FarStep = 3, FarShare = 0.6, FarDrift = 0.08, GustLo = 0.8, GustHi = 1.2, GustDrift = 0.05;
            static const float WavePxLong = 0.9, BroadPxLo = 3.5, BroadPxHi = 12, BroadShare = 0.8, BroadAmp2 = 1.49, NoiseSlope2 = 0.52;
            static const int SetWaves = 8;
            static const float2 SetDir[8] = { float2(1, 0), float2(-0.383, 0.924), float2(0.707, 0.707), float2(-0.924, 0.383), float2(0.383, 0.924), float2(0.924, 0.383), float2(-0.707, 0.707), float2(0, 1) };
            static const float SetFreq[8] = { 1, 1.29, 1.67, 2.15, 2.78, 3.59, 4.63, 5.97 };
            static const float SetSteep[8] = { 0.37, 0.31, 0.26, 0.21, 0.17, 0.135, 0.105, 0.08 };
            static const int RipOctaves = 3;
            static const float RipFreq = 0.9, RipLac = 2.45, RipPxLo = 2.5, RipPxHi = 14, RipSlope = 0.11, RipDecay = 0.85, RipPeriod = 10, RipPhase = 0.6, RipWander = 0.35, RipStretch = 1.45, RipCross = 0.7, RipDrift = 0.25, RipCalm = 0.35, RipLake = 0.7, RipBlur = 0.5, RiverBroad = 0.5, RiverAmp2 = 1.14, RiverBroadTime = 0.25;
            static const float RushSlow = 0.15, RushFast = 1.5, RushNarrowW = 6, RushNarrow = 0.8, RushSteep = 25;
            static const float FetchLong = 2, SwellFetch = 1.5, RunDepth = 1.5, RunLand = 0.8, RunMax = 0.15, RunGain = 2, RunFlat = 0.4, RunSlope = 0.2, LapGapLo = 0.15, LapGapHi = 0.7;
            static const float FootCover = 0.9, PlumeSpeedMax = 3, PlumeRun = 0.6, PlumeLift = 0.35, PlumeEdgeM = 0.4;
            static const float EdgeNoise = 0.45, EdgeJitter = 0.1, WetTone = 0.55, WetAlpha = 0.6, EdgeSlopeMin = 0.05, EdgeBandM = 0.25, EdgePx = 5, EdgeNoisePx = 5, EdgeReachJitter = 0.6, WetIn = 0.3, WetSpan = 3;
            static const int SsrSteps = 8;
            static const float SsrStart = 0.3, SsrGrow = 1.8, SsrFres = 0.05, ChromaSplit = 0.25, CausticDepth = 2.5, RefrShift = 0.25, RefrDepth = 2;

            float4 _StabbySwellSea, _StabbySwellLake;
            float _StabbyWaterLookOff, _StabbyWaterOff;

            float SwWave(float phase, float sharp, out float slope)
            {
                float f = frac(phase);
                float tri = abs(f - 0.5) * 4 - 1;
                float s = tri * (1.5 - 0.5 * tri * tri);
                slope = (1 + sharp * s) * (1.5 - 1.5 * tri * tri) * 4 * (f < 0.5 ? -1 : 1);
                return s + sharp * ((s + 1) * (s + 1) * 0.5 - 1 - s);
            }

            float SwShoreWeight(float d) { return saturate((SwStart - d) / (SwStart - SwFull)); }
            float SwShoreAmp(float4 p, float d) { return d <= 0 ? 0 : min(p.w * pow(SwRef / d, 0.25), SwBreaking * d) * SwShoreWeight(d); }
            float SwShoreLength(float4 p) { return p.z * sqrt(Gravity * SwFull); }

            float Swell(float4 p, float2 xz, float t, float d, float sd, float2 dir, float2 way, float s, float lo, out float2 grad, out float crest)
            {
                grad = 0;
                crest = 0;
                if (d <= 0) return 0;
                float h = 0, open = (1 - SwShoreFade * SwShoreWeight(d)) * min(1, SwBreaking * d / max(p.x * SwPeak * SwPeakShare, 1e-4));
                UNITY_BRANCH if (open > 0 && p.x > 0)
                {
                    float dg, dwa, dwb;
                    float gc = dot(SwGroupDir, way), gw = SwGroupDepth * abs(gc);
                    float2 gd = gc < 0 ? -SwGroupDir : SwGroupDir;
                    float group = 1 + gw * SwWave((dot(xz, gd) - t * SwGroupSpeed) / SwGroupL, 0, dg);
                    float warp = SwWarpGain * (SwWave(dot(xz, SwWarpA) / SwWarpAL, 0, dwa) + SwWave(dot(xz, SwWarpB) / SwWarpBL, 0, dwb));
                    float2 wg = SwWarpGain * (dwa * SwWarpA / SwWarpAL + dwb * SwWarpB / SwWarpBL);
                    float sum = 0, il = 1 / p.y, tr = t * sqrt(Gravity * il / TWO_PI), gate = p.y / (s * lo), oa = p.x * open;
                    float2 sg = 0;
                    UNITY_UNROLL for (int k = 0; k < SwTrains; k++)
                    {
                        float a = oa * SwTrainP[k] * saturate(gate * SwTrainL[k] - 1), dka, dkb, dm;
                        float2 da = SwTrainD[k], db = float2(-da.y, da.x);
                        float ca = dot(da, way), cb = dot(db, way), ik = il * SwTrainInvL[k];
                        float2 ka = (ca < 0 ? -da : da) * ik, kb = (cb < 0 ? -db : db) * ik;
                        float ph = SwTrainPh[k] + warp * (k + 1) - tr * SwTrainRate[k];
                        float aa = a * abs(ca), ab = a * abs(cb);
                        sum += aa * SwWave(dot(xz, ka) + ph, SwTrainS[k], dka) + ab * SwWave(dot(xz, kb) + ph + 0.41, SwTrainS[k], dkb);
                        float far = saturate(2 - p.y * SwTrainL[k] / (s * SwLeanPx)), m = SwWave(warp * SwLeanWarp + SwTrainPh[k], 0, dm);
                        m *= (1.5 - 0.5 * m * m) * SwLean * far;
                        sg += (1 - SwFarCut * far) * (aa * (1 + m) * dka * (ka + wg * (k + 1)) + ab * (1 - m) * dkb * (kb + wg * (k + 1)));
                    }
                    h += group * sum;
                    grad += group * sg + gw * dg * gd / SwGroupL * sum;
                }
                float amp = SwShoreAmp(p, d);
                UNITY_BRANCH if (amp > 0)
                {
                    float c = SwShoreLength(p), sharp = saturate(1 - d / SwSharp), ds, sp = max(sd, 0), near = max(0, 1 - sp);
                    float on = saturate((0.5 * c / s - lo) / lo);
                    float w = SwWave(2 * (sp - SwEase * near * near) / c + t / p.z, sharp, ds);
                    h += amp * on * w;
                    grad -= 2 * amp * on * ds * (1 + 2 * SwEase * near) * dir / c;
                    crest = on * sharp * SwShoreWeight(d) * smoothstep(0.7, 0.97, w);
                }
                return h;
            }

            float2 ShoreWay(float2 fuv)
            {
                float2 c = SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, fuv, SwWayMip).rg + SwGroupDir * SwWayFloor;
                return c * rsqrt(max(dot(c, c), 1e-10));
            }

            float4 SwellParamsOf(float kind) { return kind > 0.5 ? _StabbySwellSea : _StabbySwellLake; }

            float SsrDepth(float2 suv) { return LinearEyeDepth(SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_CameraDepthTexture, UnityStereoTransformScreenSpaceTex(suv), 0).r, _ZBufferParams); }

            float4 Ssr(float3 p, float3 r, float dist)
            {
                float stepL = SsrStart * (1 + dist * 0.03), along = 0, last = 0;
                UNITY_LOOP for (int k = 0; k < SsrSteps; k++)
                {
                    along += stepL;
                    float4 cs = TransformWorldToHClip(p + r * along);
                    if (cs.w <= 0) break;
                    float4 sp = ComputeScreenPos(cs);
                    float2 suv = sp.xy / sp.w;
                    if (any(suv < 0) || any(suv > 1)) break;
                    float gap = cs.w - SsrDepth(suv);
                    if (gap > 0 && gap < stepL * 2 + 0.3)
                    {
                        float reach = stepL * 2 + 0.3;
                        if (last < 0)
                        {
                            cs = TransformWorldToHClip(p + r * (along - stepL * gap / max(gap - last, 1e-4)));
                            sp = ComputeScreenPos(cs);
                            suv = sp.xy / sp.w;
                        }
                        float2 e = saturate(min(suv, 1 - suv) * 8);
                        float3 col = SAMPLE_TEXTURE2D_X_LOD(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, UnityStereoTransformScreenSpaceTex(suv), 0).rgb;
                        return float4(col, e.x * e.y * (1 - 0.5 * k / (float)SsrSteps) * saturate(2 - 2 * gap / reach));
                    }
                    last = gap;
                    stepL *= SsrGrow;
                }
                return 0;
            }

            float Caustics(float2 p, float t)
            {
                float2 w = p + 0.6 * Noise(p * 0.5 + float2(t * 0.11, 3.7)).yz;
                float a = 1 - abs(Noise(w + float2(t * 0.3, -t * 0.2)).x) * 3;
                float b = 1 - abs(Noise(mul(Turn, w) * 1.37 + float2(-t * 0.25, t * 0.35) + 9.1).x) * 3;
                return pow(saturate(a), 3) * 0.6 + pow(saturate(b), 3) * 0.5 + pow(saturate(min(a, b)), 2) * 0.8;
            }

            float3 Bubbles(float2 p, float tm)
            {
                float2 c = floor(p), f = p - c;
                int2 ci = (int2)c;
                float2 h = Grad(ci) * 0.5 + 0.5, k = Grad(ci + int2(37, 11)) * 0.5 + 0.5;
                float2 dv = f - (0.3 + 0.4 * h);
                float d = length(dv);
                float life = frac(tm * (0.12 + 0.1 * k.x) + k.y);
                float r = 0.36 * sqrt(life), w = 0.025 + 0.05 * life;
                float x = (d - r) / w, e = exp(-x * x);
                float live = step(k.x, 0.7) * (1 - life);
                float dome = smoothstep(0.14, 0, d) * smoothstep(0.12, 0, life) * step(k.x, 0.7);
                return float3(e * live + dome, dv / max(d, 1e-4) * (-0.5 * x * e * live));
            }

            float2 Broad(float2 q, float t, float fade, float m)
            {
                float2 g = (1.15 - 0.65 * m) * Noise(q + float2(t, t * 0.7)).yz;
                g += (0.3 + 0.6 * m) * mul(Noise(mul(Turn, q) * 2.3 + float2(-t * 1.3, t * 0.4)).yz, Turn);
                UNITY_BRANCH if (fade > 0)
                    g += (0.12 + 0.18 * m) * fade * mul(Turn, Noise(mul(q, Turn) * 7.1 + float2(t * 2.1, -t * 1.7)).yz);
                return g;
            }

            float2 SeaChop(float2 q, float t, float wx, float fpq, float ride, float2 way, float carry, out float lost)
            {
                float2 wq = q * 0.11;
                float3 w1 = Noise(mul(Veer, wq) + 31.7);
                float3 w2 = Noise(wq * 1.7 + 12.9);
                float m = saturate(0.5 + 0.9 * w2.x);
                float2 p0 = q + 1.4 * float2(w1.x, w2.x);
                float2 g = 0;
                float bw = 1 - smoothstep(ChopPxLo, ChopPxHi * 2, 1 / fpq);
                UNITY_BRANCH if (bw > 0)
                    g = 0.6 * bw * mul(Broad(mul(Turn, p0 - way * (t * 0.05 / ChopBroad)) * ChopBroad + float2(0, 7.7), 0, 0, m), Turn);
                float2 warp = 0;
                float2x2 r = Veer;
                float f = 1, a = 1;
                lost = 0;
                UNITY_LOOP for (int k = 0; k < ChopOctaves; k++)
                {
                    float on = smoothstep(ChopPxLo, ChopPxHi, 1 / (f * fpq));
                    float amp = a * (k < 2 ? 1.15 - 0.65 * m : (0.3 + 0.6 * m) * ride);
                    UNITY_BRANCH if (on <= 0)
                    {
                        for (; k < ChopOctaves; k++)
                        {
                            lost += amp * amp;
                            a *= ChopGain;
                            amp = a * (k < 1 ? 1.15 - 0.65 * m : (0.3 + 0.6 * m) * ride);
                        }
                        break;
                    }
                    lost += amp * amp * (1 - on);
                    {
                        float2 p = mul(r, p0 - way * (t * sqrt(Gravity * wx / (TWO_PI * f)))) * f + warp + k * 17.3;
                        float3 nz = Noise(p);
                        float ridge = k >= 2 && k <= 4 ? 0.6 : 0;
                        float2 d = nz.yz * (1 - ridge * (1 + nz.x * rsqrt(nz.x * nz.x + 0.12)));
                        g += mul(d, r) * (amp * on);
                        warp = ChopWarp * nz.yz;
                    }
                    f *= ChopLacunarity;
                    a *= ChopGain;
                    r = mul(Spin, r);
                }
                float2 sw = 0, off = 0;
                float lean = 0.6 + 0.4 * ride, den = 1;
                UNITY_UNROLL for (int j = 0; j < SetWaves; j++)
                {
                    float c = dot(SetDir[j], way), kq = TWO_PI * SetBase * SetFreq[j];
                    float2 dj = c < 0 ? -SetDir[j] : SetDir[j];
                    float on = smoothstep(ChopPxLo, ChopPxHi, TWO_PI / (kq * fpq)) * abs(c);
                    off += dj * (SetQ * SetSteep[j] / SetSteepSum * on / kq * cos(kq * dot(dj, p0) - t * sqrt(Gravity * wx * kq) + j * 2.39996));
                }
                float2 p1 = p0 - off;
                UNITY_UNROLL for (int i = 0; i < SetWaves; i++)
                {
                    float c = dot(SetDir[i], way), kq = TWO_PI * SetBase * SetFreq[i];
                    float2 di = c < 0 ? -SetDir[i] : SetDir[i];
                    float px = smoothstep(ChopPxLo, ChopPxHi, TWO_PI / (kq * fpq)), on = px * abs(c);
                    float sa = SetSteep[i] * SetGain * lean, th = kq * dot(di, p1) - t * sqrt(Gravity * wx * kq) + i * 2.39996;
                    lost += sa * sa * c * c * (1 - px);
                    sw += di * (sa * on * cos(th));
                    den -= SetQ * SetSteep[i] / SetSteepSum * on * sin(th);
                }
                sw /= max(den, 0.3);
                UNITY_BRANCH if (lost + carry > 0.01)
                {
                    float lv = log2(max(fpq * FarPx, 1e-4)) / log2(FarStep);
                    float l0 = floor(lv), bl = smoothstep(0, 1, lv - l0);
                    float f0 = pow(FarStep, -l0);
                    float2 d0 = mul(Noise(mul(Turn, p0 - SwGroupDir * (FarDrift * t / f0)) * f0 + l0 * 7.1).yz, Turn);
                    float2 d1 = Noise(mul(Veer, p0 - SwGroupDir * (FarDrift * t * FarStep / f0)) * (f0 / FarStep) + l0 * 7.1 + 3.3).yz;
                    sw += lerp(d0, d1, bl) * (sqrt(lost * FarShare * FarShare + carry) * rsqrt((1 - bl) * (1 - bl) + bl * bl));
                    lost *= 1 - FarShare * FarShare;
                }
                float gust = lerp(GustLo, GustHi, smoothstep(-0.4, 0.4, Noise(wq * 0.6 - way * (GustDrift * t) + 4.1).x));
                lost *= gust * gust;
                return (g + sw) * (gust * (0.55 + 0.6 * smoothstep(-0.35, 0.45, w1.x + 0.5 * w2.x)));
            }

            float4 PlumeAt(float2 xz)
            {
                float4 p = TmPlume(xz, sampler_StabbyPlumeAtlas);
                return float4((p.xy * 2 - 1) * PlumeSpeedMax, p.zw);
            }

            float2 Ripples(float2 cq, float2 fd, float2 sd, float run, bool advect, float stretch, float fpx, float po, out float lost)
            {
                float ph = frac(StabbyTime / RipPeriod + po), wab = advect ? abs(1 - 2 * ph) : 0, rr = rsqrt(wab * wab + (1 - wab) * (1 - wab));
                float d0 = advect ? run * RipPeriod * ph : run * StabbyTime, d1 = run * RipPeriod * frac(ph + 0.5);
                float2 g = 0;
                float f = RipFreq, a = RipSlope;
                lost = 0;
                UNITY_UNROLL for (int k = 0; k < RipOctaves; k++)
                {
                    float on = smoothstep(0, 1, -log2(fpx * f * RipPxLo) / log2(RipPxHi / RipPxLo));
                    lost += a * a * (1 - on);
                    UNITY_BRANCH if (on > 0)
                    {
                        float2 sc = float2(f / stretch, f), p = cq * sc + k * float2(3.7, 1.3);
                        float2 gk = NtNoise2(p - float2(d0 * sc.x, 0)).yz;
                        UNITY_BRANCH if (advect)
                            gk = lerp(gk, NtNoise2(p - float2(d1 * sc.x, 0) + 5.3).yz, wab) * rr;
                        g += (gk.x / stretch * fd + gk.y * sd) * (a * on);
                    }
                    f *= RipLac;
                    a *= RipDecay;
                }
                return g;
            }

            float Glitter(float2 xz, float fpr, float3 n, float3 h, float t, float tilt)
            {
                float lv = log2(max(fpr * GlitPx, 1e-4));
                float l0 = floor(lv), bl = lv - l0;
                float s = 0;
                UNITY_UNROLL for (int j = 0; j < 2; j++)
                {
                    float size = exp2(l0 + j);
                    float2 cu = xz / size;
                    int2 ci = (int2)floor(cu);
                    float2 b = Grad(ci + int2(419, 7 + 53 * j)) * 0.5 + 0.5, cf = frac(cu) - 0.5 - GlitJit * (b - 0.5);
                    float ph = t * GlitRate * (0.6 + 0.8 * b.x) + b.y;
                    int life = (int)floor(ph);
                    float2 a = Grad(ci + int2(7919 * life, 31 * j + 913));
                    float3 nf = normalize(n + float3(a.x, 0, a.y) * tilt);
                    s += (j == 0 ? 1 - bl : bl) * sin(PI * frac(ph)) * saturate(1 - GlitRound * dot(cf, cf)) * pow(saturate(dot(nf, h)), GlitExp);
                }
                return s;
            }

            float2 StillWaves(float2 q, float t, float fade, float ripple)
            {
                float2 wq = q * 0.11;
                float3 w1 = Noise(mul(Veer, wq) + 31.7);
                float3 w2 = Noise(wq * 1.7 + 12.9);
                float m = saturate(0.5 + 0.9 * w2.x);
                float2 rq = mul(q, Veer) + 1.4 * float2(w1.x, w2.x);
                float2 g = Broad(rq, t, fade, m);
                UNITY_BRANCH if (ripple < 1)
                    g += (1 - ripple) * 0.9 * mul(Noise(mul(Turn, rq) * 0.37 + float2(t * 0.4, 7.7)).yz, Veer);
                return g * (0.55 + 0.6 * smoothstep(-0.35, 0.45, w1.x + 0.5 * w2.x));
            }

            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float4 color : COLOR; float fog : TEXCOORD1; float4 screen : TEXCOORD2; float4 chan : TEXCOORD3; float along : TEXCOORD4; float4 fall : TEXCOORD5; float warm : TEXCOORD6; float4 tint : TEXCOORD7; float4 curt : TEXCOORD8; float4 swell : TEXCOORD9; float3 ground : TEXCOORD10; };

            float4 Mixed(Varyings i, int row)
            {
                float3 t = i.tint.xyz;
                return Liquid(i.warm, row) * (1 - t.x - t.y - t.z) + Liquid(_StabbyTintSlot.x, row) * t.x + Liquid(_StabbyTintSlot.y, row) * t.y + Liquid(_StabbyTintSlot.z, row) * t.z;
            }


            half4 Curtain(Varyings i, float3 v, float dist, float2 uv)
            {
                float4 L0 = Mixed(i, 0), L1 = Mixed(i, 1), L7 = Mixed(i, 7), L8 = Mixed(i, 8), L9 = Mixed(i, 9);
                float u = saturate(i.curt.y), h = i.curt.z, y = u * h, x = i.chan.x * i.chan.y;
                float2 fd = normalize(i.color.rg * 2 - 1), sd = float2(fd.y, -fd.x);
                float flowQ = DischargeResponse(i.curt.w);
                float tau = FallTime(y), tm = StabbyTime * L7.x;
                float fp = max(length(ddx(float2(x, y))), length(ddy(float2(x, y))));
                float detail = saturate(1.5 - fp * (_ScreenParams.y / 1080) * 1.2);
                float2 wq = float2(x * 0.35, tau * 1.3 + 3.1);
                float3 warp = Noise(wq) + 0.5 * Noise(wq * 2.1 + 5.7);
                float2 sq = float2(x * 1.3 + 0.9 * warp.x, (tau - tm * 0.8) * 2.2);
                float3 s1 = Noise(sq * float2(1, StrandLong));
                float3 s2 = Noise(sq * float2(2.6, 2 * StrandLong) + 7.7);
                float3 s3 = Noise(float2(x * 4.1 + 1.3 * warp.x, (tau - tm * 1.1) * 3.4 * StrandLong * 2) + 13.1) * detail;
                float str = s1.x + 0.5 * s2.x + 0.3 * s3.x;
                float aer = saturate(smoothstep(0.25, 1, u) * (0.6 + 0.45 * flowQ) + 0.1 * flowQ);
                float white = saturate(aer + smoothstep(0.1, 0.6, str) * (0.2 + 0.45 * u) * (0.6 + 0.4 * flowQ)) * L8.w;
                float wl = h - CurtainSink - y + 0.25 * (s1.x + 0.5 * warp.x);
                white = max(white, (1 - smoothstep(0, CurtainFroth, wl)) * smoothstep(-0.4, 0.3, str) * L8.w);
                float3 up = float3(0, 1, 0), f3 = float3(fd.x, 0, fd.y), s3d = float3(sd.x, 0, sd.y);
                float fade = saturate(i.curt.x);
                float3 nb = normalize(f3 * (0.35 + u) * fade + up * (1 - u * fade) * 0.9);
                float3 tb = normalize(cross(s3d, nb));
                float3 n = normalize(nb + s3d * (0.5 * s1.y + 0.3 * s2.y + 0.2 * s3.y + 0.3 * warp.y) + tb * (0.15 * s1.z + 0.1 * s2.z + 0.2 * warp.z));
                n = dot(n, v) < 0 ? -n : n;
                Light l = GetMainLight();
                float cave = CaveSky(i.positionWS);
                l.color *= cave;
                LocalGlint lg = LocalLightsGlint(i.positionWS, n, v, 120, i.positionCS);
                float3 sky = _StabbySky.rgb * cave;
                float ndv = saturate(dot(n, v));
                float edge = smoothstep(1, 0.82, abs(i.chan.x) + 0.08 * warp.x);
                float gap = smoothstep(-0.6, -0.15, s1.x + 0.4 * warp.x + StrandFlow * (flowQ - 0.5));
                float spill = smoothstep(0, CurtainSpill, y);
                float sheet = edge * lerp(0.2, 1, gap) * lerp(0.4, 1, spill);
                float path = CurtainPath * (0.25 + flowQ) * sheet / max(ndv, 0.35);
                float3 trans = exp(log(max(L1.rgb, 0.01)) * (path * L0.w));
                float dk = 1 - exp(-path * L0.w * 0.3);
                float3 teal = L1.rgb * float3(0.26, 0.4, 0.42);
                float3 tint = lerp(teal, L0.rgb, smoothstep(0.05, 0.4, dk));
                float3 body = LookColor(tint, 1.3) * (l.color * saturate(l.direction.y + 0.2) * 0.6 + sky * 0.5 + lg.diffuse * 0.6);
                float surface = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                float2 bend = mul((float3x3)UNITY_MATRIX_V, n).xy * (CurtainBend * saturate(path / CurtainPath) / (1 + dist * 0.02));
                float2 ruv = uv + bend;
                UNITY_FLATTEN if (LinearEyeDepth(SampleSceneDepth(ruv), _ZBufferParams) < surface) ruv = uv;
                float3 c = SampleSceneColor(ruv) * trans + body * (1 - trans);
                float fres = 0.04 + 0.96 * pow(1 - ndv, 5);
                float3 r = reflect(-v, n);
                float3 skyR = lerp(sky * 1.2, sky * float3(0.8, 0.88, 1.05), sqrt(saturate(r.y))) + l.color * pow(saturate(dot(r, l.direction)), 8) * 0.4;
                c = lerp(c, skyR, fres * (1 - white));
                float thinL = 1 - saturate(path / CurtainPath);
                float fwdS = pow(saturate(dot(-v, l.direction)), 3) + 0.35 * pow(1 - abs(dot(nb, l.direction)), 4);
                c += L1.rgb * l.color * fwdS * thinL * 0.7 * (1 - 0.5 * white);
                float lit = saturate(dot(n, l.direction)) * 0.55 + 0.45;
                float3 froth = (l.color * lit * 0.85 + sky * 0.3 + lg.diffuse * 0.85) * lerp(float3(1, 1, 1), 0.6 + L1.rgb * 0.5, 0.25 * (1 - u)) * (0.88 + 0.12 * s2.x) * L9.rgb;
                c = lerp(c, froth, white * (0.75 + 0.25 * u));
                float lipW = 0.12 + 0.06 * Noise(float2(x * 0.7, 1.7)).x;
                float lip = (1 - smoothstep(lipW * 0.5, lipW, y)) * saturate(ScreenPx(lipW, dist, abs(UNITY_MATRIX_P[1][1]) * 540) / _StabbyCurtainPx.z);
                c = lerp(c, skyR * 1.15 + l.color * 0.25, lip * 0.8 * fade);
                float3 h3 = normalize(l.direction + v);
                float glint = pow(saturate(dot(n, h3)), 400) * smoothstep(0.35, 0.75, s2.x + 0.5 * s3.x + 0.3 * warp.x);
                c += l.color * (glint * 3 * detail + pow(saturate(dot(n, h3)), 120) * 0.3) * (1 - white);
                c += lg.spec * 0.3 * (1 - white);
                float alpha = saturate(lerp(0.9, 1, white)) * edge * lerp(0.35, 1, gap) * lerp(0.6, 1, spill) * L7.y * smoothstep(-CurtainDrown, 0, wl);
                return half4(AirLiquidFog(c, i.positionWS, i.fog), alpha);
            }

            StructuredBuffer<float4> _StabbyWakes;
            StructuredBuffer<float4> _StabbyWakePoints;
            int _StabbyWakeCount;
            float4 _StabbyWakeIdle, _StabbyWakeTrail;

            float WakeTrail(float2 p, float surfaceY, float t, float fp, float stand, float rad, int start, int count, float now)
            {
                float hs = 0, ws = 0;
                float4 a0 = _StabbyWakePoints[3 * start], a2 = _StabbyWakePoints[3 * start + 2];
                float oldest = a2.x;
                for (int j = 1; j < count; j++)
                {
                    int q = 3 * (start + j);
                    float4 b0 = _StabbyWakePoints[q], b2 = _StabbyWakePoints[q + 2];
                    float2 seg = b0.xz - a0.xz, rel = p - a0.xz;
                    float len2 = dot(seg, seg);
                    float fu = len2 > 1e-6 ? dot(rel, seg) / len2 : 1, f = saturate(fu);
                    float d = length(rel - seg * f);
                    float wgt = 1 / (d * d * d * d + 0.02);
                    float back = max(now - lerp(a2.x, b2.x, f), 0);
                    float age = lerp(a0.w, b0.w, f), s = lerp(a2.y, b2.y, f), life = max(lerp(a2.w, b2.w, f), 0.1);
                    float sub = surfaceY - lerp(a0.y, b0.y, f);
                    float hh = 0;
                    [branch] if (sub > 0.02 && age < life)
                    {
                        float lam = clamp(6.283 * s * s / Gravity, 0.4, 1.2), kw = 6.283 / lam;
                        float x = d - rad * 0.9 - back * 0.34, w = lam * (0.4 + 0.06 * back);
                        float fade = smoothstep(0, 1, 1 - age / life) * smoothstep(0, 1.2, a2.x + (b2.x - a2.x) * fu - oldest);
                        float wob = 0.7 + 0.3 * Noise(float2(d * 0.6, lerp(a2.x, b2.x, f) * 0.5) + 3.1).x;
                        float arm = exp(-x * x / (w * w)) * cos(kw * x * 0.8 + 0.6) * wob;
                        float churn = smoothstep(0.3, -0.8, x) * 0.3 * Noise(p * 2.1 + float2(t * 0.25, -t * 0.2)).x;
                        float wet = smoothstep(0.02, 0.2, sub) * (1 - smoothstep(stand, stand + 0.8, sub));
                        hh = wet * (arm + churn) * fade * saturate(back / (rad + 0.3)) * rsqrt(1 + 0.15 * back)
                            * 0.04 * lerp(a2.z, b2.z, f) * saturate(s * 0.8) * saturate(1.5 - fp * 3 / lam);
                    }
                    hs += wgt * hh;
                    ws += wgt;
                    a0 = b0;
                    a2 = b2;
                }
                return ws > 0 ? hs / ws : 0;
            }

            float WakeAt(float2 p, float surfaceY, float t, float pace, float fp, float bend)
            {
                float h = 0;
                float4 idle = _StabbyWakeIdle;
                float period = max(_StabbyWakeTrail.x, 0.1);
                for (int k = 0; k < _StabbyWakeCount; k++)
                {
                    float4 a = _StabbyWakes[5 * k], m = _StabbyWakes[5 * k + 1], gn = _StabbyWakes[5 * k + 2], bd = _StabbyWakes[5 * k + 3];
                    float2 off = p - bd.xy;
                    [branch] if (m.w > 0 && dot(off, off) < bd.z * bd.z)
                    {
                        float4 tr = _StabbyWakes[5 * k + 4];
                        float rad = a.w, sub = surfaceY - a.y;
                        float s = length(m.xy);
                        float2 rel = p - a.xz;
                        float r2 = dot(rel, rel), reach = rad * 3 + idle.w + 2 * idle.y + 1;
                        float hk = 0;
                        [branch] if (sub > 0.02 && r2 < reach * reach)
                        {
                            float wet = smoothstep(0.02, 0.2, sub) * (1 - smoothstep(m.z, m.z + 0.8, sub));
                            float r = sqrt(r2);
                            float still = 1 - 0.8 * saturate(s * 0.8);
                            float rings = 0;
                            for (int n = 0; n < 3; n++)
                            {
                                float age = frac(t / period + n / 3.0 + k * 0.618);
                                float rr = rad + age * idle.w * pace;
                                float wd = idle.y * (0.5 + age);
                                float d = r - rr, e = d / wd;
                                rings += exp(-e * e) * sin(6.283 * d / idle.z) * (1 - age) * (1 - age) * smoothstep(0, 0.15, age);
                            }
                            float hh = rings * idle.x * gn.x * still * saturate(1.5 - fp * 2 / idle.z);
                            [branch] if (s > 0.08)
                            {
                                float2 dir = m.xy / s, side = float2(dir.y, -dir.x);
                                float ah = dot(rel, dir), bs = abs(dot(rel, side));
                                float bowA = (ah - 0.55 * rad) / (0.7 * rad + 0.1), bowB = bs / (1.1 * rad + 0.1);
                                float bow = exp(-bowA * bowA - bowB * bowB);
                                float sideA = ah / (1.2 * rad + 0.1), sideB = (bs - 1.15 * rad) / (0.5 * rad + 0.1);
                                hh += (bow - 0.4 * exp(-sideA * sideA - sideB * sideB)) * 0.025 * gn.y * min(s, 3) * saturate(1.5 - fp / (0.7 * rad + 0.1));
                            }
                            hk += hh * wet;
                        }
                        [branch] if (bend > 0) hk += WakeTrail(p, surfaceY, t, fp, m.z, rad, (int)tr.x, (int)tr.y, bd.w);
                        h += hk * m.w * lerp(1, gn.z, bend);
                    }
                }
                return h;
            }

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                float3 wp = TransformObjectToWorld(i.positionOS.xyz);
                UNITY_BRANCH if (i.fall.w > 0.5)
                {
                    float u = saturate(i.curt.y), h = i.curt.z, wd = 2 * i.chan.y;
                    float move = smoothstep(_StabbyCurtainPx.x, _StabbyCurtainPx.y, ScreenPx(wd, length(_WorldSpaceCameraPos - wp), abs(UNITY_MATRIX_P[1][1]) * 540)) * saturate(i.curt.x);
                    UNITY_BRANCH if (move > 0)
                    {
                        float2 fd = normalize(i.color.rg * 2 - 1);
                        float3 f3 = float3(fd.x, 0, fd.y), s3d = float3(fd.y, 0, -fd.x);
                        float tau = FallTime(u * h), ph = (tau - StabbyTime * 0.8 * Liquid(i.reach.w, 7).x) * 2.2;
                        float3 fl = Noise(float2(i.reach.z * 0.03 + 1.3, ph * 0.3));
                        float3 er = Noise(float2(i.chan.x * 3.7 + i.reach.z * 0.1, ph + 9.1));
                        float flowQ = DischargeResponse(i.curt.w);
                        float side = fl.x * u * min(CurtainFlutter * wd, 0.04 * h);
                        float edge = er.x * smoothstep(0, 0.3, u) * CurtainRipple * wd * i.chan.x;
                        float bulge = 6.75 * u * (1 - u) * (1 - u) * flowQ * min(CurtainBulge * h, 0.25 * wd) + fl.y * u * 0.015 * h;
                        wp += (s3d * (side + edge) + f3 * bulge) * move;
                    }
                }
                float kind = IsSea(i.color.a) ? 1 : 0;
                UNITY_BRANCH if (kind > 0 && i.fall.y > 0.5) wp.xz += floor(_WorldSpaceCameraPos.xz / SeaSnap) * SeaSnap;
                float lift = 0, plumeV = kind > 0 ? PlumeAt(wp.xz).z : 0;
                wp.y += plumeV * PlumeLift;
                UNITY_BRANCH if (IsOpen(i.color.a) && i.fall.z > 0 && i.fall.x > 0 && _StabbyWaterLookOff < 0.5)
                {
                    float4 p = SwellParamsOf(kind);
                    float visc = Liquid(i.reach.w, 5).y;
                    p.x *= i.fall.x * (1 - visc);
                    float2 fuv = wp.xz * _StabbyFieldUV.x + _StabbyFieldUV.y;
                    float d = wp.y - SAMPLE_TEXTURE2D_LOD(_StabbyBed, sampler_StabbyBed, fuv, 0).r;
                    float2 sl = SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, fuv, 0).rg;
                    float sm = length(sl);
                    float amp = p.x * SwPeak + SwShoreAmp(p, d);
                    float w = smoothstep(_StabbySwellPx.x, _StabbySwellPx.y, ScreenPx(amp, length(_WorldSpaceCameraPos - wp), abs(UNITY_MATRIX_P[1][1]) * 540));
                    UNITY_BRANCH if (w > 0)
                    {
                        float2 gr;
                        float cr;
                        lift = w * Swell(p, wp.xz, StabbyTime * (1 - 0.7 * visc), d, d / SwShoreSlope, sl / max(sm, 1e-4), ShoreWay(fuv), i.fall.z, 4, gr, cr);
                        float sw, ramp = saturate(1 - d / RunDepth) * saturate(1 + d / RunLand) * (1 - plumeV);
                        UNITY_BRANCH if (ramp > 0)
                        {
                            float run = 0.5 + 0.5 * SwWave(StabbyTime / p.z + 0.25 + 0.12 * Noise(wp.xz * 0.021 + 3.1).x, 0, sw);
                            lift += w * ramp * run * min(RunMax, RunGain * p.w * (1 - visc) * lerp(RunFlat, 1, saturate(sm / RunSlope)));
                        }
                        wp.y += lift;
                    }
                }
                UNITY_BRANCH if (_StabbyWakeCount > 0 && IsOpen(i.color.a) && i.fall.z > 0 && i.fall.w < 0.5)
                    wp.y += WakeAt(wp.xz, wp.y, StabbyTime, 1, i.fall.z, 0);
                float4 cs = TransformWorldToHClip(wp);
                o.positionCS = _StabbyWaterOff > 0 ? float4(0, 0, -2, 1) : cs;
                o.positionWS = wp;
                o.color = i.color;
                o.fog = ComputeFogFactor(cs.z);
                o.screen = ComputeScreenPos(cs);
                o.chan = float4(i.chan, i.reach.xy);
                o.along = i.reach.z;
                o.warm = i.reach.w;
                o.tint = float4(round(i.reach.w) == 0 ? saturate(i.tint.xyz) : 0, i.tint.w);
                o.ground = round(i.reach.w) == 0 ? 0 : saturate(i.tint.xyz);
                o.swell = float4(IsOpen(i.color.a) && i.fall.z > 0 ? i.fall.x : 0, lift, kind, !IsSea(i.color.a) && i.chan.y <= 0 && i.fall.y > 0 ? i.fall.y - 1 : -1);
                o.fall = i.fall;
                o.curt = i.curt;
                return o;
            }

            float3 Wakes(float2 xz, float surfaceY, float visc, float fp)
            {
                if (_StabbyWakeCount <= 0) return 0;
                float pace = 1 - 0.8 * visc, t = StabbyTime * pace;
                float e = max(fp, 0.04), fr = fp * (_ScreenParams.y / 1080);
                float c = WakeAt(xz, surfaceY, t, pace, fr, 1);
                float hx = WakeAt(xz + float2(e, 0), surfaceY, t, pace, fr, 1);
                float hz = WakeAt(xz + float2(0, e), surfaceY, t, pace, fr, 1);
                float2 g = float2(hx - c, hz - c) / e * (1 - 0.9 * visc);
                return float3(g * rsqrt(1 + dot(g, g) / (WakeTilt * WakeTilt)), c * (1 - 0.9 * visc));
            }

            half4 Sheet(Varyings i, float3 v, float dist, float2 uv)
            {
                float4 L0 = Mixed(i, 0), L1 = Mixed(i, 1), L2 = Mixed(i, 2), L3 = Mixed(i, 3), L4 = Mixed(i, 4), L5 = Mixed(i, 5), L6 = Mixed(i, 6), L7 = Mixed(i, 7);
                float opacity = L5.x, visc = L5.y, pace = 1 - 0.7 * visc;
                float3 grd = i.ground;
                float gw = L4.w * step(0.001, dot(grd, 1));
                float scene = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float surface = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                float3 bed = _WorldSpaceCameraPos - v * (dist * scene / max(surface, 0.001));
                float2 fuv = i.positionWS.xz * _StabbyFieldUV.x + _StabbyFieldUV.y;
                float lipY = saturate(i.curt.y) * i.curt.z, drop = lipY < 0.5 * i.curt.z ? lipY : 0, along = i.along + drop;
                float bedH = SAMPLE_TEXTURE2D(_StabbyBed, sampler_StabbyBed, fuv).r, field = max(0, i.positionWS.y + drop - bedH);
                float far = max(IsOpen(i.color.a) ? saturate(dist * L3.z - 1) : 0, saturate(i.curt.z));
                float4 plume = IsSea(i.color.a) && !(i.chan.y > 0.5 && dot(i.color.rg * 2 - 1, i.color.rg * 2 - 1) > 0.01) ? PlumeAt(i.positionWS.xz) : 0;
                float depth = lerp(max(0, i.positionWS.y - bed.y), field, far);

                float4 wv = L2;
                float slope = i.color.b * SlopeRange;
                if (i.chan.y > 0 && dot(i.color.rg * 2 - 1, i.color.rg * 2 - 1) > 0.01) wv.x = lerp(max(wv.x, 1 / (ChannelWaves * 2 * i.chan.y)), wv.x, smoothstep(ChurnLo, ChurnHi, slope * L4.y));
                wv.x /= 1 + (FetchLong - 1) * (i.swell.w >= 0 ? i.chan.x : i.swell.x);
                float t = StabbyTime * wv.y * pace;
                float2 xz = i.positionWS.xz + (i.color.rg * 2 - 1) * drop;
                float2 q = xz * wv.x;
                float hot = 1 - L6.w;
                float fp = max(length(ddx(xz)), length(ddy(xz))), fr = fp * (_ScreenParams.y / 1080);
                float fpa = sqrt(length(ddx(xz)) * length(ddy(xz)));
                float rpx = max(_ScreenParams.y / 1080, 1), fpw = max(fpa, fp * WavePxLong) * rpx;
                float fade = saturate(1.5 - fr * wv.x * 10);
                float ripple = saturate(1.5 - fr * wv.x * (IsSea(i.color.a) ? 4 : 1.6));
                float2 flow = i.color.rg * 2 - 1;
                float plunge = i.chan.w * SlopeRange * L4.y;
                float white = max(smoothstep(1, 2.25, slope * L4.y), 0.85 * smoothstep(0.9, 2.1, plunge));
                float churn = max(smoothstep(ChurnLo, ChurnHi, slope * L4.y), 0.8 * smoothstep(ChurnLo, ChurnHi, plunge));
                bool river = i.chan.y > 0.5 && dot(flow, flow) > 0.01;
                float2 fd = river ? normalize(flow) : float2(1, 0), sd = float2(fd.y, -fd.x);
                float2 cw = float2(along, i.chan.x * i.chan.y);
                bool look = _StabbyWaterLookOff < 0.5;
                float speed = (look && i.tint.w > 0 ? L4.x * i.tint.w : L4.x * (0.8 + 20 * slope)) * pace;
                float ph = frac(StabbyTime / RipPeriod), wab = abs(1 - 2 * ph);
                float crest = 0, swH = 0;
                float2 swGrad = 0;
                float4 swp = SwellParamsOf(i.swell.z);
                float2 sl = SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, fuv, 0).rg;
                float slm = length(sl);
                float2 sdir = sl / max(slm, 1e-4), way = ShoreWay(fuv);
                float swDepth = max(0, field - i.swell.y);
                UNITY_BRANCH if (look && !river && IsOpen(i.color.a))
                {
                    swp.x *= i.swell.x * (1 - visc);
                    float spx = max(fpw, 1e-3);
                    swH = Swell(swp, xz, StabbyTime * pace, swDepth, swDepth / SwShoreSlope, sdir, way, spx, 3, swGrad, crest);
                    float cb = CrestShare * 0.5 * SwShoreLength(swp) * SwShoreSlope / max(slm, 1e-3);
                    crest *= smoothstep(CrestPxLo, CrestPxHi, cb / spx);
                }
                float swell = IsSea(i.color.a) ? 1 : i.color.a / LiquidLake * L4.z;
                float broadPx = 1 / max(fp * rpx * L3.x, 1e-5), broadOn = smoothstep(BroadPxLo, BroadPxHi, broadPx);
                float broadA = swell * L3.y * (1 + SwellFetch * i.swell.x) * (1.2 - 0.5 * ripple);
                float broadLost = broadA * broadA * BroadAmp2 * (1 - broadOn * broadOn);
                float2 g, wg = 0;
                float rush = 1, po = 0, wander = 0;
                float3 pn = 0;
                float wl = 0, lost = 1.5 * (1 - ripple);
                bool chop = false;
                UNITY_BRANCH if (river)
                {
                    pn = NtNoise2(cw * float2(0.04, 0.01) + 41.3);
                    po = RipPhase * pn.x;
                    wander = RipWander * pn.y;
                    float rp = frac(StabbyTime / RipPeriod + po), rw = abs(1 - 2 * rp);
                    float stretch = 1.05 + 0.45 * churn;
                    float2 cq = cw * float2(1 / stretch, 1) * wv.x;
                    cq.y += 0.8 * Noise(cq * float2(0.9, 0.35) + 9.1).x + 0.9 * Noise(cw * float2(0.03, 0.09) + 2.3).x;
                    cq.x += 0.6 * Noise(cq * float2(0.35, 0.9) + 4.4).x;
                    float dr = speed * RipPeriod * wv.x / stretch;
                    float2 a = Broad(cq - float2(dr * rp, 0), t * RiverBroadTime, fade, BroadFlowMix);
                    float2 b = Broad(cq - float2(dr * frac(rp + 0.5), 0) + 0.37, t * RiverBroadTime, fade, BroadFlowMix);
                    float2 gc = lerp(a, b, rw) * rsqrt(rw * rw + (1 - rw) * (1 - rw));
                    float ra = RiverBroad * (0.45 + 0.9 * saturate(0.5 + 0.8 * Noise(cw * float2(0.05, 0.12) + 27.1).x));
                    float ron = smoothstep(BroadPxLo, BroadPxHi, 1 / max(fp * rpx * wv.x, 1e-5));
                    g = (gc.x / stretch * fd + gc.y * sd) * (ra * ron);
                    broadLost = RiverAmp2 * ra * ra * (1 - ron * ron);
                    float rough = speed * (1 + RushNarrow * saturate(1 - i.chan.y / RushNarrowW)) * (1 + RushSteep * slope);
                    rush = lerp(RipCalm, 1, smoothstep(RushSlow, RushFast, rough));
                    UNITY_BRANCH if (white > 0.01)
                    {
                        float2 wq = cw * float2(0.16, 0.42);
                        wq.y += 0.6 * Noise(wq * float2(0.5, 0.35) + 3.3).x;
                        wq.x += 0.5 * Noise(wq * float2(0.3, 0.6) + 8.7).x;
                        float wd = speed * RipPeriod * 0.16;
                        float2 w1 = wq - float2(wd * rp, 0), w2 = wq - float2(wd * frac(rp + 0.5), 0) + 4.1;
                        float3 n1 = Noise(w1) + 0.45 * Noise(w1 * float2(2.3, 1.7) + 1.9);
                        float3 n2 = Noise(w2) + 0.45 * Noise(w2 * float2(2.3, 1.7) + 1.9);
                        float msk = Noise(cw * float2(0.035, 0.08) + 21.3).x;
                        float3 nw = lerp(n1, n2, rw) * rsqrt(rw * rw + (1 - rw) * (1 - rw));
                        float3 boil = 0;
                        UNITY_BRANCH if (fade > 0)
                            boil = Noise(mul(Turn, xz) * 1.7 + float2(t * 0.9, -t * 0.6)) * fade;
                        wl = 0.5 + 0.2 * msk + nw.x * (0.75 + 0.5 * msk) + 0.35 * boil.x;
                        wg = white * (nw.y * 0.24 * fd + nw.z * 0.6 * sd + 0.35 * mul(boil.yz, Turn));
                    }
                }
                else if (dot(flow, flow) > 0.01)
                {
                    float2 fn = normalize(flow), sn = float2(fn.y, -fn.x), qf = float2(dot(q, fn), dot(q, sn));
                    float dm = length(flow) * speed * RipPeriod * wv.x;
                    float2 a = Broad(qf - float2(dm * ph, 0), t, fade, BroadFlowMix);
                    float2 b = Broad(qf - float2(dm * frac(ph + 0.5), 0) + 0.37, t, fade, BroadFlowMix);
                    float2 gf = lerp(a, b, wab);
                    g = gf.x * fn + gf.y * sn;
                }
                else if (look)
                {
                    float ride = lerp(0.55, 1.45, saturate(0.5 + 0.5 * swH / max(swp.x * SwPeak * 0.5, 1e-3)));
                    float broadShare = BroadShare * BroadShare * saturate(broadPx / BroadPxLo), gc = wv.z * ChopStrength;
                    g = SeaChop(q, t, wv.x, fpw * wv.x, ride, way, broadShare * broadLost / max(gc * gc, 1e-6), lost);
                    broadLost *= 1 - broadShare;
                    chop = true;
                }
                else g = StillWaves(q, t, fade, ripple);
                float slick = 0;
                UNITY_BRANCH if (swell > 0)
                {
                    float2 wq = mul(Turn, xz * L3.x);
                    float2 sp = wq * float2(0.15, 1.4) + float2(StabbyTime * 0.004, 0.6 * Noise(wq * 0.35 + 2.1).x);
                    float sn = Noise(sp).x + 0.5 * Noise(sp * float2(1.9, 2.1) + 5.3).x;
                    slick = swell * smoothstep(0.05, 0.45, sn) * saturate(2 - fr * L3.x * 20);
                }
                float gs = wv.z * (chop ? ChopStrength : 0.15 + 0.85 * ripple) * (1 - 0.85 * slick);
                float gk = gs * (1 + white + 0.5 * churn);
                g *= gk;
                if (river) broadLost *= gk * gk;
                g += wv.z * 3 * wg;
                float ripLost = 0;
                float2 rip = 0;
                UNITY_BRANCH if (look)
                {
                    float fpx = fp * rpx;
                    float2 rg;
                    UNITY_BRANCH if (river)
                    {
                        float seaward = i.curt.x < 0.001 ? saturate(i.curt.w) : 0;
                        float run = lerp(speed, RipDrift, seaward);
                        rg = Ripples(cw + float2(0, wander), fd, sd, run, true, RipStretch, fpx, po, ripLost) * (rush * (1 + white));
                    }
                    else
                    {
                        float2 wd = SwGroupDir, ws = float2(wd.y, -wd.x);
                        rg = Ripples(float2(dot(xz, wd), dot(xz, ws)), wd, ws, RipDrift, false, RipCross, fpx, 0, ripLost) * (IsSea(i.color.a) ? 1 : RipLake);
                        UNITY_BRANCH if (plume.z > 0.01)
                        {
                            float pv = length(plume.xy), pl;
                            float2 pd = pv > 1e-3 ? plume.xy / pv : wd, ps = float2(pd.y, -pd.x);
                            float3 pq = NtNoise2(xz * 0.004 + 61.7);
                            float2 pg = Ripples(float2(dot(xz, pd), dot(xz, ps) + RipWander * pq.y), pd, ps, max(pv * PlumeRun, RipDrift), true, RipStretch, fpx, RipPhase * pq.x, pl);
                            rg = lerp(rg, pg, plume.z);
                            ripLost = lerp(ripLost, pl, plume.z);
                        }
                    }
                    rip = rg * (1 - 0.85 * slick);
                    g += rip;
                }
                UNITY_BRANCH if (swell > 0)
                {
                    float2 sq = mul(Turn, xz * L3.x - SwGroupDir * (StabbyTime * 0.054));
                    float2 sg = mul(Noise(sq).yz, Turn) + 0.7 * Noise(mul(sq, Turn) * 0.43 + float2(0, 1.7)).yz;
                    g += broadA * broadOn * (1 - 0.5 * slick) * sg;
                }
                float pool = 0, poolBoil = 0;
                UNITY_BRANCH if (river && i.fall.y > 0)
                {
                    float rn = (i.along - i.fall.x) / max(i.fall.z, 0.5) * (1 + 0.35 * i.chan.x * i.chan.x);
                    float3 pb = Noise(xz * 0.45 + float2(t * 0.7, -t * 0.5)) + 0.5 * Noise(mul(Turn, xz) * 1.3 - float2(t * 1.1, t * 0.4));
                    rn += 0.22 * Noise(xz * 0.17 + 5.3).x;
                    pool = saturate(1 - rn);
                    poolBoil = pb.x;
                    g += pool * wv.z * 2.5 * pb.yz;
                }
                float3 bub = 0;
                UNITY_BRANCH if (L5.z > 0.01)
                {
                    float bt = StabbyTime * (1 - 0.5 * visc);
                    float2 bp = xz * 1.4 + 0.3 * Noise(xz * 0.7 + 1.9).yz;
                    bub = Bubbles(bp, bt) + 0.6 * Bubbles(mul(Turn, xz) * 2.2 + 5.3, bt * 0.8);
                    bub *= L5.z * saturate(2 - fr * 5);
                }
                g += swGrad;
                float3 wk = Wakes(xz, i.positionWS.y, visc, fp);
                g = g * (1 - visc) + bub.yz + wk.xy;
                UNITY_BRANCH if (gw > 0.01)
                {
                    float3 s1 = Noise(xz * 9 + 3.7), s2 = Noise(mul(Turn, xz) * 23 + 8.3);
                    g += gw * (s1.yz * 0.12 * saturate(2 - fr * 30) + s2.yz * 0.07 * saturate(2 - fr * 70));
                }
                float3 n = normalize(float3(-g.x, 1, -g.y));
                float streak = 0;
                UNITY_BRANCH if (river && churn > 0.35)
                {
                    float sp = frac(StabbyTime / 7), sw = abs(1 - 2 * sp);
                    float sdr = speed * 7 * 0.05;
                    float2 sq = cw * float2(0.12, 0.3);
                    sq.y += 0.5 * Noise(sq * float2(0.7, 0.3) + 11.3).x + 1.3 * Noise(cw * float2(0.02, 0.07) + 17.9).x;
                    float s1 = Noise(sq - float2(sdr * sp, 0)).x, s2 = Noise(sq - float2(sdr * frac(sp + 0.5), 0) + 5.1).x;
                    float acc = lerp(s1, s2, sw) * rsqrt(sw * sw + (1 - sw) * (1 - sw));
                    float sb = smoothstep(0.15, 0.5, Noise(cw * float2(0.21, 0.3) + float2(-sdr * 0.3 * StabbyTime / 7, 6.7)).x);
                    streak = smoothstep(0.35, 0.9, churn) * sb * smoothstep(0.84, 0.97, 1 - abs(acc)) * saturate(1.6 - fr * 0.8);
                }

                float2 ruv = uv + g * (RefrShift * min(depth, RefrDepth) / max(surface, 1));
                float rscene = LinearEyeDepth(SampleSceneDepth(ruv), _ZBufferParams);
                UNITY_FLATTEN if (rscene < surface) { ruv = uv; rscene = scene; }
                float3 under = SampleSceneColor(ruv);
                UNITY_BRANCH if (look && rscene >= surface && any(ruv != uv))
                {
                    float2 split = (ruv - uv) * ChromaSplit;
                    under.r = SampleSceneColor(ruv + split).r;
                    under.b = SampleSceneColor(ruv - split).b;
                }
                float path = lerp(max(0, dist * (rscene / max(surface, 0.001) - 1)), field / max(v.y, 0.05), far);
                float3 shallowC = L1.rgb, deepC = L0.rgb;
                float3 trans = exp(log(max(shallowC, 0.01)) * (path * L0.w));

                Light l = GetMainLight();
                float cave = CaveSky(i.positionWS);
                l.color *= cave;
                float3 sky = _StabbySky.rgb * cave;
                float dk = 1 - exp(-(i.swell.w >= 0 ? i.swell.w / max(v.y, 0.05) : max(path, field / max(v.y, 0.05))) * L0.w * 0.3);
                float3 silt = float3(0.5, 0.44, 0.3) * dot(shallowC, 1.0 / 3);
                float3 teal = shallowC * lerp(float3(0.26, 0.4, 0.42), 0.7, hot);
                float3 tint = lerp(lerp(silt, teal, saturate(dk * 2.2 + hot)), deepC, smoothstep(0.25, 1, dk));
                float3 scatter = LookColor(tint, 1.3) * (l.color * saturate(l.direction.y + 0.2) * 0.6 + sky * 0.5);
                under *= lerp(float3(1.04, 0.99, 0.86), 1, saturate(dk * 3));
                UNITY_BRANCH if (look && opacity < 0.5)
                {
                    float bedDepth = swDepth;
                    float shallow = saturate(1 - bedDepth / CausticDepth) * saturate(bedDepth * 4);
                    float lum = dot(l.color, float3(0.3, 0.59, 0.11));
                    float sun = saturate(l.direction.y * 3) * saturate(lum) * shallow * saturate(1.5 - fr * 1.2) * (1 - far);
                    UNITY_BRANCH if (sun > 0.01)
                        under *= 1 + sun * 0.9 * Caustics(bed.xz * 0.9 + g * 0.4, StabbyTime);
                }
                float sig = gs * (1 - visc);
                float mss = min(max(L7.w * L7.w, ChopFloorA2) + ChopLostBlur * lost * sig * sig + RipBlur * ripLost * (1 - visc) + SpecAA * (dot(ddx(n), ddx(n)) + dot(ddy(n), ddy(n))), SpecAAMax);
                float e = clamp(2 / min(mss + broadLost * NoiseSlope2, SpecAAMax) - 2, 8, 2000);
                float eL = min(e, LocalSpecMax);
                LocalGlint lg = LocalLightsGlint(i.positionWS, n, v, eL, i.positionCS);
                float localLit = dot(lg.diffuse, 1.0 / 3);
                float ambientLum = dot(l.color * saturate(l.direction.y + 0.2) + sky, 1.0 / 3);
                float3 transUnder = lerp(trans, dot(trans, 1.0 / 3), localLit / (localLit + ambientLum + 1e-4));
                float3 c = under * transUnder + scatter * (1 - trans);
                UNITY_FLATTEN if (look)
                    c *= 1 - RippleLit * clamp(dot(g, l.direction.xz), -0.3, 0.3);
                float graze = GrazeFlat * saturate(1 - 2.5 * v.y);
                float3 nf = river || look ? normalize(lerp(n, float3(0, 1, 0), graze)) : n;
                float ndv = saturate(dot(nf, v));
                float fres = 0.02 + (max(1 - sqrt(mss), 0.02) - 0.02) * pow(1 - ndv, 5);
                float3 r = reflect(-v, nf);
                float3 skyR = lerp(sky * SkyHorizon, sky * SkyZenith, sqrt(saturate(r.y))) + l.color * pow(saturate(dot(r, l.direction)), 6) * 0.25;
                UNITY_BRANCH if (broadLost > 1e-5)
                {
                    float2 vh = v.xz * rsqrt(max(dot(v.xz, v.xz), 1e-6)) * sqrt(broadLost * NoiseSlope2 * 0.5) * (1 - graze);
                    float3 na = normalize(nf + float3(vh.x, 0, vh.y)), nb = normalize(nf - float3(vh.x, 0, vh.y));
                    float3 ra = reflect(-v, na), rb = reflect(-v, nb);
                    float2 fab = 0.02 + (max(1 - sqrt(mss), 0.02) - 0.02) * pow(1 - saturate(float2(dot(na, v), dot(nb, v))), 5);
                    float2 up = sqrt(saturate(float2(ra.y, rb.y))), gl = pow(saturate(float2(dot(ra, l.direction), dot(rb, l.direction))), 6);
                    fres = 0.5 * (fab.x + fab.y);
                    float2 w = fab / (fab.x + fab.y);
                    skyR = lerp(sky * SkyHorizon, sky * SkyZenith, dot(w, up)) + l.color * (dot(w, gl) * 0.25);
                }
                float3 refl = skyR;
                UNITY_BRANCH if (look && fres > SsrFres && opacity < 0.5)
                {
                    float2 gs2 = g - rip * (1 - visc);
                    float3 rs = reflect(-v, normalize(lerp(normalize(float3(-gs2.x, 1, -gs2.y)), float3(0, 1, 0), graze)));
                    float4 hit = Ssr(i.positionWS, float3(rs.x, abs(rs.y), rs.z), dist);
                    refl = lerp(skyR, hit.rgb, hit.a);
                }
                c = lerp(c, refl, fres);
                c += (l.color * 0.2 + sky * 0.3) * (WakeCrest * smoothstep(0.005, 0.06, wk.z));
                c = lerp(c, refl, slick * 0.2 * (1 - ndv));
                float3 hv = l.direction + v;
                float3 h = hv * rsqrt(max(dot(hv, hv), 1e-6));
                c += l.color * pow(saturate(dot(n, h)), e) * ((e + 8) / 25.13 * 0.05);
                c += lg.spec * ((eL + 8) / 25.13 * 0.05) + LookColor(tint, 1.3) * lg.diffuse * (0.6 * (1 - dot(trans, 1.0 / 3)) * (1 - fres));
                UNITY_BRANCH if (look && !river && opacity < 0.5 && dot(lg.color, 1) > 1e-3)
                {
                    float tilt = clamp(GlitTilt + sig * sqrt(lost + 0.2), GlitTilt, GlitTiltMax);
                    float3 hl = normalize(lg.dir + v);
                    c += lg.color * (GlitGain * (1 - visc) * (1 - 0.6 * slick) * smoothstep(GlitFacetLo, GlitFacetHi, fpa)) * Glitter(xz, fr, n, hl, StabbyTime, tilt);
                }
                UNITY_BRANCH if (look && !river && opacity < 0.5 && l.direction.y > 0)
                {
                    float tilt = clamp(GlitTilt + sig * sqrt(lost + 0.2), GlitTilt, GlitTiltMax);
                    c += l.color * (GlitGain * (1 - visc) * (1 - 0.6 * slick) * saturate(l.direction.y * 4) * smoothstep(GlitFacetLo, GlitFacetHi, fpa)) * Glitter(xz, fr, n, h, StabbyTime, tilt);
                }

                float shore = depth / max(slm, 0.03);
                bool sea = IsSea(i.color.a);
                float calm = river ? 0.25 + 0.5 * churn : sea ? 1 : 0.4;
                float band = saturate(1 - shore / max(wv.w, 0.01));
                float foam = 0;
                UNITY_BRANCH if (band > 0)
                {
                    float near = saturate(2 - dist / 250);
                    float3 ph = Noise(xz * 0.021 + 3.1);
                    float swash;
                    float run = look && !river ? 0.5 + 0.5 * SwWave(StabbyTime / swp.z + 0.25 + 0.12 * ph.x, 0, swash) : 0.5 + 0.5 * sin(StabbyTime * 0.5 + 5 * ph.x + 1.7 * Noise(xz * 0.09 + 8.3).x);
                    float reach = calm * (0.3 + 0.7 * run * (0.75 + 0.5 * ph.x));
                    float2 fp = (xz + sdir * (wv.w * 0.6 * run)) * 0.35;
                    float lace = 0.5 + Noise(mul(Turn, fp) + float2(t * 0.3, -t * 0.2)).x + 0.5 * Noise(mul(fp, Turn) * 2.7 - float2(t * 0.4, t * 0.1)).x;
                    float fine = Noise(mul(Turn, fp) * 7.3 + float2(t * 0.5, t * 0.7)).x;
                    lace = lerp(0.6, lace + 0.35 * fine * saturate(2 - dist / 120), near);
                    float broad = 0.8 + 0.5 * Noise(mul(fp, Turn) * 0.23 + 3.7).x;
                    float sb = shore / max(wv.w, 0.01);
                    float lap = smoothstep(0.1 + 0.12 * saturate(lace), 0.02, sb - 0.04 * fine) * smoothstep(LapGapLo, LapGapHi, lace * broad + 0.3 * fine);
                    float wash = saturate(1 - sb / max(reach, 0.02));
                    float front = smoothstep(0.55, 0.9, wash) * (1 - smoothstep(0.9, 1, wash) * 0.5);
                    float patchy = smoothstep(0.4, 0.95, lace * broad + 0.25 * fine);
                    foam = river ? 0.5 * lap * smoothstep(0.5, 1, churn) * smoothstep(0.3, 0.8, lace * broad) : max(lap * (sea ? 0.85 : 0.6), (sea ? 1 : 0.55) * wash * patchy * (0.5 + 0.5 * front));
                }
                foam *= 1 - plume.z;
                foam = max(foam, 0.7 * white * smoothstep(0.85, 1.4, wl));
                UNITY_BRANCH if (sea && crest > 0.01)
                {
                    float cl = 0.6 + 0.6 * Noise(mul(Turn, xz) * 0.45 + float2(t * 0.2, 1.3)).x + 0.3 * Noise(xz * 1.7 + 4.1).x * fade;
                    foam = max(foam, 0.5 * crest * (1 - plume.z) * smoothstep(0.45, 0.85, cl) * saturate(1 - shore / max(2.5 * wv.w, 0.01)));
                }
                float patches = 0;
                UNITY_BRANCH if (river) patches = clamp(0.3 + 4 * (Noise(mul(Turn, xz) * 0.019 + 53.7).x + 0.5 * Noise(mul(xz, Turn) * 0.047 + 11.3).x), 0, 1.6);
                float slow = 1 - churn, inner = saturate(abs(i.chan.x) * patches);
                float eddy = inner * smoothstep(0.3, 0.9, abs(i.chan.x));
                float lw = slow * saturate(1.8 * inner - 0.1) * saturate(2.5 - fr * 3);
                UNITY_BRANCH if (river && lw > 0.01)
                {
                    float la = StabbyTime * L4.x * pace;
                    float2 lp = float2((along - 0.6 * la) * 0.19, cw.y * 0.5);
                    float3 wn = Noise(lp * float2(0.8, 0.22) + 7.3);
                    lp.y += 1.6 * wn.x + 1.5 * Noise(float2(along * 0.025, cw.y * 0.08) + 19.1).x;
                    float ridge = smoothstep(0.7, 0.95, 1 - abs(Noise(lp).x) * 1.7);
                    float brk = smoothstep(0.02, 0.38, Noise(lp * float2(1.4, 0.6) + 2.9).x + 0.25 * wn.x);
                    float2 ep = float2(along + 0.3 * la, cw.y) * 0.14 + 0.8 * wn.yz;
                    float eb = Noise(ep).x + 0.35 * Noise(ep * 3.3 + 1.7).x;
                    float grain = lerp(0.7, saturate(0.55 + 0.9 * Noise(mul(Turn, xz) * 1.9 + float2(t * 0.2, 0)).x), fade);
                    foam = max(foam, lw * ridge * brk * grain);
                    foam = max(foam, 0.8 * eddy * slow * smoothstep(0.3, 0.7, eb) * grain);
                }
                foam = max(foam, 0.15 * streak);
                UNITY_BRANCH if (pool > 0)
                {
                    float churned = smoothstep(0.05, 0.55, poolBoil + 0.6 * pool - 0.35);
                    float core = smoothstep(0.6, 0.95, pool) * (0.6 + 0.4 * churned);
                    float ring = smoothstep(0.1, 0.6, pool) * churned * 0.55;
                    foam = max(foam, max(core, ring) * saturate(depth / PoolFeather));
                }
                foam *= 1 - max(visc, 0.9 * opacity);
                c = lerp(c, l.color * 0.9 + sky * 0.2 + lg.diffuse * 0.9, foam * 0.7);
                UNITY_BRANCH if (opacity > 0.01)
                {
                    float mot = Noise(xz * 0.9 + 2.7).x + 0.5 * Noise(mul(Turn, xz) * 3.1 + 6.1).x;
                    float3 mc = lerp(L1.rgb, L0.rgb, saturate(0.45 + 0.6 * mot));
                    mc = lerp(mc, grd * (0.9 + 0.06 * mot), gw);
                    mc *= 1 + 0.3 * saturate(bub.x);
                    float3 lit = mc * (l.color * saturate(dot(n, l.direction)) * 0.9 + sky * 0.45 + lg.diffuse * 0.9);
                    lit = lerp(lit, skyR, fres * 0.5) + l.color * pow(saturate(dot(n, h)), 90) * 0.15 * (1 - L7.w);
                    c = lerp(c, lit, opacity);
                }
                float3 glow = Mixed(i, 8).rgb;
                float molten = saturate(max(glow.r, max(glow.g, glow.b)));
                float film = 0, seam = 0;
                UNITY_BRANCH if (L5.w > 0.01)
                {
                    float2 fq = mul(Turn, xz) * lerp(0.4, 1.1, molten) + StabbyTime * lerp(float2(0.01, 0), float2(0.012, 0.007), molten);
                    float fn = Noise(fq).x + 0.5 * Noise(fq * 2.3 + 7.1).x * saturate(2 - fr * 6) + 0.25 * Noise(xz * 3.7 + 2.9 + StabbyTime * 0.02 * molten).x * saturate(2 - fr * 10);
                    UNITY_BRANCH if (molten > 0.01) fn += molten * (0.22 + 0.15 * saturate(fr * 4 - 0.5) + 0.7 * Noise(fq * 0.11 + 4.7).x);
                    float plate = smoothstep(-0.02, 0.05 + fp * 0.2, fn - 0.02);
                    film = L5.w * lerp(smoothstep(-0.05, 0.45, fn), plate, molten);
                    seam = molten * (1 - smoothstep(-0.25, 0.02, fn - 0.02));
                    float3 fc = lerp(L6.rgb, grd * 0.95, gw) * (l.color * saturate(dot(n, l.direction)) * 0.8 + sky * 0.4 + lg.diffuse * 0.8) + l.color * pow(saturate(dot(n, h)), 40) * 0.08 + lg.spec * 0.15 * molten;
                    fc += glow * molten * 0.1 * saturate(1 - plate * 0.6 + 0.4 * Noise(fq * 5.3 + 3.3).x);
                    c = lerp(c, fc, film);
                }
                float pulse = 1 + 0.2 * molten * Noise(xz * 0.35 + float2(StabbyTime * 0.06, 1.7)).x;
                float gm = max(glow.r, max(glow.g, glow.b));
                c += lerp(glow, gm * float3(1, 0.72, 0.28), seam) * (1 - film) * (1 + seam) * pulse;

                float en = 0;
                UNITY_BRANCH if (look) en = NtNoise2(xz * EdgeNoise + 1.3).x * saturate(2 - fr * EdgeNoise * EdgeNoisePx) + 0.5 * NtNoise2(mul(Turn, xz) * (EdgeNoise * 3.1) + 4.7).x * saturate(2 - fr * EdgeNoise * 3.1 * EdgeNoisePx);
                float edgeD = max(0, depth + EdgeJitter * en);
                float edgeBand = max(EdgeBandM, EdgePx * fpa * (_ScreenParams.y / 1080)), reach = depth / max(slm, EdgeSlopeMin) + EdgeReachJitter * edgeBand * en;
                float edgeK = look ? smoothstep(0, edgeBand, reach) : 1;
                float alpha = lerp(saturate(max(saturate(edgeD * L1.w), foam * 0.7 * saturate(depth / 0.04))), (L3.w < 0 ? saturate(depth * L1.w) : saturate(depth * min(lerp(L3.w, 40, molten), L1.w))) * saturate((1 - i.chan.z) * MudFeather), opacity);
                alpha *= lerp(1, edgeK, 1 - opacity);
                alpha *= lerp(1, smoothstep(0, PlumeEdgeM, depth), plume.z);
                if (river && i.fall.y > 0 && L3.w >= 0) alpha = max(alpha * smoothstep(0, PoolShore, depth), FootCover * max(white, churn));
                UNITY_BRANCH if (i.chan.y > 0 && i.curt.x < 0.001)
                {
                    float mix2 = saturate(i.curt.w) * saturate(i.curt.w);
                    alpha *= 1 - mix2 * mix2;
                }
                float wet = look ? WetAlpha * (1 - plume.z) * (1 - opacity) * smoothstep(0, WetIn * edgeBand, reach) * (1 - smoothstep(edgeBand, WetSpan * edgeBand, reach)) : 0;
                float wa = max(alpha, wet);
                c = (c * alpha + under * (WetTone * (wa - alpha))) / max(wa, 1e-4);
                alpha = wa * (1 - plume.w);
                float clear = dot(trans, 1.0 / 3) * (1 - fres) * (1 - foam * 0.7) * (1 - opacity) * (1 - film);
                return half4(lerp(StabbyMixFog(c, i.positionWS, i.fog), c, clear), alpha);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 toCam = _WorldSpaceCameraPos - i.positionWS;
                float dist = length(toCam);
                float3 v = toCam / dist;
                float2 uv = i.screen.xy / i.screen.w;
                float b = smoothstep(0, 1, i.curt.x);
                UNITY_BRANCH if (b > 0.999) return Curtain(i, v, dist, uv);
                half4 s = Sheet(i, v, dist, uv);
                UNITY_BRANCH if (b > 0.001) s = lerp(s, Curtain(i, v, dist, uv), b);
                return s;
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
            #include "Assets/Viewer/Shaders/CastBias.hlsl"
            #include "Assets/Viewer/Shaders/ShadowTexel.hlsl"
            #include "Assets/Viewer/Shaders/CastProbe.hlsl"

            struct Varyings { float4 positionCS : SV_POSITION; float4 sheet : TEXCOORD0; float2 shade : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                float3 wp = TransformObjectToWorld(i.positionOS.xyz);
                float focal = _StabbyShadowPx.x, wd = 2 * i.chan.y;
                float flowQ = DischargeResponse(i.curt.w);
                float fade = ShadowTexelFade(wd, length(_StabbyShadowEye.xyz - wp));
                float4 cs = TransformWorldToHClip(CastBias(wp, 0, 1));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                bool off = i.curt.z <= 0 || focal <= 0 || _StabbyShadowPx.w <= 0 || CastProbeOff(3u);
                o.positionCS = off ? float4(0, 0, -2, 1) : cs;
                o.sheet = float4(i.chan.x * i.chan.y, saturate(i.curt.y) * i.curt.z, i.curt.x, Liquid(i.reach.w, 7).x);
                o.shade = float2(saturate(flowQ * 1.4 - 0.25) * fade * _StabbyShadowPx.w, i.chan.x);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                clip(min(i.sheet.z - 0.5, i.shade.x - 0.001));
                float tau = FallTime(i.sheet.y), ph = tau - StabbyTime * i.sheet.w * 0.8;
                float n = Noise(float2(i.sheet.x * 1.3, ph * 0.66)).x + 0.5 * Noise(float2(i.sheet.x * 2.6, ph * 1.2) + 7.7).x;
                float edge = smoothstep(1, 0.82, abs(i.shade.y));
                clip(saturate(i.shade.x * edge * (0.55 + 0.6 * n)) - Bayer(i.positionCS.xy));
                return 0;
            }
            ENDHLSL
        }
    }
}
