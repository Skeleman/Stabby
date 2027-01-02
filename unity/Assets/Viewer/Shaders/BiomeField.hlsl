#ifndef STABBY_BIOME_FIELD
#define STABBY_BIOME_FIELD

#include "Assets/Viewer/Shaders/NoiseTex.hlsl"
#include "Assets/Viewer/Shaders/TileField.hlsl"

TEXTURE2D(_StabbyBiomeTable);
TEXTURE2D(_StabbyBiomeAtlas);
float4 _StabbyBiomeUV;
TEXTURE2D(_StabbyStrataOff);
TEXTURE2D(_StabbyWaterTable);
TEXTURE2D(_StabbyWaterAtlas);
SAMPLER(sampler_StabbyWaterAtlas);
float4 _StabbyWaterUV;
TEXTURE2D(_StabbyGroundTable);
TEXTURE2D(_StabbyGroundAtlas);
float4 _StabbyGroundLv[5];
TEXTURE2D(_StabbyCanopyTable);
TEXTURE2D(_StabbyCanopyAtlas);
SAMPLER(sampler_StabbyCanopyAtlas);
float4 _StabbyCanopyUV;
float4 _StabbyBiomeColors[32], _StabbyTones[128], _StabbyCoatUV;
float4 _StabbyGroundC[64], _StabbyGroundP[64], _StabbyGroundR[64], _StabbyGroundF[64], _StabbyShoreKinds;
float4 _StabbyCoatA[4], _StabbyCoatB[4], _StabbyCoatRough, _StabbyCoverHold, _StabbyGrassFar;
float4 _StabbyRoadA[5], _StabbyRoadB[5], _StabbyRoadC[5], _StabbyRoadD[5], _StabbyRoadStone[5];
#include "Assets/Viewer/Shaders/GroundMeet.hlsl"

static const float3 TmSoilRgb = float3(0.16, 0.11, 0.07);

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

float TmStrataOff(float2 uv)
{
    float2 size;
    _StabbyStrataOff.GetDimensions(size.x, size.y);
    float2 p = uv * size - 0.5, f = frac(p);
    float4 g = GATHER_TEXTURE2D(_StabbyStrataOff, sampler_LinearClamp, (p - f + 1) / size);
    return lerp(lerp(g.w, g.z, f.x), lerp(g.x, g.y, f.x), f.y);
}

float4 TmBiomeCodes(float2 c)
{
    c = clamp(c, 0, _StabbyBiomeUV.x - 1);
    return TmTileCorners(_StabbyBiomeTable, _StabbyBiomeAtlas, c, 0, float4(0, 0, _StabbyBiomeUV.zw), _StabbyBiomeUV.y);
}

float TmBiomeSlot(float2 c) { return (uint)TmBiomeCodes(c).x & 31; }

float2 TmWaterLevel(float2 xz)
{
    float k;
    float2 uv = TmTileUV(_StabbyWaterTable, xz, _StabbyWaterUV, k);
    if (k < 0.5) return float2(0, -k);
    return SAMPLE_TEXTURE2D_LOD(_StabbyWaterAtlas, sampler_StabbyWaterAtlas, uv, 0).rg;
}

float TmWash(float hw, float level) { return hw / lerp(0.25, 1, saturate(1 - 0.5 * level)); }

float4 TmBorderWeights(float2 f, float4 k)
{
    float4 w = float4((1 - f.x) * (1 - f.y), f.x * (1 - f.y), (1 - f.x) * f.y, f.x * f.y);
    float4 c = float4(dot(w, (float4)(k == k.x)), dot(w, (float4)(k == k.y)), dot(w, (float4)(k == k.z)), dot(w, (float4)(k == k.w)));
    w *= c * c;
    return w / dot(w, 1);
}

float4 TmFieldTexels(float2 uv, out float2 f)
{
    float2 p = max(uv * _StabbyBiomeUV.x - 0.5, 0), b = floor(p);
    f = p - b;
    return TmBiomeCodes(b);
}

float2 TmCoatUV(float2 xz) { return TmBorderUV(xz, _StabbyCoatUV.x, _StabbyCoatUV.y); }

float4 TmCanopy(float2 cu)
{
    float k;
    float2 uv = TmTileUV(_StabbyCanopyTable, cu - _StabbyCoatUV.y, _StabbyCanopyUV, k);
    uint c = (uint)max(-k, 0);
    if (k < 0.5) return float4(c & 255, c >> 8 & 255, c >> 16, 0) / 255;
    return SAMPLE_TEXTURE2D_LOD(_StabbyCanopyAtlas, sampler_StabbyCanopyAtlas, uv, 0);
}

struct TmGroundSite { int4 id; float4 w; float4 cu; float4 k; float4 tint; float a; float held; float rep; float lit; float h; bool mixed; };

struct TmGroundOut { float3 c; float a; float4 k; int i; float2 far; float lit; float leaf; float soil; float edge; float4 grain; float3 feel; float own; float hold; float held; };

float TmCover(float d, float e) { return saturate(d / e + 0.5); }

uint4 TmGroundCode(float code)
{
    uint cc = (uint)code;
    return uint4(cc & 3, (cc >> 2) & 3, (cc >> 4) & 1, cc >> 5);
}

uint4 TmGroundCorners(float2 c, int sh)
{
    return (uint4)TmTileCorners(_StabbyGroundTable, _StabbyGroundAtlas, c, sh * _StabbyGroundLv[4].w, _StabbyGroundLv[sh], _StabbyGroundLv[4].xy);
}

float4 TmGroundTaps(float2 p, int sh, int2 hi, out float2 f, out bool2 near)
{
    float2 b = floor(p);
    f = p - b;
    uint4 v = TmGroundCorners(clamp(b, 0, hi), sh), k = v & 63;
    near = bool2(any(v & 64), any(v & 128));
    return k == 63 ? 255 : (float4)k;
}

float4 TmBilinear(float2 f) { return float4((1 - f.x) * (1 - f.y), f.x * (1 - f.y), (1 - f.x) * f.y, f.x * f.y); }

float TmGroundWarp(float4 s, float2 f)
{
    float4 k;
    [unroll] for (int t = 0; t < 4; t++) k[t] = s[t] < 254.5 ? (float)((uint)_StabbyGroundF[min((int)s[t], 63)].w >> 2 & 15) : 0;
    return dot(TmBilinear(f), k) / 15.0;
}

void TmShoreMix(float2 p, float2 f, int sh, int2 hi, float hw, float4 nz, float4 s, inout int4 id, inout float4 bw)
{
    float4 kinds = _StabbyShoreKinds, fam = float4(any(kinds == s.x), any(kinds == s.y), any(kinds == s.z), any(kinds == s.w)) * (s < 254.5);
    float own = dot(bw, fam);
    [branch] if (own <= 0 && hw > 0.4) return;
    float sum = 0;
    float4 share = 0;
    float2 b = round(p - f);
    float reach = max(3.0 / (1 << sh), 1);
    [loop] for (int c = 0; c < 9; c++)
    {
        float2 q = b + 2 * int2(c % 3, c / 3) - 2;
        float4 dx = (q.x + float4(0, 1, 0, 1) - p.x) / reach, dz = (q.y + float4(0, 0, 1, 1) - p.y) / reach;
        float4 t = saturate(1 - dx * dx - dz * dz), k = TmGroundCorners(clamp(q, 0, hi), sh) & 63;
        sum += dot(t, 1);
        share += float4(dot(t, k == kinds.x), dot(t, k == kinds.y), dot(t, k == kinds.z), dot(t, k == kinds.w));
    }
    float meet = smoothstep(0, 0.25, dot(share, 1) / sum), dry = lerp(1, smoothstep(-0.1, 0.3, hw + 0.1 * nz.x), meet);
    [branch] if (meet <= 0) return;
    share = 3.5 * reach * (log2(max(share, 1e-6)) + 1.5 * nz);
    share = exp2(share - max(max(share.x, share.y), max(share.z, share.w)));
    share /= dot(share, 1);
    own += dot(bw, 1 - fam) * (1 - dry);
    int4 was = id;
    float4 more = bw * (1 - fam) * dry;
    float cut = 0.02;
    id = min((int4)kinds, 63);
    bw = share * own;
    [loop] for (int t = 0; t < 4; t++)
    {
        float4 same = was == was[t];
        float x = dot(more, same);
        more *= 1 - same;
        float low = min(min(bw.x, bw.y), min(bw.z, bw.w));
        int m = bw.x == low ? 0 : bw.y == low ? 1 : bw.z == low ? 2 : 3;
        bool4 at = x > low && int4(0, 1, 2, 3) == m;
        cut = max(cut, min(low, x));
        bw = at ? x : bw;
        id = at ? was[t] : id;
    }
    share = max(bw - cut, 0);
    bw = share / max(dot(share, 1), 1e-6);
}

float4 TmOnce(float4 b, int4 id)
{
    return float4(dot(b, id == id.x), dot(b, id == id.y), dot(b, id == id.z), dot(b, id == id.w)) * float4(1, id.y != id.x, all(id.z != id.xy), all(id.w != id.xyz));
}

void TmGroundAt(float2 wa, float2 uv, float hw, float fp, bool flat, out TmGroundSite r)
{
    r = (TmGroundSite)0;
    float cells = _StabbyCoatUV.z;
    int sh = (int)clamp(floor(log2(max(fp * _StabbyCoatUV.x * cells, 1))), 0, _StabbyGroundLv[4].z);
    int2 hi = max((int)cells >> sh, 1) - 1;
    float2 rp = wa - orgO.xz;
    float f5 = OrgF(-5), f4 = OrgF(-4), f1 = OrgF(-1), w4 = OrgFade(f4, fp), w1 = OrgFade(f1, fp);
    float na = NtLN2(rp, f5, 83.3, 1).x, nb = NtLN2(rp, f5, 87.9, 1).x, f6 = OrgF(-6);
    float3 n4 = NtLN2(rp, f4, 89.1, w4);
    float nd = 0.45 * w4 * n4.x + 0.3 * w1 * NtLN2(rp, f1, 91.7, w1).x;
    float2 cu = _StabbyCoatUV.x * (hi + 1), p = uv * (hi + 1) - 0.5 + 0.55 * float2(na + 0.6 * w4 * n4.x, nb - 0.6 * w4 * n4.x), f, fq;
    bool2 near, wq;
    float4 s = TmGroundTaps(p, sh, hi, f, near);
    float roam = smoothstep(2.5, 5.5, hw);
    [branch] if (near.x && !flat && roam > 0)
    {
        float cd = 40 * cu.x;
        float wn = TmGroundWarp(s, f);
        [unroll] for (int o = 0; o < 4; o++)
        {
            float4 so = TmGroundTaps(p + cd * float2(o & 1 ? -1 : 1, o & 2 ? -1 : 1), sh, hi, fq, wq);
            wn = max(wn, TmGroundWarp(so, fq));
        }
        [branch] if (wn > 0)
        {
            float2 sw = 0.3 / f6 * NtLN2(rp, f6, 61.7, 1).yz + 0.3 / f5 * OrgFade(f5, fp) * NtLN2(rp, f5, 63.9, 1).yz + 0.3 / f4 * w4 * NtLN2(rp, f4, 67.1, 1).yz;
            p += roam * wn * sw * cu;
            s = TmGroundTaps(p, sh, hi, f, near);
        }
    }
    [branch] if (min(min(s.x, s.y), min(s.z, s.w)) > 254.5) return;
    int4 id = min((int4)s, 63);
    float4 bw = TmBorderWeights(f, s) * (s < 254.5);
    bw /= max(dot(bw, 1), 1e-6);
    [branch] if (near.y) TmShoreMix(p, f, sh, hi, hw, float4(na, nb, -0.7 * (na + nb), 0.7 * (na - nb)) + nd, s, id, bw);
    bw = TmOnce(bw, id);
    r.id = id;
    r.w = bw;
    r.h = na + nd;
    r.mixed = max(max(bw.x, bw.y), max(bw.z, bw.w)) < 0.92;
    float cs = 0;
    [loop] for (int t = 0; t < 4; t++)
    {
        float b = bw[t];
        [branch] if (b > 0)
        {
            float4 C = _StabbyGroundC[id[t]], F = _StabbyGroundF[id[t]];
            uint4 g = TmGroundCode(C.a);
            uint eg = (uint)F.w & 3;
            float cu = saturate(F.z + (flat ? 0 : eg == 1 ? 0.455 : eg == 2 ? 0.91 : 0) * nd);
            r.cu = int4(0, 1, 2, 3) == t ? cu : r.cu;
            r.k += b * (float4)(uint4(0, 1, 2, 3) == g.x);
            [branch] if (g.z == 0 || g.x == 0)
            {
                float a = g.x != 0 && g.w > 0 ? b : b * cu;
                r.a += a;
                r.held += F.z >= 1 ? b : a;
                r.rep += b * _StabbyGroundR[id[t]].z;
                r.lit += g.y == 2 && F.z < 1 ? b * cu : 0;
                r.tint += g.x == 0 && g.z == 0 ? b * cu * float4(C.rgb, 1) : 0;
                cs += b;
            }
        }
    }
    r.rep /= max(cs, 1e-3);
    r.tint /= max(r.k.x, 1e-3);
}

void TmGroundLook(TmGroundSite s, float2 stand, float3 rk, float2 p, float fp, out TmGroundOut r)
{
    r = (TmGroundOut)0;
    uint4 cc = uint4(_StabbyGroundC[s.id.x].a, _StabbyGroundC[s.id.y].a, _StabbyGroundC[s.id.z].a, _StabbyGroundC[s.id.w].a);
    bool4 plant = (cc & 3) == 0;
    int4 low = plant ? (int4)max(cc >> 5, 1) + 63 : s.id;
    float4 a = s.w * plant, b = TmOnce(s.w * (plant ? 0.15 : 1), low);
    float own = 1 - dot(a, (cc & 16) != 0);
    a *= stand.y / max(dot(a, 1), 1e-6);
    b = (1 - stand.y) * TmGrains(b / max(dot(b, 1), 1e-9), low & 63, p, fp);
    tmRim = lerp(tmRim, TmTufts(), s.k.x);
    float best = 0, cs = 0;
    [loop] for (int t = 0; t < 8; t++)
    {
        float v = t < 4 ? a[t & 3] : b[t & 3];
        [branch] if (v > 0)
        {
            int code = t < 4 ? s.id[t & 3] : low[t & 3], j = code & 63;
            float4 C = _StabbyGroundC[j];
            uint4 g = TmGroundCode(C.a);
            r.k += v * (float4)(uint4(0, 1, 2, 3) == g.x);
            [branch] if (g.z == 0 || code > 63)
            {
                float4 R = _StabbyGroundR[j], F = _StabbyGroundF[j], P = _StabbyGroundP[j];
                float cu = code > 63 ? v : v * s.cu[t & 3], ub = g.x != 0 && g.w > 0 ? v - cu : 0, ov = g.y == 2 && F.z < 1 ? cu + ub : 0;
                r.c += cu * lerp(C.rgb, rk, R.x) + ub * _StabbyGroundC[max((int)g.w - 1, 0)].rgb;
                r.a += cu + ub;
                r.grain += v * (float4)(g.x == 1 && float4(0, 1, 2, 3) == P.x);
                r.feel += v * P.yzw;
                r.own += v * ((uint)F.w >> 6 & 15) / 15.0;
                r.far += v * F.xy;
                r.hold += v * (s.rep - R.z);
                r.held += F.z >= 1 ? v : cu + ub;
                r.i = v > best ? j : r.i;
                best = max(best, v);
                r.lit += ov;
                r.leaf += ov * R.y;
                r.soil += ov * R.y * dot(_StabbyGroundC[max((int)g.w - 1, 0)].rgb, Luma) / max(dot(C.rgb, Luma), 1e-3);
                cs += v;
            }
        }
    }
    r.grain /= max(dot(r.grain, 1), 1e-9);
    r.feel = cs > 1e-3 ? r.feel / cs : 1;
    r.own /= max(cs, 1e-3);
    r.edge = saturate(4 * best - 2);
    r.soil /= max(r.leaf, 1e-6);
    r.leaf /= max(r.lit, 1e-3);
    r.c *= own;
    r.a *= own;
    r.lit *= own;
    r.held *= own;
}

void TmGroundTone(float2 wa, float fp, float3 rk, out float3 c, out float a, out float4 k, out float lit)
{
    c = 0;
    a = 0;
    k = 0;
    lit = 0;
    int sh = (int)clamp(floor(log2(max(fp * _StabbyCoatUV.x * _StabbyCoatUV.z, 1))), 0, _StabbyGroundLv[4].z);
    int2 hi = max((int)_StabbyCoatUV.z >> sh, 1) - 1;
    float2 f;
    bool2 near;
    float4 s = TmGroundTaps(TmCoatUV(wa) * (hi + 1) - 0.5, sh, hi, f, near), w = TmBorderWeights(f, s);
    int4 id = min((int4)s, 63);
    [unroll] for (int u = 0; u < 4; u++)
    {
        float wu = s[u] < 254.5 ? w[u] : 0;
        float4 C = _StabbyGroundC[id[u]];
        uint4 g = TmGroundCode(C.a);
        float wc = g.z == 0 ? wu * _StabbyGroundF[id[u]].z : 0, ub = g.z == 0 && g.w > 0 ? wu - wc : 0;
        c += wc * lerp(C.rgb, rk, _StabbyGroundR[id[u]].x) + ub * _StabbyGroundC[max((int)g.w - 1, 0)].rgb;
        a += wc + ub;
        lit += g.y == 2 && _StabbyGroundF[id[u]].z < 1 ? wc + ub : 0;
        k += wu * (float4)(uint4(0, 1, 2, 3) == g.x);
    }
}

float3 TmBiomeRgb(float2 uv)
{
    float2 f;
    uint4 k = (uint4)TmFieldTexels(uv, f) & 31;
    float4 w = TmBorderWeights(f, k);
    return w.x * _StabbyBiomeColors[k.x].rgb + w.y * _StabbyBiomeColors[k.y].rgb + w.z * _StabbyBiomeColors[k.z].rgb + w.w * _StabbyBiomeColors[k.w].rgb;
}

float TmSeaDim(float h) { return 1 - saturate(-h * 0.5) * lerp(0.38, 0.55, saturate(-h / 30)); }

float3 TmPlainGround(float2 uv, float h) { return ToLinear(h <= 0 ? _StabbyBiomeColors[0].rgb : TmBiomeRgb(uv)); }

float4 TmCoats(float4 k)
{
    k.y += 1 - saturate(dot(k, 1));
    return k / max(dot(k, 1), 1e-6);
}

float TmTreadWorn(float grass, float litter)
{
    return saturate(1.5 * (grass + litter));
}

float3 TmRoadTone(float4 ra, float4 rb, float4 rc, float pat, float3 under, float3 coat, float worn, float2 d, float rut, float cw, float3 st)
{
    float3 ground = lerp(under, lerp(coat, ra.rgb, worn), max(worn, 0.55)) * (0.86 + 0.035 * d.y), a = ground;
    [flatten] if (pat >= 0.5)
    {
        ground = ra.rgb * (0.9 + 0.12 * ra.w * d.x + 0.06 * d.y);
        ground = lerp(ground, rb.rgb, 0.35 * ra.w * smoothstep(0.15, 0.75, d.x));
        a = lerp(ground, rb.rgb * (0.92 + 0.08 * d.y), rut) * (1 + 0.12 * cw);
    }
    float3 stone = rc.rgb * (0.84 + 0.28 * st.x + 0.06 * d.y);
    float3 joint = lerp(stone * 0.72, ground * 0.8, 0.5);
    return lerp(a, lerp(joint, stone, smoothstep(0.05, 0.5, st.y)), st.z);
}

float3 TmRoadGround(float2 road, float3 under, float3 coat, float worn)
{
    int pi = (int)clamp(road.x, 0, 4);
    float4 rc = _StabbyRoadC[pi];
    float pat = _StabbyRoadD[pi].x;
    float3 a = TmRoadTone(_StabbyRoadA[pi], _StabbyRoadB[pi], rc, pat, under, coat, worn, 0, 0, 0, float3(_StabbyRoadStone[pi].x > 0 ? float2(0.57, 1) : float2(0.5, 0.35), pat > 1.5 ? rc.w : 0));
    return lerp(under, a, road.y);
}

#endif
