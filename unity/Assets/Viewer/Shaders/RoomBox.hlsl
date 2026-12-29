#ifndef STABBY_ROOM_BOX
#define STABBY_ROOM_BOX

float3 RoomLocal(float3 wp, float4 mid, float4 h)
{
    float3 d = wp - mid.xyz;
    return float3(mid.w * d.x + h.w * d.z, d.y, mid.w * d.z - h.w * d.x);
}

float RoomDepth(float3 local, float3 h)
{
    float3 in3 = h - abs(local);
    return min(in3.x, min(in3.y, in3.z));
}

float RoomDepth(float3 wp, float4 mid, float4 h) { return RoomDepth(RoomLocal(wp, mid, h), h.xyz); }

#endif
