#ifndef STABBY_GROUND_MEET
#define STABBY_GROUND_MEET

float _StabbySurfaceBaked;
TEXTURE2D_ARRAY(_StabbyStoneBed);
SAMPLER(sampler_StabbyStoneBed);
float4 _StabbyStoneSlot[64];
float _StabbyStoneSize;
static float3 tmSight = 0;
static float tmStones = 1;

float3 TmStoneUV(int j, float2 p, float3 sight, float fp)
{
    float4 s = _StabbyStoneSlot[j];
    float3 uv = float3(p * s.y, max(log2(fp * s.y * _StabbyStoneSize) + 0.5, 0));
#if !defined(STABBY_NO_STONE_BED)
    float pk = saturate(1 - uv.z) * sight.z;
    [branch] if (pk > 0) uv.xy += sight.xy * ((SAMPLE_TEXTURE2D_ARRAY_LOD(_StabbyStoneBed, sampler_StabbyStoneBed, uv.xy, 2 * s.x - 1, uv.z).b - 1) * s.z * pk * s.y);
#endif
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
    float d2 = dot(dv, dv) / (r * r), sq = sqrt(max(1 - d2, 0.02));
    float keep = step(OrgHash(int3(ci, salt + 4)), dens), inside = step(d2, 1) * keep;
    grad = -amp * inside * dv / (r * sq);
    ring = keep * saturate(1 - abs(sqrt(d2) - 1) * 6);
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

static float tmShape = 0, tmLost = 0, tmPaved = 0, tmInset = 0, tmLaying = 0;

float TmStoneHeight(int j, float2 p, float fp)
{
#if defined(STABBY_NO_STONE_BED)
    return 0.3;
#else
    float3 uv = TmStoneUV(j, p, tmSight, fp);
    return SAMPLE_TEXTURE2D_ARRAY_LOD(_StabbyStoneBed, sampler_StabbyStoneBed, uv.xy, 2 * _StabbyStoneSlot[j].x - 1, uv.z).b;
#endif
}

float TmOdds(float s) { return log2(max(s, 1e-6) / max(1 - s, 1e-6)); }

float TmMeet(float lead, float lost) { return 1 / (1 + exp2(-lead / (0.1 + 0.9 * lost))); }

float TmShape(int j, float2 p, float fp, out float lost)
{
    float3 f = OrgF(((uint)_StabbyGroundC[j].a & 3) - 1 < 2 ? 1 : -2) * float3(1, 2.7, 7.29), w = float3(OrgFade(f.x, fp), OrgFade(f.y, fp), OrgFade(f.z, fp));
    float r = 0;
    lost = 1 - dot(w, 1) / 3;
    [branch] if (_StabbyStoneSlot[j].x * _StabbySurfaceBaked > 0) return 6 * (TmStoneHeight(j, p, fp) - 0.3);
    [loop] for (int k = 0; k < 3; k++) r += w[k] * NtLN2(p, f[k], 19.31 * j + 7.7 * k, w[k]).x;
    return 4.5 * r;
}

float4 TmMeetTaps(float4 share, int4 id, float2 p, float fp, out float lead)
{
    float2 best = -20;
    float4 top = -20;
    bool4 left = share > 0;
    float lost = 0;
    [loop] for (int u = 0; u < 4 && any(left); u++)
    {
        int j = left.x ? id.x : left.y ? id.y : left.z ? id.z : id.w;
        bool4 same = left && id == j;
        float s = dot(share, same), gone, h = log2(s) + TmShape(j, p, fp, gone);
        lost += s * gone;
        top = same ? h : top;
        share = same ? share / s : share;
        best = max(best, ((uint)_StabbyGroundC[j].a & 3) == 0 ? float2(h, -20) : float2(-20, h));
        left = left && !same;
    }
    lead = clamp(best.x - best.y, -20, 20);
    share *= exp2((top - max(best.x, best.y)) / (0.1 + 0.9 * lost));
    return share / max(dot(share, 1), 1e-6);
}

float TmLaid(float share, float lift) { return share > 0 && share < 1 ? TmMeet(TmOdds(share) - tmShape - lift, tmLost) : saturate(share); }

float TmStand(float lead, float open, float inset) { return TmMeet(min(lead, TmOdds(open) + tmShape) - inset, tmLost); }

#endif
