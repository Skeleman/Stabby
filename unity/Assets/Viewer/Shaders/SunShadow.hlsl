#ifndef STABBY_SUN_SHADOW
#define STABBY_SUN_SHADOW

static const float SunShadowMaxSlope = 20;

half SunShadow(float3 wp, float3 n, float3 at)
{
#if !defined(MAIN_LIGHT_CALCULATE_SHADOWS)
    return 1;
#else
    #ifdef _MAIN_LIGHT_SHADOWS_CASCADE
    float4x4 m = _MainLightWorldToShadow[ComputeCascadeIndex(at)];
    #else
    float4x4 m = _MainLightWorldToShadow[0];
    #endif
    float3 s = mul(m, float4(at, 1)).xyz;
    float3 ru = m[0].xyz, rv = m[1].xyz, rz = m[2].xyz;
    float2 px = _MainLightShadowmapSize.xy;
    float perM = length(rz), least = perM / SunShadowMaxSlope, face = dot(n, rz);
    float2 tilt = float2(dot(n, ru) / max(dot(ru, ru), 1e-12), dot(n, rv) / max(dot(rv, rv), 1e-12));
    float2 slope = -tilt * px * perM * perM / (face < 0 ? min(face, -least) : max(face, least));
    float sharp = length(ru) * _MainLightShadowmapSize.z / max(perM, 1e-12);
    float2 t = s.xy * _MainLightShadowmapSize.zw - 0.5, b = floor(t), f = t - b, g = 1 - f;
    float2 w0 = g * g * g / 6, w3 = f * f * f / 6, w1 = (4 + f * f * (3 * f - 6)) / 6, w2 = (4 + g * g * (3 * g - 6)) / 6;
    float4 x = slope.x * (float4(-1, 0, 1, 2) - f.x) + s.z, y = slope.y * (float4(-1, 0, 1, 2) - f.y);
    float2 uv = b * px;
    float4 d00 = GATHER_RED_TEXTURE2D(_MainLightShadowmapTexture, sampler_LinearClamp, uv);
    float4 d10 = GATHER_RED_TEXTURE2D(_MainLightShadowmapTexture, sampler_LinearClamp, uv + float2(2, 0) * px);
    float4 d01 = GATHER_RED_TEXTURE2D(_MainLightShadowmapTexture, sampler_LinearClamp, uv + float2(0, 2) * px);
    float4 d11 = GATHER_RED_TEXTURE2D(_MainLightShadowmapTexture, sampler_LinearClamp, uv + float2(2, 2) * px);
    float4 wl = float4(w0.x, w1.x, w1.x, w0.x), wr = float4(w2.x, w3.x, w3.x, w2.x);
    float4 wb = float4(w1.y, w1.y, w0.y, w0.y), wt = float4(w3.y, w3.y, w2.y, w2.y);
    float sun = dot(wl * wb, saturate((x.xyyx + y.yyxx - d00) * sharp + 0.5))
              + dot(wr * wb, saturate((x.zwwz + y.yyxx - d10) * sharp + 0.5))
              + dot(wl * wt, saturate((x.xyyx + y.wwzz - d01) * sharp + 0.5))
              + dot(wr * wt, saturate((x.zwwz + y.wwzz - d11) * sharp + 0.5));
    sun = BEYOND_SHADOW_FAR(s) ? 1 : lerp(1, sun, GetMainLightShadowParams().x);
    return lerp(sun, 1, GetMainLightShadowFade(wp));
#endif
}

Light SunLight(float3 wp, float3 n)
{
    Light l = GetMainLight();
    l.shadowAttenuation = SunShadow(wp, n, wp);
    return l;
}

#endif
