#ifndef STABBY_TILE_FIELD
#define STABBY_TILE_FIELD

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"

float4 TmTileCorners(TEXTURE2D(table), TEXTURE2D(atlas), float2 c, float row, float4 lv, float2 inv)
{
    float2 t = floor((c + 0.5) / lv.z);
    float k = LOAD_TEXTURE2D(table, int2(t.x, t.y + row)).r, s = max(k - 1, 0), q = floor((s + 0.5) / lv.w);
    float2 at = lv.xy + float2(s - q * lv.w, q) * (lv.z + 1) + c - t * lv.z;
    float4 g = GATHER_RED_TEXTURE2D(atlas, sampler_LinearClamp, (at + 1) * inv).wzxy;
    return k < 0.5 ? -k : round(255 * g);
}

float2 TmTileUV(TEXTURE2D(table), float2 xz, float4 m, out float k)
{
    float2 g = clamp(xz * m.x, 0, m.y), t = floor(g / m.z);
    k = LOAD_TEXTURE2D(table, (int2)t).r;
    float s = max(k - 1, 0), q = floor(s / m.w);
    return (float2(s - q * m.w, q) * (m.z + 1) + g - t * m.z + 0.5) / (m.w * (m.z + 1));
}

TEXTURE2D(_StabbyPlumeTable);
TEXTURE2D(_StabbyPlumeAtlas);
float4 _StabbyPlumeUV;

float4 TmPlume(float2 xz, SAMPLER(s))
{
    float k;
    float2 uv = TmTileUV(_StabbyPlumeTable, xz, _StabbyPlumeUV, k);
    if (k < 0.5) return float4(128 / 255.0, 128 / 255.0, 0, 0);
    return SAMPLE_TEXTURE2D_LOD(_StabbyPlumeAtlas, s, uv, 0);
}

#endif
