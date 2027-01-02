#ifndef STABBY_COMMON
#define STABBY_COMMON

static const float3 Luma = float3(0.2126, 0.7152, 0.0722);
static const float2x2 Turn = float2x2(0.8, -0.6, 0.6, 0.8);
static const float3 NoonSun = float3(-0.50652, 0.61566, 0.60365);
float4 _StabbyEye, _StabbyTube, _StabbyTubeWay;

float3 ToLinear(float3 c) { return c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4); }

float Bayer(float2 p)
{
    uint2 q = (uint2)p & 3u;
    static const float m[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
    return (m[(q.x << 2) | q.y] + 0.5) / 16.0;
}

float TubeFade(float fade, float3 wp)
{
    float3 d = wp - _StabbyTube.xyz;
    float t = dot(d, _StabbyTubeWay.xyz);
    float2 body = d.xz - _StabbyTube.w * _StabbyTubeWay.xz;
    return t < _StabbyTube.w && dot(body, body) * _StabbyTubeWay.w > 1.5 ? fade * smoothstep(0.75, 1, (dot(d, d) - t * t) * _StabbyTubeWay.w) : fade;
}

static const float PlantNear = 0.5;
float PlantCut(float4 positionCS) { return positionCS.w - PlantNear; }

float4 Bytes01(uint h) { return float4(h & 255u, (h >> 8) & 255u, (h >> 16) & 255u, h >> 24) * (1.0 / 255); }
uint PackBytes(float4 v) { return dot((uint4)(v * 255 + 0.5), uint4(1, 1 << 8, 1 << 16, 1 << 24)); }

float ScreenPx(float size, float dist, float focal) { return size / max(dist, 0.01) * focal; }

float3 FadeCode(float y)
{
    float c = floor(0.5 * y), k = floor(c / 16);
    return float3(y - 2 * c, k, (c - 16 * k) / 15);
}

float4 _StabbySky, _StabbyGround;

float3 HemiAmbient(float3 ground, float up, float side)
{
    bool set = _StabbySky.a > 0 || _StabbyGround.a > 0;
    return lerp(set ? ground : float3(0.25, 0.24, 0.22), side * (set ? _StabbySky.rgb : float3(0.45, 0.5, 0.58)), up);
}

float3 HemiAmbient(float3 ground, float up)
{
    return HemiAmbient(ground, up, 1);
}

float3 CaveLit(float3 c, float sky)
{
    return lerp(dot(c, Luma) * float3(1.06, 1, 0.9), c, sky * sky) * sky;
}

float3 StitchOct(float2 e)
{
    float3 n = float3(e, 1 - abs(e.x) - abs(e.y));
    float k = saturate(-n.z);
    n.xy += n.xy >= 0 ? -k : k;
    return normalize(n);
}

float2 Grad(int2 p)
{
    uint2 q = asuint(p) * uint2(1597334673u, 3812015801u);
    uint h = (q.x ^ q.y) * 1597334673u;
    h ^= h >> 16;
    h *= 2246822519u;
    h ^= h >> 13;
    return float2(h & 0xffffu, h >> 16) / 32767.5 - 1;
}

float3 Noise(float2 p)
{
    float2 fl = floor(p), f = p - fl;
    int2 i = (int2)fl;
    float2 u = f * f * f * (f * (f * 6 - 15) + 10), du = 30 * f * f * (f * (f - 2) + 1);
    float2 ga = Grad(i), gb = Grad(i + int2(1, 0)), gc = Grad(i + int2(0, 1)), gd = Grad(i + 1);
    float va = dot(ga, f), vb = dot(gb, f - float2(1, 0)), vc = dot(gc, f - float2(0, 1)), vd = dot(gd, f - 1);
    float k = va - vb - vc + vd;
    float v = va + u.x * (vb - va) + u.y * (vc - va) + u.x * u.y * k;
    float2 d = ga + u.x * (gb - ga) + u.y * (gc - ga) + u.x * u.y * (ga - gb - gc + gd) + du * (u.yx * k + float2(vb - va, vc - va));
    return float3(v, d);
}

#endif
