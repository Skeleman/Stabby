#ifndef STABBY_GROUND_TARGETS_INCLUDED
#define STABBY_GROUND_TARGETS_INCLUDED

struct GroundTargets { uint4 a : SV_Target0; uint4 b : SV_Target1; uint2 c : SV_Target2; };

uint PackUnit(float v, uint top) { return (uint)(saturate(v) * top + 0.5); }
float TakeUnit(uint v, uint shift, uint top) { return ((v >> shift) & top) / (float)top; }
uint PackHalf2(float2 v) { return f32tof16(v.x) | f32tof16(v.y) << 16; }
float2 TakeHalf2(uint v) { return float2(f16tof32(v & 0xffffu), f16tof32(v >> 16)); }

uint PackOct(float3 n)
{
    float2 p = n.xy / max(abs(n.x) + abs(n.y) + abs(n.z), 1e-8);
    if (n.z < 0) p = (1 - abs(p.yx)) * float2(p.x >= 0 ? 1 : -1, p.y >= 0 ? 1 : -1);
    int2 q = (int2)round(clamp(p, -1, 1) * 32767);
    return ((uint)q.x & 0xffffu) | ((uint)q.y & 0xffffu) << 16;
}

float3 TakeOct(uint v)
{
    int2 q = int2((int)(v << 16) >> 16, (int)v >> 16);
    return StitchOct(q / 32767.0);
}

GroundTargets PackGround(Varyings i, float3 face)
{
    GroundTargets o;
    float road = saturate(i.sky.z);
    uint course = (uint)((int)round(atan2(i.course.y, i.course.x) * (8 / PI)) & 15);
    uint variant = (uint)round(i.foot.w / max(i.foot.z, 1e-3)) & 15u;
    o.a = uint4(asuint(LinearEyeDepth(i.positionCS.z, _ZBufferParams)), asuint(i.strata.z), PackOct(normalize(i.normalWS)), PackOct(face));
    float3 tone = sqrt(saturate(i.color.rgb));
    o.b.x = PackUnit(tone.r, 255) | PackUnit(tone.g, 255) << 8 | PackUnit(tone.b, 255) << 16 | PackUnit(i.color.a * 0.5, 255) << 24;
    o.b.y = f32tof16(i.strata.x) | PackUnit(i.strata.y, 255) << 16 | PackUnit(i.strata.w, 255) << 24;
    o.b.z = PackUnit(road, 255) > 0 ? PackHalf2(i.lane.xy) : asuint(i.strata.x);
    o.b.w = PackUnit(i.sinter * 0.5 + 0.5, 254) | PackUnit(i.peat.x * 0.5 + 0.5, 254) << 8 | PackUnit(i.peat.y * 0.5 + 0.5, 254) << 16 | PackUnit(i.sky.y, 255) << 24;
    o.c.x = f32tof16(i.foot.x) | PackUnit(i.foot.y, 15) << 16 | PackUnit(i.foot.z, 15) << 20 | PackUnit(i.sky.w, 15) << 24 | PackUnit(i.lane.w, 15) << 28;
    o.c.y = PackUnit(i.field, 255) | PackUnit(road, 255) << 8 | PackUnit(road > 0 ? i.lane.z / road / 8 : 0, 255) << 16 | variant << 24 | course << 28;
    return o;
}

#if defined(GROUND_ONCE)
Texture2D<uint4> _GroundA, _GroundB;
Texture2D<uint2> _GroundC;

float3 GroundRay(float2 px)
{
    float2 at = (px / _GroundSize.xy * 2 - 1) * float2(1, -1);
    float4x4 p = UNITY_MATRIX_P, v = UNITY_MATRIX_V;
    return (at.x + p[0][2]) / p[0][0] * v[0].xyz + (at.y + p[1][2]) / p[1][1] * v[1].xyz - v[2].xyz;
}

float3 GroundStep(float2 px, float3 at)
{
    float3 ray = GroundRay(px);
    float up = dot(groundFace, at), down = dot(groundFace, ray), far = dot(at, -UNITY_MATRIX_V[2].xyz);
    float t = up / (abs(down) > 1e-9 ? down : 1e-9);
    return ray * (t > 0 ? min(t, 8 * far) : 8 * far) - at;
}

float TakeOff(uint4 b, uint2 c) { return (c.y >> 8 & 255u) > 0 ? f16tof32(b.y & 0xffffu) : asfloat(b.z); }

float OffStep(int3 px, int3 to, float off)
{
    float a = off - TakeOff(_GroundB.Load(px - to), _GroundC.Load(px - to)), b = TakeOff(_GroundB.Load(px + to), _GroundC.Load(px + to)) - off;
    return abs(a) < abs(b) ? a : b;
}

Varyings TakeGround(float4 positionCS)
{
    int3 px = int3(positionCS.xy, 0);
    uint4 a = _GroundA.Load(px), b = _GroundB.Load(px);
    uint2 c = _GroundC.Load(px);
    Varyings i;
    float eye = asfloat(a.x);
    float3 at = GroundRay(positionCS.xy) * eye;
    groundFace = TakeOct(a.w);
    groundDx = GroundStep(positionCS.xy + float2(1, 0), at);
    groundDy = GroundStep(positionCS.xy + float2(0, 1), at);
    float clipZ = UNITY_MATRIX_P[2][3] - UNITY_MATRIX_P[2][2] * eye;
    i.positionCS = float4(positionCS.xy, clipZ / eye, eye);
    i.normalWS = TakeOct(a.z);
    float3 tone = float3(TakeUnit(b.x, 0, 255), TakeUnit(b.x, 8, 255), TakeUnit(b.x, 16, 255));
    i.color = float4(tone * tone, TakeUnit(b.x, 24, 255) * 2);
    i.strata = float4(TakeOff(b, c), TakeUnit(b.y, 16, 255), asfloat(a.y), TakeUnit(b.y, 24, 255));
    i.xz = at.xz + (_WorldSpaceCameraPos.xz - OrgOrigin(_WorldSpaceCameraPos));
    i.field = TakeUnit(c.y, 0, 255);
    float3 signs = float3(b.w & 255u, (b.w >> 8) & 255u, (b.w >> 16) & 255u) / 127.0 - 1;
    i.sinter = signs.x;
    i.peat = signs.yz;
    float dk = TakeUnit(b.w, 24, 255), road = TakeUnit(c.y, 8, 255);
    i.sky = float4(1 - dk * (1 - _StabbyCaveDarkOff), dk, road, TakeUnit(c.x, 24, 15));
    i.foot = float4(f16tof32(c.x & 0xffffu), TakeUnit(c.x, 16, 15), TakeUnit(c.x, 20, 15), 0);
    i.foot.w = ((c.y >> 24) & 15u) * i.foot.z;
    i.lane = float4(road > 0 ? TakeHalf2(b.z) : 0, TakeUnit(c.y, 16, 255) * 8 * road, TakeUnit(c.x, 28, 15));
    sincos((c.y >> 28) * (PI / 8), i.course.y, i.course.x);
    i.fog = float4(StabbyFogColor(at + _WorldSpaceCameraPos), ComputeFogFactor(clipZ));
    groundOff = float2(OffStep(px, int3(1, 0, 0), i.strata.x), OffStep(px, int3(0, 1, 0), i.strata.x));
    groundFw = 0;
    [branch] if (i.foot.y > 0)
    {
        float4 side = float4(f16tof32(_GroundC.Load(px + int3(-1, 0, 0)).x & 0xffffu), f16tof32(_GroundC.Load(px + int3(1, 0, 0)).x & 0xffffu), f16tof32(_GroundC.Load(px + int3(0, -1, 0)).x & 0xffffu), f16tof32(_GroundC.Load(px + int3(0, 1, 0)).x & 0xffffu));
        side = abs(side - i.foot.x);
        groundFw = min(side.x, side.y) + min(side.z, side.w);
    }
    return i;
}
#else
GroundTargets FragGround(Varyings i)
{
    float3 n = normalize(i.normalWS);
    return PackGround(i, GroundFace(float3(i.xz.x, i.strata.z, i.xz.y), n));
}
#endif

#endif
