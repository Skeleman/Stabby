#ifndef STABBY_WOOD_BED
#define STABBY_WOOD_BED

float4 _StabbyWood[3], _StabbyWoodB[3], _StabbyWoodC[3];

struct WoodCut
{
    float3 tint, grad;
    float ash, low, shade;
};

WoodCut WoodTile(int k, float2 p, float2 gx, float2 gy, uint h, float3 ax, float3 g)
{
    float4 s = _StabbyWood[k], b = _StabbyWoodB[k];
    float2 turn = float2(h & 1 ? 1 : -1, h & 2 ? 1 : -1), uv = p * s.yz * turn + float2((h >> 2) & 255, (h >> 10) & 255) * 0.00390625;
    uv.x = b.x + frac(uv.x) * b.y;
    turn *= s.yz * float2(b.y, 1);
    float4 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_StabbyStoneBed, sampler_TrilinearRepeatAniso4, uv, 2 * s.x - 2, gx * turn, gy * turn);
    float4 r = SAMPLE_TEXTURE2D_ARRAY_GRAD(_StabbyStoneBed, sampler_TrilinearRepeatAniso4, uv, 2 * s.x - 1, gx * turn, gy * turn);
    float d = (h >> 18 & 127) * 0.015625 - 1, z = (h >> 25) * 0.015625 - 1;
    WoodCut o;
    o.tint = lerp(1, a.rgb * a.rgb * (r.a * _StabbyWoodC[k].y), _StabbySurfaceBaked) * (1 + _StabbyWoodC[k].z * d) * float3(1 + 0.05 * z, 1, 1 - 0.07 * z);
    float2 sl = (r.rg * 2 - 1) * sign(turn) * s.w * _StabbySurfaceBaked;
    o.grad = ax * sl.x + g * sl.y;
    o.ash = a.a * _StabbySurfaceBaked;
    o.low = 1 - r.b;
    o.shade = 0;
    return o;
}

void WoodSeam(int k, inout float2 gx, inout float2 gy)
{
    float w = _StabbyWood[k].y;
    gx.x -= round(gx.x * w) / w;
    gy.x -= round(gy.x * w) / w;
}

WoodCut WoodRound(float2 rc, float along, uint h)
{
    float2 p = float2(atan2(rc.y, rc.x) * 0.15915494 / _StabbyWood[0].y, along), gx = ddx(p), gy = ddy(p);
    WoodSeam(0, gx, gy);
    return WoodTile(0, p, gx, gy, h, float3(1, 0, 0), float3(0, 1, 0));
}

WoodCut WoodBed(int k, float3 q, float3 g, float3 n, uint key, bool panel, bool roof, bool rod, float px)
{
    float4 b = _StabbyWoodB[k];
    float al = dot(q, g);
    float3 ax = cross(g, n), out3 = q - g * al;
    ax *= rsqrt(max(dot(ax, ax), 1e-8));
    float2 p = float2(dot(q, ax), al);
    [branch] if (abs(dot(n, g)) > 0.8)
    {
        p.x = max(length(out3), 1e-3);
        ax = out3 / p.x;
        p.y = 0.15 * dot(q, float3(1, 0.7, -0.6));
    }
    else if (rod)
    {
        float3 t = normalize(cross(g, g.yzx + float3(0.01, 0, 0)));
        p.x = atan2(dot(n, cross(g, t)), dot(n, t)) * 0.15915494 / _StabbyWood[k].y;
    }
    float2 gx = ddx(p), gy = ddy(p);
    if (rod) WoodSeam(k, gx, gy);
    float bu = p.x * b.z;
    bu += 0.13 * sin(2.1 * bu);
    float2 cell = panel ? floor(float2(bu, 0)) : 0;
    uint h = OrgHashU(uint3((uint)(int)cell.x, key, 71 + k));
    float su = p.y / b.w + (h >> 16) * 0.0000152587890625;
    cell.y = panel && !roof ? floor(su) : 0;
    h = OrgHashU(uint3(h, (uint)(int)cell.y, 73));
    WoodCut o = WoodTile(k, p, gx, gy, h, ax, g);
    [branch] if (panel)
    {
        float gap = _StabbyWoodC[k].x, bf = bu - cell.x, da = min(bf, 1 - bf) / b.z, de = roof ? 1 : min(su - cell.y, 1 - su + cell.y) * b.w;
        float w = max(gap, 0.7 * px), keep = saturate(1 - 120 * px);
        o.shade = smoothstep(1.5 * w, 0.5 * w, min(da, de)) * gap / w;
        float2 nd = float2((abs(bf - 0.5) - 0.27) / b.z, de - 0.05);
        float nail = smoothstep(0.0065, 0.004, length(nd)) * keep;
        o.tint *= 1 - max(0.65 * nail, 0.75 * o.shade);
        o.grad += ax * (sign(0.5 - bf) * 0.35 * smoothstep(0.012, 0, da) * keep + ((h >> 8 & 255) * 0.00390625 - 0.5) * 0.12);
    }
    return o;
}
#endif
