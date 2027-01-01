#ifndef STABBY_STONE_BED
#define STABBY_STONE_BED

TEXTURE2D_ARRAY(_StabbyStoneBed);
SAMPLER(sampler_StabbyStoneBed);
float4 _StabbyStoneSlot[64];
float _StabbyStoneSize;
static float tmStoneR = 0;

float StoneBedW()
{
    return _StabbyStoneSlot[tmGI & 0xffffff].x > 0 && !TmP(2097152) ? tmGA * _StabbySurfaceBaked * ((tmGI >> 24) / 255.0) : 0;
}

void StoneBedApply(float2 p, float3 v, float3 n, float fp, inout float3 c, inout float2 g)
{
    float w = tmNear > 0 ? StoneBedW() : 0;
    [branch] if (w > 0.001)
    {
        uint gi = tmGI & 0xffffff;
        float4 s = _StabbyStoneSlot[gi];
        float sl = 2 * (s.x - 1);
        float2 uv = p * s.y;
        float lod = max(log2(fp * s.y * _StabbyStoneSize) + 0.5, 0);
        float pk = saturate(1 - lod) * smoothstep(0.55, 0.92, n.y);
        [branch] if (pk > 0)
        {
            float h0 = SAMPLE_TEXTURE2D_ARRAY_LOD(_StabbyStoneBed, sampler_StabbyStoneBed, uv, sl + 1, lod).b;
            uv += v.xz * ((h0 - 1) * s.z * pk * s.y);
        }
        float4 a = SAMPLE_TEXTURE2D_ARRAY_LOD(_StabbyStoneBed, sampler_StabbyStoneBed, uv, sl, lod);
        float4 r = SAMPLE_TEXTURE2D_ARRAY_LOD(_StabbyStoneBed, sampler_StabbyStoneBed, uv, sl + 1, lod);
        w = saturate((w - 0.5 + 2.4 * w * (1 - w) * (r.b - 0.5)) * lerp(8, 2, saturate(lod * 0.25)) + 0.5) * tmNear;
        float3 gc = tmGA * _StabbyGroundC[gi].rgb, lw = float3(0.3, 0.55, 0.15);
        float3 tint = clamp(lerp(dot(tmGC, lw) / max(dot(gc, lw), 1e-3), tmGC / max(gc, 1e-3), 0.3), 0.6, 1.5);
        c = lerp(c, a.rgb * a.rgb * r.a * tint, w);
        g = lerp(g, (r.rg * 2 - 1) * s.w, w);
        tmStoneR = w * (a.a - _StabbyGroundP[gi].z);
    }
}

SAMPLER(sampler_TrilinearRepeatAniso4);

float3 RoadBed(int k, float2 p, float3 v, float ny, float2 dx, float2 dy, out float3 relief)
{
    float4 s = _StabbyRoadStone[k];
    float sl = 2 * (s.x - 1);
    float2 uv = p * s.y, gx = dx * s.y, gy = dy * s.y;
    float major = sqrt(max(max(dot(gx, gx), dot(gy, gy)), 1e-12)), minor = max(abs(gx.x * gy.y - gx.y * gy.x) / major, 0.25 * major);
    float lod = max(log2(minor * _StabbyStoneSize), 0), near = saturate(1 - lod) * smoothstep(0.55, 0.92, ny);
    [branch] if (near > 0) uv += v.xz * ((SAMPLE_TEXTURE2D_ARRAY_GRAD(_StabbyStoneBed, sampler_TrilinearRepeatAniso4, uv, sl + 1, gx, gy).b - 1) * s.z * near * s.y);
    float4 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_StabbyStoneBed, sampler_TrilinearRepeatAniso4, uv, sl, gx, gy);
    float4 r = SAMPLE_TEXTURE2D_ARRAY_GRAD(_StabbyStoneBed, sampler_TrilinearRepeatAniso4, uv, sl + 1, gx, gy);
    uint h = OrgHashU(uint3((uint2)((int2)floor(uv) + (int2)(OrgOrigin(_WorldSpaceCameraPos) * s.y)), 41));
    float w = saturate(2 - lod / 2.2) * saturate(1.3 * r.b - 0.15) * step(0.5, a.a);
    float t = frac(2 * a.a + (h & 0xffff) / 65536.0), q = 0.07 * (2 * frac(5.37 * t + (h >> 16) / 65536.0) - 1) * w, f = 1 + 0.24 * (2 * t - 1) * w;
    relief = lerp(float3(0, 0, 0.5), float3((r.rg * 2 - 1) * s.w, r.b), _StabbySurfaceBaked);
    return lerp(1, a.rgb * a.rgb * r.a * f * float3(1 + q, 1, 1 - q) / max(_StabbyRoadC[k].rgb, 1e-3), _StabbySurfaceBaked);
}

#endif
