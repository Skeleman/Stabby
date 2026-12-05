#ifndef STABBY_LIQUID_CONSTS
#define STABBY_LIQUID_CONSTS
static const int SwTrains = 7;
static const float SwTrainL[7] = { 1, 0.66, 0.47, 0.31, 0.21, 0.14, 0.095 };
static const float2 SwTrainD[7] = { float2(0.799, 0.602), float2(0.156, 0.988), float2(0.966, 0.259), float2(0.515, 0.857), float2(0.999, 0.052), float2(0.669, 0.743), float2(0.899, 0.438) };
static const float SwTrainInvL[7] = { 1, 1.515152, 2.12766, 3.225806, 4.761905, 7.142857, 10.52632 };
static const float SwTrainRate[7] = { 1, 1.230915, 1.45865, 1.796053, 2.182179, 2.672612, 3.244428 };
static const float SwTrainP[7] = { 1, 0.72, 0.55, 0.4, 0.29, 0.2, 0.14 };
static const float SwTrainS[7] = { 0.6, 0.6, 0.65, 0.7, 0.8, 0.85, 0.9 };
static const float SwTrainPh[7] = { 0, 0.37, 0.71, 0.19, 0.53, 0.83, 0.29 };
static const float2 SwGroupDir = float2(0.8, 0.6);
static const float2 SwWarpA = float2(0.6, 0.8);
static const float2 SwWarpB = float2(-0.8, 0.6);
static const float SwGroupDepth = 0.3;
static const float SwGroupL = 260;
static const float SwGroupSpeed = 4;
static const float SwWarpGain = 0.25;
static const float SwWarpAL = 3100;
static const float SwWarpBL = 2700;
static const float SwPeak = 4.29;
static const float SwStart = 12;
static const float SwFull = 4;
static const float SwRef = 8;
static const float SwBreaking = 0.39;
static const float SwSharp = 2.5;
static const float SwEase = 0.125;
static const float SwShoreSlope = 0.05;
static const float SwShoreFade = 0.3;
static const float SwPeakShare = 0.5;
static const float Gravity = 9.81;
static const float SlopeRange = 0.1;
static const float LiquidSea = 1;
static const float LiquidLake = 0.5;
static const float LiquidPool = 0;
static const float SeaGate = 0.99;
static const float LakeGate = 0.25;
static const float DischargeOctaves = 9;
#endif
