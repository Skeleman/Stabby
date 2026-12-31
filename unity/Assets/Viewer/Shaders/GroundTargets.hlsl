#ifndef STABBY_GROUND_TARGETS_INCLUDED
#define STABBY_GROUND_TARGETS_INCLUDED

struct GroundTargets { uint4 a : SV_Target0; uint2 b : SV_Target1; uint c : SV_Target2; float z : SV_Target3; };

uint PackUnit(float v, uint top) { return (uint)(saturate(v) * top + 0.5); }
float TakeUnit(uint v, uint shift, uint top) { return ((v >> shift) & top) / (float)top; }
uint PackHalf2(float2 v) { return f32tof16(v.x) | f32tof16(v.y) << 16; }
float2 TakeHalf2(uint v) { return float2(f16tof32(v & 0xffffu), f16tof32(v >> 16)); }

uint PackOct(float3 n, uint bits)
{
    float2 p = n.xy / max(abs(n.x) + abs(n.y) + abs(n.z), 1e-8);
    if (n.z < 0) p = (1 - abs(p.yx)) * float2(p.x >= 0 ? 1 : -1, p.y >= 0 ? 1 : -1);
    uint top1 = (1u << (bits - 1)) - 1;
    uint2 q = (uint2)(round(clamp(p, -1, 1) * top1) + top1);
    return q.x | q.y << bits;
}

float3 TakeOct(uint v, uint bits)
{
    float top1 = (1u << (bits - 1)) - 1;
    uint top = (1u << bits) - 1;
    return StitchOct(float2(v & top, v >> bits & top) / top1 - 1);
}

float3 GroundRay(float2 px, float2 size)
{
    float2 at = (px / size * 2 - 1) * float2(1, -1);
    float4x4 p = UNITY_MATRIX_P, v = UNITY_MATRIX_V;
    return (at.x + p[0][2]) / p[0][0] * v[0].xyz + (at.y + p[1][2]) / p[1][1] * v[1].xyz - v[2].xyz;
}

float GroundEye(float z) { return UNITY_MATRIX_P[2][3] / (z + UNITY_MATRIX_P[2][2]); }

GroundTargets PackGround(Varyings i, float3 face, float y)
{
    GroundTargets o;
    float road = saturate(i.sky.z);
    bool paved = PackUnit(road, 255) > 0;
    uint variant = (uint)round(i.foot.w / max(i.foot.z, 1e-3)) & 15u;
    o.a.x = PackOct(face, 16);
    o.a.y = PackOct(normalize(i.normalWS), 12) | PackUnit(i.color.a * 0.5, 254) << 24;
    o.a.z = asuint(i.strata.x);
    [branch] if (paved) o.a.z = f32tof16(i.strata.x - TmStrataOff(TmCoatUV(i.xz + OrgOrigin(_WorldSpaceCameraPos)))) | PackUnit(i.lane.z / max(road, 1e-3) / 8, 255) << 16 | PackUnit(i.lane.w, 15) << 24 | PackUnit(i.sky.w, 15) << 28;
    o.a.w = f32tof16(i.foot.x) | PackUnit(i.strata.y, 255) << 16 | PackUnit(i.strata.w, 255) << 24;
    o.b.x = PackUnit(i.sinter * 0.5 + 0.5, 254) | PackUnit(i.peat.x * 0.5 + 0.5, 254) << 8 | PackUnit(i.peat.y * 0.5 + 0.5, 254) << 16 | PackUnit(i.sky.y, 255) << 24;
    o.b.y = PackUnit(road, 255) | PackUnit(i.field, 63) << 8 | PackUnit(sqrt(max(i.strata.z - y, 0) / 1024), 63) << 14 | PackUnit(i.foot.y, 15) << 20 | PackUnit(i.foot.z, 15) << 24 | variant << 28;
    o.c = paved ? PackHalf2(i.lane.xy) : 0;
    o.z = i.positionCS.z;
    return o;
}

#if defined(GROUND_ONCE)
Texture2D<uint4> _GroundA;
Texture2D<uint2> _GroundB;
Texture2D<uint> _GroundC;
Texture2D<float> _GroundDepth;

float3 GroundStep(float2 px, float3 at)
{
    float3 ray = GroundRay(px, _GroundSize.xy);
    float up = dot(groundFace, at), down = dot(groundFace, ray), far = dot(at, -UNITY_MATRIX_V[2].xyz);
    float t = up / (abs(down) > 1e-9 ? down : 1e-9);
    return ray * (t > 0 ? min(t, 8 * far) : 8 * far) - at;
}

float OffStep(int3 px, int3 to, float off)
{
    float a = off - asfloat(_GroundA.Load(px - to).z), b = asfloat(_GroundA.Load(px + to).z) - off;
    uint2 ba = _GroundB.Load(px - to), bb = _GroundB.Load(px + to);
    a = ba.x == 0 || (ba.y & 255u) > 0 ? 1e9 : a;
    b = bb.x == 0 || (bb.y & 255u) > 0 ? 1e9 : b;
    float s = abs(a) < abs(b) ? a : b;
    return abs(s) < 1e6 ? s : 0;
}

float FootAt(int3 px) { return f16tof32(_GroundA.Load(px).w & 0xffffu); }

Varyings TakeGround(float4 positionCS, float3 fog)
{
    int3 px = int3(positionCS.xy, 0);
    uint4 a = _GroundA.Load(px);
    uint2 b = _GroundB.Load(px);
    Varyings i;
    float z = _GroundDepth.Load(px), eye = GroundEye(z);
    float3 at = GroundRay(positionCS.xy, _GroundSize.xy) * eye;
    groundFace = TakeOct(a.x, 16);
    groundDx = GroundStep(positionCS.xy + float2(1, 0), at);
    groundDy = GroundStep(positionCS.xy + float2(0, 1), at);
    i.positionCS = float4(positionCS.xy, z, eye);
    i.normalWS = TakeOct(a.y, 12);
    float road = TakeUnit(b.y, 0, 255), lift = TakeUnit(b.y, 14, 63), y = at.y + _WorldSpaceCameraPos.y;
    float2 o = OrgOrigin(_WorldSpaceCameraPos);
    i.xz = at.xz + (_WorldSpaceCameraPos.xz - o);
    float2 xa = i.xz + o;
    i.strata = float4(asfloat(a.z), TakeUnit(a.w, 16, 255), y + lift * lift * 1024, TakeUnit(a.w, 24, 255));
    i.color = float4(0, 0, 0, (a.y >> 24) / 127.0);
    [branch] if (i.strata.w < 1 || i.color.a > 1 || _StabbyTerrainOff == 2) i.color.rgb = TmBiomeShade(TmBiomeRgb(xa * _StabbyFieldUV.z + _StabbyFieldUV.w), i.strata.z);
    i.field = TakeUnit(b.y, 8, 63);
    float3 signs = float3(b.x & 255u, b.x >> 8 & 255u, b.x >> 16 & 255u) / 127.0 - 1;
    i.sinter = signs.x;
    i.peat = signs.yz;
    float dk = TakeUnit(b.x, 24, 255);
    i.sky = float4(1 - dk * (1 - _StabbyCaveDarkOff), dk, road, 0);
    i.foot = float4(f16tof32(a.w & 0xffffu), TakeUnit(b.y, 20, 15), TakeUnit(b.y, 24, 15), 0);
    i.foot.w = (b.y >> 28) * i.foot.z;
    i.lane = 0;
    groundOff = 0;
    [branch] if (road > 0)
    {
        i.strata.x = f16tof32(a.z & 0xffffu) + TmStrataOff(TmCoatUV(xa));
        i.lane = float4(TakeHalf2(_GroundC.Load(px)), TakeUnit(a.z, 16, 255) * 8 * road, TakeUnit(a.z, 24, 15));
        i.sky.w = TakeUnit(a.z, 28, 15);
    }
    else if (i.strata.w < 1 || i.color.a > 1) groundOff = float2(OffStep(px, int3(1, 0, 0), i.strata.x), OffStep(px, int3(0, 1, 0), i.strata.x));
    i.fog = float4(fog, ComputeFogFactor(z * eye));
    groundFw = 0;
    [branch] if (i.foot.y > 0)
    {
        float4 side = abs(float4(FootAt(px + int3(-1, 0, 0)), FootAt(px + int3(1, 0, 0)), FootAt(px + int3(0, -1, 0)), FootAt(px + int3(0, 1, 0))) - i.foot.x);
        groundFw = min(side.x, side.y) + min(side.z, side.w);
    }
    return i;
}
#else
GroundTargets FragGround(Varyings i)
{
    float3 n = normalize(i.normalWS);
    float y = _WorldSpaceCameraPos.y + GroundRay(i.positionCS.xy, _ScaledScreenParams.xy).y * GroundEye(i.positionCS.z);
    return PackGround(i, GroundFace(float3(i.xz.x, i.strata.z, i.xz.y), n), y);
}
#endif

#endif
