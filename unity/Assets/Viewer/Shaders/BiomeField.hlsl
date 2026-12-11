#ifndef STABBY_BIOME_FIELD
#define STABBY_BIOME_FIELD

#include "Assets/Viewer/Shaders/Organic.hlsl"

TEXTURE2D(_StabbyBiome);
SAMPLER(sampler_StabbyBiome);
TEXTURE2D(_StabbyForest);
SAMPLER(sampler_StabbyForest);
float4 _StabbyBiomeColors[32], _StabbyCoatUV;
float4 _StabbyGroundC[64], _StabbyGroundP[64], _StabbyGroundR[64], _StabbyGroundF[64];

float TmBorderLattice(int x, int z, uint salt)
{
    uint h = ((uint)x * 0x8da6b343u) ^ ((uint)z * 0xd8163841u) ^ salt;
    h ^= h >> 16; h *= 0x7feb352du;
    h ^= h >> 15; h *= 0x846ca68bu;
    h ^= h >> 16;
    return (h >> 8) * (2.0 / 16777216.0) - 1;
}

float TmBorderValue(float2 p, uint salt)
{
    float2 f = floor(p), t = p - f;
    int2 i = (int2)f;
    t = t * t * (3 - 2 * t);
    float lo = lerp(TmBorderLattice(i.x, i.y, salt), TmBorderLattice(i.x + 1, i.y, salt), t.x);
    float hi = lerp(TmBorderLattice(i.x, i.y + 1, salt), TmBorderLattice(i.x + 1, i.y + 1, salt), t.x);
    return lerp(lo, hi, t.y);
}

float2 TmBorderUV(float2 xz, float scale, float offset)
{
    float2 p = xz * (scale / max(2 * offset, 1e-9)) * (1.0 / 2.5);
    return xz * scale + offset + 2 * offset * 0.3 * float2(TmBorderValue(p, 0x2f6bu), TmBorderValue(p, 0x9c41u));
}

float2 TmBiomeUV(float2 xz, float4 fieldUV) { return TmBorderUV(xz, fieldUV.z, fieldUV.w); }

float4 TmBorderWeights(float2 f, float4 k)
{
    float4 w = float4((1 - f.x) * (1 - f.y), f.x * (1 - f.y), (1 - f.x) * f.y, f.x * f.y);
    float4 c = float4(dot(w, (float4)(k == k.x)), dot(w, (float4)(k == k.y)), dot(w, (float4)(k == k.z)), dot(w, (float4)(k == k.w)));
    w *= c * c;
    return w / dot(w, 1);
}

int2 TmFieldCell(float2 uv, out float2 f, out int2 hi)
{
    uint nx, ny;
    _StabbyBiome.GetDimensions(nx, ny);
    float2 p = uv * float2(nx, ny) - 0.5, b = floor(p);
    f = p - b;
    hi = int2(nx, ny) - 1;
    return (int2)b;
}

float4 TmFieldTexels(float2 uv, out float2 f, out int4 xs, out int4 zs)
{
    int2 hi, b = TmFieldCell(uv, f, hi);
    xs = clamp(int4(b.x, b.x + 1, b.x, b.x + 1), 0, hi.x);
    zs = clamp(int4(b.y, b.y, b.y + 1, b.y + 1), 0, hi.y);
    return float4(LOAD_TEXTURE2D(_StabbyBiome, int2(xs.x, zs.x)).r, LOAD_TEXTURE2D(_StabbyBiome, int2(xs.y, zs.y)).r,
        LOAD_TEXTURE2D(_StabbyBiome, int2(xs.z, zs.z)).r, LOAD_TEXTURE2D(_StabbyBiome, int2(xs.w, zs.w)).r);
}

float2 TmCoatUV(float2 xz) { return TmBorderUV(xz, _StabbyCoatUV.x, _StabbyCoatUV.y); }

struct TmGroundOut { float3 c; float a; float4 k; int i; float rep; float h; float2 far; float3 mix; };

void TmGroundAt(float2 wa, float fp, float3 rk, out TmGroundOut r)
{
    r.c = 0;
    r.a = 0;
    r.k = 0;
    r.i = 0;
    r.rep = 0;
    r.h = 0;
    r.far = 0;
    r.mix = 0;
    uint nx, ny, nm;
    _StabbyForest.GetDimensions(0, nx, ny, nm);
    float lod = clamp(floor(log2(max(fp * _StabbyCoatUV.x * nx, 1))), 0, nm - 1);
    int sh = (int)lod;
    int2 hi = max(int2(nx, ny) >> sh, 1) - 1;
    float f5 = OrgF(-5), f4 = OrgF(-4), f1 = OrgF(-1), w4 = OrgFade(f4, fp), w1 = OrgFade(f1, fp);
    float na = OrgLN2(wa, f5, 83.3, 1).x, nb = OrgLN2(wa, f5, 87.9, 1).x;
    float3 n4 = OrgLN2(wa, f4, 89.1, w4);
    float nd = 0.45 * w4 * n4.x + 0.3 * w1 * OrgLN2(wa, f1, 91.7, w1).x;
    float2 p = TmCoatUV(wa) * (hi + 1) - 0.5 + 0.55 * float2(na + 0.6 * w4 * n4.x, nb - 0.6 * w4 * n4.x), b = floor(p), f = p - b;
    int2 i0 = (int2)b;
    int4 xs = clamp(int4(i0.x, i0.x + 1, i0.x, i0.x + 1), 0, hi.x), zs = clamp(int4(i0.y, i0.y, i0.y + 1, i0.y + 1), 0, hi.y);
    float4 s = round(255 * float4(LOAD_TEXTURE2D_LOD(_StabbyForest, int2(xs.x, zs.x), sh).a, LOAD_TEXTURE2D_LOD(_StabbyForest, int2(xs.y, zs.y), sh).a,
        LOAD_TEXTURE2D_LOD(_StabbyForest, int2(xs.z, zs.z), sh).a, LOAD_TEXTURE2D_LOD(_StabbyForest, int2(xs.w, zs.w), sh).a));
    [branch] if (min(min(s.x, s.y), min(s.z, s.w)) > 254.5) return;
    float4 w = TmBorderWeights(f, s);
    int4 id = (int4)s;
    float4 nz = float4(na, nb, -0.7 * (na + nb), 0.7 * (na - nb)) + nd;
    float4 sc;
    [unroll] for (int t = 0; t < 4; t++) sc[t] = w[t] + 0.45 * nz[id[t] & 3] + (id[t] < 255 ? _StabbyGroundR[min(id[t], 63)].y : 0);
    float e = 0.14 + saturate(0.15 * fp * _StabbyCoatUV.x * nx), smax = max(max(sc.x, sc.y), max(sc.z, sc.w));
    float4 bw = saturate((sc - smax) / e + 1);
    bw /= dot(bw, 1);
    float best = 0;
    [unroll] for (int u = 0; u < 4; u++)
    {
        [branch] if (id[u] < 255 && bw[u] > 0)
        {
            int j = min(id[u], 63);
            float4 C = _StabbyGroundC[j], R = _StabbyGroundR[j];
            r.c += bw[u] * lerp(C.rgb, rk, R.x);
            r.a += bw[u];
            r.k += bw[u] * (float4)(float4(0, 1, 2, 3) == C.a);
            r.rep += bw[u] * R.z;
            r.far += bw[u] * _StabbyGroundF[j].xy;
            r.i = bw[u] > best ? j : r.i;
            best = max(best, bw[u]);
        }
        r.mix += (id[u] < 255 ? w[u] : 0) * _StabbyGroundC[min(id[u], 63)].rgb;
    }
    r.mix /= max(dot(w, (float4)(id < 255)), 1e-3);
    r.h = na + nd;
}

void TmGroundTone(float2 wa, float fp, float3 rk, out float3 c, out float a, out float4 k)
{
    c = 0;
    a = 0;
    k = 0;
    uint nx, ny, nm;
    _StabbyForest.GetDimensions(0, nx, ny, nm);
    int sh = (int)clamp(floor(log2(max(fp * _StabbyCoatUV.x * nx, 1))), 0, nm - 1);
    int2 hi = max(int2(nx, ny) >> sh, 1) - 1;
    float2 p = TmCoatUV(wa) * (hi + 1) - 0.5, b = floor(p), f = p - b;
    int2 i0 = (int2)b;
    int4 xs = clamp(int4(i0.x, i0.x + 1, i0.x, i0.x + 1), 0, hi.x), zs = clamp(int4(i0.y, i0.y, i0.y + 1, i0.y + 1), 0, hi.y);
    float4 s = round(255 * float4(LOAD_TEXTURE2D_LOD(_StabbyForest, int2(xs.x, zs.x), sh).a, LOAD_TEXTURE2D_LOD(_StabbyForest, int2(xs.y, zs.y), sh).a,
        LOAD_TEXTURE2D_LOD(_StabbyForest, int2(xs.z, zs.z), sh).a, LOAD_TEXTURE2D_LOD(_StabbyForest, int2(xs.w, zs.w), sh).a));
    float4 w = TmBorderWeights(f, s);
    int4 id = min((int4)s, 63);
    [unroll] for (int u = 0; u < 4; u++)
    {
        float wu = s[u] < 254.5 ? w[u] : 0;
        float4 C = _StabbyGroundC[id[u]];
        c += wu * lerp(C.rgb, rk, _StabbyGroundR[id[u]].x);
        a += wu;
        k += wu * (float4)(float4(0, 1, 2, 3) == C.a);
    }
}

float3 TmBiomeRgb(float2 uv)
{
    float2 f;
    int4 xs, zs;
    float4 s = TmFieldTexels(uv, f, xs, zs), w = TmBorderWeights(f, s);
    int4 k = (int4)round(s) & 31;
    return w.x * _StabbyBiomeColors[k.x].rgb + w.y * _StabbyBiomeColors[k.y].rgb + w.z * _StabbyBiomeColors[k.z].rgb + w.w * _StabbyBiomeColors[k.w].rgb;
}

#endif
