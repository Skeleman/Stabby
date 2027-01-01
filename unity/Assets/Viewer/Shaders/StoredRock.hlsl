TEXTURE2D_ARRAY(_StabbyRockTile);
SAMPLER(sampler_StabbyRockTile);
#define TM_ROCK_WORN 6
float4 _StabbyRockTileOf[8], _StabbyRockTileLo[7], _StabbyRockTileHi[7];

float4 TmRockTile(float2 uv, float slice, float px, out float2 slope)
{
    float4 r = SAMPLE_TEXTURE2D_ARRAY_LOD(_StabbyRockTile, sampler_StabbyRockTile, uv, slice, log2(max(px, 1)));
    slope = r.xy * 4 - 2;
    return float4(r.xyz * 2 - 1, 4 * r.w * r.w);
}

float2 TmRockFace(int side, float3 q) { return side == 0 ? q.xz : float2(side == 1 ? q.z : q.x, q.y); }

float3 TmRockLift(int side, float2 s) { return side == 0 ? float3(s.x, 0, s.y) : side == 1 ? float3(0, s.y, s.x) : float3(s, 0); }

float4 TmRockWorn(int side, float3 q, float2 warp, float fp, out float3 grad)
{
    float2 p = TmRockFace(side, q), s;
    float4 t = TmRockTile((float2(0.84 * p.x - 0.54 * p.y, 0.54 * p.x + 0.84 * p.y) + warp) * (1.0 / 12) + 0.37, TM_ROCK_WORN, fp * 512 / 12, s);
    grad = TmRockLift(side, float2(0.84 * s.x + 0.54 * s.y, 0.84 * s.y - 0.54 * s.x));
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

float TmStoneJoints(float3 q, float3 n, float bed, float fp, float2 wob, out float3 grad, out float wash)
{
    float2 pw = q.xz + orgO.xz;
    float3 rg = NtNoise2(pw * (1.0 / 170) + 7.3);
    float2 rcf = floor((pw + 35 * float2(rg.x, 0.5 * rg.z)) * (1.0 / 120));
    int sd = (int)OrgHashU(uint3((uint2)(int2)rcf, 91u));
    float2 pl = pw - rcf * 120;
    float ha = OrgHash(int3(sd, 1, 93)), hb = OrgHash(int3(sd, 2, 93));
    float2 d1 = normalize(tmJ1 + (ha * 2.4 - 1.2) * tmJ2), p1 = float2(-d1.y, d1.x), d2 = normalize(p1 + (hb - 0.5) * 0.6 * d1);
    float s1 = (dot(pl, d1) + wob.x) * (1.0 / 3.4), i1 = floor(s1 + 0.5), s2 = (dot(pl, d2) - 0.7 * wob.y) * (1.0 / 2.6), i2 = floor(s2 + 0.5);
    float h1 = OrgHash(int3((int)i1 ^ sd, 7, 101)), h2 = OrgHash(int3((int)i2 ^ (sd * 3 + 1), 9, 103));
    float sp1 = 2 + floor(frac(h1 * 7.7) * 2.99), g1 = floor((bed + floor(h1 * sp1)) / sp1), sp2 = 1 + floor(h2 * 2.99), g2 = floor((bed + floor(frac(h2 * 5.7) * sp2)) / sp2);
    float o1 = frac(h1 * 31.7 + g1 * 0.618), o2 = frac(h2 * 23.9 + g2 * 0.618);
    float kb = floor(bed + 0.5), h3 = frac(kb * 0.618 + ha), fl = length(n.xz);
    float2 c = float2(dot(n.xz, d1), dot(n.xz, d2)), sn = sqrt(saturate(1 - c * c));
    float3 dd, lp, k;
    k.x = TmJointLine(s1 - i1, 3.4, (h1 - 0.5) * 0.4 + (o1 - 0.5) * 0.06, 0.03 * lerp(0.6, 1.6, frac(o1 * 3.3)), fp, max(sn.x, 0.2), smoothstep(0.7, 0.5, o1) * smoothstep(0.2, 0.5, sn.x), dd.x, lp.x);
    k.y = TmJointLine(s2 - i2, 2.6, (h2 - 0.5) * 0.4 + (o2 - 0.5) * 0.08, 0.025 * lerp(0.6, 1.5, frac(o2 * 3.9)), fp, max(sn.y, 0.2), smoothstep(0.45, 0.25, o2) * smoothstep(0.2, 0.5, sn.y), dd.y, lp.y);
    k.z = TmJointLine(bed - kb + 1.1 * wob.x, 1 / _StabbyRockB.x, 0, 0.028, fp, max(fl, 0.2), step(0.5, h3) * smoothstep(0.25, 0.55, fl), dd.z, lp.z);
    float3 e1 = float3(d1.x, 0, d1.y), e2 = float3(d2.x, 0, d2.y);
    float m = max(k.x, max(k.y, k.z));
    grad = m <= 0 ? 0 : k.x >= m ? dd.x * (e1 - n * dot(n, e1)) : k.y >= m ? dd.y * (e2 - n * dot(n, e2)) : dd.z * (float3(0, 1, 0) - n * n.y);
    wash = max(lp.x, max(lp.y, lp.z));
    return m;
}

TmOut TmRock(float3 wp, float3 n, float3 v, float fp, float off, float2 dux, float2 duy, float stone)
{
    ntFp = fp;
    float4 sw = _StabbyStrataWobble;
    float period = max(_StabbyStrataPeriod, 1);
    float2 cq = wp.xz + orgO.xz, rkm = SAMPLE_TEXTURE2D_LOD(_StabbyRockMass, sampler_StabbyRockTone, cq * _StabbyCoatUV.x, 0).rg;
    float ms = _StabbyTmForce.x > 0 ? 0 : rkm.x + rkm.y, mass = smoothstep(0.45, 0.65, ms), layered = (1 - stone) * smoothstep(0.45, 0.25, ms);
    stone = max(stone, mass);
    [branch] if (_StabbyTmForce.w > 0) off = _StabbyTmForce.y;
    float fw = OrgFade(sw.y, fp) * layered;
    float3 wb = sw.x * fw * NtN2(cq * sw.y + 17.3, fw) * float3(1, sw.y, sw.y);
    float level = wp.y + off + wb.x;
    off = ms > 0.45 ? 0 : off;
    float4 st = SAMPLE_TEXTURE2D_GRAD(_StabbyStrata, sampler_StabbyStrata, float2(level / period, 0.5), dux, duy);
    float4 rp = SAMPLE_TEXTURE2D_LOD(_StabbyRockPat, sampler_StabbyRockPat, float2(level / period, 0.5), 0);
    float sed = rp.g, nl = length(n.xz);
    [branch] if (TmP(524288)) { TmOut fo; fo.albedo = st.rgb; fo.grad = 0; return fo; }
    float3 a0 = NtNoise2(float2(cq.x * 0.29 + wp.y * 0.11, cq.y * 0.29 - wp.y * 0.17) + 11.7);
    float3 a1 = NtNoise2(float2(cq.x * 1.7 + wp.y * 1.3, cq.y * 1.7 - wp.y * 1.1) + 41.9);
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
    float dt = abs(0.707 + sj - an.y), dw = rs > 0 ? abs(an.x + sj - an.z) : 1;
    if (dt < dw && rs > 0) rt = 0;
    float mix = 0.5 * saturate(1 - min(dt, dw) * 5);
    float sl = rs == 0 ? _StabbyRockTileOf[mi].y : _StabbyRockTileOf[mi].x;
    float4 lo = _StabbyRockTileLo[(int)sl], hi = _StabbyRockTileHi[(int)sl];
    float lk = clamp(0.3869 * log2(max(fp, 1e-5) * 98), 0.4, 1.999), lv = lk < 1 ? 0 : 1, f = lk - lv;
    float wm = lv > 0 ? saturate(2 - 2 * f) : saturate(2 * f) * lerp(0.6, 1, saturate(2 * f - 1)), wo = lv > 0 ? saturate(2 * f) * saturate(1.6 - 2 * fp) : saturate(2 - 2 * f);
    float3 m0 = NtNoise2(float2(cq.x * 0.029 + wp.y * 0.011, cq.y * 0.029 - wp.y * 0.017) + 5.3), q = float3(cq.x, wp.y, cq.y), gm, go;
    float2 warp = float2(5, -3) * m0.x + float2(1, 2) * m0.y;
    float4 M = TmRockWorn(rs, q, warp, fp, gm);
    [branch] if (mix > 0) { M = lerp(M, TmRockWorn(rt, q, warp, fp, go), mix); gm = lerp(gm, go, mix); }
    gm *= 0.9 * lerp(0.4, 1.15, smoothstep(-0.35, 0.35, m0.x + 0.35 * a0.x));
    float kk = (1 - lv) * hi.w * (log2(max(length(float2(dux.x, duy.x)) * period / max(fp, 1e-5) + 0.35 * a0.x + 0.15 * a1.x, 1)) + 0.3), k = floor(kk), edge = k > 0 ? min(kk - k, 1 - kk + k) : 1 - kk + k;
    float2 pu = TmRockFace(rs, q), so;
    bool across = lv < 1 && hi.w > 0;
    float ks = k > 0 ? 0.6 : 1;
    if (across) pu = ks * float2(k > 0 ? wp.y : pu.x, (wp.y + off + wb.x + 0.35 * a0.x) * exp2(-k));
    float2 cell = across ? float2(k, floor(pu.y * 0.5)) : floor(pu * (1 / 3.2) + 0.16 * a0.yz + 0.05 * a1.yz);
    float h0 = OrgHash(int3((int2)cell, across ? 61 : 61 + rs));
    float2 flip = float2(h0 > 0.5 ? 1 : -1, across && frac(h0 * 23.3) > 0.5 ? -1 : 1);
    float4 A = TmRockTile(lv > 0 ? pu * (1.0 / 72) + 0.37 : pu * flip * 0.5 + float2(frac(h0 * 7.31), across ? 0 : frac(h0 * 13.7)), lv > 0 ? TM_ROCK_WORN : sl, fp * ks * 512 / (lv > 0 ? 72 : 2), so);
    so = k > 0 ? (so * flip).yx : so * flip;
    float soft = saturate(1.1 - fp * (across ? 40 : 26)), fine = (1 - lv) * 0.9 * wo * lerp(0.55, 1, smoothstep(-0.45, 0.3, a0.x + 0.5 * M.z)) * (across ? saturate(6 * edge) : 1 - mix);
    float tl = lerp(1, A.w, fine * soft), tb = lerp(1, min(M.w, 1.5), 0.35 * wm) * (1 + 0.35 * wm * M.z) * lerp(1, lerp(1, min(A.w, 1.5), 0.35) * (1 + 0.35 * A.z), lv * wo), tone = tl * tb;
    float3 tg = wm * gm + TmRockLift(rs, so * (lv > 0 ? 0.9 * wo : lo.w * fine * (across ? ks * max(soft, 0.15) : 1)));
    float rag = 0.35 * a0.x + 0.12 * a1.x + 0.1 * wm * M.z;
    float bdk = 0.2 + 0.5 * OrgFade(2, fp) + 0.3 * OrgFade(1, fp);
    float3 sm = SAMPLE_TEXTURE2D_LOD(_StabbyStrata, sampler_StabbyStrata, float2(0.5, 0.5), 12).rgb, lw = Luma;
    float3 sr = lerp(sm * (1 + 0.06 * bt.y * float3(1.1, 1, 0.85)), SAMPLE_TEXTURE2D_GRAD(_StabbyStrata, sampler_StabbyStrata, float2((level + rag) / period, 0.5), dux, duy).rgb, bdk);
    TmOut o;
    o.grad = g + wg + tg;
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
    sc = lerp(sc, mc.rgb * (dot(sc, lw) / max(dot(mc.rgb, lw), 1e-3)), mc.w * bdk);
    float3 c = sc * tone * lerp(lo.rgb, hi.rgb, saturate(1.25 * tl * lerp(1, tb, 0.3) - 0.4));
#if defined(UNIVERSAL_INPUT_INCLUDED)
    float litw = lerp(0.35, 1, saturate(3 * dot(n, _MainLightPosition.xyz)));
#else
    float litw = 1;
#endif
    c *= (1 - 0.22 * litw * wsh) * (1 - 0.4 * litw * saturate(wcr)) * (1 - (0.1 + 0.05 * wall) * saturate(-hr / (_StabbyRockB.y * 1.2 + 1e-4)));
    float up = saturate(n.y), dn = saturate((0.05 - n.y) * 2.5), cl = dot(c, lw);
    c = lerp(c, lerp(cl, c, 0.5) * 1.15, 0.3 * up * up);
    c = lerp(c, cl, 0.6 * dn) * lerp(1, float3(0.94, 0.97, 1.03), dn);
    [branch] if (stone * tmFine > 0 && OrgRungW(0, fp) > 0)
    {
        float3 jg;
        float ws, jk = TmStoneJoints(wp, n, bed + bedF, fp, float2(0.2 * a0.x + 0.1 * a1.x, 0.16 * a0.y + 0.08 * a1.y) + 0.2 * M.z, jg, ws), fj = stone * tmFine * OrgRungW(0, fp) * saturate(0.7 + 1.3 * a0.x + 2 * M.z + A.z);
        c *= 1 - fj * (0.45 * jk + 0.16 * ws);
        o.grad += fj * 0.6 * jg;
    }
    float ww = smoothstep(0.4226, 0.2588, n.y) * OrgFade(1.0 / 6, fp);
    [branch] if (ww > 0 && !TmP(1))
    {
        float wet = TmWallField(cq).g, run = 0.5 + 0.5 * NtNoise2(float2(TmRockFace(rs, q).x * 0.31, wp.y * 0.035) + 47.3).x + 0.16 * M.z;
        float sk = ww * wet * smoothstep(0.5 - 0.25 * wet, 0.8 - 0.25 * wet, run);
        c *= 1 - _StabbyWall[1].w * sk * float3(1, 0.96, 0.9);
        tmRough = lerp(tmRough, 0.3, 0.6 * sk);
    }
    o.albedo = c;
    [branch] if (tmVariant.x > 0) { o.grad *= 1 - tmVariant.x * (1 - _StabbyVariantA[(int)tmVariant.y].y); TmVary(o, wp, fp); }
    return o;
}
