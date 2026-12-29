#ifndef STABBY_ROOM_BOX
#define STABBY_ROOM_BOX

float RoomDepth(float3 wp, float4 mid, float4 h)
{
    float3 d = wp - mid.xyz, in3 = h.xyz - abs(float3(mid.w * d.x + h.w * d.z, d.y, mid.w * d.z - h.w * d.x));
    return min(in3.x, min(in3.y, in3.z));
}

#endif
