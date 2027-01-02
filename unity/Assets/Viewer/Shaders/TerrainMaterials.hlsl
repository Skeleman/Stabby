#ifndef STABBY_TERRAIN_MATERIALS
#define STABBY_TERRAIN_MATERIALS

#include "Assets/Viewer/Shaders/Common.hlsl"
#include "Assets/Viewer/Shaders/Look.hlsl"
#include "Assets/Viewer/Shaders/Organic.hlsl"
#include "Assets/Viewer/Shaders/NoiseTex.hlsl"
#include "Assets/Viewer/Shaders/BiomeField.hlsl"

float4 _StabbyStrataWobble, _StabbyRockA, _StabbyRockB, _StabbyRockC;
float4 _StabbyVariantA[16], _StabbyVariantB[16];
float4 _StabbyRoadHalf;
float _StabbyDetailOff, _StabbyWallStrataOff, _StabbyTmProbe;
TEXTURE2D(_StabbyRockTone);
SAMPLER(sampler_StabbyRockTone);
TEXTURE2D(_StabbyRockDetailTex);
SAMPLER(sampler_StabbyRockDetailTex);
TEXTURE2D_ARRAY(_StabbyRockComp);
TEXTURE2D(_StabbyRockMass);
TEXTURE2D(_StabbyRockPat);
SAMPLER(sampler_StabbyRockPat);
float4 _StabbyRockPatT0, _StabbyRockPatT1, _StabbyRockPatS0, _StabbyMassKey, _StabbyTmForce, _StabbyTmForceCol, _StabbyRockMat[8], _StabbyRockMatB[8], _StabbyRockMatC[8], _StabbyRockLichen, _StabbyRockLichenB;
TEXTURE2D(_StabbyWallDetail);
SAMPLER(sampler_StabbyWallDetail);
float4 _StabbyWall[3];

static float tmGrass;
static float tmLitter;
static float3 tmCoat;

bool TmP(uint b) { return ((uint)_StabbyTmProbe & b) != 0; }
float4 _StabbyFarTier;
float4 _StabbyCaveGround;

static float tmFine = 1;

float TmNearK()
{
#if defined(STABBY_TERRAIN_FAR)
    return 0;
#else
    return 1;
#endif
}
static float tmRough;
static float tmNear = 1;
static float tmCurv;
static float tmCurvL;
static float tmCrag;
static float tmLand;
static float tmMid;
static float4 tmGP;
static float3 tmLandT;
static float tmGA;
static float tmCalm;
static float tmScar;
static float2 tmVariant;
static float3 tmGC;
static float3 tmBroken;
static uint tmGI;
static float4 tmGK;
static float tmGO;

float TmOwn() { return tmGA * tmGO; }

float2 TmRelief()
{
    float2 r = lerp(float2(1, 0), ((uint)_StabbyGroundF[tmGI & 0xffffff].w >> uint2(10, 14) & 15) / 15.0, (tmGI >> 24) / 255.0);
    return float2(lerp(1, r.x, tmGA), r.y * tmGA);
}
#if defined(STABBY_TERRAIN_DEBUG)
float _StabbyTerrainDebug;
float4 _StabbyDebugColors[32];
static int tmMode;
static float3 tmDbg;
#define TM_DBG(k, v) if (tmMode == (k)) tmDbg = (v);
#define TM_DBGMAX(k, v) if (tmMode == (k)) tmDbg = max(tmDbg, (v));
#define TM_DBGN(k, n, g) if (tmMode == (k)) tmDbg = 0.5 + 0.5 * normalize((n) - ((g) - (n) * dot((g), (n))));
#else
#define TM_DBG(k, v)
#define TM_DBGMAX(k, v)
#define TM_DBGN(k, n, g)
#endif
static float tmRoof;
static float tmOver;
static float tmCave;
static float4 tmShore;
static float tmSteep;
static float tmRaised;

float TmCliff(float2 q)
{
    return max(tmRaised, smoothstep(1.3, 1.7, tmSteep + 0.16 * NtNoise2(q * (1.0 / 53) + 17.3).x + 0.07 * NtNoise2(q * (1.0 / 13) + 61.1).x));
}

struct TmOut { float3 albedo; float3 grad; };


float3 TmBiomeShade(float3 biome, float h)
{
    float3 sand = _StabbyBiomeColors[0].rgb;
    return ToLinear(h <= 0 ? lerp(sand, sand * 0.6, saturate(-h / 30)) : lerp(biome, sand, smoothstep(2.8, 1.2, h)));
}


float TmGroove(float x, float width, out float slope)
{
    float c = min(x, 1 - x), t = saturate(c / width);
    slope = 6 * t * (1 - t) / width * (x < 0.5 ? 1 : -1);
    return t * t * (3 - 2 * t) - 1;
}

static const float2 tmJ1 = float2(0.96, 0.28), tmJ2 = float2(-0.28, 0.96);

float TmChip(float c, float w, float r, out float dp)
{
    float iw = 1 / (1.5 * w), u = max(c + r, 0) * iw, t = saturate(u), s = saturate((u - 0.85) * 1.25);
    dp = (6 * t * (1 - t) + 0.12 * 40 * s * (1 - s) * (1 - 2 * s)) * iw;
    return t * t * (3 - 2 * t) - 1 + 0.12 * 16 * s * s * (1 - s) * (1 - s);
}

int TmSide(float3 n, float jitter)
{
    if (abs(n.y) > 0.707 + 0.12 * jitter) return 0;
    return abs(n.x) + 0.12 * jitter > abs(n.z) ? 1 : 2;
}

float3 TmTurn(float3 v, int side) { return side == 0 ? v : side == 1 ? v.yxz : v.xzy; }

float4 TmPatRead(TEXTURE2D_PARAM(t, s), float2 p, float tile, float range, float fp, out float2 slope)
{
    float4 r = SAMPLE_TEXTURE2D_LOD(t, s, p / tile, log2(max(fp * _StabbyRockPatT1.w / tile, 1)));
    slope = (r.rg * 2 - 1) * range;
    return r;
}

float TmRockRelief(float2 qa, float level, float2 levelGrad, float hard, float fp, float layered, float beds, float wall, float2 jw, out float3 grad, out float bed, out float bedF)
{
    float4 rb = _StabbyRockB;
    float3 dal = float3(0.8, 0, 0.6), dlev = float3(levelGrad.x, 1, levelGrad.y);
    float al = dot(qa, dal.xz), b0 = level * rb.x;
    float3 tw = NtNoise2(float2(b0 * 0.37, al * (1.0 / 40)) + 5.3);
    float3 tv = NtNoise2(float2(b0 * 0.11, al * (1.0 / 90)) + 31.7);
    float b = b0 + 0.6 * tw.x + tv.x, ib = floor(b);
    float3 lg = dlev * rb.x * (1 + 0.222 * tw.y + 0.11 * tv.y) + (0.015 * tw.z + 0.0111 * tv.z) * dal;
    bed = ib;
    bedF = b - ib;
    [branch] if (layered * tmFine <= 0 || (OrgFade(rb.x * 8, fp) <= 0 && OrgFade(rb.z * 20, fp) <= 0) || TmP(4)) { grad = 0; return 0; }
    float kb = floor(b + 0.5);
    int ik = (int)kb;
    float3 w1 = NtNoise2(float2(al * (1.0 / 5.5), kb * 7.13));
    float3 w2 = NtNoise2(float2(al * (1.0 / 1.4), kb * 3.71 + 40));
    float x = b - kb + 0.12 * w1.x + 0.025 * w2.x;
    float3 xg = lg + (0.0218 * w1.y + 0.0179 * w2.y) * dal;
    float3 vw = NtNoise2(float2(al * (1.0 / 9), kb * 5.9 + 80));
    float3 vd = NtNoise2(float2(al * (1.0 / 17), kb * 2.3 + 120));
    float hk0 = OrgHash(int2(ik, 7));
    float3 vb = NtNoise2(float2(al * (1.0 / 6.5), kb * 4.1 + 160));
    float pres = lerp(smoothstep(0.05, 0.55, vd.x + 0.45 * vb.x + 0.5 * (hk0 - 0.5)), 1, 0.5 * wall);
    float depth = beds * layered * rb.y * lerp(1.6, 0.5, hard) * lerp(0.3, 1.4, hk0) * pres * (1 + 0.5 * wall) * OrgFade(rb.x * 8, fp) * tmFine;
    float ws = 0.13 * lerp(0.45, 1.6, saturate(0.5 + 0.6 * vw.x)) * (x < 0 ? 1.5 : 0.8);
    float fr = OrgRungW(1, fp);
    float3 rn = NtNoise2(float2(al * 2.7, level * 3.3) + 9.1);
    float3 rn2 = fr * NtN2(float2(al * 7.9, level * 8.3) + 21.7, fr);
    float r = ws * (0.4 * rn.x + 0.18 * rn2.x), dp;
    float3 rg = ws * (0.4 * (2.7 * rn.y * dal + 3.3 * rn.z * dlev) + 0.18 * (7.9 * rn2.y * dal + 8.3 * rn2.z * dlev));
    float gb = TmChip(abs(x), ws, r, dp);
    grad = depth * dp * ((x < 0 ? -1 : 1) * xg + rg);
    float hb = depth * gb;
    float jd = tmFine * layered * rb.w * (0.25 + 0.75 * beds) * smoothstep(0.35, 0.85, hard) * OrgFade(rb.z * 20, fp) * (1 + 0.5 * gb);
    if (jd <= 0 || all(jw <= 0)) return hb;
    float2 d1 = tmJ1, d2 = tmJ2;
    float3 pw = NtNoise2(float2(b * 0.21, al * (1.0 / 30)) + 41.3);
    float3 pv = NtNoise2(float2(level * (1.0 / 1.1), al * (1.0 / 7)) + 55.1);
    float u1 = dot(qa, d1) * rb.z;
    float3 sw1 = NtNoise2(float2(u1 * 0.31, b * 0.11) + 87.7);
    float j0 = u1 + 0.1 * sw1.x + 0.12 * pw.x + 0.015 * pv.x + 0.02 * rn.x;
    int jb = (int)floor(j0 + 0.5);
    float hp = OrgHash(int2(jb, 23));
    float sp = 1 + floor(frac(hp * 3.7) * 2.99), gv = (b + floor(frac(hp * 9.1) * sp)) / sp, g1 = floor(gv), fv = gv - g1;
    float hs = OrgHash(int3(jb, (int)g1, 29));
    float j = j0 + (hs - 0.5) * 0.22;
    float ij = floor(j + 0.5), e = j - ij;
    float3 jgv = rb.z * (1 + 0.031 * sw1.y) * float3(d1.x, 0, d1.y) + 0.0252 * pw.y * lg + 0.0136 * pv.z * dlev;
    float tj = smoothstep(0, 0.2, fv) * smoothstep(1, 0.75 - 0.2 * frac(hs * 5.3), fv);
    float3 jx = NtNoise2(float2(b * 0.3, ij * 4.7 + 19));
    float run = smoothstep(0, 0.35, jx.x + 0.6 * (hp - 0.5)) * step(0.3, hs) * tj;
    float a1 = jd * jw.x * run * lerp(0.45, 1.35, frac(hp * 7.31)) * saturate(0.6 + 0.7 * rn.x + 0.3 * vw.x);
    float wj = 0.035 * lerp(0.6, 1.5, saturate(0.5 + 0.7 * w1.x)) * lerp(0.45, 1, run), dj;
    float hj = a1 * TmChip(abs(e), wj, wj * (0.45 * rn.x + 0.2 * rn2.x), dj);
    float3 gj = a1 * dj * ((e < 0 ? -1 : 1) * jgv + wj * 0.45 * (2.7 * rn.y * dal + 3.3 * rn.z * dlev));
    float3 pw2 = NtNoise2(float2(b * 0.17, dot(qa, d1) * (1.0 / 25)) + 63.9);
    float u2 = dot(qa, d2) * rb.z * 0.6;
    float3 sw2k = NtNoise2(float2(u2 * 0.27, b * 0.13) + 23.3);
    float k0 = u2 + 0.12 * sw2k.x + 0.12 * pw2.x + 0.05 * w2.x;
    int kc = (int)floor(k0 + 0.5);
    float hq = OrgHash(int2(kc, 43)), hv = OrgHash(int3(kc, (int)ib, 47));
    float k = k0 + (hv - 0.5) * 0.18;
    float ic = floor(k + 0.5), ek = k - ic, d2p;
    float3 kx = NtNoise2(float2(b * 0.45, ic * 3.1 + 71));
    float tk = smoothstep(0, 0.15, bedF) * smoothstep(1, 0.8, bedF);
    float m = smoothstep(0.05, 0.4, kx.x + 0.5 * (hq - 0.5)) * lerp(0.4, 1.2, frac(hq * 5.13)) * saturate(0.5 + rn.x) * step(0.35, hv) * tk;
    float3 kgv = rb.z * 0.6 * (1 + 0.0324 * sw2k.y) * float3(d2.x, 0, d2.y) + 0.0204 * pw2.y * lg;
    float wk = 0.05 * lerp(0.6, 1.4, saturate(0.5 + 0.7 * vw.x)) * lerp(0.45, 1, tk);
    float hk = jd * jw.y * m * TmChip(abs(ek), wk, wk * 0.45 * rn2.x, d2p);
    float3 gk = jd * jw.y * m * d2p * ((ek < 0 ? -1 : 1) * kgv + wk * 0.45 * (7.9 * rn2.y * dal + 8.3 * rn2.z * dlev));
    float hm = min(hj, hk);
    grad += (hj < hk ? gj : gk) + 0.5 * hm / (1 + 0.5 * gb) * dp * (x < 0 ? -1 : 1) * xg;
    return hb + hm;
}

float TmRamp(float a, float b, float x, out float d)
{
    float iw = 1 / (b - a), t = saturate((x - a) * iw);
    d = 6 * t * (1 - t) * iw;
    return t * t * (3 - 2 * t);
}

float TmWallCrack(float u, float xm, float ip, float ib, float n, float set, float rate, float salt, float fp, out float dg)
{
    float ic = floor(u), hc = OrgHash(int3((int)ic, (int)ip, (int)salt));
    float b0 = floor(frac(hc * 17.3) * n), b1 = b0 + floor(frac(hc * 29.1) * 3.5);
    float on = step(hc, rate) * step(b0, ib) * step(ib, b1) * OrgFade(8, fp);
    dg = 0;
    [branch] if (on <= 0) return 0;
    float cp = ic + 0.3 + 0.4 * frac(hc * 13.1) + 0.16 * (OrgHash(int3((int)ic, (int)set, (int)salt + 1)) - 0.5) + 0.05 * sin(xm * 1.7 + hc * 40) + 0.025 * sin(xm * 4.3 + hc * 90);
    float e = (u - cp) * 6, w = 0.03 + fp, d;
    float r = TmRamp(0, w, abs(e), d);
    dg = on * d * (e < 0 ? -1 : 1);
    return on * (1 - r);
}

float TmWallBeds(float2 qa, float level, float2 levelGrad, float wall, float fp, float2 jw, out float3 grad, out float4 tone, out float shade, out float crack, out float rough)
{
    float a = dot(qa, float2(0.8, 0.6));
    float3 dlev = float3(levelGrad.x, 1, levelGrad.y);
    float3 tw = NtNoise2(float2(level * 0.09, a * (1.0 / 70)) + 13.9);
    float3 tt = NtNoise2(float2(level * 0.031, a * (1.0 / 260)) + 77.1);
    float xm = level + 1.1 * tw.x + 2.6 * tt.x;
    float3 xg = (1 + 0.099 * tw.y + 0.0806 * tt.y) * dlev + (0.0157 * tw.z + 0.01 * tt.z) * float3(0.8, 0, 0.6);
    float pu = xm * (1.0 / 13), ip = floor(pu), t = pu - ip, hp = OrgHash(int2((int)ip, 151));
    float n = 3 + floor(10 * hp * hp), k = 1.1 * (frac(hp * 7.31) - 0.5);
    float sb = n * (t + k * t * (1 - t)), ds = n * (1 + k * (1 - 2 * t)) * (1.0 / 13);
    [branch] if (OrgFade(min(ds, 0.5), fp) <= 0) { grad = 0; tone = 0; shade = 0; crack = 0; rough = 1; return 0; }
    float ib = floor(sb), tb = sb - ib, set = ip * 16 + ib;
    float dm0, dm1, m = TmRamp(1 - saturate((0.12 + 1.5 * fp) * ds), 1, tb, dm0);
    float rf = wall * OrgFade(0.5, fp) * smoothstep(-0.25, 0.3, NtNoise2(float2(a * (1.0 / 11), floor(sb + 0.5) * 1.9 + ip * 5.3) + 29.3).x), jf = wall * OrgFade(2.5, fp);
    float up = step(0.5, tb), bid = set + up, dm = (tb - up) / ds, nv = 0;
    float hj = OrgHash(int2((int)bid, 157)), pk = step(ib + up, 0.5) + step(n - 0.5, ib + up);
    float jm = jf * step(hj, lerp(0.3, 0.85, saturate(pk))), jv = 0;
    [branch] if (dm > -1.3 - fp && dm < (jm > 0 ? 0.8 + fp : 0)) nv = 10 * (OrgWarp1(dm, float3(qa.x - orgO.x, level, qa.y - orgO.z), 1.0 / 1.6, 0.1, 63.1) - dm);
    float lv = saturate(0.5 + 0.8 * nv);
    float rr = TmRamp(1 - saturate((0.25 + 0.95 * lv + fp) * ds), 1, tb, dm1);
    float hb0 = OrgHash(int2((int)set, 139)), hb1 = max(m, rr) > 0 ? OrgHash(int2((int)set + 1, 139)) : hb0;
    float tf = wall * OrgFade(ds, fp);
    tone = float4(hb0, hb1, m, tf);
    rough = lerp(lerp(0.55, 1.6, frac(hb0 * 5.9)), lerp(0.55, 1.6, frac(hb1 * 5.9)), m);
    float e0 = frac(hb0 * 3.7) * 2 - 1, e1 = frac(hb1 * 3.7) * 2 - 1;
    float h = 0.3 * rf * lerp(e0, e1, rr), dh = 0.3 * rf * (e1 - e0) * dm1 * ds;
    [branch] if (jm > 0 && dm > -0.45 - fp && dm < 0.8 + fp)
    {
        float js = smoothstep(-0.1, 0.5, NtNoise2(float2(a * (1.0 / 5), bid * 1.37) + 41.7).x + 0.6 * (frac(hj * 11.3) - 0.5));
        jv = saturate(0.3 + 0.5 * js + 0.6 * nv);
        jm *= js * smoothstep(-0.2, 0.15, nv + 0.8 * js - 0.5) * lerp(OrgFade(6, fp), 1, js * js) * lerp(0.3, 1, jv);
    }
    dm += 0.1 * nv;
    float wu = lerp(0.12, 0.35, jv) + fp, wd = lerp(0.3, 0.7, jv) + fp, dr;
    float rc = dm < 0 ? TmRamp(-wu, 0, dm, dr) : 1 - TmRamp(0, wd, dm, dr);
    dr = dm < 0 ? dr : -dr;
    h -= 0.19 * jm * rc;
    dh -= 0.19 * jm * dr;
    shade = jm * rc * (dm < 0 ? 0.08 : 0.25);
    float dg1, dg2;
    float c1 = TmWallCrack(dot(qa, tmJ1) * (1.0 / 6), xm, ip, ib, n, set, 0.2, 171, fp, dg1);
    float c2 = TmWallCrack(dot(qa, tmJ2) * (1.0 / 7), xm, ip, ib, n, set, 0.1, 181, fp, dg2);
    crack = wall * (jw.x * c1 + jw.y * c2);
    grad = dh * xg + 0.04 * wall * (jw.x * dg1 * float3(tmJ1.x, 0, tmJ1.y) + jw.y * dg2 * float3(tmJ2.x, 0, tmJ2.y));
    return h - 0.04 * crack;
}

float4 TmHewn(float3 p, float fp)
{
    float w0 = TmNearK() * OrgRungW(0, fp), w1 = TmNearK() * OrgRungW(1, fp), w2 = TmNearK() * OrgRungW(2, fp);
    float4 r = 0;
    [branch] if (w0 <= 0) return r;
    float4 face = NtRLN3(p, 0, 61.3, w0), patch = NtRLN3(p, -1, 67.9, w0);
    float fa = sqrt(face.x * face.x + 0.004), tool = smoothstep(-0.25, 0.3, patch.x);
    r = 0.3 * w0 * float4(fa - 0.25, face.yzw * (face.x / fa));
    [branch] if (w1 > 0)
    {
        float3 m = float3(p.x + 0.45 * p.y + 0.06 * patch.y, 0.14 * p.y, p.z - 0.35 * p.y + 0.06 * patch.w);
        float4 mark = 0.25 * NtLN3(m, OrgF(1), 71.7, w1) + 0.45 * w2 * NtLN3(m, OrgF(2), 77.1, w2);
        mark.z = 0.45 * mark.y + 0.14 * mark.z - 0.35 * mark.w;
        float4 chip = NtRLN3(p, 1, 73.1, w1);
        float ca = sqrt(chip.x * chip.x + 0.006);
        r += w1 * (tool * mark + 0.25 * (1 - 0.7 * tool) * float4(ca - 0.25, chip.yzw * (chip.x / ca)));
    }
    r += 0.12 * w2 * NtRLN3(p, 2, 79.3, w2);
    float seam = patch.x + 0.22 * face.x, wide = 0.02 + 1.2 * fp;
    float crack = smoothstep(wide, 0, abs(seam)), gate = w0 * (0.02 / wide) * smoothstep(0.05, 0.35, NtLN3(p, 0.55 * OrgF(-1), 83.9, w0).x);
    r.x -= 1.6 * gate * crack;
    r.yzw += 2.5 * gate * crack * (1 - crack) * sign(seam) * (patch.yzw + 0.22 * face.yzw);
    return r;
}

void TmVary(inout TmOut o, float3 wp, float fp)
{
    float4 a = _StabbyVariantA[(int)tmVariant.y];
    float w = tmVariant.x;
    float tone = 0;
    [branch] if (a.w > 0.5)
    {
        float4 p = TmHewn(wp, fp);
        o.grad += w * a.x * p.yzw;
        tone = 0.12 * a.x * p.x;
    }
    o.albedo *= lerp(1, _StabbyVariantB[(int)tmVariant.y].rgb, w) * (1 + w * tone);
    tmRough += w * a.z;
}

float4 TmWallField(float2 cq) { float2 uv = cq * _StabbyCoatUV.x; return SAMPLE_TEXTURE2D_LOD(_StabbyWallDetail, sampler_StabbyWallDetail, uv + NtNoise2(uv * 170 + 5.1).xz * (1.5 / 512), 0); }

float TmWallSet(float2 p, float y, float dipRange, float spacing, int salt, float density, float width, float3 n, float fp, out float sg, out float tp, out float hv, out float3 pn)
{
    float3 rg = NtNoise2(p * (1.0 / 170) + 0.37 * salt);
    float2 rcf = floor((p + 35 * rg.xz) * (1.0 / 120));
    int sd = (int)OrgHashU(uint3((uint2)(int2)rcf, (uint)salt));
    float2 pl = p - rcf * 120;
    float ha = OrgHash(int3(sd, 1, salt)), hb = OrgHash(int3(sd, 2, salt));
    float2 d = normalize(lerp(tmJ1, tmJ2, step(0.5, ha)) + (frac(ha * 9.1) - 0.5) * 0.5 * lerp(tmJ2, tmJ1, step(0.5, ha)));
    float dip = (hb - 0.5) * dipRange, il = rsqrt(1 + dip * dip);
    pn = float3(d.x, dip, d.y) * il;
    float2 a = float2(dot(pl, float2(-d.y, d.x)), y);
    float s = (dot(pl, d) + dip * y) * il + 0.12 * spacing * NtNoise2(a * (1.0 / 13) + salt).x;
    float i = floor(s / spacing + 0.5);
    hv = OrgHash(int3((int)i, sd, salt));
    [branch] if (density <= frac(hv * 3.7) - 0.05) { sg = 1; tp = 0; return 0; }
    float e = s - i * spacing - (hv - 0.5) * 0.3 * spacing;
    float wv = width * lerp(0.5, 1.6, frac(hv * 7.3)) * smoothstep(-0.35, 0.25, NtNoise2(a * (1.0 / 17) + hv * 37).x);
    float cn = dot(n, pn), sn = max(sqrt(saturate(1 - cn * cn)), 0.2), aa = 0.6 * fp;
    tp = saturate(abs(e) / (0.5 * wv + aa * sn + 1e-4));
    sg = e < 0 ? -1 : 1;
    float h = frac(hv * 3.7);
    return smoothstep(h - 0.05, h + 0.05, density) * smoothstep(0.2, 0.45, sn) * (wv / (wv + aa * sn + 1e-4)) * (1 - tp * tp * (3 - 2 * tp));
}

void TmWallDetail(float3 q, float3 n, float fp, float2 cq, float vg, float gx, float tw, inout float3 c, inout float3 grad)
{
    float4 wd = TmWallField(cq);
    float2 p = q.xz + orgO.xz;
    float sg, tp, hv;
    float3 pn;
    float fv = tmFine * vg * OrgFade(0.25, fp);
    [branch] if (fv > 0 && wd.r > 0.03)
    {
        float k = fv * TmWallSet(p, q.y, 1.4, 5, 211, saturate(1.2 * wd.r), _StabbyWall[0].w, n, fp, sg, tp, hv, pn);
        float3 mc = lerp(_StabbyWall[0].rgb, _StabbyWall[1].rgb, step(0.65, frac(hv * 3.1)) * smoothstep(0.3, 0.7, wd.r));
        mc = lerp(mc, dot(mc, Luma) * c / max(dot(c, Luma), 1e-3), tw);
        c = lerp(c, mc * (0.9 + 0.2 * gx), 0.85 * k);
        grad -= 0.2 * k * 6 * tp * (1 - tp) * sg * (pn - n * dot(n, pn));
    }
    float fs = vg * OrgFade(1.0 / 6, fp);
    [branch] if (fs > 0 && wd.g > 0.05)
    {
        float cn = 0.5 + 0.5 * NtLN3(q * float3(1, 0.12, 1), 0.25, 47.3, 1).x;
        float t = 0;
        [branch] if (cn > 0.5 - 0.25 * wd.g) t = frac(q.y * (1.0 / 12) + 0.5 * NtLN3(q * float3(1, 0.3, 1), 0.05, 29.1, 1).x);
        float sk = fs * wd.g * smoothstep(0.5 - 0.25 * wd.g, 0.8 - 0.25 * wd.g, cn) * sqrt(t) * smoothstep(1, 0.85, t);
        c *= 1 - _StabbyWall[1].w * sk * float3(1, 0.96, 0.9);
        tmRough = lerp(tmRough, 0.3, 0.6 * sk);
        float ck = tmFine * fs * wd.g * wd.b * smoothstep(0.6, 0.85, cn) * smoothstep(0.55, 0.9, t) * smoothstep(1, 0.88, t);
        [branch] if (ck > 0.01)
        {
            float fl = OrgFade(0.6, fp);
            float4 lump = NtLN3(q, 0.6, 19.3, fl);
            float dr = lerp(0.6, smoothstep(-0.1, 0.4, NtLN3(q * float3(1, 0.15, 1), 0.7, 61.7, fl).x), fl);
            float cr = saturate(ck * dr * (1.1 + 0.4 * fl * lump.x));
            c = lerp(c, _StabbyWall[2].rgb * (0.94 + 0.08 * fl * lump.x + 0.06 * gx), 0.75 * cr);
            tmRough = lerp(tmRough, 0.85, cr);
            grad += 0.06 * cr * fl * lump.yzw;
        }
    }
    float fc = tmFine * vg * OrgFade(1.0 / 3, fp);
    [branch] if (fc > 0 && wd.a > 0.05)
    {
        float k = fc * TmWallSet(p, q.y, 0.3, 4, 223, saturate(wd.a), 0.1, n, fp, sg, tp, hv, pn);
        c *= 1 - 0.8 * _StabbyWall[2].w * k;
        grad += 0.5 * _StabbyWall[2].w * k * 6 * tp * (1 - tp) * sg * (pn - n * dot(n, pn));
    }
}

TmOut TmRock(float3 wp, float3 n, float3 v, float fp, float off, float2 dux, float2 duy, float stone)
{
    ntFp = fp;
    float4 ra = _StabbyRockA, sw = _StabbyStrataWobble;
    float period = max(_StabbyStrataPeriod, 1);
    float2 cq = wp.xz + orgO.xz, rkm = SAMPLE_TEXTURE2D_LOD(_StabbyRockMass, sampler_StabbyRockTone, cq * _StabbyCoatUV.x, 0).rg;
    float ms = _StabbyTmForce.x > 0 ? 0 : rkm.x + rkm.y, mass = smoothstep(0.45, 0.65, ms), layered = (1 - stone) * smoothstep(0.45, 0.25, ms);
    stone = max(stone, mass);
    [branch] if (_StabbyTmForce.w > 0) off = _StabbyTmForce.y;
    float fw = OrgFade(sw.y, fp) * layered;
    float3 wb = sw.x * fw * NtN2((wp.xz + orgO.xz) * sw.y + 17.3, fw) * float3(1, sw.y, sw.y);
    float level = wp.y + off + wb.x;
    off = ms > 0.45 ? 0 : off;
    float4 st = SAMPLE_TEXTURE2D_GRAD(_StabbyStrata, sampler_StabbyStrata, float2(level / period, 0.5), dux, duy);
    float4 rp = SAMPLE_TEXTURE2D_LOD(_StabbyRockPat, sampler_StabbyRockPat, float2(level / period, 0.5), 0);
    float sed = rp.g;
    [branch] if (TmP(524288)) { TmOut fo; fo.albedo = st.rgb; fo.grad = 0; return fo; }
    float bt = NtNoise2(float2(level * (1.0 / 13), dot(cq, float2(0.45, 0.89)) * (1.0 / 1500)) + 83.9).x;
    float bh = NtNoise2(float2(level * (1.0 / 29), dot(cq, float2(-0.7, 0.71)) * (1.0 / 2100)) + 19.1).x;
    float hard = saturate(lerp(0.82, st.a, sed) + 0.12 * bt * sed);
    float sf = smoothstep(-0.35, 0.45, NtNoise2(float2(dot(wp.xz + orgO.xz, float2(0.8, 0.6)) * (1.0 / 240), level * (1.0 / 38)) + 71.3).x);
    float cf = TmCliff(cq);
    float cg = cf * smoothstep(0.7, 0.56, n.y + 0.05 * NtNoise2(cq * (1.0 / 37) + 93.7).x + 0.03 * NtNoise2(cq * (1.0 / 9) + 41.9).x);
    float bk = layered * lerp(0.08, 1, sed) * lerp(0.3, 1, sf) * cg;
    float3 g;
    float bed, bedF;
    float3 q = wp;
    float nl = length(n.xz);
    float2 ja = float2(dot(n.xz, tmJ1), dot(n.xz, tmJ2));
    float2 jc = abs(n.y * ja) / (max(nl, 1e-3) * sqrt(max(1 - ja * ja, 1e-4)));
    float2 jw = lerp(1, smoothstep(0.85, 0.6, jc), smoothstep(0.1, 0.3, nl)) * smoothstep(0.35, 0.7, nl);
    float wall = layered * cf * smoothstep(0.1, 0.6, sed) * smoothstep(0.64, 0.5, n.y) * (1 - _StabbyWallStrataOff);
    bk = lerp(bk, layered * lerp(0.6, 1, sf), wall);
    float pk = TmNearK() * _StabbyRockC.x * saturate(2 - fp * OrgRefPx() * _StabbySurface.y) * (TmP(2) ? 0 : 1);
    float nv = max(dot(v, n), 0.55);
    float hr = 0;
    g = 0;
    bed = bedF = 0;
    [branch] if (OrgFade(min(min(_StabbyRockB.x, 1.3), _StabbyRockB.z * 20), fp) > 0 || OrgRungW(0, fp) > 0) hr = TmRockRelief(q.xz + orgO.xz, q.y + off + wb.x, wb.yz, hard, fp, layered, bk, wall, jw, g, bed, bedF);
    [branch] if (pk > 0) q = wp + v * (0.7 * hr * pk / nv);
    TM_DBGN(21, n, g)
    float3 wg = 0;
    float4 wt = 0;
    float wsh = 0, wcr = 0, wro = 1;
    [branch] if (wall * tmFine > 0 && !TmP(8) && OrgFade(0.1, fp) > 0) TmWallBeds(q.xz + orgO.xz, q.y + off + wb.x, wb.yz, wall * tmFine, fp, jw, wg, wt, wsh, wcr, wro);
    TM_DBGN(22, n, wg)
    float3 rib = 0;
    float ribT = 0, ribD = 0, ribW = smoothstep(0.04, 0.2, fp) * smoothstep(0.88, 0.62, n.y) * (TmP(4) ? 0 : 1);
    [branch] if (ribW > 0)
    {
        float3 rq = q * float3(1, 0.28, 1);
        float r6 = ribW * OrgFade(OrgF(-5), fp), r5 = ribW * OrgFade(OrgF(-4), fp), r4 = ribW * OrgFade(OrgF(-3), fp);
        float4 x6 = NtRLN3(rq, -5, 11.3, r6), x5 = NtRLN3(rq + 6 * float3(x6.x, 0, -x6.x), -4, 27.9, r5), x4 = NtRLN3(rq, -3, 53.3, r4);
        rib = (0.5 * r6 * clamp(6 * x6.x, -1, 1) * x6.yzw + 0.45 * r5 * clamp(6 * x5.x, -1, 1) * x5.yzw + 0.3 * r4 * x4.yzw) * float3(1, 0.28, 1);
        ribD = smoothstep(0.72, 0.4, n.y) * (0.35 * r6 * smoothstep(0.16, 0, abs(x6.x)) + 0.4 * r5 * smoothstep(0.14, 0, abs(x5.x)) * smoothstep(-0.3, 0.3, x6.x + x4.x));
        rib *= 0.45 + 0.55 * smoothstep(-0.4, 0.5, x6.y + 0.5 * x5.z);
        ribT = 0.14 * r6 * x6.x + 0.14 * r5 * x5.x + 0.14 * r4 * x4.x + 0.22 * ribW * layered * OrgFade(1.0 / 13, fp) * bt;
    }
    float vg = smoothstep(0.4226, 0.2588, n.y);
    float4 bump = NtFbm3(q, ra.w, ra.z, 3, fp);
    float gw = TmNearK() * OrgRungW(0, fp) * (TmP(16) ? 0 : 1), fw2 = TmNearK() * OrgRungW(1, fp) * (TmP(16) ? 0 : 1);
    float fw3 = TmNearK() * OrgRungW(2, fp) * (TmP(16) ? 0 : 1);
    float3 pq = q + orgO;
    int rs = TmSide(n, 2 * bump.x * ra.w);
    float fh = OrgFade(0.12, fp) * (TmP(16) ? 0 : 1);
    float4 drift = 0, drift2 = 0;
    [branch] if (fh > 0) { drift = NtRL3(q, 0.12, 37.9, 2); drift2 = NtRL3(q, 0.31, 41.3, 4); }
    float2 fu = TmTurn(pq, rs).xz;
    float4 grain = 0, fine = 0;
    float3 dg = 0;
    [branch] if (gw > 0)
    {
        float2 ds;
        int2 gc = (int2)floor(fu * 0.4 + 1.2 * float2(drift2.y / 0.31, drift2.w / 0.31) + float2(drift.x, drift2.x));
        float4 dt = TmPatRead(TEXTURE2D_ARGS(_StabbyRockDetailTex, sampler_StabbyRockDetailTex), fu + float2(OrgHash(int3(gc, 71)), OrgHash(int3(gc, 73))) * _StabbyRockPatT0.x, _StabbyRockPatT0.x, _StabbyRockPatS0.x, fp, ds);
        grain.x = (dt.b - 0.5) * 1.25;
        fine.x = fw2 > 0 ? (dt.a - 0.5) * 1.25 : 0;
        dg = gw * TmTurn(float3(ds.x, 0, ds.y), rs);
    }
    float dsp = fw3 * smoothstep(0.35, 0.65, -fine.x);
    float rag = fh * (1.1 * drift2.x + 0.5 * drift.x) + 0.5 * gw * grain.x + 0.3 * fw2 * fine.x;
    float bdk = 0.2 + 0.5 * OrgFade(2, fp) + 0.3 * OrgFade(1, fp);
    float3 sm = SAMPLE_TEXTURE2D_LOD(_StabbyStrata, sampler_StabbyStrata, float2(0.5, 0.5), 12).rgb;
    float3 lg = float3(wb.y, 0, wb.z) + fh * (1.1 * 0.31 * drift2.yzw + 0.5 * 0.12 * drift.yzw);
    float lx = fp * length(lg.xz) / period, ly = abs(1 + lg.y);
    float2 lux = float2(abs(dux.x) * ly + lx, 0), luy = float2(abs(duy.x) * ly + lx, 0);
    float3 sr = lerp(sm * (1 + 0.1 * bh * float3(1.1, 1, 0.85)), SAMPLE_TEXTURE2D_GRAD(_StabbyStrata, sampler_StabbyStrata, float2((level + rag) / period, 0.5), lux, luy).rgb, bdk);
    TmOut o;
    o.grad = g + wg + rib + (0.4 - 0.1 * stone) * bump.yzw + 0.3 * ra.x * lerp(1, wro, wall * tmFine) * dg;
    o.grad += (1 - ribW) * smoothstep(0.88, 0.62, n.y) * fh * (0.06 * drift.yzw + 0.13 * drift2.yzw);
    [branch] if (tmVariant.x > 0) o.grad -= tmVariant.x * (1 - _StabbyVariantA[(int)tmVariant.y].y) * o.grad;
    tmRough = _StabbyRockC.z + _StabbyLook.w * (0.55 - hard + 0.4 * gw * grain.x);
    float speck = smoothstep(-0.6, 0.6, fine.x) - 0.5;
    float3 lw = Luma;
    float3 sw2 = lerp(sm, dot(sm, lw) * float3(1.05, 1, 0.9), 0.15);
    float3 sc = lerp(sr, sw2, (1 - (1 - 0.2 * smoothstep(0.12, 1.6, fp)) * (0.12 * cg + 0.38 * bk / max(layered, 1e-3))) * layered * (1 - 0.6 * wall));
    float sl = max(dot(sc, lw), 1e-3), warm = saturate((sc.r - sc.b) / sl * 4 + 0.35), pinkish = saturate((sc.r - sc.g) / sl * 4);
    float3 pal = lerp(float3(1.02, 1, 0.95), lerp(lerp(float3(1.16, 1.04, 0.8), float3(1.13, 1.05, 0.74), saturate((sc.g - sc.b) / sl * 3 - 0.5)), float3(1.1, 1.01, 0.86), pinkish), warm);
    float ex = max(wall, layered * cf * smoothstep(0.62, 0.45, n.y));
    float sl2 = lerp(dot(sw2, lw), sl, saturate(0.06 * cg + 0.32 * bk + 0.45 * wall + 0.3 * smoothstep(0.12, 1.6, fp) * cf * layered * lerp(0.35, 1, ex)));
    sc = lerp(sc, sl2 * lerp(pal, sc / sl, 0.7), 0.8);
    sc *= (1 + lerp(0.09, 0.3, ex) * layered * OrgFade(1.0 / 13, fp) * bt) * lerp(1, float3(1.08, 1, 0.88), lerp(0.25, 0.7, ex) * layered * bdk * bh);
    [branch] if (wt.w > 0)
    {
        float3 sh = SAMPLE_TEXTURE2D_LOD(_StabbyStrata, sampler_StabbyStrata, float2(wt.x, 0.5), 0).rgb;
        [branch] if (wt.z > 0) sh = lerp(sh, SAMPLE_TEXTURE2D_LOD(_StabbyStrata, sampler_StabbyStrata, float2(wt.y, 0.5), 0).rgb, wt.z);
        float bv = lerp(frac(wt.x * 13.7), frac(wt.y * 13.7), wt.z) * 2 - 1;
        sc *= lerp(1, sh / max(sm, 1e-3), 0.45 * wt.w * bdk) * (1 + 0.22 * wt.w * bdk * bv);
    }
    float4 rkt = _StabbyTmForce.x > 0 ? float4(_StabbyTmForceCol.rgb, 1) : SAMPLE_TEXTURE2D_LOD(_StabbyRockTone, sampler_StabbyRockTone, cq * _StabbyCoatUV.x, 0);
    rkm = _StabbyTmForce.x > 0 ? 0 : SAMPLE_TEXTURE2D_LOD(_StabbyRockMass, sampler_StabbyRockTone, cq * _StabbyCoatUV.x, 0).rg;
    mass = smoothstep(0.45, 0.65, rkm.x + rkm.y);
    float rkw = lerp(lerp(0.85 * rkt.a, 0.85, stone), 1, mass) * step(1e-3, rkt.a);
    float3 rkc = rkt.rgb / max(rkt.a, 1e-3);
    sc = lerp(sc, rkc * lerp(1, dot(sr, lw) / max(dot(sm, lw), 1e-3), 0.45 * (1 - mass)), rkw);
    float3 c = sc * (1 - 0.22 * dsp * lerp(0.4, 1, max(rkt.a, stone))) * (1 + ra.x * gw * grain.x) * (1 + ra.x * 0.9 * fw2 * speck) * (1 + 0.06 * bk * OrgFade(_StabbyRockB.x, fp) * (lerp(OrgHash(int2((int)bed, 11)), OrgHash(int2((int)bed + 1, 11)), smoothstep(0.7, 1, bedF)) * 2 - 1));
    c *= 1 + fh * (0.1 * drift2.x + 0.05 * drift.x * float3(1, 0.15, -0.85) + 0.025 * drift2.x * float3(-0.3, 0.6, -0.3));
    float pn = TmNearK() * _StabbySurfaceBaked * OrgFade(OrgF(1), fp) * (TmP(16) || TmP(1048576) ? 0 : 1);
    float patL = 0, patS = 0, rlic = 0, rlh = 0, pcr = 0, pgr = 1;
    int mi = (int)(rp.r * 255 + 0.5) - 1;
    [branch] if (_StabbyTmForce.x > 0) mi = (int)_StabbyTmForce.z - 1;
    else if (rkm.x + rkm.y > 0.55 + 0.1 * drift2.x + 0.06 * gw * grain.x + 0.04 * fw2 * fine.x) mi = (int)(rkm.y > rkm.x + 0.3 * drift.x * (rkm.x + rkm.y) ? _StabbyMassKey.y : _StabbyMassKey.x) - 1;
    pn *= mi >= 0 ? 1 : 0;
    float4 mc = mi >= 0 ? _StabbyRockMatC[max(mi, 0)] : 0;
    [branch] if (mc.w > 0) c = lerp(c, mc.rgb * (dot(c, lw) / max(dot(sc, lw), 1e-3)), mc.w * bdk);
    [branch] if (pn > 0)
    {
        mi = max(mi, 0);
        float mv = _StabbyTmForce.x > 0 ? 0.6667 : saturate(0.5 + 0.9 * drift.x + 0.5 * drift2.x);
        float sv = pn * lerp(0.6, 1.2, mv);
        float4 mp = _StabbyRockMat[mi], mq = _StabbyRockMatB[mi];
        float vw = smoothstep(0.3, 0.7, nl);
        patL = saturate(8 * vw * sv * mq.x);
        patS = saturate(8 * vw * sv * mq.y);
        rlic = sv * mq.z;
        rlh = mq.w;
        float2 pu = rs == 0 ? fu : float2(rs == 1 ? pq.z : pq.x, wp.y + off + wb.x);
        int2 pc = (int2)floor(pu * 0.7 + float2(drift2.x + 0.3 * grain.x, drift.x + 0.3 * fine.x));
        pu += float2(OrgHash(int3(pc, 61)), rs == 0 || mass > 0 ? OrgHash(int3(pc, 67)) : 0);
        float4 pt = SAMPLE_TEXTURE2D_ARRAY_LOD(_StabbyRockComp, sampler_StabbyRockDetailTex, pu, 2 * mi + (rs > 0 ? 1 : 0), log2(max(fp * _StabbyRockPatT0.y, 1)));
        float2 pa = (pt.rg * 2 - 1) * _StabbyRockPatT0.z;
        float3 pg = rs == 0 ? float3(pa.x, 0, pa.y) : rs == 1 ? float3(0, pa.y, pa.x) : float3(pa, 0);
        c *= lerp(1, 2 * pt.b * lerp(1, mp.rgb, saturate(pt.a)), sv);
        pcr = saturate(1.5 - 3 * pt.b);
        pgr = lerp(1, 2 * pt.b, sv);
        float blot = smoothstep(0.05, 0.3, 0.6 * grain.x + 0.4 * fine.x + 0.4 * drift2.x);
        c *= lerp(1, float3(1.1, 0.78, 0.5), 0.6 * saturate(sv * mp.w) * blot);
        o.grad += 0.5 * sv * pg;
    }
    float flam = tmFine * OrgFade(_StabbyRockB.x * 4, fp) * (layered * cg + 0.35 * stone) * (1 - patL);
    float sa = dot(q.xz + orgO.xz, float2(0.8, 0.6));
    [branch] if (flam > 0)
    {
        float lam = (q.y + off + wb.x) * _StabbyRockB.x * 4 + 0.37 * bed + 0.3 * drift2.x + 0.08 * gw * grain.x, il = floor(lam), fl = lam - il;
        int lb = (int)bed * 7 + 13;
        float lt = lerp(OrgHash(int2((int)il, lb)), OrgHash(int2((int)il + 1, lb)), smoothstep(0.7, 1, fl)) * 2 - 1;
        float kl = floor(lam + 0.5), el = lam - kl;
        float3 ln = NtNoise2(float2(sa * 0.53, kl * 2.9) + 31.7);
        float wl0 = 0.05 * (1 + 0.6 * ln.x), wl = wl0 + fp * _StabbyRockB.x * 4;
        float pt = step(0.8, OrgHash(int2((int)kl, lb + 1))) * smoothstep(0.1, 0.45, NtNoise2(float2(sa * 0.06, kl * 1.7) + 83.1).x) * saturate(0.4 + 1.2 * ln.x) * (wl0 / wl) * (1 - smoothstep(0, wl, abs(el + 0.03 * ln.y)));
        c *= 1 + flam * lerp(0.35, 0.6, bk) * (0.1 * lt - 0.12 * pt);
    }
    float fm = TmNearK() * OrgRungW(1, fp) * (TmP(16) ? 0 : 1);
    float4 mn = NtLN3(q + (0.45 / OrgF(1)) * float3(grain.x, fine.x, -grain.x), OrgF(1), 43.1, fm);
    float dm = fm * lerp(0.1, 1.5, smoothstep(-0.25, 0.35, 0.6 * drift.x + 0.4 * drift2.x)), gs = gw * grain.x * 0.5;
    float lgt = dm * (1 + gs) * smoothstep(0.45, 0.8, mn.x), dk = smoothstep(0.4, 0.8, -mn.x), drk = dm * (1 - gs) * dk;
    c = lerp(c, dot(c, lw) * 1.5, 0.15 * lgt) * (1 - 0.1 * drk);
    o.grad += 0.004 * dm * 7.5 * dk * (1 - dk) * mn.yzw;
#if defined(UNIVERSAL_INPUT_INCLUDED)
    float litw = lerp(0.35, 1, saturate(3 * dot(n, _MainLightPosition.xyz)));
#else
    float litw = 1;
#endif
    c *= (1 - 0.22 * litw * wsh) * (1 - 0.4 * litw * saturate(wcr)) * (1 - (0.1 + 0.05 * wall) * saturate(-hr / (_StabbyRockB.y * 1.2 + 1e-4)));
    c *= (1 + 0.3 * (1 - 0.5 * stone) * bump.x * ra.w) * (1 + ribT) * (1 - ribD);
    float up = saturate(n.y), dn = saturate((0.05 - n.y) * 2.5);
    float cl = dot(c, lw);
    c = lerp(c, lerp(cl, c, 0.5) * 1.15, 0.3 * up * up);
    c = lerp(c, cl, 0.6 * dn) * lerp(1, float3(0.94, 0.97, 1.03), dn);
    float steep = saturate(1 - n.y * n.y);
    float fs = tmFine * steep * vg * OrgFade(1.3, fp);
    [branch] if (fs > 0)
    {
        float fsn = fs * (1 - patS);
        float sn = NtLN3((q + float3(0.9 * drift2.x, 0, 0.9 * drift.x)) * float3(1, 0.22, 1), 1.3, 23.7, fsn).x;
        float3 sv = NtNoise2(float2(sa * 0.29, bed * 3.7) + 61.3);
        float fb = saturate(bedF + 0.05 * sv.x), wv = 0.06 + 0.1 * saturate(0.5 + 0.7 * sv.y) + fp * _StabbyRockB.x;
        float3 sr = NtNoise2(float2(sa * lerp(0.4, 1.6, OrgHash(int2((int)bed, 29))), bed * 5.3) + 67.1);
        float scl = smoothstep(0, 0.4, NtNoise2(float2(sa * 0.045, q.y * 0.03) + 73.9).x);
        float seep = fs * (0.3 + 0.7 * bk) * smoothstep(0.2, 0.9, fb) * smoothstep(1, 1 - wv, fb) * smoothstep(0.25, 0.6, sr.x + 0.25 * gw * grain.x) * scl;
        float fe = step(0.45, OrgHash(int2((int)bed, 37)));
        c *= (1 - 0.06 * fsn * layered * saturate(sn)) * (1 - 0.5 * seep * lerp(float3(1, 1.03, 1.08), float3(0.3, 0.6, 0.92), fe));
    }
    float lfa = OrgFade(1.1, fp), lic = (1 - saturate(rlic)) * layered * lfa * smoothstep(-0.2, 0.55, n.y) * smoothstep(0.05, 0.35, drift2.x + 0.35 * gw * grain.x + 0.25 * mn.x);
    c = lerp(c, lerp(dot(c, lw), c, 0.5) * float3(0.96, 1.02, 0.86) * (1.12 + 0.12 * mn.x), 0.3 * lic);
    [branch] if (rlic > 0)
    {
        float clu = smoothstep(-0.1, 0.45, drift.x + 0.6 * drift2.x + 0.2 * mn.x);
        float4 ln = NtRLN3(q + (0.5 / OrgF(2)) * float3(grain.x + mn.x, fine.x, mn.x - grain.x), 2, 47.9, OrgRungW(2, fp));
        float spk = 0.45 * ln.x + 0.35 * fine.x + 0.3 * mn.x + 0.12 * clu + 0.2 * saturate(3 * pcr), lth = 0.5 - 0.2 * saturate(rlic);
        float crust = saturate(2.5 * rlic) * lfa * smoothstep(-0.5, 0.3, n.y) * smoothstep(lth, lth + 0.22, spk) * (1 - pcr) * smoothstep(-0.5, -0.1, 0.5 * fine.x + 0.6 * gw * grain.x);
        float3 lc = lerp(_StabbyRockLichen.rgb, _StabbyRockLichenB.rgb, rlh);
        c = lerp(c, lerp(dot(lc, lw), lc, 0.35 + 0.5 * rlh) * (1 + 0.15 * mn.x + 0.3 * ln.x + 0.25 * gw * grain.x) * lerp(1, pgr, 0.8) * (1 - 1.2 * crust * (1 - crust)), _StabbyRockLichen.w * crust);
        o.grad += 0.4 * crust * (1 - crust) * (0.45 * clu * (1 - clu) * 4 * drift.yzw + 0.3 * mn.yzw) + 0.08 * crust * gw * dg + 0.04 * crust * ln.yzw;
    }
    [branch] if (stone > 0 && (OrgFade(min(ra.w, 0.9), fp) > 0 || OrgRungW(0, fp) > 0))
    {
        float fwt = OrgFade(0.9, fp), frung = OrgRungW(0, fp), fcr = tmFine * frung;
        float4 weather = NtLN3(q, 0.9, 3.3, fwt);
        float4 gate = NtLN3(q, 0.22, 7.7, fcr);
        c *= 1 - stone * 0.06 * fs * saturate(NtLN3((q + float3(0.5 * weather.x, 0, 0.5 * gate.x)) * float3(1, 0.2, 1), OrgF(0), 9.7, fs).x);
        float wx = saturate(0.5 + 0.8 * weather.x), seam = 0, lip = 0;
        [branch] if (fcr > 0)
        {
            float2 pw = q.xz + orgO.xz;
            float3 rg = NtNoise2(pw * (1.0 / 170) + 7.3);
            float2 rcf = floor((pw + 35 * float2(rg.x, 0.5 * rg.z)) * (1.0 / 120));
            int sd = (int)OrgHashU(uint3((uint2)(int2)rcf, 91u));
            float2 pl = q.xz + (orgO.xz - rcf * 120);
            float ha = OrgHash(int3(sd, 1, 93)), hb = OrgHash(int3(sd, 2, 93));
            float2 d1 = normalize(tmJ1 + (ha * 2.4 - 1.2) * tmJ2), p1 = float2(-d1.y, d1.x);
            float2 d2 = normalize(p1 + (hb - 0.5) * 0.6 * d1);
            float dens = saturate(0.15 + 0.5 * steep + 0.3 * saturate(3 * bump.x * ra.w) + 0.3 * (wx - 0.5));
            float wv = 0.18 * gate.x + 0.07 * fwt * weather.x + 0.02 * mn.x, b = bed + bedF, wj = 0.75 + 0.25 * mn.x;
            float w0 = 0.03 * (0.5 + wx), wa = 0.3 * fp;
            float s1 = (dot(pl, d1) + wv) * (1.0 / 3.4), i1 = floor(s1 + 0.5);
            int ia = (int)i1 ^ sd;
            float hj = OrgHash(int3(ia, 7, 101)), hk = OrgHash(int3(ia, 8, 101));
            float e1 = s1 - i1 - (hj - 0.5) * 0.4, m1 = i1 - (e1 < 0 ? 1 : 0);
            float sp1 = 2 + floor(hk * 2.99), gv = (b + floor(hj * sp1)) / sp1, g1 = floor(gv), fv = gv - g1;
            float tj = dot(pl, p1) * (1.0 / 9) + hj * 5.3, j1 = floor(tj), ft = tj - j1;
            float hs = OrgHash(int3(ia, (int)j1, (int)g1 * 4 + 1)), hs2 = OrgHash(int3(ia, (int)j1, (int)g1 * 4 + 2));
            e1 += (hs2 - 0.5) * 0.06;
            float ta = 0.35 * frac(hs2 * 7.1), tb = 1 - 0.35 * frac(hs2 * 13.7);
            float tap = smoothstep(ta, ta + 0.2, ft) * smoothstep(tb, tb - 0.2, ft) * lerp(1, smoothstep(0, 0.3, fv) * smoothstep(1, 0.7, fv), step(0.5, frac(hs * 9.7)));
            float c1 = dot(n.xz, d1), sn1 = sqrt(saturate(1 - c1 * c1)), ws1 = wj * w0 * lerp(0.6, 1.4, frac(hs * 3.3)) * lerp(0.45, 1, tap);
            float a1 = smoothstep(hs - 0.1, hs + 0.1, 0.9 * dens) * tap * smoothstep(0.2, 0.5, sn1) * ws1 / (ws1 + wa);
            float r1 = abs(e1) * 3.4 / (max(sn1, 0.2) * (ws1 + wa)), tc1 = saturate(r1);
            float k1 = a1 * (1 - tc1 * tc1 * (3 - 2 * tc1));
            float3 nj = float3(d1.x, 0, d1.y);
            float sj = e1, tj2 = tc1, aj = a1, sj2 = sn1, rj = r1, kx = k1;
            float s2 = (dot(pl, d2) + 0.12 * gate.x - 0.07 * fwt * weather.x - 0.02 * mn.x) * (1.0 / 2.6), i2 = floor(s2 + 0.5);
            int ib = (int)i2 ^ (sd * 3 + 1);
            float hc = OrgHash(int3(ib, 9, 103));
            float sp2 = 1 + floor(hc * 2.99), g2 = floor((b + floor(frac(hc * 5.7) * sp2)) / sp2);
            float hm = OrgHash(int3(ib, (int)m1, (int)g2 * 4 + 3));
            float e2 = s2 - i2 - (hc - 0.5) * 0.4 + (frac(hm * 11.3) - 0.5) * 0.08;
            float c2 = dot(n.xz, d2), sn2 = sqrt(saturate(1 - c2 * c2)), ws2 = 0.8 * wj * w0 * lerp(0.6, 1.3, frac(hm * 3.9));
            float a2 = smoothstep(hm - 0.1, hm + 0.1, 0.55 * dens) * smoothstep(0.2, 0.5, sn2) * ws2 / (ws2 + wa);
            float r2 = abs(e2) * 2.6 / (max(sn2, 0.2) * (ws2 + wa)), tc2 = saturate(r2);
            float k2 = a2 * (1 - tc2 * tc2 * (3 - 2 * tc2));
            if (k2 > kx) { nj = float3(d2.x, 0, d2.y); sj = e2; tj2 = tc2; aj = a2; sj2 = sn2; rj = r2; }
            kx = max(kx, k2);
            float kb = floor(b + 0.5);
            float bw = 0.11 * NtNoise2(pw * (1.0 / 2.9) + kb * float2(17.3, 5.9)).x + 0.035 * NtNoise2(pw * (1.0 / 1.2) + kb * float2(3.1, 23.7) + 41.3).x;
            float eb = b - kb + bw + 0.05 * gate.x + 0.07 * fwt * weather.x + 0.04 * mn.x;
            int ic = (int)kb ^ (sd * 5 + 2);
            float hr0 = OrgHash(int3(ic, 11, 107));
            float tp = sa * (1.0 / 7) + hr0 * 4.1, jp = floor(tp), fq = tp - jp;
            float hp = OrgHash(int3(ic, (int)jp, 109));
            float tq = smoothstep(0, 0.25, fq) * smoothstep(1, 0.6 + 0.3 * frac(hp * 5.3), fq);
            float ws3 = 0.9 * wj * w0 * lerp(0.7, 1.3, frac(hp * 7.7)) * lerp(0.45, 1, tq);
            float a3 = step(0.5, hr0) * smoothstep(hp - 0.1, hp + 0.1, 0.6 * dens) * tq * smoothstep(0.25, 0.55, nl) * ws3 / (ws3 + wa);
            float r3 = abs(eb) / (_StabbyRockB.x * max(nl, 0.2) * (ws3 + wa)), tc3 = saturate(r3);
            float k3 = a3 * (1 - tc3 * tc3 * (3 - 2 * tc3));
            if (k3 > kx) { nj = float3(0, 1, 0); sj = eb; tj2 = tc3; aj = a3; sj2 = nl; rj = r3; }
            float hl = saturate(1 - 0.09 * rj);
            float sl = saturate((rj - 0.85) * 1.25);
            seam = fcr * (0.25 * max(kx, k3) + 0.5 * wx * aj * hl * hl);
            lip = fcr * aj * 16 * sl * sl * (1 - sl) * (1 - sl);
            o.grad += stone * fcr * 0.6 * aj * (6 * tj2 * (1 - tj2) + 0.12 * 40 * sl * (1 - sl) * (1 - 2 * sl)) * (sj < 0 ? -1 : 1) * (nj - n * dot(n, nj)) / max(sj2, 0.2);
        }
        float pit = smoothstep(0.1, 0.6, -bump.x * ra.w - 0.25 * fwt * weather.x);
        c *= 1 + stone * (0.12 * fwt * weather.x - (0.5 + 0.5 * wx) * (seam + 0.06 * (1 - tmFine) * frung) - 0.12 * pit + 0.06 * lip);
        o.grad += stone * 0.06 * fwt * weather.yzw;
    }
    [branch] if (vg > 0 && !TmP(1) && OrgFade(1.0 / 6, fp) > 0) TmWallDetail(q, n, fp, cq, vg, gw * grain.x, mc.w, c, o.grad);
    o.albedo = c;
    [branch] if (tmVariant.x > 0) TmVary(o, wp, fp);
    return o;
}

TmOut TmRock(float3 wp, float3 n, float3 v, float fp, float off, float2 dux, float2 duy)
{
    return TmRock(wp, n, v, fp, off, dux, duy, 0);
}

float3 TmBlade(float2 p, float2 d, float f, float3 w, out float2 grad)
{
    float2 du = round(d * f * 410) * (1.0 / 1024), dv = round(float2(-d.y, d.x) * f * 1024) * (1.0 / 1024);
    float2 ot = orgO.xz * (1.0 / 1024);
    float3 n = NtNoise2(float2(dot(p, du), dot(p, dv)) + w.x * float2(0.3, 0.6), int2(dot(ot, du * 1024), dot(ot, dv * 1024)));
    grad = n.y * (du + 0.3 * w.yz) + n.z * (dv + 0.6 * w.yz);
    return n;
}

float TmChroma(float3 c)
{
    float hi = max(c.r, max(c.g, c.b));
    return (hi - min(c.r, min(c.g, c.b))) / max(hi, 1e-3);
}

float4 TmTone(float2 wa, float2 uv, float fp)
{
    float2 f;
    uint4 codes = (uint4)TmFieldTexels(uv, f);
    float4 t0 = _StabbyTones[codes.x], t1 = _StabbyTones[codes.y], t2 = _StabbyTones[codes.z], t3 = _StabbyTones[codes.w];
    float3 kb = float3(1, 256, 65536) * 255;
    float4 w = TmBorderWeights(f, round(float4(dot(t0.rgb, kb), dot(t1.rgb, kb), dot(t2.rgb, kb), dot(t3.rgb, kb))));
    float4 tn = w.x * t0 + w.y * t1 + w.z * t2 + w.w * t3;
    float4 r = 0;
    [branch] if (tn.a > 0.004)
    {
        float tw = _StabbyStrataWobble.w, ft = OrgFade(tw * 3.1, fp);
        float tm = 0.65 * NtNoise2(wa * tw * 1.3 + 71.3).x + 0.35 * ft * NtNoise2(wa * tw * 3.1 + 17.9).x;
        r = float4(ToLinear(tn.rgb / tn.a), tn.a * smoothstep(-0.3, 0.5, tm));
    }
    return r;
}

float TmCoatF() { return OrgF(-2); }

float3 TmCoatBump(float2 p, float fp) { return NtFbm2(p, TmCoatF(), 1, 3, fp); }

float GrassEdgeFade(float dr) { return smoothstep(1, 0.35, dr); }

float3 TmSoilTone(float3 base)
{
    float cold = 1 - smoothstep(0.22, 0.42, TmChroma(base));
    float3 soil = lerp(base, TmSoilRgb, 0.5 * (1 - tmGA));
    return lerp(soil, dot(soil, Luma) * float3(1.02, 1.0, 0.9), 0.5 * cold * (1 - tmGA));
}

float4 TmFleck(float2 p, float2x2 m, float f, float fp, int salt, float rMin, float rMax, float share)
{
    float w = TmNearK() * OrgFade(4 * f, fp);
    if (w <= 0) return 0;
    float2 q = mul(m, p) * f, fl = floor(q);
    int2 c = (int2)fl + (int2)(mul(m, orgO.xz) * f);
    float4 hs = OrgMix4(((uint)c.x * 0x8da6b343u ^ (uint)c.y * 0xd8163841u) ^ ((uint)salt + uint4(0, 1, 2, 3)) * 0xcb1ab31fu) * (1.0 / 4294967296.0);
    if (hs.w > share) return 0;
    float2 u = normalize(OrgGrad(c + int2(salt, 0)) + 1e-4), e = q - fl - (0.3 + 0.4 * hs.xy);
    float r = lerp(rMin, rMax, hs.z * hs.z), st = 1 + hs.w / share;
    float2 a = float2(dot(e, u), dot(e, float2(-u.y, u.x)) * st);
    float2 e2 = e - u * r * 0.6;
    float d = min(length(a), 1.3 * length(e2));
    float in1 = saturate((r - d) / max(fp * f, 0.04) + 0.5);
    float2 gq = -e * in1 / r;
    return w * float4(in1 * (hs.x * 2 - 1), mul(gq, m), in1);
}

float2 TmPatchTurn(float2 pa) { return mul(float2x2(0.8, -0.6, 0.6, 0.8), pa) * _StabbyStrataWobble.w; }

float3 TmTone(float3 a, float3 t)
{
    a *= t.x;
    float lum = dot(a, Luma);
    return lerp(lerp(a, lum * float3(1.22, 1.07, 0.84), t.y), lum * float3(0.9, 1.0, 1.06), t.z);
}

float2 TmGroundPatch(float2 pa)
{
    float2 q = TmPatchTurn(pa);
    float land = 0.55 * NtNoise2(q * 0.055 + 3.7).x + 0.45 * NtNoise2(q * 0.16 + 21.3).x;
    tmLand = land;
    float m = 0.6 * NtNoise2(q * 0.31 + 12.9).x + 0.4 * NtNoise2(q * 0.9 + 47.1).x;
    tmMid = NtNoise2(q * 0.11 + 71.9).x;
    float sun = clamp(5 * tmShore.y * tmShore.z, -1, 1);
    float damp = 0.8 * land + 0.45 * m + clamp(14 * tmCurv, -0.45, 0.45) + clamp(40 * tmCurvL, -0.5, 0.5) - 2.5 * max(tmSteep - 0.12, 0) - 0.35 * sun;
    return float2(smoothstep(0.05, 0.4, damp), smoothstep(-0.05, -0.4, damp));
}

float2 TmGrassPatch(float2 pa, float2 wd, float fp)
{
    float2 q = TmPatchTurn(pa);
    float wf = OrgFade(_StabbyStrataWobble.w * 2, fp), worn = 0, drift = 0;
    [branch] if (wf > 0) worn = wf * smoothstep(0.3, 0.75, NtNoise2(q * 2.1 + 31.3).x + 0.5 * NtNoise2(q * 5.3 + 7.1).x - 0.6 * wd.x + 3 * max(-tmCurv, 0));
    [branch] if (wd.y > 0) worn = max(worn, 0.75 * wd.y * smoothstep(0.05, 0.45, NtNoise2(q * 0.6 + 5.5).x + 25 * max(-tmCurvL, 0)));
    [branch] if (wd.y < 1) drift = smoothstep(0.15, 0.5, NtNoise2(q * 1.2 + 63.7).x) * (1 - wd.y);
    return float2(worn, drift);
}

static int tmSide;
static float3 tmFace;

float3 TmGrassGreen(float3 base)
{
    float lum = dot(base, Luma);
    float3 g = lerp(lum.xxx, base, 0.72) * float3(0.97, 0.93, 0.8);
    float dry = smoothstep(0.6, 1.0, base.r / max(base.g, 1e-3));
    return lerp(g, dot(g, Luma) * float3(1.08, 0.98, 0.66), 0.4 * dry);
}

TmOut TmGrass(float3 wp, float3 base, float fp, float4 A, float4 B, float3 cb)
{
    float2 p = wp.xz, pa = p + orgO.xz;
    float3 bump = A.x * cb;
    float fc = OrgFade(B.y, fp), ft = TmNearK() * OrgFade(B.y * 2.6, fp);
    float3 clump = NtLN2(p, B.y, 3.7, fc);
    float3 tuft = NtLN2(p, B.y * 2.6, 8.3, ft);
    float fb = TmNearK() * OrgRungW(3, fp) * (TmP(4096) ? 0 : 1);
    float3 blade = NtLN2(p, OrgF(3), 5.9, fb);
    float3 g2 = float3(bump.y + B.x * (fc * clump.y + 0.5 * ft * tuft.y), 0, bump.z + B.x * (fc * clump.z + 0.5 * ft * tuft.z));
    g2 += A.z * fb * float3(blade.y, 0, blade.z);
    float3 green = TmGrassGreen(base);
    float hv = fc * clump.x + 0.12 * NtNoise2(pa * _StabbyStrataWobble.w * 1.3 + 23.7).x;
    green *= 1 + 0.06 * hv * float3(1, 0.15, -1);
    float w = _StabbyStrataWobble.w;
    float hn = 0.65 * NtNoise2(pa * w * 2.7 + 5.3).x + 0.35 * NtNoise2(pa * w * 0.6 + 1.9).x;
    float3 c = green * (1 + B.w * 0.5 * hn);
    float fpa = OrgFade(w, fp);
    c *= 1 + 0.2 * _StabbyStrataWobble.z * fpa * NtN2(pa * w, fpa).x;
    c *= 1 - 0.3 * fc * (1 - smoothstep(-0.5, 0.3, clump.x));
    c *= 1 + 0.3 * B.w * ft * (smoothstep(-0.6, 0.6, tuft.x) - 0.5);
    float bl = smoothstep(-0.45, 0.45, blade.x);
    c *= 1 + B.w * 1.8 * fb * (bl - 0.5);
    c = lerp(c, green * 1.2, fb * 0.35 * saturate(blade.x * 2 - 1.2) * saturate(B.w * 4));
    float4 gp = tmGP * float4((1 - tmGA).xx, 1, 1 - tmGA);
    c *= lerp(1, float3(0.66, 0.76, 0.7), gp.x);
    c = lerp(c, dot(c, Luma) * float3(1.45, 1.27, 0.8), 0.55 * gp.y);
    c = lerp(c, c * float3(0.92, 1.0, 1.06), 0.5 * gp.w);
    float4 fl = TmFleck(p, float2x2(1, 0.4, -0.4, 1), 3.3, fp, 131, 0.08, 0.2, 0.35 * gp.w);
    c = lerp(c, fl.x > 0.3 ? float3(0.62, 0.52, 0.66) : fl.x > -0.2 ? float3(0.78, 0.78, 0.7) : float3(0.75, 0.66, 0.24), saturate(fl.w) * 0.7);
    float dirt = 0.6 * gp.z;
    c = lerp(c, TmSoilTone(base) * 0.75, dirt);
    TmOut o;
    o.grad = g2 * (1 - 0.6 * dirt);
    o.albedo = c;
    return o;
}

float3 TmSnowAlbedo(float hollow)
{
    float3 s = float3(0.84, 0.88, 0.93);
    return lerp(s, s * float3(0.84, 0.91, 1.0), saturate(hollow));
}

float TmSnowLie(float2 p, float hollow, float amount, float fp)
{
    float fm = OrgFade(0.16, fp);
    float s = NtLN2(p, 0.045, 81.3, 1).x + 0.5 * fm * NtLN2(p, 0.16, 83.9, fm).x + 0.8 * hollow;
    float t = 1 - 2.2 * amount, e = 0.14 + 0.15 * (1 - fm);
    return amount > 0 ? smoothstep(t - e, t + e, s) : 0;
}

float3 TmLichen(float2 p, float3 c, float fp, float share)
{
    float fl = TmNearK() * OrgRungW(2, fp);
    [branch] if (fl <= 0) return c;
    float clump = saturate(1.6 * NtLN2(p, 0.37, 63.1, 1).x);
    float2 q = p + 0.16 * float2(NtLN2(p, 1.4, 61.7, 1).x, NtLN2(p, 1.4, 65.3, 1).x) + 0.035 * float2(NtLN2(p, OrgF(1), 67.9, fl).x, NtLN2(p, OrgF(1), 69.1, fl).x);
    float sh = share * clump;
    float4 a = TmFleck(q, float2x2(1, 0.3, -0.3, 1), 4.1, fp, 71, 0.04, 0.34, sh * 0.6);
    float4 b = TmFleck(q, float2x2(1, -0.5, 0.5, 1), 9.7, fp, 77, 0.05, 0.32, sh * 1.4);
    float4 m = a.w >= b.w ? a : b;
    float4 d = TmFleck(q, float2x2(1, 0.8, -0.8, 1), 21, fp, 83, 0.08, 0.38, sh * 2);
    m = m.w >= d.w ? m : d;
    float tex = 0.6 + 0.4 * NtLN2(p, OrgF(2), 73.3, fl).x;
    float op = 0.4 * m.w * fl * tex * (0.55 + 0.45 * abs(m.x) / max(m.w, 1e-3));
    TM_DBGMAX(32, op)
    return lerp(c, lerp(c, float3(0.36, 0.37, 0.3), 0.5), op);
}

void TmBlocks(float2 p, float f, float salt, float fp, float tilt, float3 nw)
{
    float w = OrgFade(f, fp);
    [branch] if (w > 0)
    {
        float2 edge;
        float3 c = OrgCellEdge2(p, f, salt, 0.95, edge);
        float t = saturate(c.y / (0.16 + 0.12 * nw.x)), gap = (1 - t) * (1 - t);
        tmBroken.x *= 1 - w * (0.6 * gap - 0.35 * (c.z - 0.5));
        tmBroken.yz += w * tilt * (frac(c.z * float2(17.31, 71.93)) - 0.5 + 0.25 * nw.yz - 1.4 * (1 - t) * edge);
    }
}

void TmBrokenAt(float2 p, float fp)
{
    tmBroken = float3(1, 0, 0);
    float amount = TmRelief().y;
    [branch] if (amount > 0.01 && OrgFade(OrgF(-1), fp) > 0)
    {
        float3 nw = NtL2(p, 1.7 * OrgF(0), 53.7);
        float2 q = p + 0.3 / OrgF(0) * nw.x * float2(1, -0.7);
        TmBlocks(q, OrgF(-1), 53.7, fp, 0.3, float3(nw.x, 0, 0));
        [branch] if (TmNearK() > 0)
        {
            TmBlocks(q, OrgF(0), 59.3, fp, 0.5, nw);
            TmBlocks(q, OrgF(1), 67.1, fp, 0.5, float3(-nw.x, 0, 0));
        }
        tmBroken = lerp(float3(1, 0, 0), tmBroken, amount);
    }
}

#include "Assets/Viewer/Shaders/StoneBed.hlsl"

static const float TmStoneShare = 0.16;

float TmSoilStones(float4 G)
{
    float2 rel = TmRelief();
    float bx = _StabbyCoatB[1].x * (0.25 + 1.45 * G.y - 0.25 * G.w) * rel.x * saturate(1 - 2 * rel.y);
    return bx * lerp(1, tmStones, tmGK.y) * (1 - StoneBedW());
}

float3 TmStoneTone(float3 base, float own, float tint, float t)
{
    float3 stone = lerp(float3(0.32, 0.29, 0.25), float3(0.22, 0.2, 0.18), tint * 2 + 0.5);
    stone = lerp(stone, lerp(float3(0.44, 0.41, 0.36), float3(0.21, 0.19, 0.17), tint * 2 + 0.5), tmGK.y);
    stone = lerp(stone, base * (1.1 + 0.6 * t), 0.5 * tmGK.z);
    return lerp(stone, base * (1.15 + 0.7 * t), own);
}

float TmStoneRest(float bx, float dn, float w1, float w2)
{
    float s = TmStoneShare * saturate(dn) * saturate(10 * bx / max(_StabbyCoatB[1].x, 1e-4));
    return 1 - (1 - s * (1 - w1)) * (1 - s * (1 - w2));
}

TmOut TmSoil(float3 wp, float3 n, float3 v, float3 base, float fp, float4 A, float4 B, float3 cb)
{
    float2 p = wp.xz;
    float4 G = tmGA * tmGK;
    float2 rel = TmRelief();
    float own = saturate(TmOwn());
    float gx = 1 - dot(G.yzw, 1), dn = (0.3 + dot(G.yzw, float3(0.7, -0.1, 0.7))) * tmStrewn;
    float bx = TmSoilStones(G);
    float big = 0;
    [branch] if (tmCave > 0)
    {
        float near = saturate(2.5 * (1 - n.y) + 8 * tmCurv);
        float pm = NtLN2(wp.xz, 0.45, 87.3, 1).x + 0.4 * NtLN2(wp.xz, 1.3, 89.1, OrgFade(1.3, fp)).x;
        bx *= lerp(1, smoothstep(0.1, 0.7, 0.15 + 0.8 * near + 0.9 * pm), tmCave);
        big = tmCave * smoothstep(0.2, 0.8, 1.3 * near + 0.8 * pm);
    }
    float fpk = TmNearK() * OrgFade(B.y, fp);
    float2 gp, gq, so = 0;
    TmStoneField sw = (TmStoneField)0;
    [branch] if (bx > 0 && fpk + tmCave > 0) sw = TmStoneWarp(p);
    float ring, tint, ring2, tint2;
    [branch] if (fpk > 0 && bx > 0) so = TmPebbleSight(sw, TmNearK() * v.xz / max(dot(v, n), 0.3), bx, dn, fp);
    p += so;
    float h1 = 0, h2 = 0, fq = TmNearK() * OrgFade(B.y * 2.3, fp);
    gp = 0; gq = 0; ring = 0; ring2 = 0; tint = 0; tint2 = 0;
    [branch] if (fpk > 0 && bx > 0) h1 = TmPebbles(sw, so, B.y, bx * fpk, dn, 21, gp, ring, tint);
    [branch] if (fq > 0 && bx > 0) h2 = TmPebbles(sw, so, B.y * 2.3, bx * fq, dn, 41, gq, ring2, tint2);
    [branch] if (big > 0 && bx > 0)
    {
        float2 g0;
        float r0, t0, f0 = TmNearK() * OrgFade(B.y * 0.45, fp);
        float h0 = TmPebbles(sw, so, B.y * 0.45, bx * f0 * big, 1, 61, g0, r0, t0);
        if (h0 > max(h1, h2)) { h1 = h0; gp = g0; ring = r0; tint = t0; fpk = f0; }
    }
    TM_DBGMAX(37, saturate(max(h1, h2) / max(B.x, 1e-4)))
    float3 clod = A.x * cb * (1 - 0.3 * G.z - 0.6 * G.w) * rel.x;
    float fg = TmNearK() * OrgRungW(2, fp), ga = A.z * fg * (1 + 0.8 * G.x - 0.4 * G.z - 0.65 * G.w) * (1 + 0.5 * tmCave);
    float fl = TmNearK() * OrgRungW(1, fp), fc = TmNearK() * OrgRungW(3, fp);
    float3 patch = NtLN2(p, OrgF(-1), 33.7, fl), lump = NtLN2(p, OrgF(1), 15.7, fl), grain = NtLN2(p, OrgF(2), 9.1, fg), crumb = NtLN2(p, OrgF(3), 21.3, fc);
    float loose = smoothstep(-0.35, 0.35, patch.x + 0.3 * lump.x), crease = fl * loose * smoothstep(0.16, 0, abs(lump.x + 0.25 * grain.x));
    float2 g = clod.yz + (h1 >= h2 ? gp : gq) + ga * ((0.04 + 0.17 * loose) * (lump.x < 0 ? -1 : 1) * lump.yz + (0.06 + 0.12 * loose) * grain.yz + 0.12 * fc * crumb.yz);
    float cold = 1 - smoothstep(0.22, 0.42, TmChroma(base));
    float3 soil = TmSoilTone(base);
    float3 c = soil * (1 + ga * (0.35 * grain.x + 0.6 * fc * crumb.x + 0.35 * lump.x)) * (1 - 0.2 * crease * (1 - 0.65 * G.w)) * (1 + 0.16 * fl * patch.x * float3(1, 0.85, 0.6)) * (1 + (0.6 - 0.4 * cold) * clod.x * TmCoatF());
    float pw = h1 >= h2 ? fpk * step(1e-6, h1) : fq * step(1e-6, h2);
    float t = h1 >= h2 ? tint : tint2;
    tmPebble = pw;
    pw += (1 - pw) * TmStoneRest(bx, dn, fpk, fq);
    float3 stone = TmStoneTone(base, own, tint, t);
    c = lerp(c, stone * (1 + B.w * t * (1 - 0.5 * tmCave)), pw * (1 - 0.4 * tmCave) * (1 - 0.6 * gx));
    c *= 1 - 0.2 * (1 - 0.7 * tmCave) * max(ring * fpk, ring2 * fq) * (1 - pw);
    StoneBedApply(wp.xz, v, n, fp, c, g);
    c *= tmBroken.x;
    g += tmBroken.yz;
    [branch] if (cold > 0.01)
    {
        c = lerp(c, TmLichen(p, c, fp, 0.3 * (1 - own)), cold);
        float lie = TmSnowLie(p, saturate(-clod.x * TmCoatF() * 4), cold * 0.5 * smoothstep(620, 950, TmTurn(wp, tmSide).y), fp);
        TM_DBGMAX(40, lie)
        c = lerp(c, TmSnowAlbedo(saturate(-clod.x * TmCoatF() * 4)), lie);
        g *= 1 - 0.8 * lie;
    }
    float2 pt = tmGP.xy * (1 - tmCalm);
    c *= lerp(1, 0.72, pt.x);
    c = lerp(c, dot(c, Luma) * float3(1.3, 1.2, 1.0), 0.45 * pt.y * smoothstep(0.93, 0.84, (c.r - c.b) / max(c.r, 1e-3)));
    TmOut o;
    o.grad = float3(g.x, 0, g.y);
    o.albedo = c;
    return o;
}

float TmSwash(float2 p, float hw, float fp, inout float2 g)
{
    float rel = tmShore.w * smoothstep(-0.35, 0.05, hw) * smoothstep(1.45, 0.65, hw), r = 0;
    [branch] if (rel > 0.01) rel *= 1 - TmPlume(p + orgO.xz, sampler_StabbyWaterAtlas).b;
    [branch] if (rel > 0.01)
    {
        float d = hw / tmShore.z, dp = max(d, 0);
        float fw = OrgFade(0.45, fp), fv = OrgFade(1.4, fp);
        float3 w0 = NtLN2(p, 0.06, 71.3, 1), w1 = NtLN2(p, 0.45, 73.9, fw), w2 = NtLN2(p, 1.4, 75.1, fv);
        float lam0 = 0.42, k = 0.075, lam = lam0 + k * dp;
        float dw = d + 0.7 * lam * w0.x + 0.28 * fw * w1.x + 0.07 * fv * w2.x;
        float2 gd = tmShore.xy + 0.7 * lam * 0.06 * w0.yz + 0.28 * 0.45 * fw * w1.yz + 0.07 * 1.4 * fv * w2.yz;
        float s = dw < 0 ? dw / lam0 : log(1 + k * dw / lam0) / k;
        float li = floor(s), x = (frac(s) - 0.5) * lam;
        float hi = OrgHash(int3((int)li, 0x5a1, 3));
        float br = NtLN2(p, 0.16 + 0.1 * hi, 77.7 + 9.13 * hi, 1).x;
        float gap = smoothstep(-0.05, 0.45, br + 0.4 * hi - 0.1 + 0.35 * fw * w1.x);
        float crisp = smoothstep(16, 1, dp);
        float wid = max(lam * (0.045 + 0.05 * hi) * (0.75 + 0.45 * fv * w2.x) * (1 + 1.4 * (1 - crisp)), 0.02);
        wid *= 1.6;
        float wx = x > 0 ? 0.8 * wid : wid, e = exp(-x * x / (wx * wx));
        float fl = OrgFade(0.3 / wid, fp);
        float amp = rel * gap * (0.3 + 0.7 * crisp) * (0.6 + 0.8 * hi) * (0.75 + 0.25 * fw * w1.y);
        r = amp * lerp(min(1, 1.3 * wid / lam), e, fl);
        g += amp * fl * 0.007 * (-2 * x / (wx * wx)) * e * gd;
    }
    TM_DBGMAX(39, r)
    return r;
}

TmOut TmSand(float3 wp, float3 n, float3 v, float3 base, float fp, float shore, float hw, float4 A, float4 B, float3 cb)
{
    float2 p = wp.xz, wind = _StabbySurface.zw;
    float f = B.y * 0.3, k0 = frac(dot(orgO.xz, wind) * f);
    float3 un = TmTurn(n, tmSide);
    float calm = saturate((un.y - 0.85) / 0.1) * saturate(1 - 6 * max(0, dot(un.xz, wind))) * TmNearK() * OrgFade(f * 4, fp);
    float3 warp = NtN2((p + orgO.xz) * f * 0.1 + 13.1, calm);
    float3 patch = NtLN2(p, 0.15, 17.3, 1);
    float dn = NtLN2(p, 0.045, 23.9, 1).x;
    float dune = smoothstep(0.5, 3.2, hw + 1.3 * dn + 0.5 * patch.x) * (1 - 0.6 * shore);
    float rip = smoothstep(0.2, 5, hw + 1.5 * dn + 0.7 * patch.x) * (1 - 0.5 * shore);
    float wpk = 1 - rip;
    float warm = dune * smoothstep(0.36, 0.5, (base.r - base.b) / max(base.r, 1e-3));
    float ripple = B.x * calm * 1.2 * rip * rip * (3 - 2 * rip) * cos(6.2831853 * (dot(p, wind) * f + k0 + 0.5 * warp.x));
    float3 bump = A.x * cb;
    float fg = TmNearK() * OrgRungW(2, fp);
    float3 grain = NtLN2(p, OrgF(2), 2.9, fg);
    float fp0 = TmNearK() * OrgRungW(0, fp), fp1 = TmNearK() * OrgRungW(1, fp);
    float3 pk0 = NtLN2(p, OrgF(0), 61.3, fp0), pk1 = NtLN2(p, OrgF(1), 63.7, fp1);
    float lump = smoothstep(-0.2, 0.6, pk0.x + 0.4 * pk1.x);
    float2 g = bump.yz + ripple * (wind + 0.05 * f * warp.yz) + 0.3 * A.z * fg * grain.yz;
    g += (0.012 + 0.05 * wpk) * (fp0 * (0.6 + 0.8 * lump) * pk0.yz + 0.7 * fp1 * pk1.yz) + (0.01 + 0.035 * wpk) * fg * grain.yz;
    float fm = TmNearK() * OrgRungW(1, fp);
    float3 mid = NtLN2(p, OrgF(1), 5.7, fm);
    float3 sand = lerp(base, ToLinear(_StabbySand.rgb), (1 - 0.5 * dune) * (1 - tmGA)) * lerp(1, float3(1.03, 0.95, 0.78), warm * (1 - tmGA));
    float3 c = sand * (1 + A.z * fg * grain.x) * (1 + B.w * patch.x) * (1 + 0.5 * B.w * fm * mid.x * float3(1, 1, 0.8));
    float sw = TmSwash(p, hw, fp, g);
    c *= (1 - sw * float3(0.11, 0.12, 0.14)) * (1 + 0.04 * wpk * fp1 * pk1.x);
    TmOut o;
    o.grad = float3(g.x, 0, g.y);
    o.albedo = c;
    return o;
}

TmOut TmSnow(float3 wp, float3 n, float3 base, float fp, float4 A, float4 B, float3 cb)
{
    float2 p = wp.xz, pa = p + orgO.xz, wind = _StabbySurface.zw, side = float2(-wind.y, wind.x);
    float3 drift = A.x * cb;
    float fs = OrgFade(B.y, fp);
    float3 sz = NtN2(float2(dot(pa, wind) * B.y * 0.3, dot(pa, side) * B.y) + 7.7, fs);
    float ridge = 1 - abs(sz.x), sgn = sz.x >= 0 ? -1 : 1;
    float2 sg = sgn * (sz.y * 0.3 * wind + sz.z * side);
    float fg = TmNearK() * OrgRungW(2, fp);
    float3 grain = NtLN2(p, OrgF(2), 4.4, fg);
    float hd = drift.x * TmCoatF();
    float hollow = saturate(-hd * 3) + 0.4 * fs * (1 - ridge);
    float fb = OrgFade(0.7, fp), ff = TmNearK() * OrgRungW(0, fp), fx = TmNearK() * OrgRungW(1, fp);
    float bm = NtLN2(p, 0.7, 85.1, fb).x;
    float fn = NtN2(float2(dot(pa, wind) * 0.9, dot(pa, side) * 2.6) + 3.1, ff).x;
    float fx3 = NtLN2(p, OrgF(1), 87.3, fx).x;
    float conv = clamp(-10 * tmCurv, -0.7, 0.7) + 1.4 * hd + 0.45 * fs * (ridge - 0.5) + 1.2 * (1 - n.y) - 0.3 * dot(n.xz, wind) - 0.6 * dot(drift.yz, wind);
    float sv = 0.22 * NtLN2(p, 0.045, 81.3, 1).x - conv + 0.2 * fb * bm + 0.13 * ff * fn + 0.07 * fx * fx3;
    float ft = TmNearK() * OrgFade(1.7, fp), fh = OrgFade(0.33, fp), f1 = OrgFade(0.9, fp), f2 = TmNearK() * OrgRungW(0, fp), f3 = TmNearK() * OrgRungW(1, fp);
    float3 tuft = NtLN2(p, 1.7, 44.1, ft);
    sv += 0.09 * fg * grain.x - 0.12 * ft * tuft.x;
    float e = 0.1 + 0.3 * saturate(1.5 * fp), sd = sv + 0.42;
    float lie = smoothstep(-e, e, sd);
    float3 snow = TmSnowAlbedo(saturate(hollow) * (0.5 + B.w * 4)) * (1 + A.z * fg * grain.x * 0.5);
    snow *= lerp(0.58, 1, saturate(sd / (3 * e))) * lerp(1, base / float3(0.84, 0.88, 0.93), tmGA);
    float w5 = OrgFade(OrgF(-5), fp), w4 = OrgFade(OrgF(-4), fp);
    float3 s5 = NtLN2(p, OrgF(-5), 91.3, w5);
    float3 s4 = NtN2(float2(dot(pa, wind) * 0.35, dot(pa, side)) * OrgF(-4) + 9.3, w4);
    float scour = saturate(1.2 * w5 * s5.x + 0.8 * w4 * (0.5 - abs(s4.x)) - 6 * tmCurv - 1.5 * dot(n.xz, wind));
    float pool = saturate(-1.2 * w5 * s5.x + 6 * tmCurv);
    snow *= lerp(1, float3(0.87, 0.89, 0.92), scour);
    snow *= lerp(1, float3(0.88, 0.95, 1.04), pool);
    float2 gh = 0.5 * drift.yz + 0.4 * B.x * ft * tuft.yz + 0.3 * A.z * fg * grain.yz;
    float2 gs = drift.yz + B.x * fs * sg + 0.3 * A.z * fg * grain.yz + 0.07 * w5 * s5.yz + 0.04 * w4 * (s4.y * 0.35 * wind + s4.z * side);
    float2 g = lerp(gh, gs, lie);
    float hv = NtLN2(p, 0.33, 46.7, fh).x, m1 = NtLN2(p, 0.9, 51.3, f1).x;
    float3 heath = lerp(float3(0.15, 0.15, 0.072), float3(0.178, 0.13, 0.08), saturate(0.5 + 0.9 * fh * hv + 0.5 * f1 * m1));
    float m2 = NtLN2(p, OrgF(0), 53.9, f2).x;
    heath = lerp(heath, float3(0.2, 0.115, 0.068), saturate(1.6 * f2 * (m2 - 0.2)) * saturate(0.5 + f1 * m1));
    float m3 = NtLN2(p, OrgF(1), 57.1, f3).x;
    heath = lerp(heath, float3(0.155, 0.17, 0.07), 0.6 * saturate(2 * f3 * (m3 - 0.3)) * saturate(0.5 - f1 * m1));
    heath *= (1 + B.w * 3 * ft * tuft.x) * (1 + 0.16 * f3 * m3) * (1 + A.z * fg * grain.x * 0.3);
    heath = TmLichen(p, heath, fp, 0.22);
    heath *= 1 - 0.3 * smoothstep(-3 * e, -e, sd) * (1 - lie);
    TmOut o;
    o.grad = float3(g.x, 0, g.y);
    o.albedo = lerp(heath, snow, lie);
    return o;
}

void TmAdd(inout TmOut acc, TmOut m, float w)
{
    acc.albedo += m.albedo * w;
    acc.grad += m.grad * w;
}

float3 TmMicro(float2 p, float fp, float flat)
{
    float f0 = flat * OrgFade(0.125, fp), f1 = OrgFade(0.333, fp), f2 = OrgFade(1.43, fp), f3 = TmNearK() * OrgRungW(1, fp);
    float3 h = f0 * NtLN2(p, 0.125, 61.3, f0);
    float3 s = f1 * NtLN2(p, 0.333, 41.7, f1);
    float3 c = f2 * NtLN2(p, 1.43, 5.3, f2);
    float3 g = f3 * NtLN2(p, OrgF(1), 17.3, f3);
    float2 d = 0.1 * h.yz + 0.07 * s.yz + 0.01 * c.yz + 0.04 * g.yz;
    return float3(0.05 * h.x + 0.1 * s.x + 0.6 * c.x + 0.5 * g.x, d);
}

TmOut TmEarth(float3 wp, float3 n, float3 base, float fp)
{
    float2 p = wp.xz, pa = p + orgO.xz;
    float sn = length(n.xz);
    float2 d = n.xz / max(sn, 1e-3);
    float fr = OrgRungW(0, fp) * saturate(sn * 3) * smoothstep(0.15, 0.5, n.y);
    float rut = 0;
    float2 rg = 0;
    [branch] if (fr > 0)
    {
        float ws = 0;
        [unroll] for (int k = 0; k < 4; k++)
        {
            float2 e = k == 0 ? float2(1, 0) : k == 1 ? float2(0.7071, 0.7071) : k == 2 ? float2(0, 1) : float2(-0.7071, 0.7071);
            float2 s = float2(-e.y, e.x);
            float a = dot(d, e), wk = a * a;
            wk *= wk;
            wk *= wk;
            float3 r = NtNoise2(float2(dot(pa, e) * 0.35, dot(pa, s) * 2.5) + 11.3 * k);
            rut += wk * r.x;
            rg += wk * (r.y * 0.35 * e + r.z * 2.5 * s);
            ws += wk;
        }
        rut *= fr / ws;
        rg *= fr / ws;
    }
    float3 org = orgO;
    orgO = TmTurn(org, tmSide);
    p = TmTurn(wp, tmSide).xz;
    float fc = OrgFade(1.1, fp), fg = OrgRungW(1, fp), ff = OrgRungW(2, fp);
    float3 clod = NtLN2(p, 1.1, 8.7, fc);
    float3 grain = NtLN2(p, OrgF(1), 14.9, fg);
    float3 fine = NtLN2(p, OrgF(2), 3.3, ff);
    float4 pb1 = TmFleck(p, float2x2(1, 0.3, -0.3, 1), 9, fp, 71, 0.1, 0.26, 0.4);
    float4 pb2 = TmFleck(p, float2x2(1, -0.6, 0.6, 1), 23, fp, 79, 0.12, 0.3, 0.3);
    float3 earth = lerp(base, float3(0.15, 0.125, 0.1), 0.7);
    float3 c = earth * (1 + 0.12 * fc * clod.x + 0.1 * fg * grain.x + 0.06 * ff * fine.x) * (1 + 0.14 * rut);
    float4 pb = pb1.w >= pb2.w ? pb1 : pb2;
    c = lerp(c, float3(0.26, 0.245, 0.225) * (1 + 0.3 * pb.x), 0.8 * pb.w);
    orgO = org;
    float2 g = 0.05 * fc * clod.yz + 0.06 * fg * grain.yz + 0.1 * pb.yz;
    TmOut o;
    o.grad = float3(0.03 * rg.x, 0, 0.03 * rg.y) + TmTurn(float3(g.x, 0, g.y), tmSide);
    o.albedo = c;
    return o;
}

float TmFloorDepth(float2 p, float4 fo)
{
    return smoothstep(0.0, 0.75, fo.r + fo.g + 0.02 * NtL2(p, 0.031, 91.3).x);
}

float TmFloorCover(float2 p, float4 fo, float fp, float d)
{
    float fe = OrgFade(1.1, fp), fs = OrgRungW(0, fp), fm = OrgFade(0.42, fp);
    float cue = d + 0.22 * smoothstep(0.1, 0.6, fo.b) * d + clamp(5 * tmCurv, -0.15, 0.15) * d;
    float a = 0.7 * smoothstep(0.1, 0.9, cue);
    [branch] if (fm > 0)
    {
        float pn = 0.08 * NtL2(p, 0.42, 93.7).x;
        [branch] if (fe > 0)
        {
            float2 wq = p + 0.3 * float2(NtL2(p, 1.1, 85.3).x, NtL2(p, 1.1, 86.9).x);
            pn += 0.5 * fe * NtL2(wq, 1.4, 95.1).x;
        }
        pn += 0.42 * fs * NtLN2(p, OrgF(0), 96.7, fs).x;
        a = lerp(a, smoothstep(0.2, 0.8, cue + 0.3 * pn), fm);
    }
    return max(a, 0.6 * smoothstep(0.55, 0.95, d));
}

float TmLitter(inout TmOut k, float3 wp, float4 fo, float fp, float cov, float nd, float soil)
{
    [branch] if (cov > 0.01)
    {
        float2 p = wp.xz;
        float bd = 1 - nd;
        float fh = OrgFade(0.5, fp), fd = OrgFade(1.6, fp);
        float3 hm = NtLN2(p, 0.5, 27.1, fh), dr = NtLN2(p, 1.6, 29.3, fd);
        float sd = smoothstep(0.05, 0.75, fo.r + fo.g), wf = smoothstep(0.1, 0.6, fo.b);
        float dk = saturate(0.6 * sd + 0.25 * wf + clamp(3 * tmCurv, -0.12, 0.12) - 0.1 + 0.04 * hm.x);
        float3 base = k.albedo, c = 0;
        float2 g = 0.1 * hm.yz + 0.05 * dr.yz;
        [branch] if (bd > 0.01)
        {
            float fa = OrgRungW(2, fp), fc = OrgRungW(0, fp), fl = OrgRungW(1, fp), fx = OrgRungW(2, fp);
            float3 cl = NtLN2(p, OrgF(0), 63.1, fc), lf = NtLN2(p, OrgF(1), 67.3, fl), lx = NtLN2(p, OrgF(2), 71.9, fx);
            float mo = 0.5 * dr.x + 0.05 * hm.x + 0.15 * (0.5 - dk) + 0.3 * fc * cl.x + 0.2 * fl * lf.x + 0.1 * fx * lx.x;
            float dim = lerp(1, soil / 0.598, tmGA), gap = 1 - min(dim, 1);
            float pile = smoothstep(0.45 * gap - 0.55, 0.3 - 0.2 * gap, mo + 0.15 * fl * lf.x);
            float t = saturate(0.5 + 0.55 * (fc * cl.x + 0.8 * fl * lf.x + 0.5 * fx * lx.x - 0.4 * dr.x));
            float3 leaf = lerp(float3(0.094, 0.056, 0.032), float3(0.15, 0.088, 0.045), t);
            float3 hum = lerp(float3(0.074, 0.049, 0.029), float3(0.06, 0.04, 0.025), dk) * dim;
            float3 cb = lerp(hum, leaf, pile) * (1 + 0.24 * fx * lx.x + 0.14 * fl * lf.x);
            cb = lerp(cb, lerp(hum, leaf, 0.55), 0.35 * (1 - fa));
            float4 dl = TmFleck(p, float2x2(1, 0.6, -0.6, 1), 14, fp, 53, 0.1, 0.3, 0.3);
            float4 sg = TmFleck(p, float2x2(1, -0.4, 0.4, 1), 27, fp, 59, 0.08, 0.2, 0.25);
            cb = lerp(cb, float3(0.19, 0.12, 0.066) * (1 + 0.15 * dl.x), 0.7 * dl.w);
            cb = lerp(cb, hum * 0.75, 0.6 * sg.w * (1 - dl.w));
            g += bd * (0.06 * dl.yz + 0.03 * sg.yz);
            c += bd * cb / (1 - 0.27 * (1 - dim));
            g += bd * (0.05 * fc * cl.yz + 0.04 * fl * lf.yz + 0.02 * fx * lx.yz);
        }
        [branch] if (nd > 0.01)
        {
            float fn = OrgRungW(2, fp);
            float3 mc = float3(0.068, 0.048, 0.034) * (1.06 - 0.12 * dk + 0.02 * hm.x + 0.1 * dr.x);
            float3 cn = mc;
            [branch] if (fn > 0)
            {
                float2 g1, g2, g3;
                float3 wv = float3(2.5 * dr.x + 1.5 * hm.x, 0, 0);
                float3 b1 = TmBlade(p, float2(0.8, 0.6), 22, wv, g1);
                float3 b2 = TmBlade(p, float2(-0.6, 0.8), 31, wv * 1.3, g2);
                float3 b3 = TmBlade(p, float2(0.2, -0.98), 47, wv * 0.7, g3);
                float t = max(b1.x, max(b2.x, b3.x));
                float3 sc = lerp(float3(0.045, 0.033, 0.025), float3(0.11, 0.072, 0.047), smoothstep(-0.3, 0.6, t));
                cn = lerp(mc, sc * (1 + 0.14 * hm.x), 0.75 * fn);
                g += nd * fn * 0.03 * (b1.x > b2.x ? g1 / 22 : g2 / 31);
            }
            float4 cone = TmFleck(p, float2x2(1, 0.7, -0.7, 1), 2.2, fp, 101, 0.26, 0.4, 0.1);
            cn = lerp(cn, float3(0.05, 0.03, 0.018), 0.85 * cone.w);
            g += nd * 0.1 * cone.yz;
            c += nd * cn;
        }
        float moss = 0;
        [branch] if (wf > 0)
        {
            float fm = OrgFade(0.4, fp), fs = OrgFade(1.3, fp), fg = OrgRungW(1, fp);
            float3 m1 = NtLN2(p, 0.4, 97.3, fm), m2 = NtLN2(p, 1.3, 98.9, fs), mg = NtLN2(p, OrgF(1), 99.7, fg);
            float fe = OrgRungW(0, fp), fe2 = OrgRungW(1, fp);
            float3 e1 = NtLN2(p, OrgF(0), 102.7, fe), e2 = NtLN2(p, OrgF(1), 104.3, fe2);
            float mv = 0.25 * m1.x + 0.55 * m2.x + 0.1 * fg * mg.x + 0.16 * fe * e1.x + 0.08 * fe2 * e2.x;
            float ms = mv + 0.5 * fo.b - 0.2;
            moss = wf * smoothstep(-0.2, 0.32, ms);
            c *= 1 - 0.18 * wf * smoothstep(-0.55, -0.05, ms) * (1 - moss);
            [branch] if (moss > 0.01)
            {
                float3 mossC = lerp(float3(0.035, 0.06, 0.018), float3(0.085, 0.115, 0.03), saturate(0.5 + 0.5 * mg.x * fg + 0.3 * m2.x));
                c = lerp(c, mossC, moss);
                g = lerp(g, 0.18 * (0.7 * m1.yz + 0.3 * m2.yz) + 0.05 * fg * mg.yz, moss);
            }
        }
        TM_DBG(34, moss * cov)
        float fc = 1 - OrgFade(0.12, fp);
        c = lerp(c, lerp(float3(0.098, 0.064, 0.036), float3(0.072, 0.052, 0.036), nd) * (1.05 - 0.1 * dk), fc);
        float fw = OrgRungW(0, fp), fq = OrgFade(0.9, fp);
        float4 lv = TmFleck(p, float2x2(1, 0.2, -0.2, 1), 2.3, fp, 121, 0.12, 0.3, 0.35);
        c = lerp(c, lerp(float3(0.17, 0.105, 0.05), float3(0.13, 0.11, 0.05), saturate(0.5 + lv.x)), 0.55 * lv.w * bd);
        float tuft = 0;
        [branch] if (fw > 0)
        {
            float tc = smoothstep(-0.15, 0.45, NtLN2(p, 0.9, 137.9, fq).x) * (1 - 0.4 * sd);
            [branch] if (tc > 0)
            {
                float fr = OrgRungW(1, fp);
                float2 tw = p + 0.16 * fw * float2(NtLN2(p, OrgF(0), 131.3, fw).x, NtLN2(p, OrgF(0), 133.7, fw).x);
                tw += 0.05 * fr * float2(NtLN2(p, OrgF(1), 135.1, fr).x, NtLN2(p, OrgF(1), 136.9, fr).x);
                float4 t1 = TmFleck(tw, float2x2(1, 0.45, -0.45, 1), 1.3, fp, 113, 0.08, 0.45, 0.6 * tc);
                float4 t2 = TmFleck(tw, float2x2(1, -0.7, 0.7, 1), 3.4, fp, 117, 0.06, 0.4, 0.65 * tc);
                tuft = saturate(t1.w + t2.w) * (1 - 0.7 * sd) * fw;
                [branch] if (tuft > 0.01)
                {
                    float fj = OrgFade(1.7, fp), fk = OrgRungW(1, fp);
                    float er = fj * NtLN2(tw, 1.7, 139.3, fj).x + 0.55 * fk * NtLN2(tw, OrgF(1), 141.7, fk).x;
                    tuft *= smoothstep(-0.12, 0.32, er);
                }
            }
        }
        c *= lerp(1, clamp(tmGC / lerp(float3(0.12, 0.074, 0.04), float3(0.07, 0.05, 0.034), nd), 0.4, 2.5), tmGA);
        float lb = dot(base, Luma), lc = dot(c, Luma);
        float mid = (1 - OrgRungW(0, fp)) * (1 - smoothstep(0.55, 0.95, sd));
        c *= lerp(1, min((lb + 0.4 * (lc - lb)) / max(lc, 1e-4), 2.5), mid);
        cov *= 1 - 0.5 * tuft;
        k.albedo = lerp(k.albedo, c, cov);
        k.grad = lerp(k.grad, float3(g.x, 0, g.y), cov);
    }
    return cov;
}

void TmStoneCover(inout TmOut o, float3 wp, float3 n, float4 cw, float fp, float stone, float m)
{
    float fm = OrgFade(0.6, fp), fl = OrgRungW(1, fp);
    float4 patch = OrgLN3(wp, 0.6, 51.3, fm);
    float4 streak = OrgLN3(wp * float3(1, 0.12, 1), OrgF(1), 61.7, fl);
    float top = smoothstep(0.45, 0.9, n.y), side = 1 - top, wet = cw.x + 0.4 * cw.y, dry = cw.z + 0.5 * cw.y;
    float moss = stone * wet * top * smoothstep(-0.15, 0.35, fm * patch.x + 0.2 * fl * streak.x);
    float lichen = stone * saturate(wet + 0.3 * cw.z) * smoothstep(-0.2, 0.5, n.y) * fm * smoothstep(0.1, 0.45, patch.x + 0.3 * fl * streak.x) * (1 - moss);
    float stain = stone * saturate(0.4 + 0.4 * dry + 0.3 * wet) * side * smoothstep(0.4226, 0.2588, n.y) * fl * smoothstep(0.15, 0.6, streak.x) * smoothstep(-0.4, 0.2, -patch.x) * (1 - moss);
    float dust = stone * dry * top * fm * smoothstep(0, 0.5, patch.x) * (1 - moss);
    float frost = stone * cw.w * smoothstep(0.55, 0.85, n.y);
    TM_DBG(35, saturate(moss + lichen + stain + dust + frost))
    TM_DBG(36, moss)
    float4 cush = 0;
    [branch] if (moss > 0) cush = OrgRung3(wp, 2, 71.3, fp) + 0.5 * OrgRung3(wp, 3, 73.9, fp);
    float3 mossC = lerp(float3(0.055, 0.065, 0.014), float3(0.13, 0.13, 0.05), saturate(0.5 + fm * patch.y + 0.35 * cush.x));
    float lum = dot(o.albedo, Luma);
    o.albedo = lerp(o.albedo, m * mossC, 0.8 * moss);
    o.albedo = lerp(o.albedo, lerp(lum, o.albedo, 0.35) * float3(1.02, 1.04, 0.82) * 1.35, 0.5 * lichen);
    o.albedo *= 1 - 0.22 * stain;
    o.albedo = lerp(o.albedo, m * ToLinear(_StabbySand.rgb), 0.3 * dust);
    o.albedo = lerp(o.albedo, m * float3(0.75, 0.79, 0.84), frost);
    o.grad = o.grad * (1 - 0.6 * moss - frost) + 0.45 * moss * cush.yzw;
    tmRough = lerp(tmRough, _StabbyCoatRough.w, frost) + _StabbyLook.w * (moss + 0.5 * lichen);
}

float3 TmDirWeights(float2 d)
{
    float3 w = abs(float3(d.x, 0.5 * d.x + 0.866 * d.y, 0.866 * d.y - 0.5 * d.x));
    w *= w * w;
    w *= w;
    return w / dot(w, 1);
}

float2 TmDir(int k) { return k == 0 ? float2(1, 0) : k == 1 ? float2(0.5, 0.866) : float2(-0.5, 0.866); }

float2 TmFallLine(float2 wa, float3 n, float fp, float pn)
{
    float sl = length(n.xz), st = saturate(4 * sl), fs = OrgF(-4), fc = OrgF(-5), ws = OrgFade(fs, fp), str = 0, gl = 0;
    [branch] if (st > 0)
    {
        float3 aw = TmDirWeights(n.xz / max(sl, 1e-4));
        [unroll] for (int k = 0; k < 3; k++)
        {
            float2 dir = TmDir(k);
            [branch] if (aw[k] > 0.02)
            {
                float2 q = float2(dot(wa, float2(-dir.y, dir.x)), 0.15 * dot(wa, dir));
                gl += aw[k] * NtNoise2((q + float2(1.5 * pn, 0)) * OrgQ(fc) + 71.9 + 5.3 * k).x;
                [branch] if (ws > 0) str += aw[k] * NtNoise2((q + float2(0.6 * pn, 0)) * OrgQ(fs) + 61.3 + 7.1 * k).x;
            }
        }
    }
    return st * float2(ws * str, gl);
}

float TmGroundFar(float2 far, float3 n, float fw, float pn)
{
    float fan = smoothstep(0.7, 0.92, n.y) * (1 - smoothstep(0.95, 0.995, n.y));
    return lerp(1, (1 + 0.4 * far.y * pn) * (1 + far.x * (-0.3 * (1 - n.y) + 0.3 * fan * saturate(0.5 + pn))), fw);
}

float TmGrowth(float hw, float j)
{
    return smoothstep(0.5, 1, hw + 0.2 * clamp(j, -1, 1));
}

float TmShore(float3 wp, float beach)
{
    return smoothstep(2.1, 0.9, wp.y + 0.15 * NtLN2(wp.xz, 0.035, 19.3, step(wp.y, 3)).x) * beach;
}

float TmNearW(float fp)
{
#if defined(STABBY_TERRAIN_FAR)
    return 0;
#else
    return _StabbyFarTier.y > 0 ? 1 - smoothstep(_StabbyFarTier.x, _StabbyFarTier.y, fp * OrgRefPx()) : 1;
#endif
}

float3 TmCaveSite(float2 wa, float3 n, float fp, float ug, inout TmGroundSite gs)
{
    float pn = NtLN2(wa - orgO.xz, 0.31, 23.9, OrgFade(0.31, fp)).x, wall = smoothstep(0.97, 0.8, n.y + 0.04 * pn), a = ug * saturate(0.75 + 0.3 * pn);
    gs.a = lerp(gs.a, a, ug);
    gs.k = lerp(gs.k, float4(0, 1 - wall, 0, wall), ug);
    gs.rep = lerp(gs.rep, _StabbyGroundR[(int)_StabbyCaveGround.x].z, ug);
    gs.lit *= 1 - ug;
    return float3(wall, a, 0.6 + 0.15 * pn);
}

float3 TmCaveGround(float3 cave, float3 rk, float ug, inout TmGroundOut gd)
{
    int gi = (int)_StabbyCaveGround.x;
    float3 dust = lerp(_StabbyGroundC[gi].rgb, rk, cave.z);
    gd.c = lerp(gd.c, dust * cave.y, ug);
    gd.a = lerp(gd.a, cave.y, ug);
    gd.k = lerp(gd.k, float4(0, 1 - cave.x, 0, cave.x), ug);
    gd.i = ug > 0.5 ? gi : gd.i;
    gd.grain = lerp(gd.grain, (float4)(float4(0, 1, 2, 3) == _StabbyGroundP[gi].x), ug);
    gd.feel = lerp(gd.feel, _StabbyGroundP[gi].yzw, ug);
    gd.own = lerp(gd.own, ((uint)_StabbyGroundF[gi].w >> 6 & 15) / 15.0, ug);
    gd.edge = ug > 0.5 ? saturate(4 * ug - 2) : min(gd.edge, 2 - 4 * ug);
    gd.far *= 1 - ug;
    gd.lit *= 1 - ug;
    gd.leaf *= 1 - ug;
    return dust;
}

float2 TmWet(float3 wp, float hw, float fp)
{
    float fw = OrgFade(0.8, fp);
    float3 tide = NtLN2(wp.xz, 0.11, 7.7, 1);
    float3 dry = NtLN2(wp.xz, 0.8, 29.1, fw);
    float t = saturate(hw / (1.75 + 0.35 * tide.x));
    float edge = smoothstep(0.2, 1, t);
    float wet = (1 - smoothstep(0.12, 1, t)) * saturate(1 + edge * (0.5 * fw * dry.x + 0.12 * tide.x));
    return float2(wet, (1 - smoothstep(0.6, 4.2 + 0.5 * tide.x, hw + 0.6 * fw * dry.x)) * (1 - wet));
}

float2 TmWetten(inout float3 albedo, float3 wp, float hw, float fp, float wr)
{
    float2 wd = TmWet(wp, hw, fp);
    float lum = dot(albedo, Luma);
    albedo = max(0, lerp(lum, albedo, 1 + (0.3 * wd.x + 0.12 * wd.y) * wr)) * (1 - min(0.8, (0.38 * wd.x + 0.15 * wd.y) * wr) * (1 - exp(-20 * lum)));
    tmRough *= max(0.08, 1 - (0.55 * wd.x + 0.12 * wd.y) * wr);
    return wd;
}

#if defined(GROUND_ONCE)
static float3 groundDx, groundDy, groundFace;
static float groundFw;
static float2 groundOff;
#define GROUND_DDX(q) groundDx
#define GROUND_DDY(q) groundDy
#else
#define GROUND_DDX(q) ddx(q)
#define GROUND_DDY(q) ddy(q)
#endif

TmOut TmHostRock(float3 wp, float3 n, float fp, float off, float2 dux, float2 duy)
{
    TmOut o = TmRock(wp, n, normalize(_WorldSpaceCameraPos - orgO - wp), fp, off, dux, duy, 0);
    float level = TmWaterLevel(wp.xz + orgO.xz).x, hs = TmWash(wp.y - level, level);
    [branch] if (hs < 4.8 && !TmP(2048)) TmWetten(o.albedo, wp, hs, fp, 1);
    return o;
}

float TmUp(float sl) { return max(saturate((sl - 0.3) / 0.25), tmVariant.x * (1 - tmScar)); }

float TmOpen(float sl, float hs, float j) { return TmUp(sl) * TmGrowth(hs, j) * (1 - tmScar) * (1 - tmPaved); }

static float2 tmRockBare;

float TmRockBare(float hold, float a, float held, float fp)
{
    return tmRockBare.x * (1 - lerp(a * TmCover(hold + tmRockBare.y, 0.6 + saturate(0.08 * fp)), held, saturate((hold - _StabbyCoverHold.z) * _StabbyCoverHold.w + 1)));
}

float TmRockShare(TmGroundSite gs, float mix, float sl, float fb, float a, float b, float snow, float fp, out float br, out float hold)
{
    float calm = 1 - 0.85 * fb, lie = clamp(6 * tmCurv + 14 * tmCurvL, -0.4, 0.4);
    hold = _StabbyCoverHold.x * (sl - gs.rep) + _StabbyCoverHold.y * lie;
    br = 0.12 * a + 0.35 * b + snow;
    tmCrag = (1 - smoothstep(0.5, 0.72, sl + 0.4 * br * calm)) * (1 - tmVariant.x);
    float m = saturate(max((mix * (1 - 0.8 * fb) - 0.5) * 1.6 + 0.5 + (0.3 * a + 0.12 * b + snow - lie) * calm, tmCrag));
    tmRockBare = float2(m * (1 - tmScar), _StabbyCoverHold.x * (0.12 - tmOver) * tmRoof + 0.6 * gs.h - 0.8 * br);
    return TmRockBare(hold, gs.a, gs.held, fp);
}

TmOut TmEvaluate(float3 wp, float3 n, float2 uv, float3 shade, float field, float off, float rockMix, float stone, bool hidden)
{
#if defined(STABBY_TERRAIN_DEBUG)
    tmMode = (int)_StabbyTerrainDebug;
    hidden = hidden && tmMode == 0;
    tmDbg = 0;
    bool every = true;
#else
    bool every = false;
#endif
    float2 o2 = OrgOrigin(_WorldSpaceCameraPos);
    orgO = float3(o2.x, 0, o2.y);
    float3 dx = GROUND_DDX(wp), dy = GROUND_DDY(wp);
    float la = length(dx), lb = length(dy);
    float fp = max(max(sqrt(la * lb), 0.4 * max(la, lb)), 1e-4);
    float period = max(_StabbyStrataPeriod, 1);
    float u0 = (wp.y + off) / period;
#if defined(GROUND_ONCE)
    float2 dux = float2((dx.y + groundOff.x) / period, 0), duy = float2((dy.y + groundOff.y) / period, 0);
#else
    float2 dux = float2(ddx(u0), 0), duy = float2(ddy(u0), 0);
#endif
    float2 wa = wp.xz + orgO.xz;
    float fj = OrgFade(0.27, fp) * (TmP(512) ? 0 : 1);
    float3 jn = NtN2(wa * 0.27 + 41.7, fj);
    float f6 = OrgF(-6), f5 = OrgF(-5), f4 = OrgF(-4);
    float2 lv = TmWaterLevel(wa);
    float hw = wp.y - lv.x, hs = TmWash(hw, lv.x);
    float3 rk = SAMPLE_TEXTURE2D_LOD(_StabbyStrata, sampler_StabbyStrata, float2(u0 + 15 / period, 0.5), 4).rgb;
    TmGroundSite gs = (TmGroundSite)0;
    TmGroundOut gd;
    tmStones = saturate(2.2 * OrgMacro(wp, 13.7) - 0.6);
    [branch] if (!TmP(8192)) TmGroundAt(wa, uv, hw, fp, TmP(262144), gs);
    float ug = smoothstep(0.15, 0.6, tmRoof);
    float3 cave = 0, dust = 0;
    tmCave = ug;
    [branch] if (ug > 0) cave = TmCaveSite(wa, n, fp, ug, gs);
    bool rt = TmP(65536);
    float4 cw = lerp(TmCoats(gs.k), float4(0, 1, 0, 0), tmScar);
    float fk = OrgFade(1.3, fp) * (TmP(512) ? 0 : 1), sl = n.y, snow = 0, br;
    float3 jk = NtN2(wa * 1.3 + 13.9, fk);
    tmSide = cw.w > 0.02 ? 0 : TmSide(tmFace, jk.x + 0.5 * jn.x);
    tmSight = float3(TmTurn(normalize(_WorldSpaceCameraPos - orgO - wp), tmSide).xz, smoothstep(0.55, 0.92, TmTurn(n, tmSide).y));
    [branch] if (cw.w > 0) snow = cw.w * (0.3 * NtLN2(wp.xz, f6, 71.3, 1).x + 0.25 * OrgFade(f5, fp) * NtLN2(wp.xz, f5, 73.9, 1).x + 0.2 * OrgFade(f4, fp) * NtLN2(wp.xz, f4, 77.1, 1).x);
    float cf = saturate(cw.x + cw.y), fd = 0;
    [branch] if (rt && !TmP(256) && cf > 0) fd = TmFloorDepth(wp.xz, TmCanopy(uv));
    float2 fl2 = float2(0, rt ? cf * fd : gs.lit);
    float hold, fb = fl2.y * (1 - stone), m = TmRockShare(gs, rockMix, sl, fb, fj * jn.x, fk * jk.x, snow, fp, br, hold);
    tmOpen = TmOpen(sl, hs, jn.x) * (1 - ug);
    [branch] if (tmBlades > 0 && (gs.mixed || gs.k.x * (1 - tmOpen) > 0 || (m > 0.08 && m < 0.92) || tmLaying > 0.01)) TmShapes(wp.xz, fp);
    float2 stand = TmStand(gs.k.x, m);
    tmStood = stand.x * tmBlades;
    TmGroundLook(gs, stand, rk, TmTurn(wp, tmSide).xz, fp, gd);
    float2 strewn = TmLeast(float4(cw.y / max(cw.y + cw.z, 1e-3), m, 0, 0)).xy;
    tmStrewn = strewn.x * (1 - strewn.y);
    m = TmRockBare(hold + _StabbyCoverHold.x * gd.hold, gd.a, gd.held, fp);
    m = lerp(TmLaid(m, 0, tmCut), m, gd.k.w);
    [branch] if (ug > 0) dust = TmCaveGround(cave, rk, ug, gd);
    float gfw = 1 - OrgFade(OrgF(0), fp), run = gd.far.x + 0.8 * (1 - gd.a), gpn = 0;
    [branch] if (run > 1e-4 || gd.far.y > 0) gpn = NtL2(wp.xz, 0.7 * f5, 47.9).x;
    [branch] if (gd.a > 0 && gfw > 0 && any(gd.far > 0)) gd.c *= TmGroundFar(gd.far, n, gfw, gpn);
    gd.c *= 1 - tmScar;
    gd.a *= 1 - tmScar;
    cw = lerp(TmCoats(gd.k), float4(0, 1, 0, 0), tmScar);
    tmGA = gd.a;
    tmGC = gd.c;
    tmGK = gd.grain;
    tmGO = gd.own;
    tmCalm = max(clamp(2 * tmGA - 10 * gd.far.y, 0, tmGA), TmOwn()) * (1 - ug);
    tmGI = (uint)gd.i | (uint)(gd.edge * 255 + 0.5) << 24;
    float4 tk = 0;
    float3 grassColor = 0;
    [branch] if (every || gd.a < 0.99999)
    {
        grassColor = lerp(shade, TmPlainGround(uv, wp.y), field);
        TM_DBG(3, grassColor)
        TM_DBG(53, grassColor)
        [branch] if (!TmP(512)) tk = TmTone(wa, uv, fp);
        grassColor = lerp(lerp(grassColor, tk.rgb, tk.a), dust, ug) * (1 - gd.a);
    }
    grassColor = (grassColor + gd.c) * lerp(TmSeaDim(wp.y), 1, ug);
    float3 coatColor = grassColor;
    TM_DBG(60, gd.c)
    float shore = TmShore(wp, lv.y);
    coatColor = lerp(coatColor, TmSoilTone(coatColor), tmScar);
    tmCoat = coatColor;
    TM_DBG(4, coatColor)
    TM_DBG(54, coatColor)
    TM_DBG(5, tk.aaa)
    TM_DBG(52, tk.rgb)
    TM_DBG(2, mul(cw, float4x3(0.25, 0.75, 0.2, 0.5, 0.32, 0.14, 0.95, 0.85, 0.45, 1, 1, 1)))
    TM_DBG(50, cw.xyz)
    TM_DBG(51, float3(cw.w, tk.a, stand.x))
    TM_DBG(8, stand.xyy)
    TM_DBG(43, float3(OrgRungW(0, fp), OrgRungW(1, fp), OrgRungW(2, fp)))
    float seepH = max(0, 0.7 * hs + saturate(2 * hs) * (0.45 * fj * jn.x + 0.25 * fk * jk.x - clamp(6 * tmCurv + 14 * tmCurvL, -0.4, 0.4)));
    float silt = saturate(cw.y) * (1 - smoothstep(0, 2.2, seepH));
    tmCrag = min(tmCrag, m);
#if defined(STABBY_TERRAIN_ROCKLESS)
    m = tmCrag = 0;
#endif
    TmOut o;
    tmRough = LookRough();
    float c = 1 - m, gk = max(tmScar, m);
    tmGP = 0;
    [branch] if (every || m < 1) tmGP.xy = TmGroundPatch(wa);
    float land = 0.42 * clamp(3 * tmLand, -1, 1) + clamp(20 * tmCurvL, -0.15, 0.15);
    float lt = lerp(1 + clamp(land, -0.32, 0.32) * saturate(5 * gd.far.y + 1 - gd.a + ug), 1, gk);
    tmLandT = float3(lt * lt, c * (1 - tmCalm) * float2(0.55, 0.45) * saturate(float2(3, -3) * tmMid));
    [branch] if (hidden)
    {
        o.albedo = 0;
        o.grad = n;
        tmGrass = 0;
        tmLitter = 0;
        return o;
    }
    [branch] if (_StabbyDetailOff > 0)
    {
        float3 st = SAMPLE_TEXTURE2D_GRAD(_StabbyStrata, sampler_StabbyStrata, float2(u0, 0.5), dux, duy).rgb;
        o.albedo = lerp(coatColor, st, m);
        o.grad = n;
        return o;
    }
    TM_DBG(30, m.xxx)
    float nw = TmNearW(fp);
    tmNear = nw;
    float up = TmUp(sl);
    float tone = 1;
    [branch] if (every || m < 1)
    {
        float flm = 1;
        [branch] if (run > 1e-4 && gk < 1)
        {
            float2 fln = TmFallLine(wa, n, fp, gpn);
            flm = clamp(1 + (0.35 + 0.65 * gfw) * run * (1.3 * fln.x + 1.0 * fln.y), 0.55, 1.5);
        }
        float2 plant = cw.x * tmGP.xy;
        float2 tf = 1 + clamp(land + float2(0, 0.18 * plant.y - 0.22 * plant.x), -0.32, 0.32);
        TM_DBG(6, 0.5 * tf.y * tf.y)
        TM_DBG(7, float3(tmGP.y, 0, tmGP.x))
        tf = lerp(tf, 1, gk);
        tone = tf.y * tf.y * lerp(flm, 1, gk);
        TM_DBG(55, float3(tf.y * tf.y, c * silt, m))
        TM_DBG(9, c * silt)
    }
    o.albedo = 0;
    o.grad = 0;
    float cv = 0;
    float3 mr = 0, bank = 0;
    float lc = 0;
    float3 ka = 0, kg = 0;
    TmBrokenAt(wp.xz, fp);
    [branch] if (every || c > 0.01)
    {
        float3 org = orgO, gp = TmTurn(wp, tmSide);
        orgO = TmTurn(org, tmSide);
        TmOut k;
        k.albedo = 0;
        k.grad = 0;
        float3 cb = 0;
        [branch] if (!TmP(16384)) cb = TmCoatBump(gp.xz, fp);
        TM_DBGN(20, n, float3(cb.y, 0, cb.z))
        bool ko = !TmP(32), fa = TmP(131072);
        [branch] if (ko && (fa || cw.x + cw.w > 0.02))
        {
            [branch] if (cw.x > 0.02)
            {
                tmGP.zw = TmGrassPatch(wa, tmGP.xy, fp);
                TM_DBG(7, tmGP.yzx)
                TmAdd(k, TmGrass(gp, grassColor, fp, _StabbyCoatA[0], _StabbyCoatB[0], cb), cw.x);
            }
            [branch] if (cw.w > 0.02) TmAdd(k, TmSnow(gp, TmTurn(n, tmSide), coatColor, fp, _StabbyCoatA[3], _StabbyCoatB[3], cb), cw.w);
        }
        [branch] if (ko && (fa || cw.y + cw.z > 0.02))
        {
            [branch] if (cw.y + cw.z * tmStrewn > 0.02)
            {
                TmOut soil = TmSoil(gp, TmTurn(n, tmSide), TmTurn(normalize(_WorldSpaceCameraPos - org - wp), tmSide), coatColor, fp, _StabbyCoatA[1], _StabbyCoatB[1], cb);
                cw.yz += cw.z * tmPebble * float2(1, -1);
                TmAdd(k, soil, cw.y);
            }
            [branch] if (cw.z > 0.02) TmAdd(k, TmSand(gp, TmTurn(n, tmSide), TmTurn(normalize(_WorldSpaceCameraPos - org - wp), tmSide), coatColor, fp, shore, hw, _StabbyCoatA[2], _StabbyCoatB[2], cb), cw.z);
        }
        float4 fo = TmCanopy(uv);
        float kept = dot(cw, cw > 0.02);
        k.albedo += lerp(coatColor, grassColor, cw.x) * (1 - kept);
        float can = smoothstep(0.08, 0.35, fo.r + fo.g) * cw.x;
        k.albedo = lerp(k.albedo, dot(k.albedo, Luma) * float3(1.25, 0.95, 0.68) * 0.67, 0.15 * can);
        float cov = 0;
        [branch] if (nw > 0)
        {
            TmOut nk = k;
            float nd = 1 - gd.leaf;
            [branch] if (rt && !TmP(256) && !TmP(64) && cf > 0)
            {
                fl2.x = cf * TmFloorCover(gp.xz, fo, fp, fd);
                nd = fo.g / max(fo.r + fo.g, 1e-3);
            }
            else if (TmP(64)) fl2.x = 0;
            else if (!rt) fl2.x = gd.lit;
            cov = nw * TmLitter(nk, gp, fo, fp, fl2.x, nd, gd.soil);
            TM_DBG(33, cov.xxx)
            TM_DBG(41, can.xxx)
            TM_DBG(42, fl2.xxx)
            float bare = saturate(saturate(cw.y + cw.z) * (1 - cw.x) + can) * (1 - cov);
            [branch] if (!TmP(128) && can * (1 - cov) > 0.01)
            {
                float4 s1 = TmFleck(gp.xz, float2x2(1, 0.3, -0.3, 1), 9, fp, 43, 0.08, 0.2, 0.15 + 0.35 * can);
                float4 s2 = TmFleck(gp.xz, float2x2(1, -0.8, 0.8, 1), 15, fp, 47, 0.08, 0.18, 0.1 + 0.3 * can);
                float sp = saturate(s1.w + s2.w) * (1 - cov);
                TM_DBGMAX(38, sp)
                nk.albedo = lerp(nk.albedo, nk.albedo * lerp(float3(0.62, 0.52, 0.42), float3(1.25, 1.08, 0.85), saturate(0.5 + 0.8 * (s1.x + s2.x))), 0.6 * sp);
                nk.grad += (1 - cov) * 0.04 * float3(s1.y + s2.y, 0, s1.z + s2.z);
            }
            [branch] if (!TmP(128) && bare > 0.01)
            {
                float4 g1 = TmFleck(gp.xz, float2x2(1, 0, 0, 1), 41, fp, 23, 0.12, 0.32, 1);
                float4 g2 = TmFleck(gp.xz, float2x2(1, 0.5, -0.5, 1), 13, fp, 31, 0.15, 0.38, 0.55);
                float4 g3 = TmFleck(gp.xz, float2x2(1, -0.75, 0.75, 1), 19, fp, 37, 0.12, 0.25, 0.12);
                nk.albedo *= 1 + bare * (0.06 * g1.x + 0.05 * g2.x - 0.12 * g3.w);
                TM_DBGMAX(38, bare * saturate(g1.w + g2.w + g3.w))
                nk.grad += bare * 0.12 * float3(g2.y, 0, g2.z);
            }
            k.albedo = lerp(k.albedo, nk.albedo, nw);
            k.grad = lerp(k.grad, nk.grad, nw);
        }
        [branch] if (!TmP(128)) mr = TmMicro(gp.xz, fp, smoothstep(0.85, 0.97, n.y)) * dot(cw, float4(1, 1, 0.3, 0.5));
        k.albedo *= 1 + 0.1 * mr.x;
        k.grad += float3(mr.y, 0, mr.z);
        TM_DBGN(23, n, float3(mr.y, 0, mr.z))
        lc = cov * up;
        orgO = org;
        k.grad = TmTurn(k.grad, tmSide);
        cv = cov;
        ka = k.albedo;
        kg = k.grad;
        m -= m * tmPebble;
        c = 1 - m;
    }
    float scr = 0;
    [branch] if (nw > 0 && m > 0 && m < 1 && sl < 0.95)
    {
        float wcr = TmP(1) ? 0 : TmWallField(wa).a;
        scr = saturate(6 * m * (1 - m) * (1 + 0.8 * wcr)) * smoothstep(0.95, lerp(0.6, 0.45, wcr), sl);
    }
    float ew = 1 - saturate(cw.z + cw.w);
    TmOut e, q;
    e.albedo = coatColor;
    e.grad = 0;
    q.albedo = 0;
    q.grad = 0;
    [branch] if (nw > 0 && !TmP(1024) && ew > 0.01 && ((up < 0.99 && c > 0.01) || scr > 0.01)) e = TmEarth(wp, n, coatColor, fp);
    bank = lerp(coatColor, e.albedo, ew * nw);
    [branch] if (every || c > 0.01)
    {
        q.albedo = c * lerp(bank * (1 + 0.1 * mr.x), ka, up);
        q.grad = c * (up * kg * (1 + gd.a * (gd.feel.x - 1)) + (1 - up) * ew * nw * e.grad);
        TM_DBGN(24, n, ew * e.grad)
    }
    tmGrass = c * up * cw.x * (1 - cv);
    tmLitter = c * up * gd.lit;
    float3 pa = q.albedo, pg = q.grad, ps = 0;
    float pt = 0, sn = 0;
    [branch] if (nw > 0)
    {
        sn = stone > 0.01 && !TmP(2048) ? stone * nw * (1 - tmRoof) : 0;
        TM_DBG(31, scr.xxx)
        scr *= nw * (1 - lc) * (1 - 0.85 * fb);
        [branch] if (scr > 0.01)
        {
            float3 sm = SAMPLE_TEXTURE2D_LOD(_StabbyStrata, sampler_StabbyStrata, float2(0.5, 0.5), 12).rgb;
            ps = lerp(lerp(bank, dot(sm, Luma) * float3(1.04, 1, 0.92), 0.55 - 0.25 * ew), _StabbyGroundC[tmGI & 0xffffff].rgb, saturate(TmOwn())) * (1 + 0.3 * mr.x * (1 - ew));
            pt = 0.55 * scr;
            pg += pt * ew * e.grad;
        }
    }
    pa = pa * (1 - pt) + ps * pt;
    float wr = 1 + (1 - m) * gd.a * (gd.feel.z - 1);
    [branch] if (m > 0.01)
    {
        TmOut rock = TmRock(wp, n, normalize(_WorldSpaceCameraPos - orgO - wp), fp, off, dux, duy, stone);
        float own = saturate(TmOwn());
        [branch] if (own > 0)
        {
            float3 rk = SAMPLE_TEXTURE2D_LOD(_StabbyStrata, sampler_StabbyStrata, float2((wp.y + off + 15) / max(_StabbyStrataPeriod, 1), 0.5), 4).rgb;
            rock.albedo = lerp(rock.albedo, _StabbyGroundC[tmGI & 0xffffff].rgb * clamp(dot(rock.albedo, Luma) / max(dot(rk, Luma), 1e-3), 0.5, 1.6), own);
        }
        rock.albedo *= tmBroken.x;
        rock.grad += gd.feel.x * float3(tmBroken.y, 0, tmBroken.z);
        TmAdd(o, rock, m);
    }
    [branch] if (sn > 0) TmStoneCover(o, wp, n, cw, fp, sn, m);
    o.albedo = o.albedo * (1 - pt) + pa;
    o.grad += pg;
    float cr = dot(cw, _StabbyCoatRough);
    cr += gd.a * (gd.feel.y - cr);
    float cRough = c * (cr + 0.5 * _StabbyLook.w * br);
    tmRough = m * tmRough + cRough + c * up * cw.y * tmStoneR;
    TM_DBG(12, o.albedo)
    TM_DBG(57, o.albedo)
    float2 plant = cw.x * tmGP.xy;
    float gc = c * (1 - max(tmCalm, tmGA * cw.x));
    float4 grade = float4(1 + gc * (0.3 * plant.x - 0.25 * plant.y), gc * 0.55 * saturate(3 * tmMid + 0.3 * plant.y), gc * 0.45 * saturate(-3 * tmMid + 0.4 * plant.x), c * silt);
    o.albedo = TmTone(max(0, lerp(dot(o.albedo, Luma), o.albedo, grade.x)), float3(tone, grade.yz));
    o.albedo = lerp(o.albedo, dot(o.albedo, Luma) * float3(1.2, 0.98, 0.8) * 0.8, grade.w);
    float wet = 0;
    [branch] if (hs < 7 && !TmP(2048))
    {
        float2 wd = TmWetten(o.albedo, wp, lerp(seepH, hs, cw.x), fp, wr);
        wet = wd.x;
        float damp = wd.y;
        tmGrass *= 1 - 0.85 * smoothstep(0.45, 1, wet);
        TM_DBG(11, damp.xxx)
        TM_DBG(56, float3(wet, damp, 0))
    }
    TM_DBG(10, wet.xxx)
    float3 g = (o.grad - n * dot(o.grad, n)) * (1 - 0.5 * wet);
    o.grad = normalize(n - g);
    tmRough = saturate(tmRough);
    TM_DBG(25, 0.5 + 0.5 * o.grad)
    TM_DBG(58, float3(fp, 0, 0))
    TM_DBG(59, o.albedo)
    TM_DBGMAX(40, cw.w)
    return o;
}

float TmRoadCode(float sw, out float road, out float onStep)
{
    float t = -sw - 1;
    float k = floor(t * 0.5);
    road = saturate(t - 2 * k);
    onStep = k > 4.5 ? 1 : 0;
    return k > 7.5 ? k - 8 : k;
}

float TmRoadStone(float2 w, float pat, float lip, out float id, out float2 rise)
{
    bool cobble = pat < 2.5;
    float f = OrgF(cobble ? 0 : -1);
    float2 near, gap;
    float3 c = OrgCellRise2(w, f, cobble ? 2.1 : 4.7, cobble ? 0.85 : 0.7, near, gap);
    float up = c.y;
    if (cobble)
    {
        up -= 1.2 * max(c.x - 0.45, 0);
        gap -= c.x > 0.45 ? 1.2 * near : 0;
    }
    float t = saturate(up / (2 * lip * f));
    id = c.z;
    rise = 6 * t * (1 - t) / (2 * lip * f) * gap;
    return t * t * (3 - 2 * t);
}

struct TmRoadPick { float3 wear, fine; float fp, kind, seam, ci, lat, hw, cover; int pi; bool hides; };

TmRoadPick TmRoadAt(float road, float4 lane, float ny, float fp, float3 wear, float3 fine)
{
    TmRoadPick r;
    r.fp = fp;
    r.wear = wear;
    r.fine = fine;
    r.kind = lane.z / max(road, 1e-3);
    float pick = r.kind + 0.5 + 0.45 * clamp(r.wear.x, -1, 1);
    r.seam = abs(pick - round(pick));
    r.ci = clamp(floor(pick), 0, 5);
    r.pi = r.ci > 4.5 ? 1 : (int)r.ci;
    r.lat = length(lane.xy);
    r.hw = r.pi == 0 ? _StabbyRoadHalf.x : r.pi == 1 ? _StabbyRoadHalf.y : 0;
    float frayed = (0.08 + 0.3 * _StabbyRoadD[r.pi].w) * r.wear.x;
    r.cover = r.hw > 0 ? (1 - smoothstep(-0.45, 0.45, r.lat - r.hw + 0.3 - 1.6 * frayed)) * smoothstep(0.005, 0.08, road) : smoothstep(0.15, 0.55, road + frayed);
    r.cover *= lerp(smoothstep(0.6, 0.75, ny), 1, lane.w);
    r.hides = r.cover > 0.9999 && r.ci < 4.5 && _StabbyRoadD[r.pi].x > 1.5 && _StabbyRoadC[r.pi].w > 0.5;
    return r;
}

float TmRoadOver(float cover, float3 bed) { return TmLaid(cover, (tmStood - 1) * bed.z * TmStone(bed.x, bed.y), TmEnd(bed.x * bed.z, 1)); }

#endif
