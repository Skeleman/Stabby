#ifndef STABBY_TILE_FIELD
#define STABBY_TILE_FIELD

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
