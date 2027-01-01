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
    float pk = saturate(1 - uv.z) * sight.z;
    [branch] if (pk > 0) uv.xy += sight.xy * ((SAMPLE_TEXTURE2D_ARRAY_LOD(_StabbyStoneBed, sampler_StabbyStoneBed, uv.xy, 2 * s.x - 1, uv.z).b - 1) * s.z * pk * s.y);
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

static float3 tmTuft = 0, tmCrumb = 0;
static float2 tmGone = 0;
static float tmPaved = 0, tmOpen = 1, tmStood = 0, tmLaying = 0, tmBlades = 1, tmRim = 0, tmRimSoft = 1;

void TmShapes(float2 p, float fp)
{
    tmTuft = 0;
    tmCrumb = 0;
    tmGone = 0;
    [loop] for (int k = 0; k < 7; k++)
    {
        float f = k == 1 ? _StabbyCoatB[0].y : OrgF(k - 2), w = OrgFade(f, fp);
        float3 v = w * NtLN2(p, f, 9.1 * k - 5.4, w) * float3(1, 0.35, 0.35);
        tmTuft += k < 3 ? v : 0;
        tmCrumb += k < 3 ? 0 : v;
        tmGone += (1 - w) * (k < 3 ? float2(1.0 / 3, 0) : float2(0, 1.0 / 4));
    }
}

float4 TmLeast(float4 s) { return saturate((s - 0.08) / 0.84); }
float TmMeet(float s, float lead, float soft) { return s > 0 && s < 1 ? 1 / (1 + exp2(-(log2(s / (1 - s)) + lead) / soft)) : s; }
float TmTufts() { return 3 * tmTuft.x + tmCrumb.x; }
float TmTuftSoft() { return lerp(0.1, 1, tmGone.x); }
float TmPaved(float road, float crust, float ring) { return max(max(road, abs(crust)), smoothstep(0.35, 0.95, ring)); }

float2 TmStand(float plants, float m)
{
    float s = min(TmLeast(plants).x, tmOpen * (1 - TmLeast(m).x)), inset = 3 * _StabbyGrassFar.z;
    return lerp(min(plants, tmOpen), float2(TmMeet(s, TmTufts(), TmTuftSoft()), TmMeet(s, TmTufts() - inset, TmTuftSoft() + 0.25 * inset)), tmBlades);
}

float TmLaid(float share, float lift)
{
    share = saturate(share);
    return lerp(share, TmMeet(TmLeast(share).x, -tmRim - lift, tmRimSoft), tmBlades);
}

float4 TmGrains(float4 b, int4 id, float2 p, float fp)
{
    float4 top = 0;
    [loop] for (int t = 0; t < 4; t++)
    {
        float4 s = _StabbyStoneSlot[id[t]];
        [branch] if (b[t] > 0 && s.x * _StabbySurfaceBaked > 0)
        {
            float3 uv = TmStoneUV(id[t], p, tmSight, fp);
            top = int4(0, 1, 2, 3) == t ? clamp(40 * (SAMPLE_TEXTURE2D_ARRAY_LOD(_StabbyStoneBed, sampler_StabbyStoneBed, uv.xy, 2 * s.x - 1, uv.z).b - 0.2), -2, 1.5) : top;
        }
    }
    float3 g = 1.5 * tmTuft + (any(top > 0) ? 0 : tmCrumb);
    float4 h = top + g.x * sin(4.7 * id) + g.y * sin(5.2 * id) + g.z * sin(6.1 * id), q = log2(max(TmLeast(b), 1e-6)) + h;
    tmRimSoft = lerp(0.15, 0.3, tmGone.y);
    q = exp2((q - max(max(q.x, q.y), max(q.z, q.w))) / tmRimSoft) * (b > 0);
    q /= max(dot(q, 1), 1e-6);
    tmRim = dot(q, h);
    return lerp(b, q, tmBlades);
}

#endif
