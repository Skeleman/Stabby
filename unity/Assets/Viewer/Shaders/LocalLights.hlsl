#ifndef STABBY_LOCAL_LIGHTS
#define STABBY_LOCAL_LIGHTS

#include "RoomBox.hlsl"

#define LOCAL_SHADOW_TEXELS 2
#define LOCAL_SHADOW_LIFT_M 0.01
#define LOCAL_LIT_KNEE 0.35
#define LOCAL_LIT_ROLL 0.2
#define LOCAL_ROOM_EDGE_M 0.07
#define LOCAL_ROOM_FADE_M 0.05
#define LOCAL_DOOR_WALL_M 0.14
#define LOCAL_DOOR_SOFT_M 0.15
#define LOCAL_DOOR_BEAM 1.1
#define LOCAL_DOOR_SLANT 0.3

#if USE_CLUSTER_LIGHT_LOOP
#define LOCAL_LAMP_COUNT URP_FP_PROBES_BEGIN
#else
#define LOCAL_LAMP_COUNT GetAdditionalLightsCount()
#endif

CBUFFER_START(StabbyLightRooms)
float4 _StabbyLightRoomMid[MAX_VISIBLE_LIGHTS];
float4 _StabbyLightRoomHalf[MAX_VISIBLE_LIGHTS];
float4 _StabbyLightDoorA[MAX_VISIBLE_LIGHTS];
float4 _StabbyLightDoorB[MAX_VISIBLE_LIGHTS];
float4 _StabbyLightDoorFill[MAX_VISIBLE_LIGHTS];
CBUFFER_END

float3 LocalLightAt(int light)
{
#if USE_STRUCTURED_BUFFER_FOR_LIGHT_DATA
    return _AdditionalLightsBuffer[light].position.xyz;
#else
    return _AdditionalLightsPosition[light].xyz;
#endif
}

float DoorSpill(float3 p, float3 lamp, float3 h, float4 a, float4 b)
{
    float3 d = p - lamp;
    float2 leave = (h.xz + LOCAL_DOOR_WALL_M - lamp.xz * sign(d.xz)) / max(abs(d.xz), 1e-4);
    float3 q = lamp + min(leave.x, leave.y) * d;
    float2 in2 = float2(a.w - distance(q.xz, a.xy), b.w - distance(q.xz, b.xy));
    float2 open = saturate(0.5 + min(in2, float2(a.z, b.z) - q.y) / LOCAL_DOOR_SOFT_M);
    return max(open.x, open.y) * saturate(1 + (q.y + h.y) / LOCAL_DOOR_SOFT_M);
}

float DoorFill(float3 p, float3 n, float3 h, float4 d, float wrap)
{
    float2 over = abs(d.xy) - h.xz, face = over.x < over.y ? float2(0, sign(d.y)) : float2(sign(d.x), 0);
    float3 to = float3(d.x, 0.5 * (d.z - h.y), d.y) - p;
    float area = 2 * d.w * (d.z + h.y), d2 = dot(to, to), near = rsqrt(max(d2, 1e-4)), past = -dot(face, to.xz);
    float beam = LOCAL_DOOR_BEAM * lerp(LOCAL_DOOR_SLANT, 1, saturate(past * near)) * area / max(area + d2, 1e-4);
    return saturate(past / LOCAL_DOOR_SOFT_M) * beam * saturate((dot(n, to) * near + wrap) / (1 + wrap));
}

#ifdef ADDITIONAL_LIGHT_CALCULATE_SHADOWS
half LocalShadow(int light, half4 shadow, float3 to, float3 wp, float3 n)
{
    int slice = shadow.w;
    if (shadow.z) slice += CubeMapFaceID(-to);
#if USE_STRUCTURED_BUFFER_FOR_LIGHT_DATA
    float4x4 m = _AdditionalLightsWorldToShadow_SSBO[slice];
#else
    float4x4 m = _AdditionalLightsWorldToShadow[slice];
#endif
    float texel = dot(m[3], float4(wp, 1)) / (length(cross(m[0].xyz, m[3].xyz)) * _AdditionalShadowmapSize.z), slope = dot(n, to);
    return AdditionalLightShadow(light, wp + n * (LOCAL_SHADOW_TEXELS * texel * sqrt(saturate(1 - slope * slope))) + to * LOCAL_SHADOW_LIFT_M, to, half4(1, 1, 1, 1), half4(0, 0, 0, 0));
}
#endif

Light LocalLight(uint i, float3 wp, float3 n, float wrap, float back, out float fill)
{
#if USE_CLUSTER_LIGHT_LOOP
    int light = i;
#else
    int light = GetPerObjectLightIndex(i);
#endif
    Light a = GetAdditionalPerObjectLight(light, wp);
    float outside = 0;
    fill = 0;
#ifdef ADDITIONAL_LIGHT_CALCULATE_SHADOWS
    half4 shadow = GetAdditionalLightShadowParams(light);
    [branch] if (shadow.w >= 0)
    {
#ifndef STABBY_TRIAL_EARLY
        a.shadowAttenuation = LocalShadow(light, shadow, a.direction, wp, n);
#endif
        outside = shadow.x * (1 - GetAdditionalLightShadowFade(wp));
    }
#endif
    float4 room = _StabbyLightRoomHalf[light];
    [branch] if (room.x > 0)
    {
        float4 mid = _StabbyLightRoomMid[light];
        float3 p = RoomLocal(wp, mid, room);
        float within = saturate((RoomDepth(p, room.xyz) + LOCAL_ROOM_EDGE_M) / LOCAL_ROOM_FADE_M);
        float3 lamp = RoomLocal(LocalLightAt(light), mid, room), far = p - lamp;
#ifdef STABBY_TRIAL_DOOR
        float4 held = _StabbyLightDoorFill[light];
        [branch] if (within <= 0 && held.x + held.y > 0)
        {
            float3 turned = RoomLocal(n, float4(0, 0, 0, mid.w), room);
            fill = a.distanceAttenuation * dot(far, far) * (held.x * DoorFill(p, turned, room.xyz, _StabbyLightDoorA[light], wrap) + held.y * DoorFill(p, turned, room.xyz, _StabbyLightDoorB[light], wrap));
        }
#endif
        a.distanceAttenuation *= max(outside, max(within, DoorSpill(p, lamp, room.xyz, _StabbyLightDoorA[light], _StabbyLightDoorB[light])));
    }
#if defined(ADDITIONAL_LIGHT_CALCULATE_SHADOWS) && defined(STABBY_TRIAL_EARLY)
    [branch] if (shadow.w >= 0 && a.distanceAttenuation > 0 && dot(n, a.direction) > -back) a.shadowAttenuation = LocalShadow(light, shadow, a.direction, wp, n);
#endif
    return a;
}

#ifndef LOCAL_FAR_LAMPS_SKIP
#define LOCAL_FAR_LAMPS_SKIP false
#endif
#define FAR_LAMP_CELLS 128
#define FAR_LAMP_CELL_M 8

Texture2D<float4> _StabbyFarLamps;
Texture2D<float> _StabbyFarLampCells;
float4 _StabbyFarLampBox;

float3 FarLamps(float3 wp, float3 n, float wrap)
{
    float3 sum = 0;
    [branch] if (all(abs(wp.xz - _StabbyFarLampBox.xy) < _StabbyFarLampBox.zw) && !(LOCAL_FAR_LAMPS_SKIP))
    {
        uint span = _StabbyFarLampCells.Load(int3(int2(floor(wp.xz / FAR_LAMP_CELL_M)) & (FAR_LAMP_CELLS - 1), 0));
        uint at = (span >> 8) + FAR_LAMP_CELLS * FAR_LAMP_CELLS, end = at + (span & 255);
        [loop] for (; at < end; at++)
        {
            uint lamp = 2 * (uint)_StabbyFarLampCells.Load(int3(at % FAR_LAMP_CELLS, at / FAR_LAMP_CELLS, 0));
            int3 texel = int3(lamp % FAR_LAMP_CELLS, lamp / FAR_LAMP_CELLS, 0);
            float4 a = _StabbyFarLamps.Load(texel);
            float3 to = a.xyz - wp;
            float d2 = max(dot(to, to), HALF_MIN), fall = saturate(1 - (d2 * a.w) * (d2 * a.w));
            sum += _StabbyFarLamps.Load(texel + int3(1, 0, 0)).rgb * (fall * fall / d2 * saturate((dot(n, to) * rsqrt(d2) + wrap) / (1 + wrap)));
        }
    }
    return sum;
}

float3 LocalLightsWrap(float3 wp, float3 n, float4 positionCS, float wrap)
{
    float3 sum = 0;
#if USE_CLUSTER_LIGHT_LOOP || defined(_ADDITIONAL_LIGHTS)
    InputData inputData = (InputData)0;
    inputData.positionWS = wp;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    uint pixelLightCount = GetAdditionalLightsCount();
    [branch] if (LOCAL_LAMP_COUNT > 0)
    {
    LIGHT_LOOP_BEGIN(pixelLightCount)
        float fill;
        Light a = LocalLight(lightIndex, wp, n, wrap, wrap, fill);
        sum += a.color * (a.distanceAttenuation * a.shadowAttenuation * saturate((dot(n, a.direction) + wrap) / (1 + wrap)) + fill);
    LIGHT_LOOP_END
    }
#endif
    return sum + FarLamps(wp, n, wrap);
}

float3 LocalLit(float3 albedo, float3 light)
{
    float3 c = albedo * light;
    float peak = max(c.r, max(c.g, c.b));
    [branch] if (peak > LOCAL_LIT_KNEE) c *= (LOCAL_LIT_KNEE + LOCAL_LIT_ROLL * log(1 + (peak - LOCAL_LIT_KNEE) / LOCAL_LIT_ROLL)) / peak;
    return c;
}

float3 LocalLights(float3 albedo, float3 wp, float3 n, float4 positionCS) { return LocalLit(albedo, LocalLightsWrap(wp, n, positionCS, 0)); }

struct LocalGlint { float3 diffuse; float3 spec; float3 color; float3 dir; };

LocalGlint LocalLightsGlint(float3 wp, float3 n, float3 v, float e, float4 positionCS)
{
    LocalGlint g = (LocalGlint)0;
#if USE_CLUSTER_LIGHT_LOOP || defined(_ADDITIONAL_LIGHTS)
    InputData inputData = (InputData)0;
    inputData.positionWS = wp;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    uint pixelLightCount = GetAdditionalLightsCount();
    float3 acc = 0;
    [branch] if (LOCAL_LAMP_COUNT > 0)
    {
    LIGHT_LOOP_BEGIN(pixelLightCount)
        float fill;
        Light a = LocalLight(lightIndex, wp, n, 0, 2, fill);
        float3 col = a.color * (a.distanceAttenuation * a.shadowAttenuation);
        float3 hv = a.direction + v;
        float3 h = hv * rsqrt(max(dot(hv, hv), 1e-6));
        g.diffuse += col * saturate(dot(n, a.direction)) + a.color * fill;
        g.spec += col * pow(saturate(dot(n, h)), e);
        g.color += col;
        acc += a.direction * dot(col, float3(0.3, 0.59, 0.11));
    LIGHT_LOOP_END
    }
    g.dir = acc * rsqrt(max(dot(acc, acc), 1e-12));
#endif
    return g;
}
#endif
