using System.Threading.Tasks;
using Stabby.Viewer;
using Stabby.World;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace Stabby.Game
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    public partial class PlayerLightSystem : SystemBase
    {
        const float RangeM = 40f, Intensity = 14f, PerMetreBehind = 6f, OnNearRock = 4f, NearestM = 0.5f, EasePerSecond = 8f;
        static readonly float3 Warm = new float3(1f, 0.82f, 0.6f);

        Task<LightKind> kind;
        Entity emitter;
        bool on;
        float level;

        protected override void OnCreate()
        {
            Enabled = World.Name == GameSettings.ViewClient;
            kind = Workers.Run("light file", () => ContentFiles.Objects(ContentFiles.Biomes()).LightNamed("point"));
        }

        public static bool Toggled;
        public static string State = "idle";

        protected override void OnUpdate()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            bool press = Toggled || (kb != null && DebugKeys.Light.Down(kb));
            Toggled = false;
            State = $"on {on} ready {kind.IsCompletedSuccessfully} emitter {emitter != Entity.Null} level {level:F1} press {press}";
            if (press)
            {
                if (!kind.IsCompletedSuccessfully || kind.Result == null) { WarpHud.Show("test light: not ready"); return; }
                on = !on;
                WarpHud.Show(on ? "test light on" : "test light off");
                if (!on && emitter != Entity.Null) { EntityManager.DestroyEntity(emitter); emitter = Entity.Null; }
            }
            if (!on || !SystemAPI.TryGetSingleton<NetworkId>(out var me)) return;
            bool found = false;
            float3 at = default;
            float behind = PlayerControls.FirstPerson ? 0f : PlayerControls.BoomNow, power = Intensity + PerMetreBehind * behind;
            foreach (var (t, owner) in SystemAPI.Query<RefRO<LocalTransform>, RefRO<GhostOwner>>().WithAll<Player>())
            {
                if (owner.ValueRO.NetworkId != me.Value) continue;
                var pivot = t.ValueRO.Position + new float3(0, PlayerControls.LiftNow, 0);
                at = PlayerControls.EyeAt(pivot, PlayerControls.Back, behind, PlayerControls.LiftNow);
                found = true;
                break;
            }
            if (!found) return;
            if (SystemAPI.TryGetSingleton<Ground>(out var ground))
            {
                float rock = NearestSeen(ground, SystemAPI.TryGetSingleton<ObjectColumns>(out var cols) ? cols : default, at, behind);
                power = math.min(power, OnNearRock * rock * rock);
            }
            if (emitter == Entity.Null || !EntityManager.Exists(emitter))
            {
                emitter = EntityManager.CreateEntity();
                level = power;
                var lamp = LightEmitter.Of(kind.Result, at, Warm, RangeM, power);
                lamp.Coreless = lamp.Slot.Free = true;
                EntityManager.AddComponentData(emitter, lamp);
            }
            else
            {
                var e = EntityManager.GetComponentData<LightEmitter>(emitter);
                e.Position = at;
                e.Intensity = level = math.lerp(level, power, 1f - math.exp(-EasePerSecond * UnityEngine.Time.unscaledDeltaTime));
                EntityManager.SetComponentData(emitter, e);
            }
        }

        static float NearestSeen(Ground ground, ObjectColumns cols, float3 eye, float behind)
        {
            float3 ahead = -PlayerControls.Back, side = math.normalize(math.cross(new float3(0, 1, 0), ahead)), up = 0.6f * math.cross(ahead, side);
            float near = math.min(math.min(Reach(ahead), math.min(Reach(ahead + side), Reach(ahead - side))), math.min(Reach(ahead + up), Reach(ahead - up)));
            return math.max(near, NearestM) + PlayerControls.BoomMargin;

            float Reach(float3 way) => PlayerControls.BoomClear(ground, cols, eye + ahead * math.min(behind, NearestM), math.normalize(way), NearestM);
        }
    }
}
