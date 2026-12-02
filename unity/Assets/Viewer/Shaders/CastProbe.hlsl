#ifndef STABBY_CAST_PROBE
#define STABBY_CAST_PROBE

float _StabbyCastProbe;

bool CastProbeOff(uint family)
{
    uint m = (uint)_StabbyCastProbe;
    if (m == 0u) return false;
    if (((m >> family) & 1u) != 0u) return true;
    if ((m >> 4) == 0u) return false;
    float s = length(UNITY_MATRIX_VP[0].xyz);
    float best = 1e9;
    uint k = 0u;
    for (uint c = 0u; c < 4u; c++)
    {
        float e = abs(log2(max(length(_MainLightWorldToShadow[c][0].xyz), 1e-12) / max(s, 1e-12)) + 2);
        if (e < best) { best = e; k = c; }
    }
    return ((m >> (4u + k)) & 1u) != 0u;
}

#endif
