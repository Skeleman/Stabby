using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;
using Stabby.World;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float PlayerViewDay = 13f, PlayerViewNight = 23f, PlayerViewNewMoon = 0f, PlayerViewUp = -60f, PlayerViewDeepM = 6f, PlayerViewCloseM = 2f, PlayerViewReachM = 90f, PlayerViewHallFirst = 10000f, PlayerViewWallM = 12f, PlayerViewHallM = 60f;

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
            float spotY = 0f;
            bool found = false, hall = false;
            float bestDepth = 0f, bestFar = 0f, bestRank = float.MaxValue;
            using (var gq = server.EntityManager.CreateEntityQuery(typeof(Ground)))
            {
                if (gq.CalculateEntityCount() != 1) { GameStatus.Lines["~playerview"] = GameStatus.Failure = "playerview: no server ground"; yield break; }
                var ground = gq.GetSingleton<Ground>();
                foreach (var g in map.Parts.Caves)
                {
                    foreach (var en in g.Nodes)
                    {
                        if (!en.Entrance || !CaveBrooks.Open(w, en)) continue;
                        foreach (var node in g.Nodes)
                        {
                            float depth = ground.HeightAt(node.X, node.Z) - node.Y;
                            float far = math.distance(new float2(node.X, node.Z), new float2(en.X, en.Z));
                            float rank = far + (node.Hall ? 0f : PlayerViewHallFirst);
                            if (node.Entrance || depth < PlayerViewDeepM || far > PlayerViewReachM && !node.Hall || rank >= bestRank) continue;
                            CaveNode next = null;
                            foreach (var e in g.Edges)
                            {
                                int o = g.Nodes[e.A] == node ? e.B : g.Nodes[e.B] == node ? e.A : -1;
                                if (o < 0) continue;
                                var cand = g.Nodes[o];
                                if (next == null || math.distance(new float2(cand.X, cand.Z), new float2(en.X, en.Z)) > math.distance(new float2(next.X, next.Z), new float2(en.X, en.Z))) next = cand;
                            }
                            if (next == null) continue;
                            bestRank = rank;
                            bestFar = far;
                            bestDepth = depth;
                            hall = node.Hall;
                            spot = new float2(node.X, node.Z);
                            spotY = node.Y;
                            face = new float2(next.X, next.Z);
                            found = true;
                        }
                    }
                }
            }
            if (!found) { GameStatus.Lines["~playerview"] = GameStatus.Failure = "playerview: no deep cave node near an open entrance"; yield break; }
            GameStatus.Lines["~playerview-spot"] = $"playerview: cave {(hall ? "hall" : "tunnel")} {spot.x:F0},{spotY:F1},{spot.y:F0} depth {bestDepth:F1} m, {bestFar:F0} m from the mouth";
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
            for (var s = SettleLights(view, "playerview-night"); s.MoveNext();) yield return null;
            Shot(cam, dir, "playerview-night-light");
            PlayerLightSystem.Toggled = true;
            for (var s = Settle(30); s.MoveNext();) yield return null;

            for (var s = ShowHour(PlayerViewNight, PlayerViewNewMoon); s.MoveNext();) yield return null;
            float wall = PlayerViewHallM;
            if (FindGround(out var rock))
            {
                var eye = new float3(spot.x, spotY + 1.6f, spot.y);
                for (int a = 0; a < 36; a++)
                {
                    math.sincos(a * math.PI / 18f, out float sin, out float cos);
                    var dir3 = new float3(sin, 0f, cos);
                    float d = 1f, drop = 0f;
                    while (d < wall && rock.Open(eye + dir3 * d)) d += 0.25f;
                    if (d >= wall) continue;
                    var stand = eye + dir3 * math.max(0f, d - PlayerViewWallM);
                    while (drop < 5f && rock.Open(stand - new float3(0f, drop, 0f))) drop += 0.1f;
                    if (drop >= 5f) continue;
                    wall = d;
                    spot = stand.xz;
                    spotY = stand.y - drop;
                    face = spot + dir3.xz;
                }
            }
            GameStatus.Lines["~playerview-wall"] = $"playerview: cave wall {wall:F1} m from the hall's middle, seen from {math.min(wall, PlayerViewWallM):F1} m";
            PutPlayer(server, id, spot, spotY, face);
            PlayerControls.Yaw = math.degrees(math.atan2(face.x - spot.x, face.y - spot.y));
            PlayerControls.Pitch = 10f;
            for (var s = Settle(240); s.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, "playerview-cave-dark");
            PlayerLightSystem.Toggled = true;
            for (var s = Settle(90); s.MoveNext();) yield return null;
            OwnPlayer(server, id, out pos, out _);
            GameStatus.Lines["~playerview-cave"] = $"playerview: cave warp {spot.x:F0},{spot.y:F0} landed {pos.x:F1},{pos.y:F1},{pos.z:F1} ground {GroundHeight(pos.x, pos.z):F1} light {PlayerLightSystem.State}";
            for (var s = SettleLights(view, "playerview-cave"); s.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, "playerview-cave-light");
            PlayerControls.FirstPerson = true;
            for (var s = Settle(60); s.MoveNext();) yield return null;
            Shot(cam, dir, "playerview-cave-light-firstperson");
            PlayerControls.FirstPerson = false;
            var close = math.lerp(spot, face, math.min(wall, PlayerViewWallM) - PlayerViewCloseM);
            float fall = -2f;
            while (FindGround(out rock) && fall < 5f && rock.Open(new float3(close.x, spotY + 1.6f - fall, close.y))) fall += 0.1f;
            PutPlayer(server, id, close, spotY + 1.6f - fall, face + close - spot);
            for (var s = Settle(240); s.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, "playerview-cave-light-close");
            GameStatus.Lines["~playerview-close"] = $"playerview: {PlayerViewCloseM:F1} m from the cave wall, light {PlayerLightSystem.State}";
        }

        static System.Collections.IEnumerator SettleLights(Unity.Entities.World view, string tag)
        {
            var presenter = view.GetExistingSystemManaged<LightPresenterSystem>();
            for (int k = 0; k < 900 && (presenter.Real == 0 || presenter.Fading); k++) yield return null;
            using var bq = view.EntityManager.CreateEntityQuery(typeof(LightBudgetState));
            var b = bq.GetSingleton<LightBudgetState>();
            int shown = ShownCount(view);
            GameStatus.Lines["~" + tag + "-real"] = RealLights(view, $"{tag}: sun {b.Sun:F2} viewer dark {b.ViewerDark:F2}");
            float top = 0f;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.enabled && l.name.StartsWith("Stabby light")) top = Mathf.Max(top, l.intensity);
            using (var eq = view.EntityManager.CreateEntityQuery(typeof(LightEmitter)))
            {
                var cam = DetailView.Current;
                using var all = eq.ToComponentDataArray<LightEmitter>(Allocator.Temp);
                string near = "";
                int within = 0;
                for (int i = 0; i < all.Length; i++)
                {
                    float d = math.distance(all[i].Position, cam.Camera);
                    if (d < 40f) within++;
                    if (all[i].Slot.Free) near = $"player emitter at {all[i].Position} dist {d:F1} px {cam.ScreenSize(all[i].RangeM, all[i].Position):F0} thresholds {all[i].Thresholds.Near}/{all[i].Thresholds.Mid}/{all[i].Thresholds.Far} importance {all[i].Importance} decide {cam.Decide(Detail.Rule.LightOnly(all[i].Thresholds), all[i].RangeM, all[i].Position, default).Light}";
                }
                GameStatus.Lines["~" + tag + "-emitters"] = $"{tag}: emitters {all.Length}, within 40 m of camera {within}, caps {b.Caps.Shadowed}/{b.Caps.Unshadowed}/{b.Caps.Glow} budgeted {b.Budgeted}, ppm {cam.PixelsPerMetre:F0} quality {cam.Quality:F2}, {near}";
            }
            GameStatus.Lines["~" + tag + "-lights"] = $"{tag}: lights hidden {b.Hidden} daylight {b.Daylight:F3} counts shadowed {b.Counts.Shadowed} unshadowed {b.Counts.Unshadowed} glow {b.Counts.Glow} emissive {b.Counts.Emissive} lit {b.Counts.Lit}, presenter real {presenter.Real} shadowed {presenter.Shadowed} fading {presenter.Fading}, shown {shown}, brightest pooled light {top:F2}, glows {presenter.Glows}, far lamps {presenter.Far.Lamps} in {presenter.Far.UsedCells} cells, mean {presenter.Far.Entries / Mathf.Max(presenter.Far.UsedCells, 1f):F1} most {presenter.Far.MostPerCell} per cell, {presenter.FarBytes / 1024} KB, light {PlayerLightSystem.State}";
        }

        static void PutPlayer(Unity.Entities.World server, int id, float2 at, float floorY, float2 face)
        {
            using var gq = server.EntityManager.CreateEntityQuery(typeof(Ground));
            var ground = gq.GetSingleton<Ground>();
            ObjectColumns cols = default;
            using (var oq = server.EntityManager.CreateEntityQuery(typeof(ObjectColumns)))
                if (oq.CalculateEntityCount() == 1) cols = oq.GetSingleton<ObjectColumns>();
            float x = at.x, y = floorY + 0.3f, z = at.y;
            Walk.Step(ground, ground.EditsNear(x, z, Walk.Radius), cols, ground.WalkStep, ref x, ref y, ref z, 0, 0, Walk.Reach);
            var look = new float3(face.x - x, 0, face.y - z);
            var rot = math.lengthsq(look) > 1e-4f ? quaternion.LookRotationSafe(look, math.up()) : quaternion.identity;
            using var q = server.EntityManager.CreateEntityQuery(typeof(Player), typeof(LocalTransform), typeof(GhostOwner), typeof(PlayerMotion));
            using var es = q.ToEntityArray(Allocator.Temp);
            foreach (var e in es)
            {
                if (server.EntityManager.GetComponentData<GhostOwner>(e).NetworkId != id) continue;
                server.EntityManager.SetComponentData(e, LocalTransform.FromPositionRotation(new float3(x, y, z), rot));
                server.EntityManager.SetComponentData(e, default(PlayerMotion));
            }
        }

        static int ShownCount(Unity.Entities.World view)
        {
            ref var sys = ref view.Unmanaged.GetUnsafeSystemRef<LightBudgetSystem>(view.GetExistingSystem<LightBudgetSystem>());
            return sys.Shown.Length;
        }
    }
}
