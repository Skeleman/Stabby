#ifndef STABBY_FAR_SHADE
#define STABBY_FAR_SHADE

TEXTURE2D(_StabbyFarShade);
TEXTURE2D(_StabbyFarShade2);
SAMPLER(sampler_StabbyFarShade);
float4 _StabbyFarShadeA, _StabbyFarShadeU, _StabbyFarShadeB;
float4 _StabbyFarShadeA2, _StabbyFarShadeU2, _StabbyFarShadeB2;

float FarShadeLit(TEXTURE2D_PARAM(map, samp), float3 wp, float4 place, float4 axes, float4 look, out float edge)
{
    float2 d = wp.xz - place.xy;
    float2 uv = float2(dot(d, axes.xy), dot(d, axes.zw)) * place.z + 0.5;
    float2 e = abs(uv - 0.5);
    edge = saturate((0.5 - max(e.x, e.y)) * 20);
    float top = SAMPLE_TEXTURE2D_LOD(map, samp, uv, 0).r;
    return saturate((wp.y + look.y - top) * look.x + 0.5);
}

half FarShade(float3 wp, half atten)
{
    [branch] if (_StabbyFarShadeB.w <= 0) return atten;
    float fade = GetMainLightShadowFade(wp);
    [branch] if (fade <= 0) return atten;
    float edge;
    float lit = FarShadeLit(TEXTURE2D_ARGS(_StabbyFarShade, sampler_StabbyFarShade), wp, _StabbyFarShadeA, _StabbyFarShadeU, _StabbyFarShadeB, edge);
    float outer = 1;
    [branch] if (edge < 1 && _StabbyFarShadeB2.w > 0)
    {
        float edge2;
        outer = lerp(1, FarShadeLit(TEXTURE2D_ARGS(_StabbyFarShade2, sampler_StabbyFarShade), wp, _StabbyFarShadeA2, _StabbyFarShadeU2, _StabbyFarShadeB2, edge2), edge2);
    }
    lit = lerp(outer, lit, edge);
    return atten - fade * (1 - lit);
}

#endif
