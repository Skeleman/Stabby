#ifndef STABBY_FAR_SHADE
#define STABBY_FAR_SHADE

TEXTURE2D(_StabbyFarShade);
SAMPLER(sampler_StabbyFarShade);
float4 _StabbyFarShadeA, _StabbyFarShadeU, _StabbyFarShadeB;

half FarShade(float3 wp, half atten)
{
    [branch] if (_StabbyFarShadeB.w <= 0) return atten;
    float fade = GetMainLightShadowFade(wp);
    [branch] if (fade <= 0) return atten;
    float2 d = wp.xz - _StabbyFarShadeA.xy;
    float2 uv = float2(dot(d, _StabbyFarShadeU.xy), dot(d, _StabbyFarShadeU.zw)) * _StabbyFarShadeA.z + 0.5;
    float2 e = abs(uv - 0.5);
    float edge = saturate((0.5 - max(e.x, e.y)) * 20);
    float top = SAMPLE_TEXTURE2D_LOD(_StabbyFarShade, sampler_StabbyFarShade, uv, 0).r;
    float lit = lerp(1, saturate((wp.y + _StabbyFarShadeB.y - top) * _StabbyFarShadeB.x + 0.5), edge);
    return atten - fade * (1 - lit);
}

#endif
