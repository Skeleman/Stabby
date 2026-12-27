#ifndef STABBY_NOISE_TEX
#define STABBY_NOISE_TEX

#include "Assets/Viewer/Shaders/Organic.hlsl"

TEXTURE2D(_StabbyNoiseG);
TEXTURE2D(_StabbyNoiseV);
SAMPLER(sampler_StabbyNoiseG);
float4 _StabbyNoiseTex;

static float ntFp;

float2 NtUV(float2 p, int2 s)
{
    float2 fl = floor(p);
    int2 i = ((int2)fl + s) & ((int)_StabbyNoiseTex.x - 1);
    return ((float2)i + (p - fl)) * _StabbyNoiseTex.y + _StabbyNoiseTex.z;
}

float NtLod(float q) { return log2(max(ntFp * q * _StabbyNoiseTex.w, 1)); }

float3 NtNoise2(float2 p, int2 s) { return SAMPLE_TEXTURE2D_LOD(_StabbyNoiseG, sampler_StabbyNoiseG, NtUV(p, s), 0).xyz; }

float3 NtNoise2(float2 p) { return NtNoise2(p, int2(0, 0)); }

float3 NtNoiseUnit(float2 p) { return 0.5 * NtNoise2(p); }

float4 NtNoise3(float3 p, int3 s, float lod)
{
    float fz = floor(p.z), t = p.z - fz;
    int iz = (int)fz + s.z;
    float2 uv = NtUV(p.xy, s.xy) + (float2)((iz * int2(37, 17)) & ((int)_StabbyNoiseTex.x - 1)) * _StabbyNoiseTex.y;
    float3 a = SAMPLE_TEXTURE2D_LOD(_StabbyNoiseV, sampler_StabbyNoiseG, uv, lod).xyz;
    float3 b = SAMPLE_TEXTURE2D_LOD(_StabbyNoiseV, sampler_StabbyNoiseG, uv + float2(37, 17) * _StabbyNoiseTex.y, lod).xyz;
    float u = t * t * t * (t * (t * 6 - 15) + 10), du = 30 * t * t * (t * (t - 2) + 1);
    return float4(2 * lerp(a.x, b.x, u) - 1, 2 * lerp(a.yz, b.yz, u), 2 * (b.x - a.x) * du);
}

float3 NtN2(float2 p, float w)
{
    float3 r = 0;
    [branch] if (w > 0) r = NtNoise2(p);
    return r;
}

float3 NtL2(float2 l, float f, float2 c)
{
    float q = OrgQ(f);
    return NtNoise2(l * q + c, OrgShift(q));
}

float3 NtLN2(float2 l, float f, float c, float w)
{
    float3 r = 0;
    [branch] if (w > 0) r = NtL2(l, f, c);
    return r;
}

float3 NtRL2(float2 l, float f, float2 c, int k)
{
    if (k == 0) return NtL2(l, f, c);
    int2 i;
    float2x2 r;
    float2 p = OrgRotPos2(l, OrgQ(f), c, k, i, r);
    float3 v = NtNoise2(p, i);
    return float3(v.x, mul(v.yz, r));
}

float3 NtFbm2(float2 p, float freq, float amp, int octaves, float fp)
{
    float3 s = 0;
    for (int k = 0; k < octaves; k++)
    {
        float w = OrgFade(freq, fp);
        if (w <= 0) break;
        float q = OrgQ(freq);
        s += amp * w * NtRL2(p, freq, k * 19.31, k) / float3(q, 1, 1);
        freq *= 2.03;
        amp *= 0.6;
    }
    return s;
}

float4 NtL3(float3 l, float f, float3 c)
{
    float q = OrgQ(f);
    int2 s = OrgShift(q);
    return NtNoise3(l * q + c, int3(s.x, 0, s.y), NtLod(q));
}

float4 NtRL3(float3 l, float f, float3 c, int k)
{
    if (k == 0) return NtL3(l, f, c);
    float q = OrgQ(f);
    int3 i;
    float3x3 r;
    float4 v = NtNoise3(OrgRotPos3(l, q, c, k, i, r), i, NtLod(q));
    return float4(v.x, mul(v.yzw, r));
}

float4 NtLN3(float3 l, float f, float c, float w)
{
    float4 r = 0;
    [branch] if (w > 0) r = NtL3(l, f, c);
    return r;
}

float4 NtRLN3(float3 l, int k, float3 c, float w)
{
    float4 r = 0;
    [branch] if (w > 0) r = NtRL3(l, OrgF(k), c, k);
    return r;
}

float4 NtFbm3(float3 p, float freq, float amp, int octaves, float fp)
{
    float4 s = 0;
    for (int k = 0; k < octaves; k++)
    {
        float w = OrgFade(freq, fp);
        if (w <= 0) break;
        float q = OrgQ(freq);
        float4 n = NtRL3(p, freq, k * 19.31, k);
        s += amp * w * float4(n.x / q, n.yzw);
        freq *= 2.03;
        amp *= 0.6;
    }
    return s;
}

#endif
