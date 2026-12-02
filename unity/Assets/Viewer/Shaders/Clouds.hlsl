#ifndef STABBY_CLOUDS_INCLUDED
#define STABBY_CLOUDS_INCLUDED

#include "Assets/Viewer/Shaders/Sky.hlsl"

float4 _StabbyCloudShape, _StabbyWeather, _StabbyCloudDrift, _StabbyCloudLight, _StabbyCloudLightDir, _StabbyCloudMapAt;
float4 _StabbyCloudCover, _StabbySheetCover, _StabbySheetShape[2], _StabbySheetDrift[2], _StabbyCirrusVeil;
float _StabbyCloudDebug, _StabbyCloudsOff;
#ifndef STABBY_ORGANIC
float4 _StabbyDetail;
#endif
TEXTURE2D(_StabbyCloudMap);
SAMPLER(sampler_StabbyCloudMap);
float _StabbyDeckOn;

float CloudHash(int2 q, uint mask)
{
    uint2 u = (uint2)q & mask;
    uint h = u.x * 0x8da6b343u ^ u.y * 0xd8163841u;
    h ^= h >> 13;
    h *= 0x5bd1e995u;
    h ^= h >> 15;
    return (h & 0xffffu) / 65535.0;
}

float CloudNoise(float2 p, uint mask)
{
    float2 i = floor(p), f = p - i;
    f = f * f * f * (f * (f * 6 - 15) + 10);
    int2 c = (int2)i;
    float a = CloudHash(c, mask), b = CloudHash(c + int2(1, 0), mask);
    float d = CloudHash(c + int2(0, 1), mask), e = CloudHash(c + int2(1, 1), mask);
    return lerp(lerp(a, b, f.x), lerp(d, e, f.x), f.y);
}

float CloudBase(float2 p, int octaves)
{
    float s = 0, w = 0.5, n = 0;
    uint mask = 255u;
    for (int k = 0; k < octaves; k++)
    {
        s += w * CloudNoise(p, mask);
        n += w;
        p = p * 2 + float2(17.3, 41.9);
        mask = mask * 2 + 1;
        w *= 0.5;
    }
    return s / n;
}

float CloudRamp(float x)
{
    return x <= 0 ? 0 : x < 1 ? 0.5 * x * x : x - 0.5;
}

float2 CloudDetailScale()
{
    float f = _StabbyDetail.x / max(_StabbyCloudShape.z, 1e-6), lac = _StabbyDetail.y;
    if (_StabbyDetail.x <= 0 || lac <= 1) return float2(8, 22);
    float m = max(round(f / pow(lac, round(log(f / 8) / log(lac)))), 1);
    return float2(m, max(round(m * lac), m + 1));
}

float CloudBody(float2 xz, float2 churn, int octaves, float detail, out float raw, out float fill)
{
    float2 p = xz * _StabbyCloudShape.z;
    float2 warp = float2(CloudNoise(p * 0.5 + _StabbyCloudDrift.xy * 0.5 + 91.7, 127u), CloudNoise(p * 0.5 + _StabbyCloudDrift.xy * 0.5 + 13.1, 127u)) - 0.5;
    float n = CloudBase(p + _StabbyCloudDrift.xy + warp * 0.6, octaves);
    raw = (n - lerp(0.68, 0.32, _StabbyCloudCover.x) + _StabbyWeather.y * 0.06) * 5.5;
    float body = saturate(raw);
    fill = raw;
    if (detail > 0)
    {
        float2 m = CloudDetailScale();
        float gain = _StabbyDetail.w > 0 ? _StabbyDetail.w : 0.55;
        float e = (CloudNoise(p * m.x + churn * m.x, 255u) - 0.5) * saturate(detail * 2) + (CloudNoise(p * m.y + churn * m.y + 37.1, 255u) - 0.5) * gain * saturate(detail * 2 - 1);
        body -= e * 0.6 * (1 - body * 0.7);
        fill -= e * 0.6;
    }
    raw += body - saturate(raw);
    return body;
}

float CloudCap(float body, float h0, float h1)
{
    float top = body * (0.55 + 0.45 * body);
    float h = (h0 + h1) * 0.5;
    float w = h1 - h0;
    float cap = w > 1e-4 ? (CloudRamp((top - h0) * 6.5) - CloudRamp((top - h1) * 6.5)) / (6.5 * w) : saturate((top - h) * 6.5);
    return cap * saturate(h * 6 + 0.25);
}

float CloudShape(float2 xz, float h0, float h1, float2 churn, int octaves, float detail, out float raw)
{
    float fill;
    return CloudCap(CloudBody(xz, churn, octaves, detail, raw, fill), h0, h1);
}

// The map squeezes the plane into a disc so a texel grows with distance like a horizon pixel does.
float2 CloudMapUV(float2 xz)
{
    float2 o = xz - _StabbyCloudMapAt.xy;
    return o / (length(o) + _StabbyCloudMapAt.z) * 0.5 + 0.5;
}

float2 CloudMapXZ(float2 uv)
{
    float2 m = uv * 2 - 1;
    return _StabbyCloudMapAt.xy + m * _StabbyCloudMapAt.z / max(1 - length(m), 1e-3);
}

float3 CloudMapRead(float2 xz)
{
    return SAMPLE_TEXTURE2D_LOD(_StabbyCloudMap, sampler_StabbyCloudMap, CloudMapUV(xz), 0).xyz;
}

float CloudTop(float fill)
{
    return 1 - exp(-max(fill, 0) * 1.2);
}

float CloudSunDepth(float2 q, float h, float3 l, float thick)
{
    float inv = 1 / max(abs(l.y), 0.15);
    float2 run = l.xz * inv * thick;
    float rise = l.y * inv;
    float od = 0, r0 = 0;
    [unroll] for (int i = 0; i < 3; i++)
    {
        float r = i == 0 ? 0.1 : i == 1 ? 0.3 : 0.6;
        float lh = h + r * rise;
        float top = CloudTop(CloudMapRead(q + run * r).z);
        od += saturate((top - lh) * 2.5) * (lh > 0 && lh < 1 ? 1 : 0) * (r - r0);
        r0 = r;
    }
    return od * inv;
}

struct CloudLit
{
    float3 l, under, over, sun;
    float phase, rim, sigma, wet;
};

float4 CloudMarch(float3 d, float bottom, float thick, float t0, float span, int steps, bool map, CloudLit c)
{
    float dt = span / steps;
    float2 cam = _WorldSpaceCameraPos.xz;
    float trans = 1;
    float3 light = 0;
    float rawPrev = 1, densPrev = 0, aPrev = 1;
    for (int k = 0; k < steps; k++)
    {
        float t = t0 + span * (k + 0.5) / steps;
        float2 q = cam + d.xz * t;
        float h = saturate((t * d.y - bottom) / thick);
        float hs = dt * d.y / thick * 0.5;
        float raw, dens;
        if (map)
        {
            float3 m = CloudMapRead(q);
            raw = m.y;
            dens = CloudCap(m.x, saturate(h - hs), saturate(h + hs));
        }
        else dens = CloudShape(q, saturate(h - hs), saturate(h + hs), _StabbyCloudDrift.zw, 4, 1, raw);
        float entry = rawPrev >= 0 ? 0 : saturate(-rawPrev / max(raw - rawPrev, 1e-4));
        float f = max(entry, aPrev);
        rawPrev = raw;
        float densStep = densPrev;
        densPrev = dens;
        if (dens <= 0.001) { aPrev = 0; continue; }
        float od = dens * c.sigma * dt / thick * 3;
        float a = 1 - exp(-od);
        aPrev = a;
        // Shade at the interpolated cloud entry between this step's point and the last one, so adjacent steps meet in colour.
        float back = (1 - f) * dt;
        float hS = saturate(h - back * d.y / thick);
        float2 qS = q - d.xz * back;
        float densS = lerp(densStep, dens, f);
        float odS = densS * c.sigma * dt / thick * 3;
        float sunOd;
        if (_StabbyCloudMapAt.w > 0) sunOd = CloudSunDepth(qS, hS, c.l, thick) * 1.6;
        else
        {
            float lh = hS + c.l.y * 0.45;
            float2 lq = qS + c.l.xz / max(abs(c.l.y), 0.15) * thick * 0.45;
            float shadeRaw;
            sunOd = CloudShape(lq, saturate(lh), saturate(lh), _StabbyCloudDrift.zw, 3, 0, shadeRaw) * (lh > 1 ? 0 : 1) * 1.4;
        }
        float lod = (sunOd + densS * 0.6) * c.sigma;
        float direct = exp(-lod * 1.6) * (1 - exp(-odS * 2.2) * 0.35);
        float depth = saturate(CloudTop(raw) - hS);
        float3 amb = lerp(c.under, c.over, hS) * (0.65 + 0.35 * (1 - densS)) * (1 - 0.3 * depth) * (1 - c.wet * 0.55 * (1 - hS));
        float rim = (1 - densS) * (1 - densS) * exp(-lod * 0.8) * c.rim;
        light += trans * a * (c.sun * (direct * c.phase + rim) + amb);
        trans *= 1 - a;
        if (trans < 0.02) break;
    }
    return float4(light, trans);
}

float4 StabbyClouds(float3 d, float2 px, float3 horizon, float3 zenith, float3 glow, float toward)
{
    if (_StabbyCloudsOff > 0 || d.y < 0.012 || _StabbyCloudCover.x <= 0) return float4(0, 0, 0, 1);
    CloudLit c;
    c.wet = _StabbyWeather.y;
    float thick = _StabbyCloudShape.y;
    float bottom = max(_StabbyCloudShape.x - _WorldSpaceCameraPos.y, 100);
    float t0 = bottom / d.y;
    float span = min(thick / d.y, thick * 5);
    int ms = _StabbyCloudDebug == 1 ? 32 : (int)clamp(span / thick * 13, 32, 64);
    c.l = normalize(_StabbyCloudLightDir.xyz);
    float mu = dot(d, c.l);
    c.phase = 0.55 + 0.9 * pow(saturate(mu), 6) + 0.25 * saturate(mu);
    c.rim = 0.2 + 1.4 * pow(saturate(mu), 4);
    c.sigma = _StabbyCloudLight.w * (1 + c.wet);
    c.under = horizon * 0.55 + glow * (1.2 + 2.6 * toward * toward);
    c.over = zenith * 0.75 + horizon * 0.25;
    c.sun = _StabbyCloudLight.rgb;
    // Low rays cross the field sideways, so four procedural steps draw stacked copies of the outline; there the march reads the prefiltered map in many cheap steps.
    float low = _StabbyCloudMapAt.w > 0 ? saturate((0.3 - d.y) / 0.1) : 0;
    float4 r;
    if (low >= 1) r = CloudMarch(d, bottom, thick, t0, span, ms, true, c);
    else if (low <= 0) r = CloudMarch(d, bottom, thick, t0, span, 4, false, c);
    else r = lerp(CloudMarch(d, bottom, thick, t0, span, 4, false, c), CloudMarch(d, bottom, thick, t0, span, ms, true, c), low);
    float3 light = r.rgb;
    float trans = r.a;
    float fade = saturate(1.15 - t0 / 45000);
    float haze = exp(-t0 / 22000);
    light = lerp(horizon * (1 - trans), light, haze) * fade;
    trans = lerp(1, trans, fade);
    return float4(light, trans);
}

float2 SheetPlane(int i, float2 xz, float zoom = 1)
{
    float4 shape = _StabbySheetShape[i];
    float2 q = xz * shape.y * zoom;
    float2 w = shape.zw;
    float2 stretch = i == 1 ? float2(1.2, 0.35) : float2(0.5, 1.5);
    return float2(dot(q, w) * stretch.x + _StabbySheetDrift[i].x * zoom, (q.x * w.y - q.y * w.x) * stretch.y);
}

float StratusNoise(float2 s, float warp, float base, float unitPx)
{
    float fine = CloudNoise(float2(s.x * 4 + _StabbySheetDrift[1].y, s.y * 4 + warp * 2), 255u) - 0.5;
    return base + fine * 0.3 * smoothstep(3, 12, unitPx / 4);
}

float3 StratusLight(float n, float dens, float mu, float3 horizon, float3 zenith, float3 glow, float toward)
{
    float3 amb = lerp(horizon, zenith, 0.3) * 0.9 + glow * (0.4 + toward * toward);
    return amb * (0.95 - 0.45 * smoothstep(0.35, 0.8, n)) + _StabbyCloudLight.rgb * (0.08 + 0.5 * pow(saturate(mu), 6)) * (1 - dens);
}

float3 StratusShade(float2 s, float warp, float base, float unitPx, float cover, float mu, float up, float3 horizon, float3 zenith, float3 glow, float toward, out float dens)
{
    float n = StratusNoise(s, warp, base, unitPx);
    dens = saturate((n - lerp(0.75, 0.3, cover)) * 2.5);
    return lerp(horizon, StratusLight(n, dens, mu, horizon, zenith, glow, toward), smoothstep(0, 0.3, up));
}

float3 StratusTops(float2 xz, float n, float warp, float unitPx, float3 horizon, float3 zenith, float3 glow, float up)
{
    float3 l = normalize(_StabbyCloudLightDir.xyz);
    float2 s = SheetPlane(1, xz + normalize(l.xz + 1e-4) * (0.12 / _StabbySheetShape[1].y));
    float lit = saturate(0.5 + (n - StratusNoise(s, warp, CloudBase(s + float2(warp, -warp) * 0.8, 2), unitPx)) * 6);
    float3 amb = (lerp(horizon, zenith, 0.4) * 0.8 + glow * 0.4) * (0.4 + 0.9 * n);
    float3 c = amb + _StabbyCloudLight.rgb * (0.12 + 0.88 * saturate(l.y * 1.5) * (0.35 + 0.65 * lit));
    return lerp(horizon, c, smoothstep(0, 0.06, up));
}

float4 StabbyStratusAt(float3 d, float t, float3 horizon, float toward, out float dens, out float base, out float warp, float top = 0)
{
    float2 xz = _WorldSpaceCameraPos.xz + d.xz * t;
    float2 s = SheetPlane(1, xz);
    warp = CloudNoise(s + 91.7, 255u) - 0.5;
    base = CloudBase(s + float2(warp, -warp) * 0.8, 2);
    float unitPx = 540 * abs(UNITY_MATRIX_P._m11) / (_StabbySheetShape[1].y * t);
    float3 light = StratusShade(s, warp, base, unitPx, _StabbySheetCover.z, dot(d, normalize(_StabbyCloudLightDir.xyz)), abs(d.y), horizon, _StabbyZenith.rgb, _StabbyGlow.rgb, toward, dens);
    [branch] if (top > 0) light = lerp(light, StratusTops(xz, StratusNoise(s, warp, base, unitPx), warp, unitPx, horizon, _StabbyZenith.rgb, _StabbyGlow.rgb, abs(d.y)), top);
    return float4(light, saturate(dens * _StabbySheetCover.w) * saturate(abs(d.y) * 12));
}

float StabbyDeckDepth(float y)
{
    float rel = (y - _StabbySheetShape[1].x) / max(_StabbySheetDrift[1].z, 1);
    return rel > 0 ? rel * 2.5 : -rel;
}

static const float CirrusFine = 4;

float CirrusSoft(float strandPx)
{
    return smoothstep(8, 32, strandPx);
}

float CirrusStrands(float fib, float soft)
{
    return lerp(smoothstep(0.3, 0.85, fib), 0.36 + 0.08 * fib, soft);
}

float CirrusFibre(float2 p, float bend, float drift)
{
    p *= CirrusFine;
    return CloudNoise(float2(p.x * 2 + drift * CirrusFine, p.y * 10 + bend) + 117.3, 255u);
}

float4 StabbySheet(int i, float3 d, float3 horizon, float3 zenith, float3 glow, float toward)
{
    float2 cd = i == 0 ? _StabbySheetCover.xy : _StabbySheetCover.zw;
    float4 shape = _StabbySheetShape[i], drift = _StabbySheetDrift[i];
    float cover = cd.x;
    if (_StabbyCloudsOff > 0 || d.y < 0.01 || cover <= 0 || shape.x <= 0) return float4(0, 0, 0, 1);
    bool low = i == 1;
    float t = max(shape.x - _WorldSpaceCameraPos.y, low ? 150 : 1000) / d.y;
    float dens, alpha, base, warp;
    if (low)
    {
        float4 st = StabbyStratusAt(d, t, horizon, toward, dens, base, warp);
        st.a *= _WorldSpaceCameraPos.y > shape.x ? 1 - smoothstep(0.5, 1.5, StabbyDeckDepth(_WorldSpaceCameraPos.y)) : 1;
        return float4(st.rgb * st.a, 1 - st.a);
    }
    float2 s = SheetPlane(i, _WorldSpaceCameraPos.xz + d.xz * t);
    warp = CloudNoise(s + 91.7, 255u) - 0.5;
    base = CloudBase(s + float2(warp, -warp) * 0.8, 2);
    float unitPx = 540 * abs(UNITY_MATRIX_P._m11) / (shape.y * t);
    float mu = dot(d, normalize(_StabbyCloudLightDir.xyz));
    float3 light;
    {
        float fib = CloudNoise(float2(s.x * 4 + drift.y, s.y * 10 + warp * 6), 255u);
        // Strands sharing one direction converge on a single horizon point and read as rays, so patches turn about 35 degrees either way.
        float2 r = float2(s.x * 0.42 - sign(warp) * s.y * 0.91, s.y * 0.42 + sign(warp) * s.x * 0.91);
        float fibB = CloudNoise(float2(r.x * 4 + drift.y, r.y * 10 + warp * 6) + 53.1, 255u);
        float turn = smoothstep(0.06, 0.2, abs(warp));
        fib = lerp(fib, fibB, turn);
        // A strand wider than a few dozen reference pixels reads as a shaft converging on the wind's horizon point, so wide strands ease to a soft veil.
        float soft = CirrusSoft(unitPx / 15);
        float strands = CirrusStrands(fib, soft);
        [branch] if (soft > 0)
        {
            float bend = fib * 3 + warp * 6;
            float fibF = 0;
            [branch] if (turn < 1) fibF = CirrusFibre(s, bend, drift.y) * (1 - turn);
            [branch] if (turn > 0) fibF += CirrusFibre(r, bend, drift.y) * turn;
            float fine = lerp(0.36 + 0.5 * (fibF - 0.5), 0.36, CirrusSoft(unitPx / (15 * CirrusFine)));
            strands = lerp(strands, fine * (0.7 + 0.6 * fib), soft);
        }
        float mask = CloudBase(s * _StabbyCirrusVeil.x + float2(warp, -warp) * 0.3, 2);
        float edge = lerp(0.68, 0.3, cover);
        float thick = lerp(_StabbyCirrusVeil.y, 1, saturate((mask - edge) * 2.5)) * (0.75 + 0.5 * base);
        dens = smoothstep(edge - 0.12, edge + 0.12, mask) * saturate(thick) * strands;
        float fade = saturate(1.2 - t / 90000) * saturate(d.y * 12);
        alpha = dens * cd.y * fade;
        float phase = 0.45 + 1.2 * pow(saturate(mu), 8) + 0.3 * saturate(mu);
        float3 amb = zenith * 0.55 + horizon * 0.35 + glow * (0.5 + 1.5 * toward * toward);
        light = _StabbyCloudLight.rgb * phase * (0.6 + 0.9 * (1 - dens)) + amb;
        light = lerp(horizon, light, exp(-t / 80000));
    }
    return float4(light * alpha, 1 - alpha);
}

float3 StabbySkyAboveDeck(float3 d, float3 c, float2 px, float3 horizon, float toward)
{
    float4 cl = StabbyClouds(d, px, horizon, _StabbyZenith.rgb, _StabbyGlow.rgb, toward);
    [branch] if (cl.a > 0.02)
    {
        float4 sh = StabbySheet(0, d, horizon, _StabbyZenith.rgb, _StabbyGlow.rgb, toward);
        c = lerp(c, c * sh.a + sh.rgb, cl.a);
    }
    return c * cl.a + cl.rgb;
}

float3 StabbySkyLayers(float3 d, float3 c, float2 px)
{
    float toward = StabbySkyToward(d);
    float3 horizon = StabbySkyHorizon(d);
    float4 st = StabbySheet(1, d, horizon, _StabbyZenith.rgb, _StabbyGlow.rgb, toward);
    [branch] if (st.a > 0.01) c = StabbySkyAboveDeck(d, c, px, horizon, toward);
    return c * st.a + st.rgb;
}

float StabbyDeckSide(float side, float3 p, float2 w, float deckY, float band, float base, float warp, float hole, float fine)
{
    float rel = side * (p.y - deckY) / band;
    float h0 = rel - side * (base - 0.5);
    float k = side > 0 ? 0.9 : 0.5;
    float r = (0.5 + 0.25 * fine) * k;
    float lo = side > 0 ? -1.4 : -0.3;
    float rag = 0, wn = 1;
    [branch] if (h0 + r > lo - 1e-3 && h0 - r < 0.2 + 1e-3)
    {
        rag = CloudNoise(w, 255u) - 0.5 + (CloudNoise(float2(w.x * 2.9 + rel * 1.3, w.y * 2.9) + float2(warp, base) * 4, 255u) - 0.5) * 0.5 * fine;
        wn = CloudNoise(w * 1.7 + float2(rel * 0.9, 33.1), 255u);
    }
    float h = h0 - rag * k;
    float wisp = lerp(1, wn, 0.6 * fine * (1 - saturate(h * 5)));
    return smoothstep(lo, 0.2, h) * wisp * lerp(hole, 1, smoothstep(0, 0.2, h));
}

float StabbyDeckInside()
{
    float4 shape = _StabbySheetShape[1];
    float cover = _StabbySheetCover.z, band = _StabbySheetDrift[1].z;
    if (_StabbyCloudsOff > 0 || _StabbyDeckOn <= 0 || cover <= 0 || band <= 0 || shape.x <= 0) return 0;
    return (1 - smoothstep(0.5, 1.5, StabbyDeckDepth(_WorldSpaceCameraPos.y))) * saturate(cover * 1.4);
}

float3 StabbyDeckInsideColor(float3 d, float y)
{
    float lift = saturate((y - _StabbySheetShape[1].x) / (3 * _StabbySheetDrift[1].z) + 0.5);
    float3 amb = lerp(_StabbyHorizon.rgb, _StabbyZenith.rgb, 0.3) + _StabbyGlow.rgb * 0.4;
    float3 c = amb * 1.2 + _StabbyCloudLight.rgb * 0.35;
    c = lerp(dot(c, float3(0.3, 0.5, 0.2)).xxx, c, 0.35);
    return c * (0.62 + 0.42 * lift + 0.08 * d.y);
}

float StabbyDeckThick(float3 q)
{
    float2 w = SheetPlane(1, q.xz, 1 / (_StabbySheetShape[1].y * 45));
    float n = CloudNoise(w + float2(q.y / 35, _StabbySheetDrift[1].y * 3), 255u) * 0.65 + CloudNoise(w * 2.3 + float2(17.3, q.y / 18), 255u) * 0.35;
    return lerp(0.25, 2.2, smoothstep(0.2, 0.8, n));
}

float3 StabbySkyInCloud(float3 d, float3 c)
{
    float fog = StabbyDeckInside();
    return fog > 0 ? lerp(c, StabbyDeckInsideColor(d, _WorldSpaceCameraPos.y + d.y * 40), fog) : c;
}

float4 StabbyDeck(float3 p)
{
    float4 shape = _StabbySheetShape[1];
    float cover = _StabbySheetCover.z, band = _StabbySheetDrift[1].z;
    if (_StabbyCloudsOff > 0 || _StabbyDeckOn <= 0 || cover <= 0 || band <= 0 || shape.x <= 0) return 0;
    float3 cam = _WorldSpaceCameraPos;
    float below = smoothstep(-0.4 * band, band, shape.x - cam.y);
    float inside = 1 - smoothstep(0.5, 1.5, StabbyDeckDepth(cam.y));
    if (inside <= 0 && ((below >= 1 && p.y < shape.x - 2.5 * band) || (below <= 0 && p.y > shape.x + band))) return 0;
    float dist = distance(p, cam);
    float3 d = (p - cam) / max(dist, 1e-3);
    float covered = saturate(cover * 1.4);
    float fog = 0;
    float3 inCloud = 0;
    [branch] if (inside > 0)
    {
        float thick = (StabbyDeckThick(lerp(cam, p, 0.3)) + StabbyDeckThick(lerp(cam, p, 0.7))) * 0.5;
        fog = inside * covered * (1 - exp(-dist * thick / 55));
        inCloud = StabbyDeckInsideColor(d, cam.y + d.y * min(dist * 0.5, 40));
        if (inside >= 1) return float4(inCloud, fog);
    }
    float ppm = 540 * abs(UNITY_MATRIX_P._m11) / max(dist, 1);
    float t = max(abs(shape.x - cam.y), 150) / max(abs(d.y), 0.01);
    float dens, base, warp;
    float3 horizon = StabbySkyHorizon(d);
    float toward = StabbySkyToward(d);
    float4 st = StabbyStratusAt(d, t, horizon, toward, dens, base, warp, 1 - below);
    float fine = smoothstep(3, 12, band * 0.27 * ppm);
    float hole = lerp(0.4, 1, saturate(dens * _StabbySheetCover.w));
    float2 w = SheetPlane(1, p.xz, 1 / (shape.y * band * 0.8));
    float side = below > 0 ? StabbyDeckSide(1, p, w, shape.x, band, base, warp, hole, fine) : 0;
    if (below < 1) side = lerp(StabbyDeckSide(-1, p, w, shape.x, band, base, warp, hole, fine), side, below);
    float y0 = min(cam.y, p.y), y1 = max(cam.y, p.y);
    float seg = dist * saturate((min(y1, shape.x + 2.5 * band) - max(y0, shape.x - 2.5 * band)) / max(y1 - y0, 1e-3));
    side *= covered * (1 - exp(-seg / (band * 0.6))) * (1 - fog);
    float a = side + fog;
    if (a <= 0) return 0;
    float3 light = st.rgb;
    [branch] if (side * (1 - st.a) > 0 && side > 0.003 && d.y > 0.01 && st.a < 0.995 && cam.y < shape.x) light = lerp(StabbySkyAboveDeck(d, StabbySkyColor(d), 0, horizon, toward), st.rgb, st.a);
    return float4((light * side + inCloud * fog) / a, a);
}

half3 StabbyDeckMix(half3 c, float3 positionWS, float sky)
{
    float4 deck = StabbyDeck(positionWS);
    return lerp(c, deck.rgb * sky, deck.a);
}

#endif
