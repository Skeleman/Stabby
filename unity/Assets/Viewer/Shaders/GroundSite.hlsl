#ifndef STABBY_GROUND_SITE
#define STABBY_GROUND_SITE

TEXTURE2D(_StabbyBareTable);
TEXTURE2D(_StabbyBareAtlas);
SAMPLER(sampler_StabbyBareAtlas);
float4 _StabbyBareUV;

float TmBare(float2 xz)
{
    float k;
    float2 uv = TmTileUV(_StabbyBareTable, xz, _StabbyBareUV, k);
    if (k < 0.5) return saturate(k + 1);
    return SAMPLE_TEXTURE2D_LOD(_StabbyBareAtlas, sampler_StabbyBareAtlas, uv, 0).r;
}

void TmSiteNormal(inout float3 n, inout float3 face, float above, float boulder)
{
    face *= dot(face, n) < 0 ? -1 : 1;
    float pull = smoothstep(0.2, 0.5, 1 - dot(face, n)) * step(max(abs(face.x), abs(face.z)), 0.995);
    float sunk = saturate((n.y - face.y) * 4) * (1 - smoothstep(0.6, 0.9, face.y)) * (1 - smoothstep(0.8, 1.6, above));
    n = normalize(lerp(n, face, lerp(pull, sunk, boulder)));
}

float TmFoot(float2 xa, float above, float boulder, float fw, inout float f, inout float stone, inout float mix)
{
    float foot = boulder * smoothstep(0, min(0.9, (0.04 + 1.5 * fw) * (1 + 0.4 * OrgNoise2(xa * 2.3 + 1.9).x)), above);
    f = min(f, 1 - foot);
    stone = max(stone, foot);
    mix = max(mix, foot);
    return foot;
}

float TmRockMix(float2 xa, float h, float mix, float stone, float f, float variant, float ny, out float floorY)
{
    floorY = h;
    [branch] if (f > 0)
    {
        float fr = h > 0 ? TmBare(xa) * saturate(h / 6) : 0;
        mix = lerp(mix, lerp(fr, lerp(min(fr, mix), mix, smoothstep(0.95, 0.8, ny)), variant), f);
    }
    [branch] if (f < 1)
    {
        floorY = SAMPLE_TEXTURE2D_LOD(_StabbyBed, sampler_StabbyBed, xa * _StabbyFieldUV.x + _StabbyFieldUV.y, 0).r;
        mix = lerp(mix, min(mix, 0.5), (1 - f) * (1 - stone) * smoothstep(0.8, 0.97, ny) * smoothstep(-1, 0, h - floorY));
    }
    return mix;
}

float2 TmSlopeTap(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, uv, 0).rg; }

void TmCurvature(float2 xa, out float2 ge, out float2 gw, out float2 gn, out float2 gs)
{
    float2 xc = xa * _StabbyFieldUV.x + _StabbyFieldUV.y, e = float2(3 * _StabbyFieldUV.y, 0);
    float d = e.x / _StabbyFieldUV.x;
    ge = TmSlopeTap(xc + e);
    gw = TmSlopeTap(xc - e);
    gn = TmSlopeTap(xc + e.yx);
    gs = TmSlopeTap(xc - e.yx);
    tmCurv = (ge.x - gw.x + gn.y - gs.y) / (2 * d);
    e *= 5;
    tmCurvL = (TmSlopeTap(xc + e).x - TmSlopeTap(xc - e).x + TmSlopeTap(xc + e.yx).y - TmSlopeTap(xc - e.yx).y) / (10 * d);
}

#endif
