#ifndef STABBY_AIR_LIQUID
#define STABBY_AIR_LIQUID

#include "Assets/Viewer/Shaders/LocalLights.hlsl"
#include "Assets/Viewer/Shaders/Sky.hlsl"
#include "Assets/Viewer/Shaders/CaveSky.hlsl"
#include "Assets/Viewer/Shaders/CloudDeck.hlsl"

float3 AirLiquidLight(float3 wp, float3 v, float4 positionCS)
{
    Light l = GetMainLight();
    float cave = CaveSky(wp);
    float sun = saturate(l.direction.y * 2 + 0.1);
    float fwd = pow(saturate(dot(-v, l.direction)), 4);
    float3 sky = _StabbySky.rgb * cave;
    float floorLift = 0.12 * saturate(dot(sky, 1.0 / 3) * 2.5);
    return sky * 0.9 + floorLift + l.color * cave * sun * (0.6 + 0.9 * fwd) + LocalLightsWrap(wp, v, positionCS, 1);
}

half3 AirLiquidFog(half3 c, float3 wp, float fog) { return StabbyDeckMix(StabbyMixFog(c, wp, fog), wp, 1); }

#endif
