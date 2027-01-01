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

static const float4 TmMeetZone = float4(2.4, 2, 2.4, 1.2);
static const float3 TmBladeTone = float3(1, 1, 0.76);
static float tmMeetShade = 1, tmMeadow = 1;

struct TmClump { float3 a, b, tuft; float2 lost; };

TmClump TmClumpAt(float2 p, float fp)
{
    float3 f = float3(OrgF(-2), OrgF(-1), 4.7), amp = float3(0.8, 0.65, 0.9), w = amp * float3(OrgFade(f.x, fp), OrgFade(f.y, fp), OrgFade(f.z, fp)), l = amp * amp - w * w;
    float3 u = w.x * float3(1, f.xx) * NtLN2(p, f.x, 12.7, w.x), v = w.y * float3(1, f.yy) * NtLN2(p, f.y, 45.1, w.y);
    TmClump c;
    c.a = u + v;
    c.b = 0.9 * (v - u);
    c.tuft = w.z * float3(1, f.zz) * NtLN2(p, f.z, 78.9, w.z);
    c.lost = float2(l.x + l.y, l.z);
    return c;
}

float2 TmBend(float2 p, TmClump c) { return p + 0.07 * float2(c.tuft.x, c.a.x); }

struct TmRim { float v, d, gate, zone, soft, most, loose; float2 dir; };

TmRim TmRimAt(float share, float2 slope, TmClump c, uint turn, uint kind, float lift)
{
    float tuft = kind > 1 ? 1 : 0.2 + 0.2 * kind;
    float3 clump = (turn & 1 ? c.b : c.a) + (turn & 1 ? -tuft : tuft) * c.tuft;
    TmRim r;
    r.zone = 4 * saturate(share * (1 - share));
    r.gate = sqrt(r.zone);
    r.v = share - 0.5 + r.gate * (clump.x + lift);
    r.dir = slope + r.gate * clump.yz;
    r.most = 1 / max(length(r.dir), 0.5);
    r.dir *= r.most;
    r.d = r.v * r.most;
    r.soft = 1.2 * r.gate * sqrt(c.lost.x + tuft * tuft * c.lost.y) * r.most;
    r.loose = any(slope) ? 0 : 1.5 * r.most;
    return r;
}

float TmRimCover(TmRim r, float width, float shift) { return saturate((r.d + r.gate * shift) / min(width + r.soft, r.most) + 0.5); }

float TmFill(TmRim r) { return TmRimCover(r, 0.6 * r.most, 0); }

float TmFillShare(float share, TmClump c) { return TmFill(TmRimAt(saturate(share), 0, c, 0, 0, 0)); }

uint TmPieceKind(int j)
{
    uint c = (uint)_StabbyGroundC[j].a;
    int grain = (int)_StabbyGroundP[j].x;
    return (c >> 2 & 3) == 2 ? ((c & 3) == 1 ? 0 : (c & 3) == 0 && grain == 2 ? 3 : 2) : _StabbyStoneSlot[j].x * _StabbySurfaceBaked > 0;
}

float TmStoneHeight(int j, float2 p, float fp)
{
#if defined(STABBY_NO_STONE_BED)
    return 0.2;
#else
    float3 uv = TmStoneUV(j, p, tmSight, fp);
    return SAMPLE_TEXTURE2D_ARRAY_LOD(_StabbyStoneBed, sampler_StabbyStoneBed, uv.xy, 2 * _StabbyStoneSlot[j].x - 1, uv.z).b;
#endif
}

float TmStonePiece(TmRim r, float h, float fp, float near, out float shade)
{
    float x = 1 - saturate(r.v + 0.5), x2 = x * x, x4 = x2 * x2, rise = h - (0.34 * x + 0.75 * x4 * x4 - 0.04);
    shade = 1 - 0.35 * near * r.zone * saturate(1 + rise / 0.06);
    return lerp(TmRimCover(r, r.most, 0), saturate(rise / (0.05 + 10 * fp) + 0.5), near);
}

float TmCushionPiece(TmRim r, float2 p, float fp, out float3 tone, out float shade)
{
    float w = OrgRungW(1, fp);
    r.d += r.gate * 0.04 * w * NtLN2(p, OrgF(1), 95.3, w).x;
    tone = 1 - 0.3 * w * r.zone * saturate(1 - r.d / 0.09);
    shade = 1 - 0.3 * w * r.zone * saturate(1 + r.d / 0.07);
    return TmRimCover(r, 0.03 + 6 * fp, 0);
}

float TmBladePiece(TmRim r, float2 p, float fp, out float3 tone, out float shade)
{
    float q = OrgQ(24), fade = saturate(2.5 - 5 * q * fp), zone = r.zone * (1 - smoothstep(0.1, 0.45, r.d)), plain = TmRimCover(r, 0.2 + 8 * fp, 0.04);
    shade = 1 - 0.3 * fade * r.zone * saturate(1 + r.d / 0.15);
    tone = lerp(1, TmBladeTone * 0.8, zone);
    tmMeadow = min(tmMeadow, 1 - fade * zone);
#if defined(STABBY_NO_STONE_BED)
    return TmRimCover(r, 0.08, -0.02);
#else
    [branch] if (fade <= 0) return plain;
    [branch] if (r.d < -min(8 / q * (1 + r.loose), 0.45 * r.most)) return plain * (1 - fade);
    float cover = TmRimCover(r, 0.03 + 2 * fp, -0.04), best = 0, own = 0.8;
    [loop] for (int k = 0; k < 3; k++)
    {
        int2 i = OrgShift(q).yx;
        float2x2 m = float2x2(0, 1, 1, 0);
        float2 s = p.yx * q;
        if (k > 0) s = OrgRotPos2(p, q, 0, k, i, m);
        if (k == 1)
        {
            s.x = -s.x;
            i.x = -i.x;
            m = -m;
        }
        float row = floor(s.y);
        int ri = (int)row + i.y;
        float u = (s.x + (i.x & 7)) / 8 + OrgHash(int3(ri, 7, k)), j = floor(u);
        uint n = (uint)ri * 0x8da6b343u ^ (uint)((int)j + (i.x >> 3)) * 0xd8163841u;
        float4 h = OrgMix4(n ^ (uint4(11, 13, 17, 19) + 8 * k) * 0xcb1ab31fu) * (1.0 / 4294967296.0);
        float t = (u - j) / (0.55 + 0.45 * h.y), root = r.d + min((u - j) * 8 / q * (r.loose - dot(r.dir, m[0])), 0.45 * r.most);
        float wide = 0.34 * sqrt(saturate(1 - t)) * saturate(8 * t) * saturate(root / (0.05 + 0.1 * r.loose) + 0.5), px = q * fp;
        float a = saturate((wide - abs(s.y - row - 0.5 - 1.1 * (h.z - 0.5) * t * t)) / px + 0.5) * saturate(2 * wide / px), z = a * (0.2 + 0.6 * h.w + 0.2 * t);
        cover = max(cover, a);
        own = z > best ? lerp(0.5, 1.15, t) * (0.85 + 0.3 * h.x) : own;
        best = max(best, z);
    }
    tone = lerp(tone, lerp(1, TmBladeTone * own, zone), fade);
    return lerp(plain, cover, fade);
#endif
}

float TmPiece(uint kind, TmRim r, float stone, float2 p, float fp, float near, out float3 tone, out float shade)
{
    tone = shade = 1;
    [branch] if (kind == 3) return TmBladePiece(r, p, fp, tone, shade);
    [branch] if (kind == 2) return TmCushionPiece(r, p, fp, tone, shade);
    return kind == 1 ? TmStonePiece(r, stone, fp, near, shade) : TmFill(r);
}

float TmMossOver(float share, float2 p, float fp, out float3 tone, out float shade)
{
    TmClump c = TmClumpAt(p, fp);
    return TmCushionPiece(TmRimAt(share, 0, c, 0, 2, 0), p, fp, tone, shade);
}

float TmMeetOver(int j, float share, float lift, float2 p, float fp, out float3 tone, out float shade)
{
    TmClump c = TmClumpAt(p, fp);
    uint kind = TmPieceKind(j);
    float near = OrgFade(20, fp), stone = 0.2;
    [branch] if (kind == 1 && near > 0) stone = TmStoneHeight(j, p, fp);
    return TmPiece(kind, TmRimAt(share, 0, c, 0, kind, lift), stone, TmBend(p, c), fp, near, tone, shade);
}

float4 TmMeetTaps(float4 share, int4 id, float2x4 slope, float2 p, float fp, out float3 relief)
{
    uint4 rank = 0;
    [unroll] for (int t = 0; t < 4; t++) rank[t] = share[t] > 0 ? TmPieceKind(id[t]) * 64 + id[t] + 1 : 0;
    uint4 beds = (rank - 1) >> 6 == 1 ? rank : 0;
    uint bed = max(max(beds.x, beds.y), max(beds.z, beds.w));
    float near = OrgFade(20, fp), stone = 0.2, left = dot(share, 1), rest = 1;
    [branch] if (bed > 0 && near > 0) stone = TmStoneHeight((bed - 1) & 63, p, fp);
    TmClump c = TmClumpAt(p, fp);
    float2 bent = TmBend(p, c);
    float4 o = 0;
    relief = 1;
    [loop] for (int u = 0; u < 4 && any(rank > 0); u++)
    {
        uint top = max(max(rank.x, rank.y), max(rank.z, rank.w)), kind = (top - 1) >> 6;
        float4 same = rank == top;
        float s = dot(share, same), cover = 1, shade = 1;
        float3 tone = 1;
        rank = rank == top ? 0 : rank;
        [branch] if (any(rank > 0)) cover = TmPiece(kind, TmRimAt(s / left, mul(slope, same) / left, c, top, kind, kind > 1 ? 1.2 * near * (0.2 - stone) : 0), stone, bent, fp, near, tone, shade);
        o += same * share * (rest * cover / s);
        relief *= lerp(shade, tone, cover);
        rest *= 1 - cover;
        left = max(left - s, 1e-5);
    }
    return o;
}

#endif
