#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

float4 _StabbyFieldUV, _StabbyIce;
float _StabbyStrataPeriod;
TEXTURE2D(_StabbyStrata);
SAMPLER(sampler_StabbyStrata);
TEXTURE2D(_StabbySlope);
SAMPLER(sampler_StabbySlope);
TEXTURE2D(_StabbyBed);
SAMPLER(sampler_StabbyBed);

#include "Assets/Viewer/Shaders/Organic.hlsl"
#include "Assets/Viewer/Shaders/Contact.hlsl"
#include "Assets/Viewer/Shaders/Look.hlsl"
#include "Assets/Viewer/Shaders/LocalLights.hlsl"
#include "Assets/Viewer/Shaders/CaveSky.hlsl"
#include "Assets/Viewer/Shaders/Sky.hlsl"
#include "Assets/Viewer/Shaders/SunShadow.hlsl"

struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tone : TEXCOORD0; float3 skin : TEXCOORD1; CREATURE_INPUT };
struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 normalWS : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    float4 local : TEXCOORD2;
    float4 tone : TEXCOORD3;
    float3 origin : TEXCOORD4;
    float3 ground : TEXCOORD5;
    CREATURE_VARY(6)
};

Varyings vert(Attributes i)
{
    Varyings o;
    #ifdef STABBY_CREATURE_BUFFER
    o.creatureId = i.creatureId;
    CreaturePart ci = CreatureAt(i.creatureId);
    float4 fade = ci.fade;
    float4x4 m = CreatureMatrix(ci), sm = CreatureSkinned(ci, i.skin.xy);
    o.positionWS = mul(sm, float4(CreatureSkinPoint(ci, i.positionOS.xyz, i.skin), 1)).xyz;
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.normalWS = CreatureNormal(sm, i.normalOS);
    #else
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_TRANSFER_INSTANCE_ID(i, o);
    VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
    o.positionCS = p.positionCS;
    o.positionWS = p.positionWS;
    o.normalWS = TransformObjectToWorldNormal(i.normalOS);
    float4x4 m = UNITY_MATRIX_M;
    float4 fade = _Fade;
    #endif
    float3 scale = float3(length(m._m00_m10_m20), length(m._m01_m11_m21), length(m._m02_m12_m22));
    o.local = float4(i.positionOS.xyz * scale, ComputeFogFactor(o.positionCS.z));
    o.tone = i.tone;
    o.origin = m._m03_m13_m23;
    o.ground = 0;
    #ifndef STABBY_DEPTH_CLIPS
    [branch] if (_StabbyFieldUV.z > 0)
    {
        contactRoad = FadeCode(fade.y).yz;
        o.ground = GroundTone(o.positionWS.xz, fade.z);
        [branch] if (_StabbyFieldUV.x > 0) o.ground = BounceGround(o.ground, o.positionWS.xz, fade.z);
    }
    #endif
    return o;
}

half4 frag(Varyings i) : SV_Target
{
    #ifdef STABBY_CREATURE_BUFFER
    CreaturePart ci = CreatureAt(i.creatureId);
    [branch] if (_CreatureBench & 2) return half4(0.4, 0.3, 0.2, 1);
    float4 fade = ci.fade;
    float4x4 mm = CreatureMatrix(ci);
    float3 baseC = _CreatureFur[3 * ci.fur].rgb, accentC = _CreatureFur[3 * ci.fur + 1].rgb, darkC = _CreatureFur[3 * ci.fur + 2].rgb;
    #else
    UNITY_SETUP_INSTANCE_ID(i);
    float4 fade = _Fade;
    float4x4 mm = UNITY_MATRIX_M;
    float3 baseC = _FurBase.rgb, accentC = _FurAccent.rgb, darkC = _FurDark.rgb;
    #endif
    clip(Dither(TubeFade(fade.x, i.positionWS), i.positionCS.xy));
    contactRoad = FadeCode(fade.y).yz;
    float3 wp = i.positionWS;
    float la = length(ddx(wp)), lb = length(ddy(wp));
    float fp = max(max(sqrt(la * lb), 0.4 * max(la, lb)), 1e-4);
    float3 n = normalize(i.normalWS);
    float3 ax = normalize(mm._m00_m10_m20), ay = normalize(mm._m01_m11_m21), az = normalize(mm._m02_m12_m22);
    float3 lp = i.local.xyz;
    bool eye = i.tone.w > 0.5 && i.tone.x > 1.5;

    float4 big = OrgNoise3(wp * 1.7 + 13.1, int3(0, 0, 0));
    float4 mid = OrgNoise3(lp * float3(9, 9, 4) + 3.3, int3(0, 0, 0));
    float edge = saturate(i.tone.y + 0.18 * mid.x + 0.08 * big.x);
    float3 albedo = lerp(baseC, accentC, smoothstep(0.38, 0.62, edge));
    albedo *= 1 + 0.1 * big.x + 0.06 * mid.x;
    float dorsal = smoothstep(0.55, 0.95, dot(n, float3(0, 1, 0)) + 0.1 * mid.y);
    albedo = lerp(albedo, albedo * float3(0.72, 0.68, 0.66), dorsal * (1 - i.tone.y));
    albedo = i.tone.x > 1.5 ? darkC * (1 + 0.15 * mid.x) : albedo;
    albedo = i.tone.x > 0.5 && i.tone.x <= 1.5 ? lerp(accentC, baseC, 0.15 + 0.1 * mid.x) : albedo;

    float3 freq = float3(110, 110, 16);
    float4 strand = OrgNoise3(lp * freq, int3(0, 0, 0));
    float4 tuft = OrgNoise3(lp * float3(34, 34, 6) + 7.7, int3(0, 0, 0));
    float fs = OrgRungW(4, fp) * (eye ? 0 : 1), ft = OrgRungW(2, fp) * (eye ? 0 : 1);
    albedo *= 1 + 0.16 * strand.x * fs + 0.1 * tuft.x * ft;
    float4 knot = OrgNoise3(lp * float3(5, 5, 2.5) + 21.7, int3(0, 0, 0));
    float4 ripple = OrgNoise3(lp * float3(13, 13, 6) + 5.1, int3(0, 0, 0));
    float fk = OrgRungW(1, fp) * (eye ? 0 : 1), fr = OrgRungW(2, fp) * (eye ? 0 : 1);
    float3 g = (strand.yzw * freq) * (0.0016 * fs) + (tuft.yzw * float3(34, 34, 6)) * (0.003 * ft)
             + (knot.yzw * float3(5, 5, 2.5)) * (0.03 * fk) + (ripple.yzw * float3(13, 13, 6)) * (0.008 * fr);
    float3 gw = g.x * ax + g.y * ay + g.z * az;
    n = normalize(n - (gw - n * dot(gw, n)));
    float rough = eye ? 0.12 : 0.9;

    float size = max(fade.w, 0.1), ground = fade.z;
    float thick = abs(mm._m10) + abs(mm._m11) + abs(mm._m12);
    [branch] if (_StabbyFieldUV.x > 0)
    {
        ground += ContactBed(wp.xz) - ContactBed(i.origin.xz);
        albedo = ContactObject(albedo, wp, ground, size, thick);
    }
    float above = max(wp.y - ground, 0);
    float ao = lerp(0.8, 1, smoothstep(0, min(0.6 * size, 0.5), above)) * lerp(1, 0.6, saturate(-n.y));
    SURFACE_LAYER(albedo, n, rough, ao)
    Light l = SunLight(wp, normalize(i.normalWS));
    float3 room;
    float sky = CaveSky(wp, room);
    l.color *= sky;
    float3 bounce = _StabbyGround.rgb;
    [branch] if (_StabbyFieldUV.z > 0)
    {
        float3 lit = i.ground * (_MainLightColor.rgb * saturate(_MainLightPosition.y) + _StabbySky.rgb);
        bounce = lerp(_StabbyGround.rgb, lerp(_StabbyGround.rgb, lit, 0.5), smoothstep(2.5 * size + 2, 0, above));
    }
    float3 ambient = CaveLit(HemiAmbient(bounce, n.y * 0.5 + 0.5), sky) + room;
    float3 v = normalize(_WorldSpaceCameraPos - wp);
    float wrap = eye ? saturate(dot(n, l.direction)) : saturate((dot(n, l.direction) + 0.35) / 1.35);
    float rim = eye ? 0 : pow(1 - saturate(dot(n, v)), 4) * 0.25 * saturate(dot(-v, l.direction) + 0.3);
    float3 look = LookColor(albedo, 1);
    float3 c = look * (l.color * (wrap + rim) * l.shadowAttenuation + ambient * ao) + LocalLights(look, wp, n, i.positionCS) * ao;
    c += eye ? l.color * l.shadowAttenuation * 0.6 * pow(saturate(dot(n, normalize(l.direction + v))), 120) + ambient * 0.05 * pow(1 - saturate(dot(n, v)), 2) : LookSheen(n, v, l.direction, l.color * l.shadowAttenuation, rough) * ao * 0.5;
    return half4(MixFogColor(c, CaveLit(unity_FogColor.rgb, sky), i.local.w), 1);
}
