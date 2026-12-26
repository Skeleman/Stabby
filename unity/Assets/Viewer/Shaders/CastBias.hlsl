#ifndef STABBY_CAST_BIAS
#define STABBY_CAST_BIAS

float3 _LightDirection;
float3 _LightPosition;

float3 CastBias(float3 wp, float3 wn, float depth)
{
    float3 to = any(UNITY_MATRIX_VP[3].xyz != 0) ? normalize(_LightPosition - wp) : _LightDirection;
    return ApplyShadowBias(wp, wn, to) - to * _ShadowBias.x * (1 - depth);
}

#endif
