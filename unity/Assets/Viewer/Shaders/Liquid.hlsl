#ifndef STABBY_LIQUID
#define STABBY_LIQUID
#include "Assets/Viewer/Shaders/Common.hlsl"
#include "Assets/Viewer/Shaders/LiquidConsts.hlsl"

float4 _StabbyLiquid[160];

float4 Liquid(float id, int row) { return _StabbyLiquid[clamp((int)round(id), 0, 15) * 10 + row]; }
bool IsSea(float kind) { return kind >= SeaGate; }
bool IsOpen(float kind) { return kind > LakeGate; }
float DischargeResponse(float discharge) { return saturate(log2(1 + discharge) / DischargeOctaves); }
float FallTime(float drop) { return sqrt(2 * max(drop, 0) / Gravity); }

#endif
