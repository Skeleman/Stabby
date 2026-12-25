#ifndef STABBY_TERRAIN_STITCH
#define STABBY_TERRAIN_STITCH

#include "Assets/Viewer/Shaders/Common.hlsl"

CBUFFER_START(UnityPerMaterial)
float4 _StitchMask;
CBUFFER_END

#ifdef UNITY_DOTS_INSTANCING_ENABLED
UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
    UNITY_DOTS_INSTANCED_PROP(float4, _StitchMask)
UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
#define _StitchMask UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _StitchMask)
#endif

float3 StitchOct(float2 e)
{
    float3 n = float3(e, 1 - abs(e.x) - abs(e.y));
    float k = saturate(-n.z);
    n.xy += n.xy >= 0 ? -k : k;
    return normalize(n);
}

float StitchT(float3 positionOS, float4 stitch)
{
    float4 sm = _StitchMask;
    uint bits = (uint)stitch.w, mask = (uint)sm.x;
    float t = 0;
    if (sm.z > 0) t = saturate((distance(TransformObjectToWorld(positionOS), _StabbyEye.xyz) - sm.y) / (sm.z - sm.y));
    if ((bits & (mask >> 8 | 32768u)) != 0) t = 0;
    if ((bits & mask & 255u) != 0) t = 1;
    return t;
}

float3 StitchPosition(float3 positionOS, uint3 offset, float bits, out float4 stitch, out float lift, out float t)
{
    stitch = float4(positionOS + f16tof32(offset), bits);
    lift = ((uint)bits & 4096u) != 0 ? _StitchMask.w * 0.5 + 20 : 0;
    t = StitchT(positionOS + float3(0, lift, 0), stitch);
    return lerp(positionOS, stitch.xyz, t);
}

#endif
