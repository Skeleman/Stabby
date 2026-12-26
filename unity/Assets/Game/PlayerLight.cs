#if UNITY_EDITOR || DEVELOPMENT_BUILD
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
        const float RangeM = 25f, Intensity = 6f;
        static readonly float3 Warm = new float3(1f, 0.82f, 0.6f);

        Task<LightKind> kind;
        Entity emitter;
        bool on;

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
            bool press = Toggled || (kb != null && kb.lKey.wasPressedThisFrame);
            Toggled = false;
            State = $"on {on} ready {kind.IsCompletedSuccessfully} emitter {emitter != Entity.Null} press {press}";
            if (press)
            {
                if (!kind.IsCompletedSuccessfully || kind.Result == null) { WarpHud.Show("player light: not ready"); return; }
                on = !on;
                WarpHud.Show(on ? "player light on" : "player light off");
                if (!on && emitter != Entity.Null) { EntityManager.DestroyEntity(emitter); emitter = Entity.Null; }
            }
            if (!on || !SystemAPI.TryGetSingleton<NetworkId>(out var me)) return;
            bool found = false;
            float3 at = default;
            foreach (var (t, owner) in SystemAPI.Query<RefRO<LocalTransform>, RefRO<GhostOwner>>().WithAll<Player>())
            {
                if (owner.ValueRO.NetworkId != me.Value) continue;
                var pivot = t.ValueRO.Position + new float3(0, PlayerControls.LiftNow, 0);
                at = PlayerControls.EyeAt(pivot, PlayerControls.Back, PlayerControls.FirstPerson ? 0f : PlayerControls.BoomNow, PlayerControls.LiftNow);
                found = true;
                break;
            }
            if (!found) return;
            if (emitter == Entity.Null || !EntityManager.Exists(emitter))
            {
                emitter = EntityManager.CreateEntity();
                var lamp = LightEmitter.Of(kind.Result, at, Warm, RangeM, Intensity);
                lamp.Coreless = true;
                EntityManager.AddComponentData(emitter, lamp);
            }
            else
            {
                var e = EntityManager.GetComponentData<LightEmitter>(emitter);
                e.Position = at;
                EntityManager.SetComponentData(emitter, e);
            }
        }
    }
}
#endif
