#ifndef STABBY_GROUND_MEET
#define STABBY_GROUND_MEET

float _StabbySurfaceBaked;
TEXTURE2D_ARRAY(_StabbyStoneBed);
SAMPLER(sampler_StabbyStoneBed);
float4 _StabbyStoneSlot[64];
float _StabbyStoneSize;
static float4 tmSight = 0;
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

float TmBlades(float2 p, float fp)
{
    float q = OrgQ(50), best = 0;
    p = TmStoneWarp(p).p;
    [unroll] for (int k = 0; k < 3; k++)
    {
        int2 i = OrgShift(q).yx;
        float2x2 r;
        float2 s = p.yx * q;
        if (k > 0) s = OrgRotPos2(p, q, 0, k, i, r);
        if (k == 1)
        {
            s.x = -s.x;
            i.x = -i.x;
        }
        float row = floor(s.y);
        int ri = (int)row + i.y;
        float u = (s.x + (i.x & 7)) / 8 + OrgHash(int3(ri, 7, k)), j = floor(u);
        uint m = (uint)ri * 0x8da6b343u ^ (uint)((int)j + (i.x >> 3)) * 0xd8163841u;
        float4 h = OrgMix4(m ^ (uint4(11, 13, 17, 19) + 8 * k) * 0xcb1ab31fu) * (1.0 / 4294967296.0);
        float t = (u - j) / (0.55 + 0.45 * h.y);
        float side = 0.34 * sqrt(saturate(1 - t)) * saturate(8 * t) - abs(s.y - row - 0.5 - 1.1 * (h.z - 0.5) * t * t);
        best = max(best, t < 1 ? (0.84 * h.w + 0.26 * t) * saturate(side / (q * fp) + 1) : 0);
    }
    return min(best, 1);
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

float TmDomes(float2 p, float2 sight, float bx, float dome, float fp)
{
    TmStoneField w = TmStoneWarp(p);
    float2 so = TmPebbleSight(w, sight, bx, 1, fp);
    float best = 0.25 + 0.25 * NtLN2(p, OrgF(1), 95.3, OrgFade(OrgF(1), fp)).x;
    [unroll] for (int k = 0; k < 2; k++)
    {
        float f = _StabbyCoatB[1].y * (k ? 2.3 : 1), q = OrgQ(f), r;
        int2 ci;
        float2 d = TmStoneCell(w, so, q, k ? 41 : 21, r, ci);
        float l = length(d) / r;
        best = lerp(best, max(best, 1 - dome - 0.38 * OrgHash(int3(ci, k ? 45 : 25)) + dome * sqrt(saturate(1 - l * l))), saturate((1 - l) * r / (q * fp) + 0.5) * OrgFade(f, fp) * (bx > 0));
    }
    return best;
}

uint TmElementKind(int j)
{
    int grain = (int)_StabbyGroundP[j].x;
    return grain == 1 ? 1 : ((uint)_StabbyGroundC[j].a & 3) != 0 ? 0 : grain == 0 || grain == 3 ? 3 : 2;
}

float2 TmElement(int j, float2 p, float fp)
{
    uint kind = TmElementKind(j);
    float slot = _StabbyStoneSlot[j].x * _StabbySurfaceBaked, h = 0;
    float2 own = p + j * float2(3.7, 1.3);
    [branch] if (kind == 0) h = 0.5 + 0.25 * NtLN2(own, OrgF(1), 95.3, 1).x;
    else if (kind == 2) h = TmBlades(own, fp);
#if !defined(STABBY_NO_STONE_BED)
    else if (kind == 1 && slot > 0)
    {
        float3 uv = TmStoneUV(j, p, tmSight.xyz, fp);
        h = SAMPLE_TEXTURE2D_ARRAY_LOD(_StabbyStoneBed, sampler_StabbyStoneBed, uv.xy, 2 * slot - 1, uv.z).b;
    }
#endif
    else h = kind == 1 ? TmDomes(p, tmSight.xy * tmSight.w, 1.7 * _StabbyCoatB[1].x * tmStones * (((uint)_StabbyGroundF[j].w >> 10 & 15) / 15.0), 0.12, fp) : TmDomes(2 * own, 0, 1, 0.45, 2 * fp);
    return float2(h, lerp(0.2, 0.03 + 8 * fp, kind == 0 ? 0 : saturate(5 * h - 0.5)));
}

float4 TmLean(float4 share)
{
    float4 t = clamp(3.4 * share - 1.7, -1, 1);
    return sign(t) * (1 - sqrt(saturate(1 - abs(t))));
}

float TmMeet(float share, float2 a, float2 b, float near)
{
    float e = min(a.y, b.y);
    return lerp(share, saturate((TmLean(share).x * (1 + 2 * e) + a.x - b.x) / (2 * e) + 0.5), near);
}

float TmMeetTone(float h, float zone, float near) { return 1 + 0.6 * near * zone * (h - 0.65); }

float4 TmMeetTaps(float4 share, int4 id, float2 p, float fp, float near, out float relief)
{
    float4 lean = 0, high = 0, part = 0, sum = 0;
    bool4 left = share > 0;
    float e = 1;
    [loop] for (int u = 0; u < 4 && any(left); u++)
    {
        int j = left.x ? id.x : left.y ? id.y : left.z ? id.z : id.w;
        bool4 same = left && id == j;
        float all = dot(share, same);
        float2 h = TmElement(j, p, fp);
        lean = same ? TmLean(all) : lean;
        high = same ? h.x : high;
        sum = same ? all : sum;
        part = same ? share / all : part;
        e = min(e, h.y);
        left = left && !same;
    }
    float4 top = share > 0 ? 0.5 * (1 + 2 * e) * lean + high : -9;
    top = part * saturate((top - max(max(top.x, top.y), max(top.z, top.w))) / (2 * e) + 0.5);
    top /= max(dot(top, 1), 1e-6);
    relief = TmMeetTone(dot(top, high), 2 - 2 * dot(share, sum), near);
    return lerp(share, top, near);
}

#endif
