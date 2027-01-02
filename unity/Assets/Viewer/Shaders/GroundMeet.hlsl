#ifndef STABBY_GROUND_MEET
#define STABBY_GROUND_MEET

float _StabbySurfaceBaked;
TEXTURE2D_ARRAY(_StabbyStoneBed);
SAMPLER(sampler_TrilinearRepeatAniso4);
float4 _StabbyStoneSlot[64];
float _StabbyStoneSize;
static float3 tmAt = 0, tmUpright = 0;
static int tmSide;
static float tmStones = 1;

float3 TmTurn(float3 v, int side) { return side == 0 ? v : side == 1 ? v.yxz : v.xzy; }
float3 TmSight() { return float3(TmTurn(normalize(_WorldSpaceCameraPos - orgO - tmAt), tmSide).xz, smoothstep(0.55, 0.92, TmTurn(tmUpright, tmSide).y)); }
uint TmAny(float4 s) { return dot((uint4)(s > 0), uint4(1, 2, 4, 8)); }

float TmStoneTop(float slice, float3 uv) { return SAMPLE_TEXTURE2D_ARRAY_LOD(_StabbyStoneBed, sampler_TrilinearRepeatAniso4, uv.xy, 2 * slice - 1, uv.z).b; }

float3 TmStoneUV(int j, float2 p, float3 sight, float fp)
{
    float4 s = _StabbyStoneSlot[j];
    float3 uv = float3(p * s.y, max(log2(fp * s.y * _StabbyStoneSize) + 0.5, 0));
    float pk = saturate(1 - uv.z) * sight.z;
    [branch] if (pk > 0) uv.xy += sight.xy * ((TmStoneTop(s.x, uv) - 1) * s.z * pk * s.y);
    return uv;
}

struct TmStoneField
{
    float2 p;
    float2x2 to, back;
    float fit;
};

TmStoneField TmStoneWarp(float2 p)
{
    float f = _StabbyCoatB[1].y / 6;
    float3 a = NtLN2(p, f, 27.1, 1), b = NtLN2(p, f, 61.7, 1);
    TmStoneField o;
    o.p = p + 2.0 / (6 * f) * float2(a.x, b.x);
    float2x2 j = float2x2(1, 0, 0, 1) + (2.0 / 6) * float2x2(a.yz, b.yz);
    float d = determinant(j), wide = 0.5 * (length(float2(j._11 + j._22, j._12 - j._21)) + length(float2(j._11 - j._22, j._12 + j._21)));
    o.to = j;
    o.back = float2x2(j._22, -j._12, -j._21, j._11) / max(d, 0.1);
    o.fit = min(1, 1 / wide) * clamp(2.5 * d - 0.25, 1e-3, 1);
    return o;
}

float2 TmStoneCell(TmStoneField w, float2 off, float q, int salt, out float r, out int2 ci)
{
    float2 s = (w.p + mul(w.to, off)) * q, cl = floor(s);
    ci = (int2)cl + OrgShift(q);
    r = 0.2 + 0.22 * OrgHash(int3(ci, salt + 2));
    float2 d = s - cl - r - (1 - 2 * r) * float2(OrgHash(int3(ci, salt)), OrgHash(int3(ci, salt + 1)));
    r *= w.fit;
    return mul(w.back, d);
}

float TmPebbles(TmStoneField w, float2 off, float freq, float amp, float dens, int salt, out float2 grad, out float ring, out float tint)
{
    float q = OrgQ(freq), r;
    int2 ci;
    float2 dv = TmStoneCell(w, off, q, salt, r, ci);
    r *= clamp(9 * dens - 8 * OrgHash(int3(ci, salt + 4)), 1e-3, 1);
    float d2 = dot(dv, dv) / (r * r), sq = sqrt(max(1 - d2, 0.02)), inside = step(d2, 1);
    grad = -amp * inside * dv / (r * sq);
    ring = saturate(1 - abs(sqrt(d2) - 1) * 6);
    tint = inside * (OrgHash(int3(ci, salt + 3)) - 0.5);
    return inside * amp * r * sq / q;
}

float2 TmPebbleSight(TmStoneField w, float2 sight, float bx, float dn, float fp)
{
    float4 B = _StabbyCoatB[1];
    float pk = B.z * OrgFade(B.y, fp) * saturate(2 - fp * OrgRefPx() * _StabbySurface.y), a, b;
    float2 so = 0, g;
    [branch] if (pk > 0 && any(sight))
        [loop] for (int k = 0; k < 2; k++)
            so = sight * pk * (max(TmPebbles(w, so, B.y, bx, dn, 21, g, a, b), TmPebbles(w, so, B.y * 2.3, bx, dn, 41, g, a, b)) - bx * 0.35 / B.y);
    return so;
}

float _StabbyPaveFade;
float4 _StabbyShapes;
TEXTURE2D(_StabbyTufts);
TEXTURE2D(_StabbyCrumbs);
static float3 tmTuft = 0, tmCrumb = 0;
static float2 tmEnds = 1;
static float tmPaved = 0, tmOpen = 1, tmStood = 0, tmBlades = 1, tmRim = 0, tmClump = 0, tmCut = 1, tmThin = 0, tmPixel = 1e3, tmStrewn = 1, tmPebble = 0, tmGlaze = 0;
static bool tmShaped = false, tmEdged = false;

float4 TmShape(Texture2D map, float2 uv, float lod) { return (255 * SAMPLE_TEXTURE2D_LOD(map, sampler_TrilinearRepeatAniso4, uv, lod) - 128) * _StabbyShapes.w; }

float TmEnd(float piece, float relief) { return lerp(1 + relief * OrgFade(OrgF(1), tmPixel), 10, piece); }

void TmShapes(float2 p, float fp)
{
    fp *= _StabbyPaveFade;
    float2 lod = log2(max(fp * ORG_FADE * OrgRefPx() * _StabbyShapes.xy * _StabbyShapes.z, 1));
    float4 tuft = TmShape(_StabbyTufts, p * _StabbyShapes.x, lod.x);
    tmTuft = tuft.xyz;
    tmClump = tuft.w;
    tmCrumb = TmShape(_StabbyCrumbs, (p + float2(0.13, 0.08) * tmClump) * _StabbyShapes.y, lod.y).xyz;
    tmEnds = float2(TmEnd(OrgFade(OrgF(2), fp), 0), TmEnd(0, 1));
    tmShaped = true;
}

float4 TmLeast(float4 s) { return saturate((s - 0.08) / 0.84); }
bool TmBetween(float4 s) { return any(s > 0.08 && s < 0.92); }
float TmPiece(float4 stone, float fp) { return OrgFade(0.4 / max(stone.z, 1e-3), fp); }
float2 TmMeet(float s, float2 lead, float2 cut)
{
    return 1 / (1 + exp2(cut * (log2((1 - s) / s) - lead)));
}
float TmTufts() { return 3 * tmTuft.x + tmCrumb.x; }
float TmCrust(float field) { return saturate(3 * field - 1); }
float TmPaved(float road, float ring) { return max(road, smoothstep(0.7, 0.95, ring)); }

float TmSown(float plants, float m) { return min(TmLeast(plants).x, tmOpen * (1 - TmLeast(m).x)); }

float2 TmStand(float plants, float m)
{
    float bare = 1 - TmCrust(abs(tmGlaze));
    tmThin = TmSown(plants, m);
    return lerp(min(plants, tmOpen) * bare, TmMeet(tmThin * bare, TmTufts() - float2(0, 3 * _StabbyGrassFar.z), tmEnds), tmBlades);
}

float TmLaid(float share, float lift, float cut)
{
    share = TmLeast(share).x;
    return lerp(share, TmMeet(share, -tmRim - lift, cut).x, tmBlades);
}

float TmSkin(float field) { return TmLaid(TmCrust(field), 0, TmEnd(0, 1)); }

float TmStone(float body, float size) { return 6.7 * (body * (0.35 + 0.65 * size) - 0.5); }

float4 TmGrains(float4 b, int4 id, float2 p, float fp, bool seen)
{
    b = TmLeast(b);
    b /= max(dot(b, 1), 1e-6);
    [branch] if (!tmShaped || !(seen || tmEdged)) return b;
    float4 h = 0;
    float3 g = 0.7 * tmCrumb;
    float piece = 0, relief = 0;
    [loop] for (uint left = TmAny(b); left > 0; left &= left - 1)
    {
        int t = firstbitlow(left);
        float4 s = _StabbyStoneSlot[id[t]];
        float whole = s.x * _StabbySurfaceBaked > 0 ? TmPiece(s, fp) : 0;
        relief += b[t] * _StabbyGroundP[id[t]].y;
        [branch] if (whole > 0)
        {
            float3 uv = TmStoneUV(id[t], p, TmSight(), fp);
            float body = saturate(8 * TmStoneTop(s.x, uv) - 0.8), size = saturate(2.4 * TmStoneTop(s.x, float3(uv.xy, max(uv.z, 3))));
            h = int4(0, 1, 2, 3) == t ? whole * TmStone(body, size) : h;
            g *= 1 - whole * body;
            piece = max(piece, whole * body * saturate(12 * b[t]));
        }
    }
    g += 0.25 * tmTuft;
    h += g.x * sin(2.0 * id) + g.y * sin(0.9 * id) + g.z * sin(4.7 * id);
    float4 q = log2(max(b, 1e-6)) + h;
    tmCut = TmEnd(piece, relief);
    q = exp2(tmCut * (q - max(max(q.x, q.y), max(q.z, q.w)))) * (b > 0);
    q /= max(dot(q, 1), 1e-6);
    tmRim = dot(q, h);
    return lerp(b, q, tmBlades);
}

#endif
