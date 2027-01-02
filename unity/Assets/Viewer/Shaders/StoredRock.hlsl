TEXTURE2D_ARRAY(_StabbyRockTile);
SAMPLER(sampler_StabbyRockTile);
#define TM_ROCK_WORN 6
float4 _StabbyRockMatC[5], _StabbyRockTileOf[5], _StabbyRockTileLo[7], _StabbyRockTileHi[7];

float4 TmRockTile(float2 uv, float slice, float px, out float2 slope)
{
    float4 r = SAMPLE_TEXTURE2D_ARRAY_LOD(_StabbyRockTile, sampler_StabbyRockTile, uv, slice, log2(max(px, 1)));
    slope = r.xy * 4 - 2;
    return float4(r.xyz * 2 - 1, 4 * r.w * r.w);
}

float2 TmRockFace(int side, float3 q) { return side == 0 ? q.xz : float2(side == 1 ? q.z : q.x, q.y); }

float3 TmRockLift(int side, float2 s) { return side == 0 ? float3(s.x, 0, s.y) : side == 1 ? float3(0, s.y, s.x) : float3(s, 0); }

float4 TmRockWorn(int side, float3 q, float2 warp, float fp, float calm, out float3 grad)
{
    float2 p = TmRockFace(side, q), s;
    float4 t = TmRockTile((float2(0.84 * p.x - 0.54 * p.y, 0.54 * p.x + 0.84 * p.y) + warp) * (1.0 / 12) + 0.37, TM_ROCK_WORN, fp * lerp(512, 1024, smoothstep(0.01, 0.04, fp)) / 12, s);
    grad = calm * TmRockLift(side, float2(0.84 * s.x + 0.54 * s.y, 0.84 * s.y - 0.54 * s.x));
    return lerp(float4(0, 0, 0, 1), t, calm);
}

float2 TmRockTilt(float2 cq)
{
    float2 size;
    _StabbyStrataOff.GetDimensions(size.x, size.y);
    float2 p = (cq * _StabbyCoatUV.x + _StabbyCoatUV.y) * size - 0.5, f = frac(p);
    float4 g = GATHER_TEXTURE2D(_StabbyStrataOff, sampler_LinearClamp, (p - f + 1) / size);
    return _StabbyCoatUV.x * size * float2(lerp(g.z - g.w, g.y - g.x, f.y), lerp(g.x - g.w, g.y - g.z, f.x));
}

float4 TmRockNear(int side, int next, float3 q, float slice, float scale, float beds, float level, float2 ragged, float2 tilt, float3 n, float fp, out float3 grad, out float edge)
{
    float2 p = TmRockFace(side, q), e1, e2, at, s;
    if (beds > 0)
    {
        scale *= beds;
        float gu = side == 0 ? tilt.x * n.y - n.x : (side == 1 ? -1 : 1) * (tilt.x * n.z - tilt.y * n.x), gy = side == 0 ? tilt.y * n.y - n.z : side == 1 ? n.x - tilt.x * n.y : n.z - tilt.y * n.y, sg = (gu < 0) == (gy < 0) ? 1 : -1;
        float kk = clamp(0.631 * log2(max(abs(gu), 1e-9) / max(abs(gy), 1e-9)) + 0.5 + 0.3 * ragged.x, -1, 3.9), k = floor(kk) + 1, up = kk - k + 1;
        edge = 12 * (k < 1 ? 1 - up : min(up, 1 - up));
        k += next * (k < 1 || up > 0.5 ? 1 : -1);
        float2 cs = k < 1 ? float2(1, 0) : k < 2 ? float2(0.707, 0.707 * sg) : float2(0, sg);
        e1 = float2(cs.x, -cs.y);
        e2 = cs.yx;
        p = scale * float2(dot(e1, p), level * (k < 1 ? 1 : k < 2 ? 0.707 : exp2(1.585 - 1.585 * k)));
        float h = OrgHash(int3(k < 1 ? 0 : k * 2 + sg, floor(p.y * 0.5), scale < 0.5 ? 67 : 61));
        at = p * 0.5 + float2(frac(h * 7.31), 0);
    }
    else
    {
        p *= scale;
        float2 c = p * (1 / 3.2) + ragged, f = frac(c) - 0.5, d = 0.5 - abs(f);
        edge = min(d.x, d.y) * 12;
        float h = OrgHash(int3((int2)(floor(c) + next * (d.x < d.y ? float2(f.x < 0 ? -1 : 1, 0) : float2(0, f.y < 0 ? -1 : 1))), 61 + side + (scale < 1 ? 4 : 0)));
        sincos(h * 6.2832, e1.y, e1.x);
        e2 = float2(-e1.y, e1.x);
        at = float2(dot(e1, p), dot(e2, p)) * 0.5 + float2(frac(h * 7.31), frac(h * 13.7));
    }
    float4 t = TmRockTile(at, slice, fp * 256 * scale, s);
    grad = TmRockLift(side, s.x * e1 + s.y * e2);
    return t;
}

float TmJointLine(float s, float spacing, float jitter, float width, float fp, float sn, float a, out float d, out float lip)
{
    float e = abs(s + jitter) * spacing / sn, w = width + 0.3 * fp, r = e / w, t = saturate(r), l = saturate((r - 0.85) * 1.25);
    float k = a * width / w;
    d = k * 6 * t * (1 - t) * (s + jitter < 0 ? -1 : 1);
    lip = k * saturate(1 - 0.09 * r);
    return k * (1 - t * t * (3 - 2 * t));
}

float TmStoneJoints(float3 q, float3 n, float bed, float fp, float2 wob, float small, float reach, out float3 grad, out float3 tilt, out float wash, out float shade)
{
    float2 pw = q.xz + orgO.xz;
    float3 rg = NtNoise2(pw * (1.0 / 170) + 7.3);
    float2 rc = (pw + 35 * float2(rg.x, 0.5 * rg.z)) * (1.0 / 120), rcf = floor(rc), rb = 0.5 - abs(rc - rcf - 0.5);
    int sd = (int)OrgHashU(uint3((uint2)(int2)rcf, 91u));
    float2 pl = pw - rcf * 120;
    float ha = OrgHash(int3(sd, 1, 93)), hb = OrgHash(int3(sd, 2, 93));
    float2 d1 = normalize(tmJ1 + (ha * 2.4 - 1.2) * tmJ2), p1 = float2(-d1.y, d1.x), d2 = normalize(p1 + (hb - 0.5) * 0.6 * d1);
    float2 c = float2(dot(n.xz, d1), dot(n.xz, d2));
    float3 sn = float3(sqrt(saturate(1 - c * c)), length(n.xz)), sm = max(sn, 0.2), sp = float3(3.4, 2.6, 1 / _StabbyRockB.x);
    float2 s12 = (float2(dot(pl, d1), dot(pl, d2)) + (float2(ha, hb) - 0.5) * 0.5 * q.y + wob * sn.xy) / sp.xy, i12 = floor(s12 + 0.5), gi = floor(i12 * 0.3334 + 0.1);
    float h1 = OrgHash(int3((int)i12.x ^ sd, 7, 101)), h2 = OrgHash(int3((int)i12.y ^ (sd * 3 + 1), 9, 103));
    float2 j12 = s12 - i12 + (float2(h1, h2) - 0.5) * 0.7, pick = i12 - 3 * gi - floor(3 * float2(OrgHash(int3((int)gi.x ^ sd, 13, 107)), OrgHash(int3((int)gi.y ^ (sd * 3 + 1), 15, 109))));
    float2 ic = gi - float2(pick.x < 0 || (pick.x == 0 && j12.x < 0), pick.y < 0 || (pick.y == 0 && j12.y < 0));
    float hc = OrgHash(int3((int2)ic, sd ^ 211)), bs = bed + 0.8 * wob.x * sn.z + (hc - 0.5) * (dot(s12 - 3 * ic, 0.5) + 0.4), kb = floor(bs + 0.5), h3 = OrgHash(int3((int)kb, (int)ic.x ^ sd, (int)ic.y + 7)), j3 = bs - kb + 0.6 * h3 - 0.3;
    float gb = floor(kb * 0.2 + 0.1), pb = kb - 5 * gb - floor(5 * frac(hc * 7.7 + gb * 0.618)), ib = gb - (pb < 0 || (pb == 0 && j3 < 0));
    float3 big = float3(pick.x == 0, pick.y == 0, pb == 0);
    float2 run = (float2(2, 1) + floor(frac(float2(h1 * 7.7, h2)) * 2.99)) * (1 + 2 * big.xy), part = bed / run + frac(float2(h1, h2) * 5.7), pf = floor(part), o = frac(float2(h1 * 31.7, h2 * 23.9) + pf * 0.618);
    o = lerp(o, frac(o + 0.618), saturate(2 * (part - pf) - 1));
    float inner = smoothstep(0.004, 0.02, min(rb.x, rb.y));
    float3 dd, lp, k;
    float3 on = lerp(small * saturate(3.3 * float3(-o, h3) + float3(2, 1.7, -2.1)), saturate(1.6 * float3(o, h3) + 0.15), big) * smoothstep(0.3, 0.6, sn) * inner * saturate(4.2 * reach - (3 - 1.2 * big) * float3(h1, h2, h3) + 2.5 * wob.yxy);
    float3 wd = float3(0.03, 0.025, 0.028) * lerp(0.6, 1.6, frac(float3(o, h3) * 3.3)) * (1 + 1.5 * big);
    k.x = TmJointLine(j12.x, sp.x, 0, wd.x, fp, sm.x, on.x, dd.x, lp.x);
    k.y = TmJointLine(j12.y, sp.y, 0, wd.y, fp, sm.y, on.y, dd.y, lp.y);
    k.z = TmJointLine(j3, sp.z, 0, wd.z, fp, sm.z, on.z, dd.z, lp.z);
    float3 e1 = float3(d1.x, 0, d1.y), e2 = float3(d2.x, 0, d2.y), x = lerp(1.3, abs(float3(j12, j3)) * sp / sm, big), sh = saturate(1 - x * (1 / 1.3)), sg = float3(j12.x < 0 ? -1 : 1, j12.y < 0 ? -1 : 1, j3 < 0 ? -1 : 1);
    sh *= sh * step(0.3, on) * sg;
    float m = max(k.x, max(k.y, k.z)), calm = smoothstep(0, 0.4 + 3 * fp, min(x.x, min(x.y, x.z))) * inner;
    grad = m <= 0 ? 0 : k.x >= m ? dd.x * (e1 - n * dot(n, e1)) : k.y >= m ? dd.y * (e2 - n * dot(n, e2)) : dd.z * (float3(0, 1, 0) - n * n.y);
    float3 h = float3(OrgHash(int3((int)ib, (int2)ic + 31)), OrgHash(int3((int)ib, (int2)ic + 57)), OrgHash(int3((int)ib, (int2)ic + 83))) - 0.5;
    float away = smoothstep(0.02, 0.07, fp);
    tilt = calm * h * 0.15 + lerp(0.12, 0.34, away) * (sh.x * e1 + sh.y * e2 + sh.z * float3(0, 1, 0));
    shade = calm * (h.x + h.y + h.z);
    wash = max(lp.x, max(lp.y, lp.z)) * lerp(0.16, 0.32, away);
    return m;
}

TmOut TmRock(float3 wp, float3 n, float3 v, float fp, float off, float2 dux, float2 duy, float stone)
{
    ntFp = fp;
    float4 sw = _StabbyStrataWobble;
    float period = max(_StabbyStrataPeriod, 1);
    float2 cq = wp.xz + orgO.xz, rkm = SAMPLE_TEXTURE2D_LOD(_StabbyRockMass, sampler_StabbyRockTone, cq * _StabbyCoatUV.x, 0).rg;
    float ms = _StabbyTmForce.x > 0 ? 0 : rkm.x + rkm.y, mass = smoothstep(0.45, 0.65, ms), layered = (1 - stone) * smoothstep(0.45, 0.25, ms);
    float reach = max(stone, saturate(2.4 * ms - 1.05));
    stone = max(stone, mass);
    [branch] if (_StabbyTmForce.w > 0) off = _StabbyTmForce.y;
    float fw = OrgFade(sw.y, fp) * layered;
    float3 wb = sw.x * fw * NtN2(cq * sw.y + 17.3, fw) * float3(1, sw.y, sw.y);
    float level = wp.y + off + wb.x;
    off = ms > 0.45 ? 0 : off;
    float4 st = SAMPLE_TEXTURE2D_GRAD(_StabbyStrata, sampler_StabbyStrata, float2(level / period, 0.5), dux, duy);
    float nl = length(n.xz);
    [branch] if (TmP(524288)) { TmOut fo; fo.albedo = st.rgb; fo.grad = 0; return fo; }
    float3 a0 = NtNoise2(float2(cq.x * 0.29 + wp.y * 0.11, cq.y * 0.29 - wp.y * 0.17) + 11.7);
    float3 a1 = NtNoise2(float2(cq.x * 1.7 + wp.y * 1.3, cq.y * 1.7 - wp.y * 1.1) + 41.9);
    float3 m0 = NtNoise2(float2(cq.x * 0.029 + wp.y * 0.011, cq.y * 0.029 - wp.y * 0.017) + 5.3);
    float rag = 1.2 * m0.y + 0.6 * a0.x + 0.15 * a1.x;
    float4 rp = SAMPLE_TEXTURE2D_LOD(_StabbyRockPat, sampler_StabbyRockPat, float2((level + rag) / period, 0.5), 0);
    float sed = rp.g;
    float3 bt = NtNoise2(float2(level * (1.0 / 13), dot(cq, float2(0.45, 0.89)) * (1.0 / 1500)) + 83.9);
    float hard = saturate(lerp(0.82, st.a, sed) + 0.12 * bt.x * sed);
    float sf = smoothstep(-0.35, 0.45, NtNoise2(float2(dot(cq, float2(0.8, 0.6)) * (1.0 / 240), level * (1.0 / 38)) + 71.3).x);
    float cf = TmCliff(cq), cg = cf * smoothstep(0.7, 0.56, n.y + 0.06 * a0.x);
    float2 ja = float2(dot(n.xz, tmJ1), dot(n.xz, tmJ2)), jc = abs(n.y * ja) / (max(nl, 1e-3) * sqrt(max(1 - ja * ja, 1e-4)));
    float2 jw = lerp(1, smoothstep(0.85, 0.6, jc), smoothstep(0.1, 0.3, nl)) * smoothstep(0.35, 0.7, nl);
    float wall = layered * cf * smoothstep(0.1, 0.6, sed) * smoothstep(0.64, 0.5, n.y) * (1 - _StabbyWallStrataOff);
    float bk = lerp(layered * lerp(0.08, 1, sed) * lerp(0.3, 1, sf) * cg, layered * lerp(0.6, 1, sf), wall);
    float3 g = 0, wg = 0;
    float4 wt = 0;
    float hr = 0, bed = 0, bedF = 0, wsh = 0, wcr = 0, wro = 1;
    [branch] if (OrgFade(min(min(_StabbyRockB.x, 1.3), _StabbyRockB.z * 20), fp) > 0 || OrgRungW(0, fp) > 0) hr = TmRockRelief(cq, wp.y + off + wb.x, wb.yz, hard, fp, layered, bk, wall, jw, g, bed, bedF);
    [branch] if (wall * tmFine > 0 && !TmP(8) && OrgFade(0.1, fp) > 0) TmWallBeds(cq, wp.y + off + wb.x, wb.yz, wall * tmFine, fp, jw, wg, wt, wsh, wcr, wro);
    int mi = (int)(rp.r * 255 + 0.5) - 1;
    [branch] if (_StabbyTmForce.x > 0) mi = (int)_StabbyTmForce.z - 1;
    else if (rkm.x + rkm.y > 0.55 + 0.1 * a0.x + 0.06 * a1.x) mi = (int)(rkm.y > rkm.x + 0.3 * a0.x * (rkm.x + rkm.y) ? _StabbyMassKey.y : _StabbyMassKey.x) - 1;
    mi = max(mi, 0);
    float sj = 0.12 * (1.4 * a0.x + a1.x);
    int rs = TmSide(n, 1.4 * a0.x + a1.x), rt = rs > 0 ? 3 - rs : abs(n.x) + sj > abs(n.z) ? 1 : 2;
    float3 an = abs(n);
    float dt = abs(0.707 + sj - an.y), dw = rs > 0 ? abs(an.x + sj - an.z) : 1, turn = min(dt, dw);
    if (dt < dw && rs > 0) rt = 0;
    float sl = rs == 0 ? _StabbyRockTileOf[mi].y : _StabbyRockTileOf[mi].x;
    float4 lo = _StabbyRockTileLo[(int)sl], hi = _StabbyRockTileHi[(int)sl];
    float lk = clamp(0.3869 * log2(max(fp, 1e-5) * 72), 0.4, 1.999), lv = lk < 1 ? 0 : 1, f = lk - lv;
    float wm = lv > 0 ? saturate(2 - 2 * f) : saturate(2 * f) * lerp(0.6, 1, saturate(2 * f - 1)), wo = lv > 0 ? saturate(2 * f) * saturate(1.6 - 2 * fp) : saturate((hi.w > 0 ? 4 : 2) * (1 - f));
    float3 q = float3(cq.x, wp.y, cq.y), gm, go;
    float calm = smoothstep(0, 0.18, turn);
    float4 M = TmRockWorn(rs, q, float2(5, -3) * m0.x + float2(1, 2) * m0.y, fp, calm, gm), A;
    gm *= lerp(0.5, 0.08, smoothstep(0.012, 0.07, fp)) * lerp(0.4, 1.15, smoothstep(-0.35, 0.35, m0.x + 0.35 * a0.x));
    float away = smoothstep(0.02, 0.07, fp), broad = clamp(2.5 * fp - 0.06, 0.1, 0.34), tl = 1, tb = lerp(1, lerp(1, min(M.w, 1.5), 0.35 * wm) * (1 + 0.35 * wm * M.z), 0.5);
    float3 tg = wm * gm;
    [branch] if (lv > 0)
    {
        float2 so;
        A = TmRockTile(TmRockFace(rs, q) * (1.0 / 72) + 0.37, TM_ROCK_WORN, fp * 1536 / 72, so);
        A = lerp(float4(0, 0, 0, 1), A, calm);
        tb *= lerp(1, lerp(1, min(A.w, 1.5), 0.35) * (1 + 0.35 * A.z), 0.5 * wo);
    }
    else
    {
        float edge, e2, lev = wp.y + off + wb.x + 0.35 * a0.x;
        float2 ragged = 0.16 * a0.yz + 0.05 * a1.yz, tilt = 0;
        [branch] if (hi.w > 0 && off != 0) tilt = TmRockTilt(cq);
        float step = 5 * log2(max(fp, 1e-5) * 60), sz = step > 0 ? 0.3333 : 1;
        A = TmRockNear(rs, 0, q, sl, sz, hi.w, lev, ragged, tilt, n, fp, go, edge);
        bool over = turn * 12 < edge, other = abs(step) < min(edge, turn * 12);
        edge = min(abs(step), min(edge, turn * 12));
        [branch] if (edge < 1)
        {
            float3 gn;
            float4 B = TmRockNear(over && !other ? rt : rs, over || other ? 0 : 1, q, sl, other ? 1.3333 - sz : sz, hi.w, lev, ragged, tilt, n, fp, gn, e2);
            float bl = saturate(0.5 * (1 - edge) * (1 + 1.5 * (B.z - A.z)));
            A = lerp(A, B, bl);
            go = lerp(go, gn, bl);
        }
        float soft = lerp(hi.w > 0 ? 0.85 : 0.65, 1, smoothstep(5, -5, step)) * saturate(1.5 - fp * 14), fine = 0.9 * wo * lerp(0.55, 1, smoothstep(-0.45, 0.3, a0.x + 0.5 * M.z));
        tl = lerp(1, A.w, fine * soft);
        tg += lo.w * fine * max(soft, 0.15) * go;
    }
    float tone = tl * tb;
    float bdk = 0.2 + 0.5 * OrgFade(2, fp) + 0.3 * OrgFade(1, fp);
    float4 sa = SAMPLE_TEXTURE2D_LOD(_StabbyStrata, sampler_StabbyStrata, float2(0.5, 0.5), 12), sb = SAMPLE_TEXTURE2D_GRAD(_StabbyStrata, sampler_StabbyStrata, float2((level + rag) / period, 0.5), dux, duy);
    float3 sm = sa.rgb, lw = Luma, sr = lerp(sm * (1 + 0.06 * bt.y * float3(1.1, 1, 0.85)), sb.rgb, bdk);
    TmOut o;
    float stp = smoothstep(0.88, 0.62, n.y), rw0 = stp * OrgFade(0.083, fp) * (0.35 + 0.65 * smoothstep(-0.4, 0.5, m0.y));
    float run = (abs(dux.x) + abs(duy.x)) * period, bw = smoothstep(3.5, 1.8, run / fp) * layered * lerp(0.3, 1, sed) * stp * OrgFade(_StabbyRockB.x, fp) * lerp(0.35, 1, smoothstep(-0.3, 0.3, m0.x + 0.4 * a0.y));
    float3 bedG = 0;
    float bedT = 0;
    [branch] if (bw > 0)
    {
        float b = bed + bedF + 0.3 * a0.x + 0.12 * a1.x, ib = floor(b), gb = 0.23 * b + 0.3 * m0.x + 0.08 * a0.y, ig = floor(gb);
        float h0 = OrgHash(int2((int)ib, 17)), dh = OrgHash(int2((int)ib + 1, 17)) - h0, g0 = OrgHash(int2((int)ig, 23)), g1 = OrgHash(int2((int)ig + 1, 23)), e = smoothstep(0.35, 1, b - ib), eg = smoothstep(0.3, 1, gb - ig);
        bedT = bw * (0.5 * (h0 + dh * e - 0.5) + 0.9 * (lerp(g0, g1, eg) - 0.5));
        bedG = bw * (4 * e * (1 - e) * dh * abs(dh) + lerp(3, 6, away) * eg * (1 - eg) * (g1 - g0)) * (float3(0, 1, 0) - n * n.y);
    }
    float3 r0 = rw0 * NtNoise2(cq * 0.083 + 0.9 * m0.yz + wp.y * float2(0.012, -0.016) + 3.1);
    o.grad = g + wg + tg + lerp(0.5, 0.75, away) * bedG + 0.15 * float3(r0.y, 0, r0.z);
    tmRough = _StabbyRockC.z + _StabbyLook.w * (0.55 - hard + 0.25 * A.z);
    float3 sw2 = lerp(sm, dot(sm, lw) * float3(1.05, 1, 0.9), 0.15);
    float3 sc = lerp(sr, sw2, (1 - (1 - 0.2 * smoothstep(0.12, 1.6, fp)) * (0.12 * cg + 0.38 * bk / max(layered, 1e-3))) * layered * (1 - 0.6 * wall));
    float slm = max(dot(sc, lw), 1e-3), warm = saturate((sc.r - sc.b) / slm * 4 + 0.35), pinkish = saturate((sc.r - sc.g) / slm * 4);
    float3 pal = lerp(float3(1.02, 1, 0.95), lerp(lerp(float3(1.16, 1.04, 0.8), float3(1.13, 1.05, 0.74), saturate((sc.g - sc.b) / slm * 3 - 0.5)), float3(1.1, 1.01, 0.86), pinkish), warm);
    float ex = max(wall, layered * cf * smoothstep(0.62, 0.45, n.y));
    float sl2 = lerp(dot(sw2, lw), slm, saturate(0.06 * cg + 0.32 * bk + 0.45 * wall + 0.3 * smoothstep(0.12, 1.6, fp) * cf * layered * lerp(0.35, 1, ex)));
    sc = lerp(sc, sl2 * lerp(pal, sc / slm, 0.7), 0.8);
    sc *= 1 + lerp(0.09, 0.3, ex) * layered * OrgFade(1.0 / 13, fp) * bt.x;
    [branch] if (wt.w > 0)
    {
        float3 sh = SAMPLE_TEXTURE2D_LOD(_StabbyStrata, sampler_StabbyStrata, float2(wt.x, 0.5), 0).rgb;
        [branch] if (wt.z > 0) sh = lerp(sh, SAMPLE_TEXTURE2D_LOD(_StabbyStrata, sampler_StabbyStrata, float2(wt.y, 0.5), 0).rgb, wt.z);
        float bv = lerp(frac(wt.x * 13.7), frac(wt.y * 13.7), wt.z) * 2 - 1;
        sc *= lerp(1, sh / max(sm, 1e-3), 0.45 * wt.w * bdk) * (1 + 0.22 * wt.w * bdk * bv);
    }
    float4 rkt = _StabbyTmForce.x > 0 ? float4(_StabbyTmForceCol.rgb, 1) : SAMPLE_TEXTURE2D_LOD(_StabbyRockTone, sampler_StabbyRockTone, cq * _StabbyCoatUV.x, 0);
    float rkw = lerp(lerp(0.85 * rkt.a, 0.85, stone), 1, mass) * step(1e-3, rkt.a);
    sc = lerp(sc, rkt.rgb / max(rkt.a, 1e-3) * lerp(1, dot(sr, lw) / max(dot(sm, lw), 1e-3), 0.45 * (1 - mass)), rkw);
    float4 mc = _StabbyRockMatC[mi];
    sc = lerp(sc, mc.rgb * (dot(sc, lw) / max(dot(mc.rgb, lw), 1e-3)), mc.w * bdk * saturate(3.5 * min(abs(ms - 0.55), ms < 0.55 ? 1 : abs(rkm.x - rkm.y)) - 0.1));
    float3 c = sc * tone * lerp(lo.rgb, hi.rgb, saturate(1.25 * tl * lerp(1, tb, 0.3) - 0.4)) * (1 + broad * r0.x) * (1 + lerp(0.6, 0.85, away) * bedT);
#if defined(UNIVERSAL_INPUT_INCLUDED)
    float litw = lerp(0.35, 1, saturate(3 * dot(n, _MainLightPosition.xyz)));
#else
    float litw = 1;
#endif
    c *= (1 - 0.22 * litw * wsh) * (1 - 0.4 * litw * saturate(wcr)) * (1 - (0.1 + 0.05 * wall) * saturate(-hr / (_StabbyRockB.y * 1.2 + 1e-4)));
    float up = saturate(n.y), dn = saturate((0.05 - n.y) * 2.5), cl = dot(c, lw);
    c = lerp(c, lerp(cl, c, 0.5) * 1.15, 0.3 * up * up);
    c = lerp(c, cl, 0.6 * dn) * lerp(1, float3(0.94, 0.97, 1.03), dn);
    [branch] if (stone * tmFine > 0 && OrgFade(0.25, fp) > 0)
    {
        float3 jg, jt;
        float ws, js, small = OrgRungW(0, fp), far = OrgFade(0.25, fp);
        float jk = TmStoneJoints(wp, n, bed + bedF, fp, float2(0.35 * a0.x + 0.09 * a1.x, 0.3 * a0.y + 0.06 * a1.y) + 1.2 * m0.xy + 0.2 * M.z, small, reach, jg, jt, ws, js), fj = stone * tmFine * far * saturate(0.8 + 1.3 * a0.x + 2 * M.z + A.z) * lerp(1, lerp(0.3, 1, smoothstep(-0.3, 0.25, m0.x + 0.6 * a0.y)), away);
        c *= (1 - fj * (0.4 * jk + 0.9 * ws)) * (1 + broad * stone * stp * far * js);
        o.grad += fj * 0.6 * small * jg + stone * stp * far * jt;
    }
    float ww = smoothstep(0.4226, 0.2588, n.y) * OrgFade(1.0 / 6, fp);
    [branch] if (ww > 0 && !TmP(1))
    {
        float wet = TmWallField(cq).g, run = 0.5 + 0.5 * NtNoise2(float2(TmRockFace(rs, q).x * 0.31, wp.y * 0.035) + 47.3).x + 0.16 * M.z;
        float fall = frac(wp.y * (1.0 / 12) + 1.5 * m0.y + 0.2 * a0.x), sk = 0.2 * ww * wet * smoothstep(0.5 - 0.25 * wet, 0.8 - 0.25 * wet, run) * sqrt(fall) * smoothstep(1, 0.85, fall);
        c *= 1 - _StabbyWall[1].w * sk * float3(1, 0.96, 0.9);
        tmRough = lerp(tmRough, 0.3, 0.6 * sk);
    }
    o.albedo = c;
    [branch] if (tmVariant.x > 0) { o.grad *= 1 - tmVariant.x * (1 - _StabbyVariantA[(int)tmVariant.y].y); TmVary(o, wp, fp); }
    return o;
}
