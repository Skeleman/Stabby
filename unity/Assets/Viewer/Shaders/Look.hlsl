#ifndef STABBY_LOOK_INCLUDED
#define STABBY_LOOK_INCLUDED

#include "Assets/Viewer/Shaders/Common.hlsl"

float4 _StabbyLook;

float LookRough() { return _StabbyLook.y; }

float3 LookColor(float3 c, float allow)
{
    float t = _StabbyLook.x * allow;
    float mx = max(c.r, max(c.g, c.b)), mn = min(c.r, min(c.g, c.b));
    float s = (mx - mn) / max(mx, 1e-5);
    if (t <= 0 || s <= t) return c;
    float o = s - t;
    float k = (t + o / (1 + 2.5 * o)) / s;
    float lum = dot(c, Luma);
    return lum + (c - lum) * k;
}

float3 LookSheen(float3 n, float3 v, float3 ld, float3 lc, float rough)
{
    if (_StabbyLook.y <= 0) return 0;
    float r = max(rough, 0.05), a = r * r, e = max(2 / (a * a) - 2, 1);
    float nl = saturate(dot(n, ld)), nv = saturate(dot(n, v));
    float f = _StabbyLook.z + (1 - _StabbyLook.z) * pow(1 - nv, 5) * (1 - r);
    return lc * (nl * f * pow(saturate(dot(n, normalize(ld + v))), e) * (e + 8) / 25.13);
}

#if defined(STABBY_TERRAIN_DEBUG)
float _StabbySurfaceDebug;

half4 SurfaceLayer(float3 albedo, float3 n, float rough, float ao)
{
    float3 c = _StabbySurfaceDebug < 1.5 ? albedo : _StabbySurfaceDebug < 2.5 ? 0.5 + 0.5 * n : (_StabbySurfaceDebug < 3.5 ? rough : ao).xxx;
    return half4(c, 1);
}
#define SURFACE_LAYER(albedo, n, rough, ao) [branch] if (_StabbySurfaceDebug > 0) return SurfaceLayer(albedo, n, rough, ao);
#else
#define SURFACE_LAYER(albedo, n, rough, ao)
#endif

#endif
