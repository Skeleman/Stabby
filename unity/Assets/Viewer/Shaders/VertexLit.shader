Shader "Stabby/VertexLit"
{
    Properties { _StitchMask ("Stitch mask", Vector) = (0, 0, 0, 0) _StabbyChunkStains ("Chunk stains", Vector) = (0, 0, 0, 0) }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #include "TerrainStitch.hlsl"
            #include "LocalLights.hlsl"

            float4 _StabbyFieldUV, _StabbySand, _StabbyGrassFar;
            float4 _StabbySinterA, _StabbySinterB, _StabbySinterC, _StabbyMudClay, _StabbyMudGrey, _StabbyMudSurface, _StabbyPeatWet, _StabbyPeatDark, _StabbyPeatFibre, _StabbyIce, _StabbyRoad, _StabbyRut, _StabbyObsidian, _StabbyFertile, _StabbyFertileDamp;
            float _StabbyStrataPeriod, _StabbyCellMeters, _StabbyCaveDarkOff, _StabbyMudCrustOff, _StabbyTerrainOff;
            StructuredBuffer<float4> _StabbyStains;
            float4 _StabbyStainLook[8], _StabbyStainColor[8];
            TEXTURE2D(_StabbyStrata);
            SAMPLER(sampler_StabbyStrata);
            TEXTURE2D(_StabbySlope);
            SAMPLER(sampler_StabbySlope);
            TEXTURE2D(_StabbyBiome);
            SAMPLER(sampler_StabbyBiome);
            TEXTURE2D(_StabbyBed);
            SAMPLER(sampler_StabbyBed);

            #include "Assets/Viewer/Shaders/Common.hlsl"

            #include "TerrainMaterials.hlsl"
            #include "Look.hlsl"
            #include "Sky.hlsl"
            #include "Assets/Game/Grass/Wind.hlsl"
            #include "Assets/Viewer/Shaders/Clock.hlsl"
            #include "Contact.hlsl"
            #include "Clouds.hlsl"
            #include "FarShade.hlsl"

            struct Attributes { float4 positionOS : POSITION; float2 strata : TEXCOORD0; float4 normals : TEXCOORD1; float4 cover : TEXCOORD2; uint4 offset : TEXCOORD3; float4 mix : TEXCOORD5; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float4 color : COLOR; float4 fog : TEXCOORD1; float4 strata : TEXCOORD2; float2 xz : TEXCOORD3; float field : TEXCOORD4; float sinter : TEXCOORD5; float2 peat : TEXCOORD6; float4 sky : TEXCOORD7; float2 foot : TEXCOORD8; float3 lane : TEXCOORD9; nointerpolation float4 stains : TEXCOORD10; };

            float RoadStone(float2 l, float pat, float2 along, float4 basis, out float id)
            {
                float2 w = OrgWarp2(l, 1.3, 0.05, 5.3);
                [branch] if (pat < 2.5)
                {
                    float3 c = OrgCells2(w, OrgF(0), 2.1, 0.85);
                    id = c.z;
                    return smoothstep(0, 0.32, c.y);
                }
                [branch] if (pat < 3.5)
                {
                    float ri, cj;
                    float by = OrgBand(dot(w, along) * OrgF(0) + basis.x, 0.18, ri);
                    ri += basis.z;
                    float bx = OrgBand(dot(w, float2(along.y, -along.x)) * OrgF(0) * 0.7 + basis.y + 0.5 * (ri - 2 * floor(ri * 0.5)) + 0.2 * OrgHash(int3((int)ri, 0, 13)), 0.12, cj);
                    id = OrgHash(int3((int)ri, (int)(cj + basis.w), 11));
                    return by * bx;
                }
                float3 f = OrgCells2(w, OrgF(-1), 4.7, 0.7);
                id = f.z;
                return smoothstep(0, 0.07, f.y);
            }

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                float4 sm = _StitchMask;
                float4 stitch = float4(i.positionOS.xyz + f16tof32(i.offset.xyz), i.strata.y), stitchNormal = float4(StitchOct(i.normals.zw), i.mix.y);
                float4 strata = float4(i.strata.x, i.mix.x, i.cover.xy);
                float4 color = float4(TmBiomeShade(TmBiomeRgb(i.positionOS.xz * _StabbyFieldUV.z + _StabbyFieldUV.w), i.positionOS.y), (i.offset.w & 255u) / 127.0);
                float4 stitchColor = float4(TmBiomeShade(TmBiomeRgb(stitch.xz * _StabbyFieldUV.z + _StabbyFieldUV.w), stitch.y), (i.offset.w >> 8) / 127.0);
                float lift = ((uint)stitch.w & 4096u) != 0 ? sm.w * 0.5 + 20 : 0;
                float t = StitchT(i.positionOS.xyz + float3(0, lift, 0), stitch);
                VertexPositionInputs p = GetVertexPositionInputs(lerp(i.positionOS.xyz, stitch.xyz, t));
                o.positionCS = _StabbyTerrainOff == 1 ? float4(0, 0, -2, 1) : p.positionCS;
                o.normalWS = TransformObjectToWorldNormal(normalize(lerp(StitchOct(i.normals.xy), stitchNormal.xyz, t)));
                o.color = lerp(color, stitchColor, t);
                float cv = strata.z;
                o.strata = float4(strata.x, lerp(strata.y, stitchNormal.w, t), p.positionWS.y + lift, FieldShare(cv));
                o.foot = float2(-cv, ((uint)stitch.w & 16384u) != 0 ? 1 : 0);
                o.xz = p.positionWS.xz - OrgOrigin(_WorldSpaceCameraPos);
                o.field = sm.w > 0 ? lerp(saturate(sm.w / _StabbyCellMeters - 1), saturate(2 * sm.w / _StabbyCellMeters - 1), t) : 1;
                float sw = strata.w;
                o.sinter = sw < -1 ? 0 : sw;
                o.stains = _StabbyChunkStains;
                float pf = frac(stitch.w) * 2;
                o.peat = float2(pf <= 1 ? pf : -saturate((pf - 1.02) / 0.978), ((uint)stitch.w & 8192u) != 0 ? 1 : 0);
                float dk = lerp(i.mix.z, i.mix.w, t);
                float road = 0, rk = sw < -1 ? TmRoadCode(sw, road) : 0;
                o.sky = float4(1 - dk * (1 - _StabbyCaveDarkOff), dk, road, rk > 3.5 ? 1 : 0);
                o.lane = float3(i.cover.zw, rk * road);
                o.fog = float4(StabbyFogColor(p.positionWS), ComputeFogFactor(p.positionCS.z));
                return o;
            }

            float SinterRim(float p) { return smoothstep(0.55, 0.93, p) * (1 - smoothstep(0.93, 1, p)); }
            float4 SinterN(float3 p, float f, float c, float w) { float4 r = 0; [branch] if (w > 0) r = OrgRL3(p, f, c, 1); return r; }

            float StainWeight(float2 p, float4 ids, out float3 tint)
            {
                float best = 0, sum = 0;
                tint = 0;
                [loop] for (int k = 0; k < 4; k++)
                {
                    uint id = (uint)ids[k];
                    [branch] if (id == 0) break;
                    uint at = 3 * (id - 1);
                    float4 a = _StabbyStains[at], b = _StabbyStains[at + 1];
                    float2 rel = p - a.xy;
                    float len = b.x, r0 = b.y, reach = r0 + 1.6 * len, w;
                    [branch] if (dot(rel, rel) >= reach * reach) continue;
                    uint ty = (uint)b.w;
                    float4 lk = _StabbyStainLook[ty];
                    float4 c = _StabbyStains[at + 2];
                    [branch] if (lk.x == 1 || lk.x == 3)
                    {
                        float al = dot(rel, a.zw), l = length(rel - al * a.zw);
                        float along = smoothstep(-0.25 * r0, 0.1 * r0, al) * (1 - smoothstep((1 - lk.y) * len, len, al));
                        float width = (lk.x == 1 ? 0.25 * r0 + 0.6 * max(al, 0) : 0.15 * r0 + 0.08 * len) * (0.85 + 0.3 * c.w);
                        w = along * (1 - smoothstep(0.5 * width, width, l));
                    }
                    else
                    {
                        float d = length(rel);
                        w = lk.x == 2 ? 1 - smoothstep(0.25 * lk.y * len, 0.5 * lk.y * len, abs(d - (1 - 0.5 * lk.y) * len)) : 1 - smoothstep((1 - lk.y) * len, len, d);
                    }
                    [branch] if (w <= 0) continue;
                    [branch] if (c.x > 0) w *= smoothstep(-0.2 * c.y, 0.4 * c.y + 0.5, length(p - a.xy + a.zw * r0) - c.x);
                    w = saturate(w * (1 + lk.z * OrgNoise2(p * 0.15 + 37 * c.z).x)) * b.z;
                    tint += w * ToLinear(_StabbyStainColor[ty].rgb);
                    sum += w;
                    best = max(best, w);
                }
                tint /= max(sum, 1e-4);
                return best;
            }

            half4 frag(Varyings i) : SV_Target
            {
                [branch] if (_StabbyTerrainOff == 2) return half4(i.color.rgb, 1);
                float3 n = normalize(i.normalWS);
                float3 color = i.color.rgb;
                float off = i.strata.x, mix = i.strata.y, h = i.strata.z, f = saturate(i.strata.w), stone = saturate(i.color.a - 1), ao = min(i.color.a, 1), fw = fwidth(i.foot.x), foot = 0;
                float3 fq = float3(i.xz.x, i.strata.z, i.xz.y), ff = cross(ddy(fq), ddx(fq));
                [branch] if (i.foot.y > 0)
                {
                    float3 fn = normalize(ff);
                    fn = dot(fn, n) < 0 ? -fn : fn;
                    n = normalize(lerp(n, fn, i.foot.y * saturate((n.y - fn.y) * 4) * (1 - smoothstep(0.6, 0.9, fn.y)) * (1 - smoothstep(0.8, 1.6, i.foot.x))));
                    float2 xa = i.xz + OrgOrigin(_WorldSpaceCameraPos);
                    foot = i.foot.y * smoothstep(0, min(0.9, (0.04 + 1.5 * fw) * (1 + 0.4 * OrgNoise2(xa * 2.3 + 1.9).x)), i.foot.x);
                    f = min(f, 1 - foot);
                    stone = max(stone, foot);
                    mix = max(mix, foot);
                }
                if (f > 0)
                {
                    float2 xa = i.xz + OrgOrigin(_WorldSpaceCameraPos);
                    float2 sl = SAMPLE_TEXTURE2D(_StabbySlope, sampler_StabbySlope, xa * _StabbyFieldUV.x + _StabbyFieldUV.y).rg;
                    float4 bo = SAMPLE_TEXTURE2D_LOD(_StabbyBiome, sampler_StabbyBiome, TmBiomeUV(xa, _StabbyFieldUV), 0);
                    float3 fn = normalize(float3(-sl.x, 1, -sl.y)), fc;
                    float fr = 0;
                    if (h <= 0) fc = ToLinear(_StabbySand.rgb) * lerp(0.62, 0.45, saturate(-h / 30));
                    else
                    {
                        float slope = sqrt(max(0, 1 - fn.y * fn.y)) / max(fn.y, 0.05), shore = saturate(1 - h / 6);
                        fc = ToLinear(TmBiomeRgb(TmBiomeUV(xa, _StabbyFieldUV)));
                        fr = saturate((slope - 0.25) / 0.35) * (1 - shore);
                    }
                    n = normalize(lerp(n, fn, f * i.field * (1 - foot)));
                    color = lerp(color, fc, f);
                    off = lerp(off, bo.g, f);
                    mix = lerp(mix, fr, f);
                }
                if (f < 1)
                {
                    float2 xa = i.xz + OrgOrigin(_WorldSpaceCameraPos);
                    float bed = SAMPLE_TEXTURE2D_LOD(_StabbyBed, sampler_StabbyBed, xa * _StabbyFieldUV.x + _StabbyFieldUV.y, 0).r;
                    mix = lerp(mix, min(mix, 0.5), (1 - f) * (1 - stone) * smoothstep(0.8, 0.97, n.y) * smoothstep(-1, 0, h - bed));
                    ao *= lerp(1, lerp(0.5, 1, saturate((h - bed) / 0.8)) * lerp(0.7, 1, saturate(n.y + 0.8)), stone);
                }
                {
                    float2 xc = (i.xz + OrgOrigin(_WorldSpaceCameraPos)) * _StabbyFieldUV.x + _StabbyFieldUV.y;
                    float du = 3 * _StabbyFieldUV.y, d = du / _StabbyFieldUV.x;
                    float2 ge = SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, xc + float2(du, 0), 0).rg, gw = SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, xc - float2(du, 0), 0).rg;
                    float2 gn = SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, xc + float2(0, du), 0).rg, gs = SAMPLE_TEXTURE2D_LOD(_StabbySlope, sampler_StabbySlope, xc - float2(0, du), 0).rg;
                    tmCurv = (ge.x - gw.x + gn.y - gs.y) / (2 * d);
                    float2 gm = 0.25 * (ge + gw + gn + gs);
                    tmSteep = 0.25 * (length(ge) + length(gw) + length(gn) + length(gs));
                    float gl = length(gm), coh = gl / max(tmSteep, 1e-5);
                    tmShore = float4(gm / max(gl, 1e-5), gl, smoothstep(0.004, 0.014, gl) * smoothstep(0.32, 0.18, gl) * smoothstep(0.82, 0.96, coh));
                }
                tmRoof = i.sky.y;
                float3 ng = n;
                TmOut m = TmEvaluate(float3(i.xz.x, h, i.xz.y), n, color, off, mix, stone);
                n = m.grad;
                float stainW = 0;
                float3 stainC = 0;
                [branch] if (i.stains.x > 0)
                {
                    stainW = StainWeight(i.xz + OrgOrigin(_WorldSpaceCameraPos), i.stains, stainC);
                    m.albedo = lerp(m.albedo, stainC, 0.45 * stainW);
                }
                [branch] if (i.sinter > 0.01)
                {
                    float4 ra = _StabbyRockA, rb = _StabbyRockB;
                    ra.y = OrgF(0);
                    float3 q = float3(i.xz.x, h, i.xz.y), lw = Luma;
                    float3 dx = ddx(q), dy = ddy(q);
                    float la = length(dx), lb = length(dy);
                    float fp = max(max(sqrt(la * lb), 0.4 * max(la, lb)), 1e-4);
                    float s = saturate(i.sinter), t = smoothstep(0.05, 0.5, 1 - ng.y);
                    float4 wa = SinterN(q, ra.y * 0.45, 43.7, 1), wb = SinterN(q, ra.y * 0.45, 47.1, 1);
                    float4 ma = SinterN(q, rb.z, 51.3, 1), mb = SinterN(q, rb.z, 53.9, 1);
                    float3 qw = q + float3(wa.x, 0, wb.x) * (0.55 / ra.y), qm = q + float3(ma.x, 0, mb.x) * (0.5 / rb.z);
                    float hl = length(ng.xz), sw = smoothstep(0.04, 0.2, hl);
                    float2 dd = ng.xz / max(hl, 1e-4);
                    float ag = atan2(2 * dd.x * dd.y, dd.x * dd.x - dd.y * dd.y) * 0.63662, ak = floor(ag), afr = ag - ak;
                    float2 da, db;
                    sincos(ak * 0.785398, da.y, da.x);
                    sincos((ak + 1) * 0.785398, db.y, db.x);
                    float2 pa = qm.xz - 0.75 * da * dot(da, qm.xz), pb = qm.xz - 0.75 * db * dot(db, qm.xz);
                    float3 qa = float3(pa.x, 0.25 * qm.y, pa.y), qb = float3(pb.x, 0.25 * qm.y, pb.y);
                    float4 zone = SinterN(qm, ra.w * 0.3, 61.7, 1), chan = SinterN(qm, ra.w * 0.9, 67.3, 1 - sw), chA = SinterN(qa, ra.w * 0.9, 67.3, sw * (1 - afr)), chB = SinterN(qb, ra.w * 0.9, 67.3, sw * afr), spot = SinterN(qm, ra.w * 0.5, 63.1, 1), sect = SinterN(qm, ra.w * 0.15, 59.9, 1);
                    float4 bump = OrgFbm3(qm + (qw - q), ra.w, 1, 3, fp);
                    float gw = OrgRungW(0, fp), fw2 = OrgRungW(1, fp), fw3 = OrgRungW(2, fp);
                    float4 grain = SinterN(qw, ra.y, 71.3, gw);
                    float3 qf = qw + float3(grain.y, 0, grain.w) * (0.1 / ra.y);
                    float4 fine = SinterN(qf, OrgF(1), 77.9, fw2), micro = SinterN(qf + float3(fine.w, 0, fine.y) * (0.06 / ra.y), OrgF(2), 83.1, fw3);
                    float bv = bump.x * ra.w;
                    float bleach = smoothstep(0, 0.3, s * (1 + 0.6 * zone.x + 0.25 * bv));
                    float crust = smoothstep(0.42, 0.72, s + 0.22 * zone.x + 0.1 * bv + 0.05 * gw * grain.x);
                    float vent = smoothstep(0.7, 0.95, s + 0.12 * zone.x);
                    float near = smoothstep(0.45, 0.85, s + 0.1 * zone.x), cwid = 0.09 + 0.1 * vent;
                    float cj = 0.2 * gw * grain.x + 0.1 * fw2 * fine.x;
                    float chd = min(abs(chA.x + cj) / max(1 - afr, 1e-3), abs(chB.x + cj) / max(afr, 1e-3));
                    float chv = min(abs(chan.x + cj) / max(1 - sw, 1e-3), chd / max(sw, 1e-3));
                    float runoff = smoothstep(cwid, 0.35 * cwid, chv) * smoothstep(0.15, 0.6, stainW + 0.25 * sect.x) * smoothstep(-0.6, 0.0, spot.x) * crust;
                    float core = smoothstep(0.6 * cwid, 0, chv), outlet = runoff * vent;
                    float tf = rb.x * 2, ftf = OrgFade(tf, fp), tr = smoothstep(0.15, 0.55, 1 - ng.y);
                    float w1 = (h + 0.06 * ma.x + 0.03 * wa.x + 0.01 * gw * grain.x) * tf;
                    float dr = (SinterRim(frac(w1 + 0.02)) - SinterRim(frac(w1 - 0.02))) * 25;
                    float3 terr = 0.02 * dr * tf * ftf * tr * crust * near * (float3(0, 1, 0) + 0.18 * bump.yzw);
                    float cf = rb.z * 2, fcr = OrgFade(cf * 4, fp);
                    float4 cn = SinterN(qm + 0.25 * (qw - q), cf, 91.3, fcr);
                    float cv = cn.x + 0.3 * gw * grain.x, cw = 0.07 + 0.03 * fine.x * fw2;
                    float ck = saturate(abs(cv) / cw), crack = (1 - ck * ck * (3 - 2 * ck)) * fcr * crust * (1 - runoff);
                    float3 crg = 0.06 * ck * (1 - ck) * fcr * crust * (1 - runoff) * sign(cv) / cw * (cf * cn.yzw + 0.3 * ra.y * gw * grain.yzw);
                    float3 nod = (0.1 * fw2 * (0.7 + 0.3 * fine.x) * fine.yzw + 0.06 * fw3 * (0.7 + 0.3 * micro.x) * micro.yzw) * crust * (0.3 + 0.7 * vent) * (1 - runoff);
                    float rf = OrgF(1), w2 = (h + 0.04 * gw * grain.x / ra.y + 0.02 * wa.x / ra.y) * rf;
                    float3 rip = 0.004 * rf * fw2 * sin(6.2832 * w2) * runoff * t * t * float3(0, 1, 0);
                    float3 grad = 0.35 * bump.yzw * crust + 0.3 * ra.x * gw * grain.yzw * bleach + terr + crg + nod + rip;
                    n = normalize(lerp(n, ng, crust));
                    grad -= n * dot(grad, n);
                    float3 base = m.albedo;
                    float3 dead = lerp(dot(base, lw) * float3(1.08, 1.0, 0.84) * 1.2, _StabbyMudGrey.rgb, 0.4 + 0.2 * zone.x);
                    float pg = saturate(0.35 + 0.4 * zone.x - 0.2 * bv + 0.1 * sect.x);
                    float3 cream = lerp(_StabbySinterA.rgb, _StabbyMudGrey.rgb, 0.4 * pg) * (0.96 + 0.03 * bv + 0.02 * gw * grain.x - 0.05 * fw2 * saturate(-fine.x));
                    float3 mineral = lerp(stainW > 0 ? stainC : _StabbySinterB.rgb, _StabbySinterC.rgb, saturate(0.35 * core + 0.65 * vent)) * lerp(1, 0.6, outlet * core) * (0.94 + 0.04 * gw * grain.x);
                    float3 a = lerp(base, dead, bleach);
                    a = lerp(a, cream, crust);
                    a = lerp(a, mineral, 0.85 * runoff);
                    m.albedo = a * (1 - 0.1 * crack);
                    tmRough = lerp(lerp(tmRough, _StabbySinterB.w, crust), 0.2, 0.7 * outlet);
                    tmGrass *= 1 - bleach;
                    n = normalize(n - grad);
                }
                [branch] if (i.sinter < -0.01)
                {
                    float3 q = float3(i.xz.x, h, i.xz.y);
                    float fp = max(max(length(ddx(q)), length(ddy(q))) * 0.7, 1e-4);
                    float4 big = OrgNoise3(q * 0.9 + 5.3, int3(0, 0, 0)), mid = OrgRL3(q, OrgF(0), 1.3, 0), fine = OrgRL3(q, OrgF(2), 8.9, 2);
                    float fm = OrgRungW(0, fp), ff = OrgRungW(2, fp);
                    float cover = smoothstep(0.3, 0.7, -i.sinter + 0.3 * big.x + 0.12 * mid.x * fm);
                    float crust = cover * smoothstep(0.55, 0.85, ng.y + 0.1 * big.x) * (1 - _StabbyMudCrustOff);
                    float wet = smoothstep(0.75, 1, -i.sinter + 0.15 * big.x) * (1 - crust);
                    float crack = smoothstep(0.08, 0, abs(fine.x + 0.3 * mid.x)) * ff * (1 - wet) * (1 - crust);
                    float4 pc = OrgRL3(q + 0.15 * float3(mid.x, 0, big.x), OrgF(1), 37.3, 1);
                    float fc = OrgRungW(1, fp), pv = pc.x + 0.25 * fine.x * ff, pw = 0.07 + 0.02 * fine.x * ff;
                    float pk = saturate(abs(pv) / pw), seam = (1 - pk * pk * (3 - 2 * pk)) * fc * crust;
                    float3 a = lerp(_StabbyMudGrey.rgb, _StabbyMudClay.rgb, smoothstep(-0.4, 0.5, big.x + 0.5 * mid.x * fm));
                    a *= 0.92 + 0.08 * fine.x * ff - 0.25 * crack;
                    a = lerp(a, _StabbyMudSurface.rgb, 0.7 * wet);
                    a = lerp(a, lerp(a, _StabbyMudGrey.rgb * 1.15, 0.5) * (1 - 0.4 * seam), crust);
                    float3 grad = (0.06 * mid.yzw * fm + 0.05 * fine.yzw * ff) * (1 - crust) + (0.012 * fine.yzw * ff + 0.024 * pk * (1 - pk) * sign(pv) / pw * OrgF(1) * pc.yzw * fc) * crust;
                    n = normalize(lerp(n, ng, crust));
                    grad -= n * dot(grad, n);
                    m.albedo = lerp(m.albedo, a, cover);
                    tmRough = lerp(tmRough, lerp(0.9, _StabbyMudSurface.w, wet), cover);
                    n = normalize(n - grad * cover);
                }
                [branch] if (i.peat.x > 0.01 && i.peat.y < 0.5)
                {
                    float3 q = float3(i.xz.x, h, i.xz.y);
                    float fp = max(max(length(ddx(q)), length(ddy(q))) * 0.7, 1e-4);
                    float4 big = OrgNoise3(q * 0.7 + 2.9, int3(0, 0, 0)), mid = OrgRL3(q, OrgF(0), 6.1, 0), fine = OrgRL3(q, OrgF(2), 4.4, 2);
                    float fm = OrgRungW(0, fp), ff = OrgRungW(2, fp);
                    float cover = smoothstep(0.35, 0.7, i.peat.x + 0.2 * big.x + 0.08 * mid.x * fm);
                    float wet = smoothstep(0.6, 1, i.peat.x + 0.15 * big.x + 0.06 * mid.x * fm);
                    float fib = smoothstep(0.3, 0.8, 0.6 * fine.x + 0.5 * mid.x) * ff * (1 - wet);
                    float3 a = lerp(_StabbyPeatWet.rgb, _StabbyPeatDark.rgb, wet * (0.75 + 0.25 * mid.x * fm));
                    a = lerp(a, _StabbyPeatFibre.rgb, 0.55 * fib) * (0.92 + 0.08 * fine.x * ff);
                    float3 grad = 0.05 * mid.yzw * fm * (1 - 0.6 * wet) + 0.03 * fine.yzw * ff;
                    grad -= n * dot(grad, n);
                    m.albedo = lerp(m.albedo, a, cover);
                    tmRough = lerp(tmRough, lerp(0.8, _StabbyPeatWet.w, wet), cover);
                    tmGrass *= 1 - cover;
                    n = normalize(n - grad * cover);
                }
                [branch] if (i.peat.x > 0.01 && i.peat.y > 0.5)
                {
                    float3 q = float3(i.xz.x, h, i.xz.y);
                    float fp = max(max(length(ddx(q)), length(ddy(q))) * 0.7, 1e-4);
                    float4 big = OrgNoise3(q * 0.5 + 5.3, int3(0, 0, 0)), mid = OrgRL3(q, OrgF(0), 7.3, 0), fine = OrgRL3(q, OrgF(2), 2.9, 2);
                    float fm = OrgRungW(0, fp), ff = OrgRungW(2, fp);
                    float cover = smoothstep(0.2, 0.6, i.peat.x + 0.3 * big.x + 0.1 * mid.x * fm);
                    float damp = smoothstep(0.7, 1, i.peat.x + 0.12 * big.y + 0.05 * mid.x * fm);
                    float tuft = smoothstep(0.35, 0.8, 0.6 * fine.x + 0.5 * mid.x) * ff;
                    float3 a = lerp(_StabbyFertile.rgb, _StabbyFertileDamp.rgb, damp) * (0.88 + 0.1 * mid.x * fm + 0.1 * tuft);
                    float3 grad = 0.04 * mid.yzw * fm + 0.05 * fine.yzw * ff;
                    grad -= n * dot(grad, n);
                    m.albedo = lerp(m.albedo, a, cover);
                    tmRough = lerp(tmRough, lerp(_StabbyFertile.w, _StabbyFertileDamp.w, damp), cover);
                    n = normalize(n - grad * cover);
                }
                [branch] if (i.sky.z > 0.01)
                {
                    float3 q = float3(i.xz.x, h, i.xz.y);
                    float fp = max(max(length(ddx(q)), length(ddy(q))) * 0.7, 1e-4);
                    float road = i.sky.z;
                    float3 wear = OrgDetail2(OrgWarp2(i.xz, 0.11, 2.5, 3.1), -3, 4, 8.3, fp);
                    float3 fine = OrgDetail2(i.xz, 1, 3, 6.3, fp);
                    float ci = clamp(floor(i.lane.z / max(road, 1e-3) + 0.5 + 0.45 * wear.x), 0, 4);
                    int pi = ci > 3.5 ? 1 : (int)ci;
                    float4 ra = _StabbyRoadA[pi], rb = _StabbyRoadB[pi], rc = _StabbyRoadC[pi], rd = _StabbyRoadD[pi];
                    float pat = ci > 3.5 ? 0 : rd.x;
                    float lat = length(i.lane.xy);
                    float hw = pi == 0 ? _StabbyRoadHalf.x : pi == 1 ? _StabbyRoadHalf.y : 0;
                    float frayed = (0.08 + 0.3 * rd.w) * wear.x + 0.1 * rd.w * fine.x;
                    float cover = hw > 0 ? (1 - smoothstep(-0.45, 0.45, lat - hw + 0.3 - 1.6 * frayed)) * smoothstep(0.005, 0.08, road) : smoothstep(0.15, 0.55, road + frayed);
                    float2 n2 = i.lane.xy / max(lat, 1e-4);
                    n2 *= dot(n2, float2(0.83, 0.557)) < 0 ? -1 : 1;
                    float2 along = float2(-n2.y, n2.x);
                    float sw = dot(i.lane.xy, n2) + 0.12 * OrgL2(i.xz, 0.35, 7.7).x + 0.04 * OrgL2(i.xz, 1.5, 2.2).x;
                    float fr = OrgRungW(-1, fp);
                    float u = saturate(abs(abs(sw) - rd.y) / 0.22);
                    float rs = pat > 0.5 && pat < 1.5 ? rb.w * fr * saturate(0.7 + 0.6 * wear.x) : 0;
                    float rut = (1 - smoothstep(0, 1, u)) * rs;
                    float2 grad2 = 0.03 * wear.yz + 0.05 * fine.yz + n2 * (0.6 * rs * u * (1 - u) * sign(abs(sw) - rd.y) * sign(sw));
                    float cw = rd.z * (1 - smoothstep(0, max(rd.y * 0.6, 0.35), abs(sw))) * saturate(0.6 + 0.6 * wear.x);
                    float3 ground, a;
                    float rough;
                    [branch] if (pat < 0.5)
                    {
                        float worn = saturate(1.5 * tmGrass);
                        float3 tone = lerp(tmCoat, ra.rgb, worn);
                        cover = lerp(cover, smoothstep(0.35, 0.75, cover + 0.3 * fine.x + 0.2 * wear.x), worn);
                        ground = lerp(m.albedo, tone, max(worn, 0.55)) * (0.86 + 0.035 * fine.x);
                        a = ground;
                        rough = tmRough - 0.1 - 0.04 * cw;
                        float2 tq = float2(dot(i.xz, along) * 0.35, dot(i.xz, n2) * 1.8);
                        float3 tr = OrgDetail2(tq, 1, 3, 9.7, fp * 1.8);
                        float3 pr = OrgDetail2(OrgWarp2(i.xz, 0.6, 0.4, 5.3), 1, 2, 4.1, fp);
                        float mid = 1 - smoothstep(0.2, 1, lat / max(hw, 0.3));
                        grad2 = 0.08 * fine.yz + 0.06 * mid * (tr.y * 0.35 * along + tr.z * 1.8 * n2) + 0.05 * pr.yz * (0.4 + 0.6 * mid);
                    }
                    else
                    {
                        ground = ra.rgb * (0.9 + 0.12 * ra.w * wear.x + 0.06 * fine.x);
                        ground = lerp(ground, rb.rgb, 0.35 * ra.w * smoothstep(0.15, 0.75, wear.x));
                        a = lerp(ground, rb.rgb * (0.92 + 0.08 * fine.x), rut) * (1 + 0.12 * cw);
                        rough = lerp(_StabbyRoad.w, _StabbyRut.w, rut) - 0.08 * cw;
                    }
                    [branch] if (pat > 1.5)
                    {
                        float sc = rc.w * OrgRungW(pat > 3.5 ? -1 : 0, fp) * smoothstep(-0.45, 0.05, wear.x + 0.25 - 0.5 * rut);
                        [branch] if (sc > 0.01)
                        {
                            float2 o2 = OrgOrigin(_WorldSpaceCameraPos);
                            float by = dot(o2, along) * OrgF(0), bx = dot(o2, float2(along.y, -along.x)) * OrgF(0) * 0.7;
                            float4 basis = float4(by - floor(by), bx - floor(bx), floor(by), floor(bx));
                            float id, idx, idz, e = 0.02;
                            float h0 = RoadStone(i.xz, pat, along, basis, id);
                            float hx = RoadStone(i.xz + float2(e, 0), pat, along, basis, idx);
                            float hz = RoadStone(i.xz + float2(0, e), pat, along, basis, idz);
                            float depth = pat > 3.5 ? 0.012 : 0.03;
                            float3 stone = rc.rgb * (0.84 + 0.28 * id + 0.06 * fine.x);
                            float3 joint = lerp(stone * 0.72, ground * 0.8, 0.5);
                            a = lerp(a, lerp(joint, stone, smoothstep(0.05, 0.5, h0)), sc);
                            grad2 += float2(hx - h0, hz - h0) * (depth / e) * sc;
                            rough = lerp(rough, lerp(0.92, 0.72, h0), sc);
                        }
                    }
                    float3 grad = float3(grad2.x, 0, grad2.y);
                    grad -= n * dot(grad, n);
                    [branch] if (i.sky.w > 0.01)
                    {
                        float k = h / 0.28 + 0.15 * wear.x, fk = max(fwidth(k), 1e-3), s = frac(k);
                        float riser = 1 - smoothstep(0.2 - fk, 0.2 + fk, s), lip = smoothstep(0.2, 0.24, s) * (1 - smoothstep(0.24, 0.34, s));
                        float2 down = n.xz / max(length(n.xz), 1e-3);
                        float3 sn = normalize(lerp(float3(0, 1, 0), float3(down.x, 0.25, down.y), riser));
                        float3 stone = lerp(_StabbyRoad.rgb * float3(0.85, 0.88, 0.9) + 0.06, _StabbyRut.rgb, 0.25 * saturate(wear.x)) * (0.88 + 0.12 * fine.x) * (1 + 0.12 * lip);
                        float st = i.sky.w * (1 - smoothstep(0.3, 0.8, fk));
                        a = lerp(a, stone * (1 - 0.45 * riser), st);
                        n = normalize(lerp(n, sn, st * cover));
                        rough = lerp(rough, 0.8, st);
                    }
                    m.albedo = lerp(m.albedo, a, cover);
                    tmRough = lerp(tmRough, saturate(rough), cover);
                    tmGrass *= 1 - cover;
                    n = normalize(n - grad * cover);
                }
                float wrap = 0, ice = 0, glint = 0;
                [branch] if (i.peat.x < -0.01)
                {
                    float3 q = float3(i.xz.x, h, i.xz.y);
                    float fp = max(max(length(ddx(q)), length(ddy(q))) * 0.7, 1e-4);
                    float4 big = OrgNoise3(q * float3(0.5, 0.15, 0.5) + 7.3, int3(0, 0, 0)), mid = OrgRL3(q, OrgF(0), 8.3, 0), fine = OrgRL3(q, OrgF(2), 5.9, 2);
                    float fm = OrgRungW(0, fp), ff = OrgRungW(2, fp);
                    float cover = smoothstep(0.12, 0.5, -i.peat.x + 0.2 * big.x + 0.06 * mid.x * fm);
                    float thick = saturate(-i.peat.x * (0.75 + 0.35 * big.x) + 0.12 * mid.x * fm);
                    float glass = i.peat.y;
                    float3 a = lerp(_StabbyIce.rgb * 1.06, _StabbyIce.rgb * float3(0.74, 0.88, 1.0), thick * thick) * (0.95 + 0.04 * mid.x * fm + 0.03 * fine.x * ff);
                    a = lerp(a, _StabbyObsidian.rgb * (0.8 + 0.3 * big.x + 0.1 * mid.x * fm), glass);
                    float3 grad = 0.06 * big.yzw + 0.04 * mid.yzw * fm + 0.02 * fine.yzw * ff;
                    grad -= n * dot(grad, n);
                    m.albedo = lerp(m.albedo, a, cover);
                    tmRough = lerp(tmRough, lerp(0.15, 0.06, glass), cover);
                    tmGrass *= 1 - cover;
                    wrap = _StabbyIce.w * cover * (1 - glass);
                    ice = cover;
                    glint = glass * cover;
                    ao = lerp(ao, 1, 0.85 * cover);
                    n = normalize(n - grad * cover);
                }
                [branch] if (_StabbyGrassFar.x > 0 && tmGrass > 0.01)
                {
                    float2 xa = i.xz + OrgOrigin(_WorldSpaceCameraPos);
                    float dr = distance(float3(xa.x, h, xa.y), _WorldSpaceCameraPos) / _StabbyGrassFar.x;
                    float far = smoothstep(0.7, 1, dr);
                    m.albedo = lerp(m.albedo, TmBladeTone(m.albedo), tmGrass * (1 - GrassEdgeFade(dr)));
                    float gust = WindGust(xa, StabbyTime);
                    m.albedo *= 1 + tmGrass * (_StabbyGrassFar.y + (gust - 0.5) * 0.3 * far * (0.4 + _StabbyWind.z));
                }
                float2 xv = i.xz + OrgOrigin(_WorldSpaceCameraPos);
                m.albedo = ContactGround(m.albedo, xv, h, n.y, ice);
                float2 sj = 0.08 * float2(OrgL2(xv, 0.9, 113.1).x, OrgL2(xv, 0.9, 117.9).x) + 0.03 * float2(OrgL2(xv, OrgF(0), 121.3).x, OrgL2(xv, OrgF(0), 125.7).x);
                Light l = GetMainLight(TransformWorldToShadowCoord(float3(xv.x + sj.x, h, xv.y + sj.y)), float3(xv.x, h, xv.y), half4(1, 1, 1, 1));
                l.shadowAttenuation = FarShade(float3(xv.x, h, xv.y), l.shadowAttenuation);
                l.color *= l.shadowAttenuation;
                float3 v = normalize(_WorldSpaceCameraPos - float3(xv.x, h, xv.y));
                float3 ambient = HemiAmbient(_StabbyGround.rgb, saturate(n.y * 0.5 + 0.5 + wrap));
                float sky = saturate(i.sky.x);
                float3 c = (LookColor(m.albedo, 1) * (sky * (l.color * saturate((dot(n, l.direction) + wrap) / (1 + wrap)) + ambient) + LocalLightsWrap(float3(xv.x, h, xv.y), n, i.positionCS, wrap)) + sky * LookSheen(n, v, l.direction, l.color, tmRough)) * ao;
                [branch] if (glint > 0.01) c += LocalLightsGlint(float3(xv.x, h, xv.y), n, v, 140, i.positionCS).spec * glint * 4;
                return half4(StabbyDeckMix(MixFogColor(c, i.fog.rgb * sky, i.fog.w), float3(xv.x, h, xv.y), sky), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "TerrainStitch.hlsl"
            #include "CastProbe.hlsl"

            float3 _LightDirection;

            struct Attributes { float4 positionOS : POSITION; float2 strata : TEXCOORD0; float4 normals : TEXCOORD1; uint4 offset : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID };

            float4 vert(Attributes i) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 stitch = float4(i.positionOS.xyz + f16tof32(i.offset.xyz), i.strata.y);
                float lift = ((uint)stitch.w & 4096u) != 0 ? _StitchMask.w * 0.5 + 20 : 0;
                i.positionOS.y += lift;
                stitch.y += lift;
                float t = StitchT(i.positionOS.xyz, stitch);
                float3 wp = TransformObjectToWorld(lerp(i.positionOS.xyz, stitch.xyz, t));
                float3 wn = TransformObjectToWorldNormal(normalize(lerp(StitchOct(i.normals.xy), StitchOct(i.normals.zw), t)));
                float4 cs = TransformWorldToHClip(ApplyShadowBias(wp, wn, _LightDirection));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return CastProbeOff(0u) ? float4(0, 0, -2, 1) : cs;
            }

            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
