using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using UnityEngine;
using Stabby.World;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float PlayerViewDay = 13f, PlayerViewNight = 23f, PlayerViewNewMoon = 0f, PlayerViewUp = -60f, PlayerViewInsideM = 4f;

        static System.Collections.IEnumerator PlayerViewTour(Camera cam, string dir)
        {
            var server = ServerWorld();
            var view = ViewWorld();
            var map = view?.GetExistingSystemManaged<ClientMapSystem>();
            var w = map?.Map;
            Entity conn = Entity.Null;
            int id = -1;
            if (view != null)
            {
                using var nq = view.EntityManager.CreateEntityQuery(typeof(NetworkId));
                if (nq.CalculateEntityCount() == 1) { conn = nq.GetSingletonEntity(); id = nq.GetSingleton<NetworkId>().Value; }
            }
            if (server == null || w == null || map.Parts == null || id < 0) { GameStatus.Lines["~playerview"] = GameStatus.Failure = "playerview: no worlds, map or network id"; yield break; }
            float2 spot = default, face = default;
            bool found = false;
            foreach (var g in map.Parts.Caves)
            {
                foreach (var node in g.Nodes)
                    if (node.Entrance && CaveBrooks.Open(w, node)) { spot = new float2(node.X - node.Hx * PlayerViewInsideM, node.Z - node.Hz * PlayerViewInsideM); face = new float2(node.X - node.Hx * 2 * PlayerViewInsideM, node.Z - node.Hz * 2 * PlayerViewInsideM); found = true; break; }
                if (found) break;
            }
            if (!found) { GameStatus.Lines["~playerview"] = GameStatus.Failure = "playerview: no open cave entrance"; yield break; }
            PlayerControls.Scripted = true;
            PlayerControls.ScriptMove = PlayerControls.ScriptLook = float2.zero;
            cam.fieldOfView = 60f;
            GameStatus.HoldCamera = false;
            for (var s = ShowHour(PlayerViewDay); s.MoveNext();) yield return null;
            for (var s = Settle(120); s.MoveNext();) yield return null;
            PlayerControls.Yaw = 30f;
            PlayerControls.Pitch = PlayerViewUp;
            for (var s = Settle(90); s.MoveNext();) yield return null;
            OwnPlayer(server, id, out var pos, out _);
            GameStatus.Lines["~playerview-up"] = $"playerview: look up pitch {PlayerControls.Pitch:F0}, boom {PlayerControls.BoomNow:F2} m at {pos.x:F0},{pos.y:F0},{pos.z:F0}";
            Shot(cam, null, "warmup");
            Shot(cam, dir, "playerview-lookup");

            PlayerControls.Pitch = 5f;
            PlayerControls.FirstPerson = true;
            for (var s = Settle(60); s.MoveNext();) yield return null;
            GameStatus.Lines["~playerview-fp"] = $"playerview: first person {PlayerControls.FirstPerson}";
            Shot(cam, dir, "playerview-firstperson");
            PlayerControls.FirstPerson = false;

            for (var s = ShowHour(PlayerViewNight, PlayerViewNewMoon); s.MoveNext();) yield return null;
            PlayerControls.Pitch = 12f;
            for (var s = Settle(120); s.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, "playerview-night");
            PlayerLightSystem.Toggled = true;
            for (var s = Settle(90); s.MoveNext();) yield return null;
            using (var bq = view.EntityManager.CreateEntityQuery(typeof(LightBudgetState)))
                if (bq.CalculateEntityCount() == 1) { var b = bq.GetSingleton<LightBudgetState>(); GameStatus.Lines["~playerview-budget"] = $"playerview: budget hidden {b.Hidden} daylight {b.Daylight:F3} counts {b.Counts} light {PlayerLightSystem.State}"; }
            Shot(cam, dir, "playerview-night-light");
            PlayerLightSystem.Toggled = true;
            for (var s = Settle(30); s.MoveNext();) yield return null;

            for (var s = ShowHour(PlayerViewDay); s.MoveNext();) yield return null;
            using (var ecb = new EntityCommandBuffer(Allocator.Temp))
            {
                Rpc.Send(ecb, conn, new WarpRpc { At = spot, Face = face });
                ecb.Playback(view.EntityManager);
            }
            PlayerControls.Yaw = math.degrees(math.atan2(face.x - spot.x, face.y - spot.y));
            PlayerControls.Pitch = 10f;
            for (var s = Settle(240); s.MoveNext();) yield return null;
            PlayerLightSystem.Toggled = true;
            for (var s = Settle(90); s.MoveNext();) yield return null;
            OwnPlayer(server, id, out pos, out _);
            GameStatus.Lines["~playerview-cave"] = $"playerview: cave warp {spot.x:F0},{spot.y:F0} landed {pos.x:F1},{pos.y:F1},{pos.z:F1} ground {GroundHeight(pos.x, pos.z):F1} light {PlayerLightSystem.State}";
            using (var bq = view.EntityManager.CreateEntityQuery(typeof(LightBudgetState)))
                if (bq.CalculateEntityCount() == 1) { var b = bq.GetSingleton<LightBudgetState>(); GameStatus.Lines["~playerview-cavebudget"] = $"playerview: cave budget hidden {b.Hidden} daylight {b.Daylight:F3} counts {b.Counts}"; }
            Shot(cam, null, "warmup");
            Shot(cam, dir, "playerview-cave-light");
        }
    }
}
