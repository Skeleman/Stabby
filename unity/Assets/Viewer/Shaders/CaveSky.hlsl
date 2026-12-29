#ifndef STABBY_CAVE_SKY
#define STABBY_CAVE_SKY

#include "RoomBox.hlsl"

TEXTURE3D(_StabbyCaveDark);
SAMPLER(sampler_StabbyCaveDark);
float4 _StabbyCaveDarkMin, _StabbyCaveDarkInv;
float _StabbyCaveDarkOff;
float3 _StabbyRoomDay;
int _StabbyRoomFires;
float4 _StabbyRoomFireAt[4], _StabbyRoomFireMid[4], _StabbyRoomFireHalf[4], _StabbyRoomFireColor[4];

float3 RoomFire(float3 wp)
{
    float3 sum = 0;
    [loop] for (int k = 0; k < _StabbyRoomFires; k++)
    {
        float4 at = _StabbyRoomFireAt[k];
        float3 far = wp - at.xyz;
        sum += _StabbyRoomFireColor[k].rgb * (saturate(5 * (RoomDepth(wp, _StabbyRoomFireMid[k], _StabbyRoomFireHalf[k]) + 0.1)) * (1 / (1 + 0.1 * dot(far, far)) + at.w));
    }
    return sum;
}

float CaveSky(float3 wp, out float3 room)
{
    room = 0;
    float3 uvw = (wp - _StabbyCaveDarkMin.xyz) * _StabbyCaveDarkInv.xyz;
    [branch] if (_StabbyCaveDarkMin.w <= 0 || any(uvw < 0) || any(uvw > 1)) return 1;
    float2 v = SAMPLE_TEXTURE3D_LOD(_StabbyCaveDark, sampler_StabbyCaveDark, uvw, 0).rg;
    room = v.g * _StabbyRoomDay + RoomFire(wp);
    return 1 - v.r * (1 - _StabbyCaveDarkOff);
}

float CaveSky(float3 wp)
{
    float3 room;
    return CaveSky(wp, room);
}

#endif
