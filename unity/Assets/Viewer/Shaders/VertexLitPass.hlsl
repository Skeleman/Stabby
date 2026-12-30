#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

#include "TerrainStitch.hlsl"
#include "LocalLights.hlsl"

float4 _StabbyFieldUV, _StabbySand, _StabbyGrassFar;
float4 _StabbySinterA, _StabbySinterB, _StabbySinterC, _StabbyMudClay, _StabbyMudGrey, _StabbyMudSurface, _StabbyPeatWet, _StabbyPeatDark, _StabbyPeatFibre, _StabbyIce, _StabbyRoad, _StabbyRut, _StabbyObsidian, _StabbyFertile, _StabbyFertileDamp;
float _StabbyStrataPeriod, _StabbyCellMeters, _StabbyCaveDarkOff, _StabbyMudCrustOff, _StabbyTerrainOff;
TEXTURE2D(_StabbyStrata);
SAMPLER(sampler_StabbyStrata);
TEXTURE2D(_StabbySlope);
SAMPLER(sampler_StabbySlope);
TEXTURE2D(_StabbyBed);
SAMPLER(sampler_StabbyBed);
TEXTURE2D(_StabbyBareTable);
TEXTURE2D(_StabbyBareAtlas);
SAMPLER(sampler_StabbyBareAtlas);
float4 _StabbyBareUV;

#include "Assets/Viewer/Shaders/Common.hlsl"
#include "Assets/Viewer/Shaders/Liquid.hlsl"

#include "TerrainMaterials.hlsl"
#include "Look.hlsl"
#include "Sky.hlsl"
#include "Assets/Game/Grass/Wind.hlsl"
#include "Assets/Viewer/Shaders/Clock.hlsl"
#include "Contact.hlsl"
#include "FarShade.hlsl"

float TmBare(float2 xz)
{
    float k;
    float2 uv = TmTileUV(_StabbyBareTable, xz, _StabbyBareUV, k);
    if (k < 0.5) return saturate(k + 1);
    return SAMPLE_TEXTURE2D_LOD(_StabbyBareAtlas, sampler_StabbyBareAtlas, uv, 0).r;
}

struct Attributes { float4 positionOS : POSITION; float2 strata : TEXCOORD0; float4 normals : TEXCOORD1; float4 cover : TEXCOORD2; uint4 offset : TEXCOORD3; float4 mix : TEXCOORD5; UNITY_VERTEX_INPUT_INSTANCE_ID };
struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float4 color : COLOR; float4 fog : TEXCOORD1; float4 strata : TEXCOORD2; float2 xz : TEXCOORD3; float field : TEXCOORD4; float sinter : TEXCOORD5; float2 peat : TEXCOORD6; float4 sky : TEXCOORD7; float4 foot : TEXCOORD8; float4 lane : TEXCOORD9; };

float2 RoadSide(float2 off)
{
    float2 n = off / max(length(off), 1e-4);
    return dot(n, float2(0.83, 0.557)) < 0 ? -n : n;
}

float RoadStone(float2 w, float pat, float lip, out float id)
{
    float2 to;
    [branch] if (pat < 2.5)
    {
        float3 c = OrgCells2(w, OrgF(0), 2.1, 0.85, to);
        id = c.z;
        return smoothstep(0, 2 * lip * OrgF(0), c.y - 1.2 * max(c.x - 0.45, 0));
    }
    float3 f = OrgCells2(w, OrgF(-1), 4.7, 0.7, to);
    id = f.z;
    return smoothstep(0, 2 * lip * OrgF(-1), f.y);
}

float RoadFade(int k, float fp, float area)
{
    float f = max(0.7 * sqrt(area), 2 * fp / max(_StabbySurface.x, 2));
    return 0.5 * (OrgRungW(k, f) + OrgRungW(k, 2 * f));
}

float3 PaveCell(float2 l, float f, float c, float jitter, float spread, out float2 to, out float4 pick)
{
    float q = OrgQ(f);
    float2 fl = floor((l + 0.07 * OrgL2(l, 0.8, 5.3).yz) * q + c), fr = (l + 0.07 * OrgL2(l, 0.8, 5.3).yz) * q + c - fl;
    int2 i = (int2)fl + OrgShift(q);
    float3 a = float3(0, 0, 9), b = a, d = a;
    pick = 0;
    [loop] for (uint k = 0; k < 9; k++)
    {
        int2 at = int2(k % 3, k / 3) - 1, cell = i + at;
        uint m = (uint)cell.x * 0x8da6b343u ^ (uint)cell.y * 0xd8163841u;
        float4 h = OrgMix4(m ^ uint4(3 * 0xcb1ab31fu, 5 * 0xcb1ab31fu, 7 * 0xcb1ab31fu, 11 * 0xcb1ab31fu)) * (1.0 / 4294967296.0);
        float2 o = at + 0.5 + jitter * (h.xy - 0.5) - fr;
        float3 v = float3(o, dot(o, o) - spread * h.w);
        bool first = v.z < a.z, second = v.z < b.z;
        d = second ? b : v.z < d.z ? v : d;
        b = first ? a : second ? v : b;
        a = first ? v : a;
        pick = first ? h : pick;
    }
    to = a.xy / q;
    float2 u = b.xy - a.xy, v2 = d.xy - a.xy;
    float iu = rsqrt(max(dot(u, u), 1e-4)), iv = rsqrt(max(dot(v2, v2), 1e-4));
    float eu = 0.5 * (b.z - a.z) * iu, ev = 0.5 * (d.z - a.z) * iv, t = saturate(0.5 + (ev - eu) * 5);
    return float3((lerp(ev, eu, t) - 0.1 * t * (1 - t)) / q, -lerp(v2 * iv, u * iu, t));
}

float3 PaveStone(float2 l, bool split, out float2 id)
{
    float2 to;
    float4 h;
    float3 e = PaveCell(l, OrgF(split ? 0 : -1), split ? 2.1 : 4.7, 0.88, 0.2, to, h);
    id = h.zw;
    float2 d = normalize(h.xy - 0.5 + 1e-3);
    float t = dot(to, d) + (split ? 0.03 : 0.12) * (h.x - 0.5);
    [flatten] if (h.z < (split ? 0.5 : 0.65) && h.w > (split ? 0.6 : 0.5))
    {
        id = frac(id + (t > 0 ? float2(0.417, 0.31) : 0));
        e = abs(t) < e.x ? float3(abs(t), t > 0 ? -d : d) : e;
    }
    return e;
}

float2 PlankAcross(float2 off, float kind)
{
    float a = kind > 2.5 ? 5 : round((atan2(off.y, off.x) - 0.2094) * (8 / 3.14159265));
    a -= 8 * floor(a / 8);
    float2 d;
    sincos(a * (3.14159265 / 8) + 0.2094, d.y, d.x);
    return d;
}

float3 PavePlank(float2 l, float2 across, out float2 id, out float3 at)
{
    const float w = 0.24, run = 3.7;
    float2 along = float2(-across.y, across.x);
    float t = (dot(l, along) + dot(orgO.xz, along)) / w, s = dot(l, across) + dot(orgO.xz, across), b = floor(t), u = t - b;
    uint4 q = (uint4)((int)b + int4(-1, 0, 1, 2)) * 0x8da6b343u;
    float4 j0 = OrgMix4(q) * (1.0 / 4294967296.0), js = s / 1.9 + 5 * j0, jn = floor(js), jf = js - jn;
    uint4 qn = (uint4)(int4)jn * 0xd8163841u;
    float4 j1 = OrgMix4(q ^ qn) * (1.0 / 4294967296.0), j2 = OrgMix4(q ^ (qn + 0xd8163841u)) * (1.0 / 4294967296.0);
    float4 j = float4(-1, 0, 1, 2) + 0.42 * (j0 - 0.5) + 0.26 * (lerp(j1, j2, jf * jf * (3 - 2 * jf)) - 0.5);
    float3 p = u < j.y ? float3(j.xy, b - 1) : u > j.z ? float3(j.zw, b + 1) : float3(j.yz, b);
    uint m = (uint)(int)p.z * 0xd8163841u;
    float k = s / run + 7 * OrgHash(int2((int)p.z, 37)), n = floor(k), v = k - n;
    float4 g = OrgMix4(m ^ (uint)(int)n * 0x8da6b343u ^ uint4(3 * 0xcb1ab31fu, 5 * 0xcb1ab31fu, 7 * 0xcb1ab31fu, 11 * 0xcb1ab31fu)) * (1.0 / 4294967296.0);
    id = g.xy;
    at = float3(s, t * w, (u - p.x) / max(p.y - p.x, 0.1) - 0.5);
    float2 side = float2(u - p.x, p.y - u) * w - 0.016 * g.zw * g.zw, end = float2(v, 1 - v) * run - 0.006;
    float ds = min(side.x, side.y), de = min(end.x, end.y);
    return de < ds ? float3(de, end.x < end.y ? across : -across) : float3(ds, side.x < side.y ? along : -along);
}

Varyings vert(Attributes i)
{
    Varyings o;
    UNITY_SETUP_INSTANCE_ID(i);
    float4 sm = _StitchMask;
    float4 stitch, stitchNormal = float4(StitchOct(i.normals.zw), i.mix.y);
    float lift, t;
    VertexPositionInputs p = GetVertexPositionInputs(StitchPosition(i.positionOS.xyz, i.offset.xyz, i.strata.y, stitch, lift, t));
    float4 strata = float4(i.strata.x, i.mix.x, i.cover.xy);
    float4 color = float4(TmBiomeShade(TmBiomeRgb(i.positionOS.xz * _StabbyFieldUV.z + _StabbyFieldUV.w), i.positionOS.y), (i.offset.w & 255u) / 127.0);
    float4 stitchColor = float4(TmBiomeShade(TmBiomeRgb(stitch.xz * _StabbyFieldUV.z + _StabbyFieldUV.w), stitch.y), (i.offset.w >> 8) / 127.0);
    o.positionCS = _StabbyTerrainOff == 1 ? float4(0, 0, -2, 1) : p.positionCS;
    o.normalWS = TransformObjectToWorldNormal(normalize(lerp(StitchOct(i.normals.xy), stitchNormal.xyz, t)));
    o.color = lerp(color, stitchColor, t);
    float cv = strata.z;
    o.strata = float4(strata.x, lerp(strata.y, stitchNormal.w, t), p.positionWS.y + lift, FieldShare(cv));
    uint variant = ((uint)stitch.w >> 8) & 15u;
    o.foot = float4(-cv, ((uint)stitch.w & 16384u) != 0 ? 1 : 0, variant != 0 ? 1 : 0, variant);
    o.xz = p.positionWS.xz - OrgOrigin(_WorldSpaceCameraPos);
    o.field = sm.w > 0 ? lerp(saturate(sm.w / _StabbyCellMeters - 1), saturate(2 * sm.w / _StabbyCellMeters - 1), t) : 1;
    float sw = strata.w;
    o.sinter = sw < -1 ? 0 : sw;
    float pf = frac(stitch.w) * 2;
    bool marked = ((uint)stitch.w & 8192u) != 0;
    o.peat = pf > 1 ? float2(-saturate((pf - 1.02) / 0.978), marked ? -1 : 0) : marked ? float2(0, pf) : float2(pf, 0);
    float dk = lerp(i.mix.z, i.mix.w, t);
    float road = 0, rk = 0, onStep = 0;
    [branch] if (sw < -1) rk = TmRoadCode(sw, road, onStep);
    o.sky = float4(1 - dk * (1 - _StabbyCaveDarkOff), dk, road, rk > 4.5 ? 1 : 0);
    o.lane = float4(i.cover.zw, rk * road, onStep);
    o.fog = float4(StabbyFogColor(p.positionWS), ComputeFogFactor(p.positionCS.z));
    return o;
}

float SinterRim(float p) { return smoothstep(0.55, 0.93, p) * (1 - smoothstep(0.93, 1, p)); }
float4 SinterN(float3 p, float f, float c, float w) { float4 r = 0; [branch] if (w > 0) r = OrgRL3(p, f, c, 1); return r; }

struct RoadPick { float3 wear, fine; float fp, kind, seam, ci, lat, hw, cover; int pi; bool hides; };

RoadPick RoadFrom(Varyings i, float ny, float fp, float3 wear, float3 fine)
{
    RoadPick r;
    float road = i.sky.z;
    r.fp = fp;
    r.wear = wear;
    r.fine = fine;
    r.kind = i.lane.z / max(road, 1e-3);
    float pick = r.kind + 0.5 + 0.45 * clamp(r.wear.x, -1, 1);
    r.seam = abs(pick - round(pick));
    r.ci = clamp(floor(pick), 0, 5);
    r.pi = r.ci > 4.5 ? 1 : (int)r.ci;
    r.lat = length(i.lane.xy);
    r.hw = r.pi == 0 ? _StabbyRoadHalf.x : r.pi == 1 ? _StabbyRoadHalf.y : 0;
    float fray = _StabbyRoadD[r.pi].w;
    float frayed = (0.08 + 0.3 * fray) * r.wear.x + 0.1 * fray * r.fine.x;
    r.cover = r.hw > 0 ? (1 - smoothstep(-0.45, 0.45, r.lat - r.hw + 0.3 - 1.6 * frayed)) * smoothstep(0.005, 0.08, road) : smoothstep(0.15, 0.55, road + frayed);
    r.cover *= lerp(smoothstep(0.6, 0.75, ny), 1, i.lane.w);
    r.hides = r.cover > 0.9999 && r.ci < 4.5 && _StabbyRoadD[r.pi].x > 1.5 && _StabbyRoadC[r.pi].w > 0.5;
    return r;
}

RoadPick RoadCover(Varyings i, float ny, float fp)
{
    float2 o = OrgOrigin(_WorldSpaceCameraPos);
    orgO = float3(o.x, 0, o.y);
    float3 wear = OrgDetail2(OrgWarp2(i.xz, 0.11, 2.5, 3.1), -3, 4, 8.3, fp), fine = OrgDetail2(i.xz, 1, 3, 6.3, fp);
    return RoadFrom(i, ny, fp, wear, fine);
}

static const float SeaHiddenStops = 12;
float4 _StabbySwellSea;
float _StabbyWaterOff;

float SeaBed(float2 xz) { return SAMPLE_TEXTURE2D_LOD(_StabbyBed, sampler_StabbyBed, xz * _StabbyFieldUV.x + _StabbyFieldUV.y, 0).r; }

bool SeaHides(float2 at, float h)
{
    float3 cam = _WorldSpaceCameraPos, v = cam - float3(at.x, h, at.y), shallow = Liquid(0, 1).rgb;
    float peak = _StabbySwellSea.x * SwPeak, len = length(v), up = v.y / len;
    float reach = SeaHiddenStops / max(-log2(max(max(shallow.r, max(shallow.g, shallow.b)), 0.01)) * Liquid(0, 0).w, 1e-4);
    [branch] if (_StabbyWaterOff > 0 || cam.y <= 0 || -h - peak < reach * up) return false;
    float2 entry = lerp(at, cam.xz, -h / v.y);
    [branch] if (len * cam.y / v.y * Liquid(0, 3).z > 1 && -SeaBed(entry) - peak < reach * max(up, 0.05)) return false;
    return cam.y > min(peak, -SeaBed(cam.xz)) + 0.5 && TmWaterLevel(entry).x <= 0;
}

half4 frag(Varyings i) : SV_Target
{
    [branch] if (_StabbyTerrainOff == 2) return half4(i.color.rgb, 1);
    [branch] if (i.strata.z < -1 && SeaHides(i.xz + OrgOrigin(_WorldSpaceCameraPos), i.strata.z)) return half4(0.02, 0.02, 0.02, 1);
    float3 n = normalize(i.normalWS);
    float2 xa = i.xz + OrgOrigin(_WorldSpaceCameraPos), uv = TmCoatUV(xa);
    float off = i.strata.x, mix = i.strata.y, h = i.strata.z, f = saturate(i.strata.w), stone = saturate(i.color.a - 1), ao = 1 - 0.55 * smoothstep(6, 45, -i.foot.x), fw = fwidth(i.foot.x), foot = 0, low = 1;
    tmScar = saturate(stone - mix);
    stone -= tmScar;
    f = min(f, 1 - tmScar);
    float3 fq = float3(i.xz.x, i.strata.z, i.xz.y), ff = cross(ddy(fq), ddx(fq)), face = dot(ff, ff) > 1e-20 ? normalize(ff) : n;
    face = dot(face, n) < 0 ? -face : face;
    n = normalize(lerp(n, face, (1 - i.foot.y) * smoothstep(0.2, 0.5, 1 - dot(face, n)) * step(max(abs(face.x), abs(face.z)), 0.995)));
    tmScar = smoothstep(0, 0.5, tmScar) * smoothstep(0.95, 0.8, n.y);
    [branch] if (i.foot.y > 0)
    {
        float3 fn = face;
        n = normalize(lerp(n, fn, i.foot.y * saturate((n.y - fn.y) * 4) * (1 - smoothstep(0.6, 0.9, fn.y)) * (1 - smoothstep(0.8, 1.6, i.foot.x))));
        foot = i.foot.y * smoothstep(0, min(0.9, (0.04 + 1.5 * fw) * (1 + 0.4 * OrgNoise2(xa * 2.3 + 1.9).x)), i.foot.x);
        f = min(f, 1 - foot);
        stone = max(stone, foot);
        mix = max(mix, foot);
    }
    if (f > 0)
    {
        float2 sl = SAMPLE_TEXTURE2D(_StabbySlope, sampler_StabbySlope, xa * _StabbyFieldUV.x + _StabbyFieldUV.y).rg;
        float3 fn = normalize(float3(-sl.x, 1, -sl.y));
        float fr = h > 0 ? TmBare(xa) * saturate(h / 6) : 0;
        n = normalize(lerp(n, fn, f * i.field * (1 - foot) * (1 - i.foot.z)));
        off = lerp(off, TmStrataOff(uv), f);
        mix = lerp(mix, lerp(fr, lerp(min(fr, mix), mix, smoothstep(0.95, 0.8, n.y)), i.foot.z), f);
    }
    if (f < 1)
    {
        float bed = SAMPLE_TEXTURE2D_LOD(_StabbyBed, sampler_StabbyBed, xa * _StabbyFieldUV.x + _StabbyFieldUV.y, 0).r;
        mix = lerp(mix, min(mix, 0.5), (1 - f) * (1 - stone) * smoothstep(0.8, 0.97, n.y) * smoothstep(-1, 0, h - bed));
        low = lerp(0.5, 1, saturate((h - bed) / 0.8)) * lerp(0.7, 1, saturate(n.y + 0.8));
    }
    {
        float2 xc = xa * _StabbyFieldUV.x + _StabbyFieldUV.y;
        float du = 3 * _StabbyFieldUV.y, d = du / _StabbyFieldUV.x;
        float2 ge = SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, xc + float2(du, 0), 0).rg, gw = SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, xc - float2(du, 0), 0).rg;
        float2 gn = SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, xc + float2(0, du), 0).rg, gs = SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, xc - float2(0, du), 0).rg;
        tmCurv = (ge.x - gw.x + gn.y - gs.y) / (2 * d);
        float dl = 5 * du;
        tmCurvL = (SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, xc + float2(dl, 0), 0).r - SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, xc - float2(dl, 0), 0).r + SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, xc + float2(0, dl), 0).g - SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, xc - float2(0, dl), 0).g) / (10 * d);
        float2 gm = 0.25 * (ge + gw + gn + gs);
        tmSteep = 0.25 * (length(ge) + length(gw) + length(gn) + length(gs));
        tmRaised = max(smoothstep(1.5, 4, -h), smoothstep(1.5, 4, -i.foot.x));
        float gl = length(gm), coh = gl / max(tmSteep, 1e-5);
        tmShore = float4(gm / max(gl, 1e-5), gl, smoothstep(0.004, 0.014, gl) * smoothstep(0.32, 0.18, gl) * smoothstep(0.82, 0.96, coh));
    }
    tmRoof = i.sky.y;
    tmOver = max(0, n.y - face.y - 0.25);
    tmVariant = float2(i.foot.z, round(i.foot.w / max(i.foot.z, 1e-3)));
    float3 ng = n;
    tmFace = i.foot.z > 0.5 ? face : n;
#if defined(STABBY_TERRAIN_BARE)
    const bool roadHides = false;
#else
    uint3 roadNoise = 0;
    bool roadHides = false;
    float rfp = max(max(length(ddx(fq)), length(ddy(fq))) * 0.7, 1e-4);
    [branch] if (i.sky.z > 0.01)
    {
        RoadPick r0 = RoadCover(i, 0.5 * (ng.y + tmFace.y), rfp);
        roadHides = r0.hides;
        roadNoise = f32tof16(r0.wear) | f32tof16(r0.fine) << 16;
    }
#endif
    TmOut m = TmEvaluate(float3(i.xz.x, h, i.xz.y), n, uv, i.color.rgb, f, off, mix, stone, roadHides);
    ao *= lerp(1, low, max(min(stone, 1 - f), i.foot.x > 0 ? i.foot.y * tmCrag : 0) * (1 - smoothstep(0, 2, -i.foot.x)));
#if defined(STABBY_TERRAIN_DEBUG)
    [branch] if (tmMode == 1) tmDbg = ToLinear(_StabbyDebugColors[(int)TmBiomeSlot(floor(uv / (2 * _StabbyFieldUV.w))) & 31].rgb);
    [branch] if (tmMode == 60) tmDbg = tmRough;
    [branch] if (tmMode == 61) tmDbg = ao;
    [branch] if (tmMode > 0 && tmMode != 13 && tmMode != 62) return half4(tmDbg, 1);
#endif
    n = m.grad;
    [branch] if (i.sinter > 0.01)
    {
        float4 ra = _StabbyRockA, rb = _StabbyRockB;
        ra.y = OrgF(0);
        float3 q = float3(i.xz.x, h, i.xz.y), lw = Luma;
        float3 dx = ddx(q), dy = ddy(q);
        float la = length(dx), lb = length(dy);
        float fp = max(max(sqrt(la * lb), 0.4 * max(la, lb)), 1e-4);
        float s = saturate(i.sinter), t = smoothstep(0.05, 0.5, 1 - ng.y);
        float4 wa = SinterN(q, ra.y * 0.45, 43.7, 1), wb = SinterN(q, ra.y * 0.45, 47.1, 1);
        float4 ma = SinterN(q, rb.z, 51.3, 1), mb = SinterN(q, rb.z, 53.9, 1);
        float3 qw = q + float3(wa.x, 0, wb.x) * (0.55 / ra.y), qm = q + float3(ma.x, 0, mb.x) * (0.5 / rb.z);
        float hl = length(ng.xz), sw = smoothstep(0.04, 0.2, hl);
        float2 dd = ng.xz / max(hl, 1e-4);
        float ag = atan2(2 * dd.x * dd.y, dd.x * dd.x - dd.y * dd.y) * 0.63662, ak = floor(ag), afr = ag - ak;
        float2 da, db;
        sincos(ak * 0.785398, da.y, da.x);
        sincos((ak + 1) * 0.785398, db.y, db.x);
        float2 pa = qm.xz - 0.75 * da * dot(da, qm.xz), pb = qm.xz - 0.75 * db * dot(db, qm.xz);
        float3 qa = float3(pa.x, 0.25 * qm.y, pa.y), qb = float3(pb.x, 0.25 * qm.y, pb.y);
        float4 zone = SinterN(qm, ra.w * 0.3, 61.7, 1), chan = SinterN(qm, ra.w * 0.9, 67.3, 1 - sw), chA = SinterN(qa, ra.w * 0.9, 67.3, sw * (1 - afr)), chB = SinterN(qb, ra.w * 0.9, 67.3, sw * afr), spot = SinterN(qm, ra.w * 0.5, 63.1, 1), sect = SinterN(qm, ra.w * 0.15, 59.9, 1);
        float4 bump = OrgFbm3(qm + (qw - q), ra.w, 1, 3, fp);
        float gw = OrgRungW(0, fp), fw2 = OrgRungW(1, fp), fw3 = OrgRungW(2, fp);
        float4 grain = SinterN(qw, ra.y, 71.3, gw);
        float3 qf = qw + float3(grain.y, 0, grain.w) * (0.1 / ra.y);
        float4 fine = SinterN(qf, OrgF(1), 77.9, fw2), micro = SinterN(qf + float3(fine.w, 0, fine.y) * (0.06 / ra.y), OrgF(2), 83.1, fw3);
        float bv = bump.x * ra.w;
        float bleach = smoothstep(0, 0.3, s * (1 + 0.6 * zone.x + 0.25 * bv));
        float crust = smoothstep(0.42, 0.72, s + 0.22 * zone.x + 0.1 * bv + 0.05 * gw * grain.x);
        float vent = smoothstep(0.7, 0.95, s + 0.12 * zone.x);
        float near = smoothstep(0.45, 0.85, s + 0.1 * zone.x), cwid = 0.09 + 0.1 * vent;
        float cj = 0.2 * gw * grain.x + 0.1 * fw2 * fine.x;
        float chd = min(abs(chA.x + cj) / max(1 - afr, 1e-3), abs(chB.x + cj) / max(afr, 1e-3));
        float chv = min(abs(chan.x + cj) / max(1 - sw, 1e-3), chd / max(sw, 1e-3));
        float runoff = smoothstep(cwid, 0.35 * cwid, chv) * near * smoothstep(-0.15, 0.25, sect.x) * smoothstep(-0.4, 0.0, spot.x) * crust;
        float core = smoothstep(0.6 * cwid, 0, chv), outlet = runoff * vent;
        float tf = rb.x * 2, ftf = OrgFade(tf, fp), tr = smoothstep(0.15, 0.55, 1 - ng.y);
        float w1 = (h + 0.06 * ma.x + 0.03 * wa.x + 0.01 * gw * grain.x) * tf;
        float dr = (SinterRim(frac(w1 + 0.02)) - SinterRim(frac(w1 - 0.02))) * 25;
        float3 terr = 0.02 * dr * tf * ftf * tr * crust * near * (float3(0, 1, 0) + 0.18 * bump.yzw);
        float cf = rb.z * 2, fcr = OrgFade(cf * 4, fp);
        float4 cn = SinterN(qm + 0.25 * (qw - q), cf, 91.3, fcr);
        float cv = cn.x + 0.3 * gw * grain.x, cw = 0.07 + 0.03 * fine.x * fw2;
        float ck = saturate(abs(cv) / cw), crack = (1 - ck * ck * (3 - 2 * ck)) * fcr * crust * (1 - runoff);
        float3 crg = 0.06 * ck * (1 - ck) * fcr * crust * (1 - runoff) * sign(cv) / cw * (cf * cn.yzw + 0.3 * ra.y * gw * grain.yzw);
        float3 nod = (0.1 * fw2 * (0.7 + 0.3 * fine.x) * fine.yzw + 0.06 * fw3 * (0.7 + 0.3 * micro.x) * micro.yzw) * crust * (0.3 + 0.7 * vent) * (1 - runoff);
        float rf = OrgF(1), w2 = (h + 0.04 * gw * grain.x / ra.y + 0.02 * wa.x / ra.y) * rf;
        float3 rip = 0.004 * rf * fw2 * sin(6.2832 * w2) * runoff * t * t * float3(0, 1, 0);
        float3 grad = 0.35 * bump.yzw * crust + 0.3 * ra.x * gw * grain.yzw * bleach + terr + crg + nod + rip;
        n = normalize(lerp(n, ng, crust));
        grad -= n * dot(grad, n);
        float3 base = m.albedo;
        float3 dead = lerp(dot(base, lw) * float3(1.08, 1.0, 0.84) * 1.2, _StabbyMudGrey.rgb, 0.4 + 0.2 * zone.x);
        float pg = saturate(0.35 + 0.4 * zone.x - 0.2 * bv + 0.1 * sect.x);
        float3 cream = lerp(_StabbySinterA.rgb, _StabbyMudGrey.rgb, 0.4 * pg) * (0.96 + 0.03 * bv + 0.02 * gw * grain.x - 0.05 * fw2 * saturate(-fine.x));
        float3 mineral = lerp(_StabbySinterB.rgb, _StabbySinterC.rgb, saturate(0.35 * core + 0.65 * vent)) * lerp(1, 0.6, outlet * core) * (0.94 + 0.04 * gw * grain.x);
        float3 a = lerp(base, dead, bleach);
        a = lerp(a, cream, crust);
        a = lerp(a, mineral, 0.85 * runoff);
        m.albedo = a * (1 - 0.1 * crack);
        tmRough = lerp(lerp(tmRough, _StabbySinterB.w, crust), 0.2, 0.7 * outlet);
        tmGrass *= 1 - bleach;
        tmLitter *= 1 - bleach;
        n = normalize(n - grad);
    }
    [branch] if (i.sinter < -0.01)
    {
        float3 q = float3(i.xz.x, h, i.xz.y);
        float fp = max(max(length(ddx(q)), length(ddy(q))) * 0.7, 1e-4);
        float4 big = OrgNoise3(q * 0.9 + 5.3, int3(0, 0, 0)), mid = OrgRL3(q, OrgF(0), 1.3, 0), fine = OrgRL3(q, OrgF(2), 8.9, 2);
        float fm = OrgRungW(0, fp), ff = OrgRungW(2, fp);
        float cover = smoothstep(0.3, 0.7, -i.sinter + 0.3 * big.x + 0.12 * mid.x * fm);
        float crust = cover * smoothstep(0.55, 0.85, ng.y + 0.1 * big.x) * (1 - _StabbyMudCrustOff);
        float wet = smoothstep(0.75, 1, -i.sinter + 0.15 * big.x) * (1 - crust);
        float crack = smoothstep(0.08, 0, abs(fine.x + 0.3 * mid.x)) * ff * (1 - wet) * (1 - crust);
        float4 pc = OrgRL3(q + 0.15 * float3(mid.x, 0, big.x), OrgF(1), 37.3, 1);
        float fc = OrgRungW(1, fp), pv = pc.x + 0.25 * fine.x * ff, pw = 0.07 + 0.02 * fine.x * ff;
        float pk = saturate(abs(pv) / pw), seam = (1 - pk * pk * (3 - 2 * pk)) * fc * crust;
        float3 a = lerp(_StabbyMudGrey.rgb, _StabbyMudClay.rgb, smoothstep(-0.4, 0.5, big.x + 0.5 * mid.x * fm));
        a *= 0.92 + 0.08 * fine.x * ff - 0.25 * crack;
        a = lerp(a, _StabbyMudSurface.rgb, 0.7 * wet);
        a = lerp(a, lerp(a, _StabbyMudGrey.rgb * 1.15, 0.5) * (1 - 0.4 * seam), crust);
        float3 grad = (0.06 * mid.yzw * fm + 0.05 * fine.yzw * ff) * (1 - crust) + (0.012 * fine.yzw * ff + 0.024 * pk * (1 - pk) * sign(pv) / pw * OrgF(1) * pc.yzw * fc) * crust;
        n = normalize(lerp(n, ng, crust));
        grad -= n * dot(grad, n);
        m.albedo = lerp(m.albedo, TmTone(a, tmLandT), cover);
        tmRough = lerp(tmRough, lerp(0.9, _StabbyMudSurface.w, wet), cover);
        n = normalize(n - grad * cover);
    }
    [branch] if (i.peat.x > 0.01)
    {
        float3 q = float3(i.xz.x, h, i.xz.y);
        float fp = max(max(length(ddx(q)), length(ddy(q))) * 0.7, 1e-4);
        float4 big = OrgNoise3(q * 0.7 + 2.9, int3(0, 0, 0)), mid = OrgRL3(q, OrgF(0), 6.1, 0), fine = OrgRL3(q, OrgF(2), 4.4, 2);
        float fm = OrgRungW(0, fp), ff = OrgRungW(2, fp);
        float cover = smoothstep(0.35, 0.7, i.peat.x + 0.2 * big.x + 0.08 * mid.x * fm);
        float wet = smoothstep(0.6, 1, i.peat.x + 0.15 * big.x + 0.06 * mid.x * fm);
        float fib = smoothstep(0.3, 0.8, 0.6 * fine.x + 0.5 * mid.x) * ff * (1 - wet);
        float3 a = lerp(_StabbyPeatWet.rgb, _StabbyPeatDark.rgb, wet * (0.75 + 0.25 * mid.x * fm));
        a = lerp(a, _StabbyPeatFibre.rgb, 0.55 * fib) * (0.92 + 0.08 * fine.x * ff);
        float3 grad = 0.05 * mid.yzw * fm * (1 - 0.6 * wet) + 0.03 * fine.yzw * ff;
        grad -= n * dot(grad, n);
        m.albedo = lerp(m.albedo, TmTone(a, tmLandT), cover);
        tmRough = lerp(tmRough, lerp(0.8, _StabbyPeatWet.w, wet), cover);
        tmGrass *= 1 - cover;
        tmLitter *= 1 - cover;
        n = normalize(n - grad * cover);
    }
    [branch] if (i.peat.y > 0.01)
    {
        float3 q = float3(i.xz.x, h, i.xz.y);
        float fp = max(max(length(ddx(q)), length(ddy(q))) * 0.7, 1e-4);
        float4 big = OrgNoise3(q * 0.5 + 5.3, int3(0, 0, 0)), mid = OrgRL3(q, OrgF(0), 7.3, 0), fine = OrgRL3(q, OrgF(2), 2.9, 2);
        float fm = OrgRungW(0, fp), ff = OrgRungW(2, fp);
        float cover = smoothstep(0.2, 0.6, i.peat.y + (0.3 * big.x + 0.1 * mid.x * fm) * saturate(4 * i.peat.y));
        float damp = smoothstep(0.7, 1, i.peat.y + 0.12 * big.y + 0.05 * mid.x * fm);
        float tuft = smoothstep(0.35, 0.8, 0.6 * fine.x + 0.5 * mid.x) * ff;
        float3 a = lerp(_StabbyFertile.rgb, _StabbyFertileDamp.rgb, damp) * (0.88 + 0.1 * mid.x * fm + 0.1 * tuft);
        float3 grad = 0.04 * mid.yzw * fm + 0.05 * fine.yzw * ff;
        grad -= n * dot(grad, n);
        m.albedo = lerp(m.albedo, TmTone(a, tmLandT), cover);
        tmRough = lerp(tmRough, lerp(_StabbyFertile.w, _StabbyFertileDamp.w, damp), cover);
        n = normalize(n - grad * cover);
    }
#if !defined(STABBY_TERRAIN_BARE)
    [branch] if (i.sky.z > 0.01)
    {
        float2 rdx = ddx(i.xz), rdy = ddy(i.xz);
        float rdet = rdx.x * rdy.y - rdx.y * rdy.x;
        RoadPick rp = RoadFrom(i, 0.5 * (ng.y + tmFace.y), rfp, f16tof32(roadNoise), f16tof32(roadNoise >> 16));
        float3 wear = rp.wear, fine = rp.fine;
        float fp = rp.fp, kind = rp.kind, seam = rp.seam, ci = rp.ci, lat = rp.lat, hw = rp.hw, cover = rp.cover;
        int pi = rp.pi;
        float4 ra = _StabbyRoadA[pi], rb = _StabbyRoadB[pi], rc = _StabbyRoadC[pi], rd = _StabbyRoadD[pi];
        float kin = clamp(kind, 0, 4);
        if (ci < 4.5) rc.rgb = lerp(_StabbyRoadC[(int)kin].rgb, _StabbyRoadC[min((int)kin + 1, 4)].rgb, frac(kin));
        float pat = ci > 4.5 ? 0 : rd.x;
        float2 n2 = RoadSide(i.lane.xy);
        float2 along = float2(-n2.y, n2.x);
        float sw = dot(i.lane.xy, n2) + 0.12 * OrgL2(i.xz, 0.35, 7.7).x + 0.04 * OrgL2(i.xz, 1.5, 2.2).x;
        float fr = OrgRungW(-1, fp);
        float u = saturate(abs(abs(sw) - rd.y) / 0.22);
        float rs = pat > 0.5 && pat < 1.5 ? rb.w * fr * saturate(0.7 + 0.6 * wear.x) : 0;
        float rut = (1 - smoothstep(0, 1, u)) * rs;
        float2 grad2 = 0.03 * wear.yz + 0.05 * fine.yz + n2 * (0.6 * rs * u * (1 - u) * sign(abs(sw) - rd.y) * sign(sw));
        [branch] if (pat > 3.5 && pat < 4.5)
        {
            float fx = frac(sw / (2 * rd.y) + 0.5) - 0.5, s = 2 * abs(fx), ff = OrgRungW(0, fp);
            rut = rb.w * lerp(0.45, smoothstep(0.3, 0.95, s + 0.2 * wear.x + 0.15 * fine.x), ff);
            grad2 -= n2 * (0.42 * rb.w * ff * s * (1 - s) * sign(fx) / rd.y * saturate(0.8 + 0.4 * wear.x));
        }
        float cw = rd.z * (1 - smoothstep(0, max(rd.y * 0.6, 0.35), abs(sw))) * saturate(0.6 + 0.6 * wear.x);
        float3 sv = 0;
        float worn = 0, rough;
        [branch] if (pat < 0.5)
        {
            worn = TmTreadWorn(tmGrass, tmLitter);
            cover = lerp(cover, smoothstep(0.35, 0.75, cover + 0.3 * fine.x + 0.2 * wear.x), worn);
            rough = tmRough - 0.1 - 0.04 * cw;
            float3 aw = TmDirWeights(along);
            float2 tg2 = 0;
            [unroll] for (int k = 0; k < 3; k++)
            {
                float2 dir = TmDir(k), side = float2(-dir.y, dir.x);
                [branch] if (aw[k] > 0.02)
                {
                    float3 tr = OrgDetail2(float2(dot(i.xz, dir) * 0.35, dot(i.xz, side) * 1.8), 1, 3, 9.7 + 5.3 * k, fp * 1.8);
                    tg2 += aw[k] * (tr.y * 0.35 * dir + tr.z * 1.8 * side);
                }
            }
            float3 pr = OrgDetail2(OrgWarp2(i.xz, 0.6, 0.4, 5.3), 1, 2, 4.1, fp);
            float mid = 1 - smoothstep(0.2, 1, lat / max(hw, 0.3));
            grad2 = 0.08 * fine.yz + 0.06 * mid * tg2 + 0.05 * pr.yz * (0.4 + 0.6 * mid);
        }
        else rough = lerp(_StabbyRoad.w, _StabbyRut.w, rut) - 0.08 * cw;
        [branch] if (pat > 1.5 && pat < 4.5)
        {
            float laid = rc.w * smoothstep(-0.45, 0.05, 0.25 + (wear.x - 0.5) * rut), sc = laid * RoadFade(pat > 2.5 ? -1 : 0, fp, abs(rdet));
            sv = float3(0.5, 0.35, laid);
            [branch] if (sc > 0.01)
            {
                float2 l2 = OrgWarp2(i.xz, 0.8, 0.045, 5.3);
                float lip = 0.03 + 0.7 * sqrt(abs(rdet));
                float3 chip = OrgDetail2(i.xz, 3, 2, 6.9, fp);
                float id, idx, idz, e = clamp(fp, 0.004, 0.02);
                float h0 = RoadStone(l2, pat, lip, id);
                float hx = RoadStone(l2 + float2(e, 0), pat, lip, idx);
                float hz = RoadStone(l2 + float2(0, e), pat, lip, idz);
                float depth = pat > 2.5 ? 0.012 : 0.02;
                int low = clamp((int)floor(kind), 0, 3);
                if (_StabbyRoadD[low].x == _StabbyRoadD[low + 1].x) seam = 1;
                sv = float3(lerp(sv.xy, float2(id + 0.3 * chip.x, h0 * smoothstep(0.01, 0.05, seam)), sc / laid), laid);
                grad2 += float2(hx - h0, hz - h0) * (depth / e) * sc + 0.09 * chip.yz * sc;
                rough = lerp(rough, lerp(0.92, 0.72, h0), sc);
            }
            grad2 -= 0.03 * wear.yz * laid;
            n = normalize(lerp(n, ng, laid * cover));
        }
        [branch] if (pat > 4.5)
        {
            bool plank = pat > 6.5, split = pat > 5.5 && !plank;
            float px = 0.7 * sqrt(abs(rdet)), wide = plank ? 1.5 : 1, sc = rc.w * RoadFade(pat < 5.5 ? -1 : 0, wide * fp, wide * wide * abs(rdet));
            sv = float3(0.5, plank ? 0.45 : 0.35, rc.w);
            [branch] if (sc > 0.01)
            {
                float3 e, form;
                float2 id, face;
                float top = 1, tone;
                [branch] if (plank)
                {
                    float2 across = PlankAcross(i.lane.xy, kind), side = float2(-across.y, across.x);
                    float3 at;
                    e = PavePlank(i.xz + 0.008 * wear.yz + 0.0008 * fine.yz, across, id, at);
                    float2 gp = float2(at.x * 0.06, at.y) + 9.1 * id;
                    float3 grain = OrgRung2(gp, 2, 4.3, fp) + 0.6 * OrgRung2(gp, 3, 7.9, fp);
                    float mud = 0.8 * wear.x + 0.12 * fine.x + 0.45 * (id.y - 0.5) + at.z * at.z;
                    form = float3(0.004 + 0.005 * fine.x + 0.012 * saturate(mud), 0.022, 0.007);
                    top = 1 - 0.8 * smoothstep(0.15, 1.1, mud);
                    face = side * (0.07 * grain.z + 0.12 * (id.x - 0.5) - 0.16 * at.z) + across * 0.03 * (id.y - 0.5) + 0.02 * fine.yz;
                    tone = 0.6 * grain.x + 0.2 * fine.x + 0.25 * wear.x + 0.5 * (id.x - 0.5);
                    cover *= smoothstep(0.7, 0.95, ng.y + 0.1 * (id.y - 0.5));
                    rough = lerp(rough, 0.9, sc);
                }
                else
                {
                    e = PaveStone(i.xz + (split ? 0.0016 : 0.0024) * fine.yz, split, id);
                    float bare = 0.8 * wear.x + 0.35 * fine.x + 0.5 * (id.x - 0.5);
                    form = split ? float3(0.004 + 0.006 * id.y + 0.006 * fine.x, 0.03, 0.007) : float3(0.008 + 0.022 * id.y * id.y + 0.012 * fine.x + 0.02 * saturate(bare), 0.045, 0.008);
                    top = split ? 1 : 1 - 0.8 * smoothstep(0.3, 0.8, bare);
                    face = (split ? 0.13 : 0.08) * (float2(id.x, frac(7.3 * id.x)) - 0.5) + 0.05 * fine.yz;
                    tone = 0.32 * fine.x + 0.2 * wear.x;
                    rough = lerp(rough, split ? 0.9 : 0.94, sc);
                }
                float w = max(form.y, px), t = saturate((e.x - form.x + 0.3 * (w - form.y)) / w), up = t * (2 - t);
                sv = float3(lerp(sv.xy, float2(id.x + tone, up * top), sc / rc.w), rc.w);
                grad2 = lerp(grad2, face * top + e.yz * (2 * (1 - t) * (t > 0 ? 1 : 0) * top * form.z / w), sc);
            }
            n = normalize(lerp(n, ng, rc.w * cover));
        }
        ra.rgb = TmTone(ra.rgb, tmLandT);
        rb.rgb = TmTone(rb.rgb, tmLandT);
        rc.rgb = TmTone(rc.rgb, tmLandT);
        float3 a = TmRoadTone(ra, rb, rc, pat, m.albedo, TmTone(tmCoat, tmLandT), worn, float2(wear.x, fine.x), rut, cw, sv);
        float3 grad = float3(grad2.x, 0, grad2.y);
        grad -= n * dot(grad, n);
        [branch] if (i.sky.w > 0.01)
        {
            float k = h / 0.28 + 0.15 * wear.x, fk = max(fwidth(k), 1e-3), s = frac(k);
            float riser = 1 - smoothstep(0.2 - fk, 0.2 + fk, s), lip = smoothstep(0.2, 0.24, s) * (1 - smoothstep(0.24, 0.34, s));
            float2 down = n.xz / max(length(n.xz), 1e-3);
            float3 sn = normalize(lerp(float3(0, 1, 0), float3(down.x, 0.25, down.y), riser));
            float3 stone = lerp(_StabbyRoad.rgb * float3(0.85, 0.88, 0.9) + 0.06, _StabbyRut.rgb, 0.25 * saturate(wear.x)) * (0.88 + 0.12 * fine.x) * (1 + 0.12 * lip);
            float st = i.sky.w * (1 - smoothstep(0.3, 0.8, fk));
            a = lerp(a, TmTone(stone, tmLandT) * (1 - 0.45 * riser), st);
            n = normalize(lerp(n, sn, st * cover));
            rough = lerp(rough, 0.8, st);
        }
        m.albedo = lerp(m.albedo, a, cover);
        tmRough = lerp(tmRough, saturate(rough), cover);
        tmGrass *= 1 - cover;
        n = normalize(n - grad * cover);
    }
#endif
    float wrap = 0, ice = 0, glint = 0;
    [branch] if (i.peat.x < -0.01)
    {
        float3 q = float3(i.xz.x, h, i.xz.y);
        float fp = max(max(length(ddx(q)), length(ddy(q))) * 0.7, 1e-4);
        float4 big = OrgNoise3(q * float3(0.5, 0.15, 0.5) + 7.3, int3(0, 0, 0)), mid = OrgRL3(q, OrgF(0), 8.3, 0), fine = OrgRL3(q, OrgF(2), 5.9, 2);
        float fm = OrgRungW(0, fp), ff = OrgRungW(2, fp);
        float cover = smoothstep(0.12, 0.5, -i.peat.x + 0.2 * big.x + 0.06 * mid.x * fm);
        float thick = saturate(-i.peat.x * (0.75 + 0.35 * big.x) + 0.12 * mid.x * fm);
        float glass = saturate(-i.peat.y);
        float3 a = lerp(_StabbyIce.rgb * 1.06, _StabbyIce.rgb * float3(0.74, 0.88, 1.0), thick * thick) * (0.95 + 0.04 * mid.x * fm + 0.03 * fine.x * ff);
        a = lerp(a, _StabbyObsidian.rgb * (0.8 + 0.3 * big.x + 0.1 * mid.x * fm), glass);
        float3 grad = 0.06 * big.yzw + 0.04 * mid.yzw * fm + 0.02 * fine.yzw * ff;
        grad -= n * dot(grad, n);
        m.albedo = lerp(m.albedo, a, cover);
        tmRough = lerp(tmRough, lerp(0.15, 0.06, glass), cover);
        tmGrass *= 1 - cover;
        wrap = _StabbyIce.w * cover * (1 - glass);
        ice = cover;
        glint = glass * cover;
        ao = lerp(ao, 1, 0.85 * cover);
        n = normalize(n - grad * cover);
    }
    [branch] if (_StabbyGrassFar.x > 0 && tmGrass > 0.01)
    {
        float2 xa = i.xz + OrgOrigin(_WorldSpaceCameraPos);
        float dr = distance(float3(xa.x, h, xa.y), _WorldSpaceCameraPos) / _StabbyGrassFar.x;
        float far = smoothstep(0.7, 1, dr), gust = 0.5;
        [branch] if (far > 0) gust = WindGust(xa, StabbyTime);
        m.albedo *= 1 + tmGrass * (_StabbyGrassFar.y + (gust - 0.5) * 0.3 * far * (0.4 + _StabbyWind.z));
    }
    float2 xv = i.xz + OrgOrigin(_WorldSpaceCameraPos);
    m.albedo = ContactGround(m.albedo, xv, h, n.y, ice, i.foot.x * i.foot.y);
#if defined(STABBY_TERRAIN_DEBUG)
    [branch] if (tmMode == 13) return half4(m.albedo, 1);
    [branch] if (tmMode == 62) m.albedo = 0.35;
#endif
    Light l = GetMainLight();
    [branch] if (GetMainLightShadowFade(float3(xv.x, h, xv.y)) < 1)
    {
        float2 sj = 0.0276 * NtLN2(xv, 0.9, 113.1, 1).yz + 0.0104 * NtLN2(xv, OrgF(0), 121.3, 1).yz;
        l = GetMainLight(TransformWorldToShadowCoord(float3(xv.x + sj.x, h, xv.y + sj.y)), float3(xv.x, h, xv.y), half4(1, 1, 1, 1));
    }
    l.shadowAttenuation = FarShade(float3(xv.x, h, xv.y), l.shadowAttenuation);
    l.color *= l.shadowAttenuation;
    float3 v = normalize(_WorldSpaceCameraPos - float3(xv.x, h, xv.y));
    float3 ambient = HemiAmbient(_StabbyGround.rgb, saturate(n.y * 0.5 + 0.5 + wrap));
    float sky = saturate(i.sky.x);
    float3 look = LookColor(m.albedo, 1);
    float3 c = (look * (sky * l.color * saturate((dot(n, l.direction) + wrap) / (1 + wrap)) + CaveLit(ambient, sky)) + LocalLit(look, LocalLightsWrap(float3(xv.x, h, xv.y), n, i.positionCS, wrap)) + sky * LookSheen(n, v, l.direction, l.color, tmRough)) * ao;
    [branch] if (glint > 0.01) c += LocalLightsGlint(float3(xv.x, h, xv.y), n, v, 140, i.positionCS).spec * glint * 4;
    return half4(MixFogColor(c, CaveLit(i.fog.rgb, sky), i.fog.w), 1);
}
