using System.Collections.Generic;
using System.Threading.Tasks;
using Stabby.Game.Urp;
using Stabby.Viewer;
using Stabby.World;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(LightBudgetSystem))]
    public partial class LightPresenterSystem : SystemBase
    {
        static readonly int GlowsId = Shader.PropertyToID("_Glows"), FlamesId = Shader.PropertyToID("_Flames");
        static readonly int RoomFiresId = Shader.PropertyToID("_StabbyRoomFires"), RoomFireAtId = Shader.PropertyToID("_StabbyRoomFireAt"), RoomFireMidId = Shader.PropertyToID("_StabbyRoomFireMid"), RoomFireHalfId = Shader.PropertyToID("_StabbyRoomFireHalf"), RoomFireColorId = Shader.PropertyToID("_StabbyRoomFireColor");
        public const int RoomFireCount = 4, FlameVertices = 18;
        const float RoomFireShare = 0.012f, RoomFireFadeM = 2f, RoomFillM2 = 300f, RoomFillMost = 2f;
        readonly Vector4[] roomAt = new Vector4[RoomFireCount], roomMid = new Vector4[RoomFireCount], roomHalf = new Vector4[RoomFireCount], roomColor = new Vector4[RoomFireCount];
        readonly int[] roomPick = new int[RoomFireCount + 1];
        readonly float[] roomNear = new float[RoomFireCount + 1];
        static readonly int PrecipLightsId = Shader.PropertyToID("_StabbyPrecipLights"), PrecipLightColorsId = Shader.PropertyToID("_StabbyPrecipLightColors");
        public const int PrecipLightCount = 4;
        readonly Vector4[] precipLights = new Vector4[PrecipLightCount], precipColors = new Vector4[PrecipLightCount];
        readonly float[] precipNear = new float[PrecipLightCount];
        public static readonly ProfilerMarker GlowUpload = new ProfilerMarker("LightPresenter.GlowUpload");
        Task<LightBudget.Caps> capsTask;
        readonly List<Light> pool = new List<Light>();
        readonly FarLampTextures farLamps = new FarLampTextures();
        GraphicsBuffer glows, flames;
        Material material, flameMaterial;
        SystemHandle budgetSystem;
        int uploaded = -1, uploadedFlames = -1, used;
        public int Real, Shadowed, Glows, Cores, Flames;
        public bool Fading;
        public FarLampField Far;
        public long FarBytes => farLamps.Bytes;

        protected override void OnCreate()
        {
            budgetSystem = World.GetOrCreateSystem<LightBudgetSystem>();
            capsTask = Workers.Run("light file", () => ContentFiles.Objects(ContentFiles.Biomes()).LightCaps);
        }

        protected override void OnDestroy()
        {
            glows?.Release();
            flames?.Release();
            if (World.Name == GameSettings.ViewClient) farLamps.Release();
            if (material != null) Object.Destroy(material);
            if (flameMaterial != null) Object.Destroy(flameMaterial);
            foreach (var l in pool) if (l != null) Object.Destroy(l.gameObject);
            pool.Clear();
        }

        protected override void OnUpdate()
        {
            if (capsTask != null && capsTask.IsCompleted)
            {
                if (capsTask.IsFaulted) GameStatus.Failure = capsTask.Exception.ToString();
                else if (!SystemAPI.HasSingleton<LightBudgetState>()) EntityManager.CreateSingleton(new LightBudgetState { Caps = capsTask.Result, Budgeted = true });
                capsTask = null;
            }
            if (!SystemAPI.TryGetSingletonRW<LightBudgetState>(out var budget)) { Hide(); return; }
            budget.ValueRW.Clock = (float)(DayNightSystem.Clock % 3600.0);
            budget.ValueRW.Daylight = Mathf.Clamp01(DayNightSystem.Shown.Intensity);
            budget.ValueRW.Sun = DayNightSystem.Loaded?.SunShare(DayNightSystem.Shown) ?? 0f;
            if (budget.ValueRO.Hidden) { Hide(); return; }
            ref var b = ref World.Unmanaged.GetUnsafeSystemRef<LightBudgetSystem>(budgetSystem);
            var r = b.ShownResult.Value;
            Real = r.Real;
            Shadowed = r.Shadowed;
            Cores = r.Cores;
            Glows = r.Glows;
            Fading = r.Fading;
            var lit = b.Shown;
            bool rooms = World.Name == GameSettings.ViewClient;
            if (rooms) LightRooms.Clear();
            for (int i = 0; i < lit.Length; i++)
            {
                var e = lit[i];
                var s = e.Slot;
                var l = Take(i);
                l.transform.position = e.Position;
                l.color = Srgb(e.Color);
                var type = e.ConeDeg > 0f ? LightType.Spot : LightType.Point;
                if (l.type != type) l.type = type;
                if (type == LightType.Spot)
                {
                    l.spotAngle = e.ConeDeg;
                    l.innerSpotAngle = e.ConeDeg * 0.4f;
                    l.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                }
                l.range = e.RangeM;
                l.intensity = e.Intensity * e.Gain(r.Clock) * s.RealWeight;
                l.shadows = s.Shadow > 0f ? LightShadows.Soft : LightShadows.None;
                l.shadowStrength = s.ShadowWeight;
                if (rooms && e.HasRoom) LightRooms.Add(l, RoomMid(e), RoomHalf(e), (float4)e.DoorA, (float4)e.DoorB, new Vector4(DoorFill(e, e.DoorA), DoorFill(e, e.DoorB), 0, 0));
            }
            Release(lit.Length);
            Far = b.ShownFar.Field.Value;
            if (rooms)
            {
                PrecipLights(lit, r.Clock);
                RoomFires(lit, r.Clock);
                farLamps.Show(b.ShownFar, b.Published);
            }
            CountFlames(b.ShownFlames.Length);
            DrawFlames(b.ShownFlames, b.Published);
            int count = b.ShownGlows.Length;
            if (count == 0 || !Ready(ref material, ref glows, ref uploaded, "Stabby/Glow", GlowsId, count, 32)) return;
            if (uploaded != b.Published)
            {
                using (GlowUpload.Auto()) glows.SetData(b.ShownGlows.AsArray(), 0, 0, count);
                uploaded = b.Published;
            }
            Draw(material, 6, count);
        }

        static void Draw(Material m, int vertices, int count)
        {
            var rp = new RenderParams(m)
            {
                worldBounds = new Bounds(Vector3.zero, Vector3.one * 1e6f),
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                motionVectorMode = MotionVectorGenerationMode.ForceNoMotion,
            };
            Graphics.RenderPrimitives(rp, MeshTopology.Triangles, vertices, count);
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        void CountFlames(int count) => Flames = count;

        void DrawFlames(NativeList<LightFlame> shown, int published)
        {
            int count = shown.Length;
            if (!Ready(ref flameMaterial, ref flames, ref uploadedFlames, "Stabby/Flame", FlamesId, math.max(count, 1), LightFlame.Bytes) || count == 0) return;
            if (uploadedFlames != published)
            {
                using (GlowUpload.Auto()) flames.SetData(shown.AsArray(), 0, 0, count);
                uploadedFlames = published;
            }
            Draw(flameMaterial, FlameVertices, count);
        }

        static Vector4 RoomMid(in LightEmitter e) => new float4(e.Position + e.RoomOff, e.RoomCos);

        static Vector4 RoomHalf(in LightEmitter e) => new float4(e.RoomHalf, e.RoomSin);

        static float DoorFill(in LightEmitter e, half4 door)
        {
            if (door.w <= 0f) return 0f;
            var r = e.Room;
            var d = LightEmitter.Door(door);
            r.Into(0f, 0f, 0f, out float x, out float y, out float z);
            float far = math.lengthsq(new float3(d.X - x, d.MidY(r) - y, d.Z - z));
            return RoomFireShare * Daylight.Held(far, RoomFill(e.RoomHalf));
        }

        static float RoomFill(float3 half) => math.min(RoomFillM2 / math.max(8f * (half.x * half.y + half.y * half.z + half.z * half.x), 1f), RoomFillMost);

        void RoomFires(NativeList<LightEmitter> lit, float clock)
        {
            for (int k = 0; k <= RoomFireCount; k++) roomNear[k] = float.MaxValue;
            var cam = Camera.main;
            int count = 0;
            if (cam != null)
            {
                float3 eye = cam.transform.position;
                for (int i = 0; i < lit.Length; i++)
                {
                    var e = lit[i];
                    if (!e.HasRoom || e.Slot.Free) continue;
                    float d = math.distance(e.Position, eye);
                    int at = RoomFireCount + 1;
                    while (at > 0 && roomNear[at - 1] > d) at--;
                    if (at > RoomFireCount) continue;
                    for (int k = RoomFireCount; k > at; k--)
                    {
                        roomNear[k] = roomNear[k - 1];
                        roomPick[k] = roomPick[k - 1];
                    }
                    roomNear[at] = d;
                    roomPick[at] = i;
                    count = math.min(count + 1, RoomFireCount);
                }
            }
            for (int k = 0; k < count; k++)
            {
                var e = lit[roomPick[k]];
                float gain = RoomFireShare * e.Intensity * e.Gain(clock) * e.Slot.RealWeight * math.saturate((roomNear[RoomFireCount] - roomNear[k]) / RoomFireFadeM);
                roomAt[k] = new Vector4(e.Position.x, e.Position.y, e.Position.z, RoomFill(e.RoomHalf));
                roomMid[k] = RoomMid(e);
                roomHalf[k] = RoomHalf(e);
                roomColor[k] = new Vector4(e.Color.x * gain, e.Color.y * gain, e.Color.z * gain, 0);
            }
            Shader.SetGlobalInteger(RoomFiresId, count);
            if (count == 0) return;
            Shader.SetGlobalVectorArray(RoomFireAtId, roomAt);
            Shader.SetGlobalVectorArray(RoomFireMidId, roomMid);
            Shader.SetGlobalVectorArray(RoomFireHalfId, roomHalf);
            Shader.SetGlobalVectorArray(RoomFireColorId, roomColor);
        }

        void PrecipLights(NativeList<LightEmitter> lit, float clock)
        {
            System.Array.Clear(precipColors, 0, PrecipLightCount);
            for (int k = 0; k < PrecipLightCount; k++) precipNear[k] = float.MaxValue;
            var cam = Camera.main;
            if (cam != null)
            {
                Vector3 eye = cam.transform.position;
                for (int i = 0; i < lit.Length; i++)
                {
                    var e = lit[i];
                    if (e.Sky || e.HasRoom || e.Slot.Free || e.ConeDeg > 0f || e.RangeM <= 0f) continue;
                    float d = ((Vector3)e.Position - eye).sqrMagnitude;
                    int at = PrecipLightCount;
                    while (at > 0 && precipNear[at - 1] > d) at--;
                    if (at >= PrecipLightCount) continue;
                    for (int k = PrecipLightCount - 1; k > at; k--)
                    {
                        precipNear[k] = precipNear[k - 1];
                        precipLights[k] = precipLights[k - 1];
                        precipColors[k] = precipColors[k - 1];
                    }
                    float gain = e.Intensity * e.Gain(clock) * e.Slot.RealWeight;
                    precipNear[at] = d;
                    precipLights[at] = new Vector4(e.Position.x, e.Position.y, e.Position.z, 1f / (e.RangeM * e.RangeM));
                    precipColors[at] = new Vector4(e.Color.x * gain, e.Color.y * gain, e.Color.z * gain, 0);
                }
            }
            Shader.SetGlobalVectorArray(PrecipLightsId, precipLights);
            Shader.SetGlobalVectorArray(PrecipLightColorsId, precipColors);
        }

        void Hide()
        {
            if (World.Name == GameSettings.ViewClient)
            {
                System.Array.Clear(precipColors, 0, PrecipLightCount);
                Shader.SetGlobalVectorArray(PrecipLightColorsId, precipColors);
                Shader.SetGlobalInteger(RoomFiresId, 0);
                LightRooms.Clear();
                farLamps.Hide();
            }
            Far = default;
            Real = Shadowed = Glows = Cores = 0;
            CountFlames(0);
            Fading = false;
            Release(0);
        }

        void Release(int keep)
        {
            for (int i = keep; i < used; i++) if (pool[i].enabled) pool[i].enabled = false;
            used = keep;
        }

        public static void TightShadows(Light l)
        {
            var data = l.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
            if (data == null) data = l.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
            data.usePipelineSettings = false;
            l.shadowBias = 0.08f;
            l.shadowNormalBias = 0.5f;
        }

        Light Take(int i)
        {
            while (pool.Count <= i)
            {
                var go = new GameObject("Stabby light " + pool.Count) { hideFlags = HideFlags.DontSave };
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                TightShadows(l);
                pool.Add(l);
            }
            var light = pool[i];
            if (!light.enabled) light.enabled = true;
            return light;
        }

        static bool Ready(ref Material m, ref GraphicsBuffer buffer, ref int sent, string name, int id, int count, int stride)
        {
            if (m == null)
            {
                var shader = Shader.Find(name);
                if (shader == null) return false;
                m = new Material(shader) { name = name };
            }
            if (buffer == null || buffer.count < count)
            {
                int old = buffer == null ? 32 : buffer.count;
                buffer?.Release();
                buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, math.max(count, old * 2), stride);
                m.SetBuffer(id, buffer);
                sent = -1;
            }
            return true;
        }

        static Color Srgb(float3 c)
        {
            var s = math.select(1.055f * math.pow(c, 1f / 2.4f) - 0.055f, 12.92f * c, c <= 0.0031308f);
            return new Color(s.x, s.y, s.z);
        }
    }
}
