#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
float4 _StabbyFieldUV, _StabbyIce;
TEXTURE2D(_StabbyBed);
SAMPLER(sampler_StabbyBed);
float _StabbyStrataPeriod;
TEXTURE2D(_StabbyStrata);
SAMPLER(sampler_StabbyStrata);

#include "Assets/Viewer/Shaders/Look.hlsl"
#include "Assets/Viewer/Shaders/Organic.hlsl"
#include "Assets/Viewer/Shaders/Contact.hlsl"
#include "Assets/Viewer/Shaders/Bark.hlsl"
#include "Assets/Viewer/Shaders/LocalLights.hlsl"
#include "Assets/Viewer/Shaders/CaveSky.hlsl"
#include "Assets/Viewer/Shaders/Sky.hlsl"
#include "Assets/Viewer/Shaders/FarShade.hlsl"
#include "Assets/Viewer/Shaders/SunShadow.hlsl"

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 normalWS : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    float4 uv : TEXCOORD2;
    float fog : TEXCOORD3;
    float4 imp0 : TEXCOORD4;
    float4 imp1 : TEXCOORD5;
    float cut : SV_ClipDistance0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

Varyings vert(FoliageIn i)
{
    Varyings o;
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_TRANSFER_INSTANCE_ID(i, o);
    float3 n = 0;
    float3 wp;
    o.uv = i.uv;
    o.imp0 = 0;
    o.imp1 = 0;
    [branch] if (i.uv.w > 1.5) wp = ImpostorVertex(i, o.imp0, o.imp1, n);
    else wp = FoliageWind(i, n);
    o.positionWS = wp;
    o.positionCS = _StabbyFoliageOff > 0 || (_StabbyImpostorOff > 0 && i.uv.w > 1.5) || (_StabbyFoliageLeafOff > 0 && i.uv.w > 0.5 && i.uv.w < 1.5) ? float4(0, 0, -2, 1) : TransformWorldToHClip(wp);
    o.cut = i.uv.w > 0.5 ? PlantCut(o.positionCS) : 1;
    o.normalWS = n;
    o.fog = ComputeFogFactor(o.positionCS.z);
    return o;
}

half4 frag(Varyings i) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i);
    float4 fade = _Fade;
    contactRoad = FadeCode(fade.y).yz;
    float dither = Bayer(i.positionCS.xy);
    clip(TubeFade(fade.x, i.positionWS) - dither);
    float size = max(fade.w, 0.1);
    float3 wp = i.positionWS;
    bool imp = i.uv.w > 1.5;
    clip(imp ? _Imp - dither : dither - _Imp);
    bool leaf = i.uv.w > 0.5;
    float4 la = 0;
    float j = (i.uv.w - 1) * 3.333;
    [branch] if (leaf && !imp)
    {
        la = SAMPLE_TEXTURE2D(_LeafAtlas, sampler_LeafAtlas, i.uv.xy);
        clip(la.a - LeafCut(i.uv.z, j));
    }
    float3 n = imp ? 0 : normalize(i.normalWS);
    float3 v = normalize(_WorldSpaceCameraPos - wp);
    float3 albedo;
    float trans = 0, ao = 1;
    float2 m = i.uv.xy * size, dm1 = ddx(m), dm2 = ddy(m);
    float3 dp1 = ddx(wp), dp2 = ddy(wp);
    Light l = SunLight(wp, leaf ? 0 : n);
    l.shadowAttenuation = FarShade(wp, l.shadowAttenuation);
    float3 room;
    float sky = CaveSky(wp, room);
    l.color *= sky;
    float above = max(wp.y - fade.z, 0);
    [branch] if (imp)
    {
        float3 cells = round(i.normalWS);
        float3 w = float3(i.imp1.zw, 1 - i.imp1.z - i.imp1.w);
        float4 u0 = ImpUv(cells.x, i.imp0.xy), u1 = ImpUv(cells.y, i.imp0.zw), u2 = ImpUv(cells.z, i.imp1.xy);
        w *= float3(u0.z, u1.z, u2.z);
        float4 a = w.x * SAMPLE_TEXTURE2D(_ImpA, sampler_ImpA, u0.xy) + w.y * SAMPLE_TEXTURE2D(_ImpA, sampler_ImpA, u1.xy) + w.z * SAMPLE_TEXTURE2D(_ImpA, sampler_ImpA, u2.xy);
        clip(a.a - 0.4);
        float4 b = (w.x * SAMPLE_TEXTURE2D(_ImpB, sampler_ImpA, u0.xy) + w.y * SAMPLE_TEXTURE2D(_ImpB, sampler_ImpA, u1.xy) + w.z * SAMPLE_TEXTURE2D(_ImpB, sampler_ImpA, u2.xy)) / a.a;
        a.rgb /= a.a;
        n = normalize(TransformObjectToWorldNormal(b.rgb * 2 - 1));
        float shade = a.r * 1.5;
        float3 leafColor = LeafTint(a.g - 0.5);
        albedo = lerp(leafColor, _BaseColor.rgb * 1.3, a.b) * shade;
        trans = 1 - a.b;
        ao = b.a;
    }
    else if (leaf)
    {
        float4 a = la;
        float shade = a.r * 1.5 * (1 + 0.16 * j);
        float3 leafColor = LeafTint(a.g - 0.5 + 0.3 * j);
        albedo = lerp(leafColor * shade, _BaseColor.rgb * shade * 1.3, a.b);
        trans = 1 - a.b;
        [branch] if (_StabbyFoliageLeafDetailOff > 0) { albedo = _Leaf.rgb; trans = 1; }
        ao = i.uv.z;
    }
    else
    {
        float fp = max(length(dm1), length(dm2));
        bool spruce = i.uv.w > 0.125;
        float tone = 0.5, fresh = 0;
        float3 b = 0;
        [branch] if (_StabbyFoliageBarkOff <= 0) b = spruce ? SpruceBark(m, fp, tone, fresh) : OakBark(m, fp, tone);
        float3 lw = Luma;
        albedo = _BaseColor.rgb * (spruce ? 0.62 + 0.5 * tone : 0.5 + 0.6 * tone);
        albedo = spruce ? lerp(albedo, albedo * float3(1.35, 0.95, 0.75), fresh) : lerp(albedo, dot(albedo, lw) * float3(1.04, 1, 0.94), 0.4 * saturate(tone));
        float moss = 0;
        [branch] if (above < 2.6 && _StabbyFoliageMossOff <= 0)
        {
            float3 sideN = normalize(float3(n.x, 0, n.z) + 1e-4);
            float shadeSide = 0.5 - 0.5 * dot(sideN.xz, normalize(NoonSun.xz));
            float4 mn = OrgRP3(wp, OrgF(0), 0, 0), mf = OrgRP3(wp, OrgF(1), 17.3, 1);
            float reach = lerp(0.25, 1.6, shadeSide) + 0.45 * mn.x;
            moss = saturate((reach - above) * 3 + 0.5 * mf.x) * smoothstep(0.15, 0.6, shadeSide + 0.35 * mn.x) * (spruce ? 0.8 : lerp(1.3, 0.7, saturate(tone)));
            moss = saturate(moss);
            albedo = lerp(albedo, float3(0.15, 0.19, 0.065) * (0.85 + 0.3 * mf.x), moss);
        }
        [branch] if (_StabbyFoliageLichenOff <= 0)
        {
            float4 lc = OrgRP3(wp, OrgF(1), 31.1, 1);
            float lic = smoothstep(0.42, 0.62, lc.x) * (spruce ? 0.35 : 0.55) * (1 - moss) * BarkFade(4.7, fp);
            albedo = lerp(albedo, dot(albedo, lw) * float3(0.9, 1.03, 0.78) * (2.1 + 0.3 * lc.y), 0.6 * lic);
        }
        [branch] if (_StabbyFieldUV.x > 0 && above < 1) albedo = ContactObject(albedo, wp, fade.z + ContactBed(wp.xz) - ContactBed(UNITY_MATRIX_M._m03_m13_m23.xz), size);
        float3 dp2perp = cross(dp2, n), dp1perp = cross(n, dp1);
        float3 T = dp2perp * dm1.x + dp1perp * dm2.x, B = dp2perp * dm1.y + dp1perp * dm2.y;
        float inv = rsqrt(max(max(dot(T, T), dot(B, B)), 1e-12));
        float depth = (spruce ? 0.012 : 0.01) * (1 - 0.6 * moss);
        n = normalize(n - depth * inv * (T * b.y + B * b.z));
        ao = i.uv.z * (spruce ? 0.8 + 0.2 * tone : 0.7 + 0.3 * saturate(tone));
    }
    float groundAo = lerp(0.6, 1, smoothstep(0, min(1.2, 0.5 * size), above));
    ao *= groundAo;
    SURFACE_LAYER(albedo, n, 1, ao)
    float ndl = dot(n, l.direction);
    float leafy = imp ? trans : leaf ? 1 : 0;
    float diffuse = lerp(saturate(ndl), saturate((ndl + 0.6) / 1.6), leafy);
    float3 ambient = CaveLit(HemiAmbient(_StabbyGround.rgb, n.y * 0.5 + 0.5), sky) + room;
    float vl = saturate(dot(-v, l.direction));
    float back = vl * vl * vl * 0.8 + saturate(-ndl) * 0.35;
    float3 direct = l.color * l.shadowAttenuation;
    float3 glow = l.color * lerp(0.25, 1, l.shadowAttenuation) * lerp(0.4, 1, ao);
    float3 sun = lerp(1, float3(1.1, 1.04, 0.86), leafy * saturate(ndl)), cool = lerp(1, lerp(float3(0.84, 0.93, 1.06), 1, ao * ao), leafy);
    float3 c = albedo * (direct * diffuse * lerp(0.6, 1, ao) * sun + ambient * cool * lerp(ao, lerp(0.3, 1.15, ao), leafy)) + LocalLights(albedo, wp, n, i.positionCS) * lerp(ao, lerp(0.3, 1.15, ao), leafy) + albedo * float3(1.1, 1.2, 0.55) * 1.35 * glow * back * trans;
    return half4(MixFogColor(c, CaveLit(unity_FogColor.rgb, sky), i.fog), 1);
}
