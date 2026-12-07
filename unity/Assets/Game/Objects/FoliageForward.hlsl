float4 _StabbySand, _StabbyFieldUV, _StabbyIce;
TEXTURE2D(_StabbyBiome);
SAMPLER(sampler_StabbyBiome);
TEXTURE2D(_StabbyBed);
SAMPLER(sampler_StabbyBed);
float _StabbyStrataPeriod;
TEXTURE2D(_StabbyStrata);
SAMPLER(sampler_StabbyStrata);

#include "Assets/Viewer/Shaders/TerrainMaterials.hlsl"
#include "Assets/Viewer/Shaders/Contact.hlsl"
#include "Assets/Viewer/Shaders/Bark.hlsl"
#include "Assets/Viewer/Shaders/LocalLights.hlsl"
#include "Assets/Viewer/Shaders/CaveSky.hlsl"
#include "Assets/Viewer/Shaders/Clouds.hlsl"
#include "Assets/Viewer/Shaders/FarShade.hlsl"

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 normalWS : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    float4 uv : TEXCOORD2;
    float fog : TEXCOORD3;
    float4 imp0 : TEXCOORD4;
    float4 imp1 : TEXCOORD5;
#ifdef STABBY_FAR_TREES
    nointerpolation float4 fade : TEXCOORD6;
    nointerpolation float4 leaf : TEXCOORD7;
    nointerpolation float4 bark : TEXCOORD8;
    nointerpolation float4 frame : TEXCOORD9;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

#ifdef STABBY_FAR_TREES
struct FarTree { float4 pos; float4 center; float4 scale; float4 leaf; float4 bark; };
StructuredBuffer<FarTree> _FarTrees;

float3 FarToObject(float3 v, float2 cs, float3 scale) { return float3(cs.x * v.x - cs.y * v.z, v.y, cs.y * v.x + cs.x * v.z) / scale; }
float3 FarToWorld(float3 v, float2 cs) { return float3(cs.x * v.x + cs.y * v.z, v.y, -cs.y * v.x + cs.x * v.z); }

#define FOLIAGE_FADE i.fade
#define FOLIAGE_FADE_CLIP(f, d) clip((d) - 1 + (f))
#define FOLIAGE_IMP 1
#define FOLIAGE_BARK i.bark
#define FOLIAGE_LEAF i.leaf
#define FOLIAGE_NORMAL(v) normalize(FarToWorld((v) * i.frame.yzw, float2(cos(i.frame.x), sin(i.frame.x))))
#define FOLIAGE_ORIGIN wp

Varyings vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
{
    Varyings o;
    FarTree t = _FarTrees[iid];
    uint k = vid % 6;
    uint c = k < 3 ? k : (k == 3 ? 0 : k - 1);
    float2 q = float2(c == 0 || c == 3 ? -1 : 1, c < 2 ? -1 : 1);
    float2 cs = float2(cos(t.scale.w), sin(t.scale.w));
    float3 vr = normalize(FarToObject(UNITY_MATRIX_V[0].xyz, cs, t.scale.xyz)), vu = normalize(FarToObject(UNITY_MATRIX_V[1].xyz, cs, t.scale.xyz));
    float3 n = 0;
    o.uv = float4(q, floor(t.leaf.w), 2);
    float3 p = ImpostorCore(FarToObject(_WorldSpaceCameraPos - t.pos.xyz, cs, t.scale.xyz), vr, vu, o.uv, t.center, o.imp0, o.imp1, n);
    float3 wp = t.pos.xyz + FarToWorld(p * t.scale.xyz, cs);
    o.positionWS = wp;
    o.positionCS = _StabbyFoliageOff > 0 || _StabbyImpostorOff > 0 ? float4(0, 0, -2, 1) : TransformWorldToHClip(wp);
    o.normalWS = n;
    o.fog = ComputeFogFactor(o.positionCS.z);
    o.fade = float4(frac(t.leaf.w) * 1.001, 0, t.bark.w, t.pos.w);
    o.leaf = float4(t.leaf.rgb, 2);
    o.bark = float4(t.bark.rgb, 1);
    o.frame = float4(t.scale.w, 1 / t.scale.xyz);
    return o;
}
#else
#define FOLIAGE_FADE _Fade
#define FOLIAGE_FADE_CLIP(f, d) clip((f) - (d))
#define FOLIAGE_IMP _Imp
#define FOLIAGE_BARK _BaseColor
#define FOLIAGE_LEAF _Leaf
#define FOLIAGE_NORMAL(v) normalize(TransformObjectToWorldNormal(v))
#define FOLIAGE_ORIGIN UNITY_MATRIX_M._m03_m13_m23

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
    o.normalWS = n;
    o.fog = ComputeFogFactor(o.positionCS.z);
    return o;
}
#endif

half4 frag(Varyings i) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i);
    float4 fade = FOLIAGE_FADE;
    float dither = Bayer(i.positionCS.xy);
    FOLIAGE_FADE_CLIP(fade.x, dither);
    float size = max(fade.w, 0.1);
    float3 wp = i.positionWS;
    bool imp = i.uv.w > 1.5;
    clip(imp ? FOLIAGE_IMP - dither : dither - FOLIAGE_IMP);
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
    float alpha = 1;
    float2 m = i.uv.xy * size, dm1 = ddx(m), dm2 = ddy(m);
    float3 dp1 = ddx(wp), dp2 = ddy(wp);
    Light l = GetMainLight(TransformWorldToShadowCoord(wp), wp, half4(1, 1, 1, 1));
    l.shadowAttenuation = FarShade(wp, l.shadowAttenuation);
    float sky = CaveSky(wp);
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
        n = FOLIAGE_NORMAL(b.rgb * 2 - 1);
        float shade = a.r * 1.5;
        float3 leafColor = LeafTint(FOLIAGE_LEAF.rgb, a.g - 0.5);
        albedo = lerp(leafColor, FOLIAGE_BARK.rgb * 1.3, a.b) * shade;
        trans = 1 - a.b;
        ao = b.a;
    }
    else if (leaf)
    {
        float4 a = la;
        alpha = a.a;
        float shade = a.r * 1.5 * (1 + 0.16 * j);
        float3 leafColor = LeafTint(FOLIAGE_LEAF.rgb, a.g - 0.5 + 0.3 * j);
        albedo = lerp(leafColor * shade, FOLIAGE_BARK.rgb * shade * 1.3, a.b);
        trans = 1 - a.b;
        [branch] if (_StabbyFoliageLeafDetailOff > 0) { albedo = FOLIAGE_LEAF.rgb; trans = 1; }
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
        albedo = FOLIAGE_BARK.rgb * (spruce ? 0.62 + 0.5 * tone : 0.5 + 0.6 * tone);
        albedo = spruce ? lerp(albedo, albedo * float3(1.35, 0.95, 0.75), fresh) : lerp(albedo, dot(albedo, lw) * float3(1.04, 1, 0.94), 0.4 * saturate(tone));
        float moss = 0;
        [branch] if (above < 2.6 && _StabbyFoliageMossOff <= 0)
        {
            float3 sideN = normalize(float3(n.x, 0, n.z) + 1e-4), ld = normalize(float3(l.direction.x, 0, l.direction.z) + 1e-4);
            float shadeSide = 0.5 - 0.5 * dot(sideN, ld);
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
        [branch] if (_StabbyFieldUV.x > 0 && above < 1) albedo = ContactObject(albedo, wp, fade.z + ContactBed(wp.xz) - ContactBed(FOLIAGE_ORIGIN.xz), size);
        float3 dp2perp = cross(dp2, n), dp1perp = cross(n, dp1);
        float3 T = dp2perp * dm1.x + dp1perp * dm2.x, B = dp2perp * dm1.y + dp1perp * dm2.y;
        float inv = rsqrt(max(max(dot(T, T), dot(B, B)), 1e-12));
        float depth = (spruce ? 0.012 : 0.01) * (1 - 0.6 * moss);
        n = normalize(n - depth * inv * (T * b.y + B * b.z));
        ao = i.uv.z * (spruce ? 0.8 + 0.2 * tone : 0.7 + 0.3 * saturate(tone));
    }
    float groundAo = lerp(0.6, 1, smoothstep(0, min(1.2, 0.5 * size), above));
    ao *= groundAo;
    float ndl = dot(n, l.direction);
    float diffuse = lerp(saturate(ndl), saturate((ndl + 0.6) / 1.6), imp ? trans : leaf ? 1 : 0);
    float3 ambient = HemiAmbient(_StabbyGround.rgb, n.y * 0.5 + 0.5) * sky;
    float vl = saturate(dot(-v, l.direction));
    float back = vl * vl * vl * 0.8 + saturate(-ndl) * 0.35;
    float self = imp ? lerp(0.45, 1, ao * ao) : 1;
    float3 direct = l.color * l.shadowAttenuation * self;
    float3 glow = l.color * lerp(0.25, 1, l.shadowAttenuation) * lerp(0.4, 1, ao) * self * self;
    float leafy = imp ? trans : leaf ? 1 : 0;
    float3 sun = lerp(1, float3(1.1, 1.04, 0.86), leafy * saturate(ndl) * (imp ? 0.35 : 1)), cool = lerp(1, lerp(float3(0.84, 0.93, 1.06), 1, ao * ao), leafy);
    float3 c = albedo * (direct * diffuse * lerp(0.6, 1, ao) * sun + (ambient * cool + LocalLights(wp, n, i.positionCS)) * (leaf && !imp ? lerp(0.3, 1.15, ao) : ao)) + albedo * float3(1.1, 1.2, 0.55) * 1.35 * glow * back * trans;
    return half4(StabbyDeckMix(MixFogColor(c, unity_FogColor.rgb * sky, i.fog), i.positionWS, sky), alpha);
}
