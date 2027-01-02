#ifndef STABBY_MASONRY_BED
#define STABBY_MASONRY_BED

float4 _StabbyMasonry[2], _StabbyMasonryB[2], _StabbyMasonryC[2], _StabbyMasonryLedge;

float3 MasonryTint(int k, float3 t, bool own)
{
    float3 c = _StabbyMasonryC[k].rgb;
    float lt = max(dot(t, Luma), 1e-3), lm = dot(c, Luma);
    return own ? t / c : clamp(sqrt(lt / lm), 0.55, 1.4) * lerp(1, t * lm / (c * lt), 0.5);
}

float2 MasonryUv(int k, float2 p, out float bed, out float flip)
{
    float4 b = _StabbyMasonryB[k];
    bed = floor(p.y);
    float f = frac(2 * p.x + 0.5 * bed);
    bed -= p.y - bed < b.z * (f < _StabbyMasonryLedge.x ? 0 : f < _StabbyMasonryLedge.y ? 1 : _StabbyMasonryLedge.z) ? 1 : 0;
    uint h = OrgHashU(uint3((uint)(int)bed, 57, k));
    flip = b.z > 0 || (h & 1) != 0 ? 1 : -1;
    float row = 2 * floor(((h >> 1) & 127) * 0.00390625 / b.w) + ((uint)(int)bed & 1);
    return float2(p.x * flip + ((h >> 9) & (b.z > 0 ? 8 : 15)) * 0.0625, (row + p.y - bed) * b.w);
}

TmOut MasonryBed(int k, float3 q, float3 n, float3 qa, float3 qb, float3 t, bool own, float fp, inout float grow)
{
    float4 s = _StabbyMasonry[k], b = _StabbyMasonryB[k], c = _StabbyMasonryC[k];
    float2 along = round(normalize(float2(-n.z, n.x) + float2(1e-5, 0)) * 64) * 0.015625 * s.y;
    float2 p = float2(dot(q.xz, along), (q.y + b.y * OrgNoise3(q * 0.35, int3(0, 0, 0)).x) * b.x);
    float2 gx = float2(dot(qa.xz, along), qa.y * s.y), gy = float2(dot(qb.xz, along), qb.y * s.y);
    float major = sqrt(max(max(dot(gx, gx), dot(gy, gy)), 1e-12)), minor = max(abs(gx.x * gy.y - gx.y * gy.x) / major, 0.25 * major);
    float lod = max(log2(minor * _StabbyStoneSize), 0), sl = 2 * (s.x - 1), bed, flip;
    float2 uv = MasonryUv(k, p, bed, flip), turn = float2(flip, 1);
    [branch] if (lod < 1)
    {
        float3 v = normalize(_WorldSpaceCameraPos - orgO - q);
        p += float2(dot(v.xz, along), v.y * b.x) * ((SAMPLE_TEXTURE2D_ARRAY_GRAD(_StabbyStoneBed, sampler_TrilinearRepeatAniso4, uv, sl + 1, gx * turn, gy * turn).b - 1) * s.z * (1 - lod) / max(dot(v, n), 0.35));
        uv = MasonryUv(k, p, bed, flip);
        turn.x = flip;
    }
    float4 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_StabbyStoneBed, sampler_TrilinearRepeatAniso4, uv, sl, gx * turn, gy * turn);
    float4 r = SAMPLE_TEXTURE2D_ARRAY_GRAD(_StabbyStoneBed, sampler_TrilinearRepeatAniso4, uv, sl + 1, gx * turn, gy * turn);
    uint e = OrgHashU(uint3((uint)((int)floor(uv.x) + (int)(dot(orgO.xz, along) * flip)), (uint)(int)bed, 43 + k));
    float w = saturate(2 - lod / 2.2) * saturate(1.3 * r.b - 0.15) * step(0.5, a.a);
    float d = frac(2 * a.a + (e & 0xffff) / 65536.0), z = 0.07 * (2 * frac(5.37 * d + (e >> 16) / 65536.0) - 1) * w;
    float wf = OrgRungW(4, fp);
    float3 f = wf * NtLN2(float2(dot(q.xz, along) / s.y, q.y), OrgF(4), 4.3, wf);
    TmOut o;
    o.albedo = lerp(c.rgb, a.rgb * a.rgb * r.a * (1 + 0.22 * (2 * d - 1) * w) * float3(1 + z, 1, 1 - z), _StabbySurfaceBaked) * MasonryTint(k, t, own) * (1 + 0.1 * f.x);
    float2 g = (r.rg * 2 - 1) * s.w * _StabbySurfaceBaked;
    o.grad = float3(along.x, 0, along.y) * ((g.x * flip + 0.08 * f.y) / s.y) + float3(0, g.y + 0.08 * f.z, 0);
    tmRough = c.a;
    grow *= 1 - (0.3 + 0.55 * smoothstep(0.2, 0.55, r.b)) * _StabbySurfaceBaked;
    return o;
}
#endif
