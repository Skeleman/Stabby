using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;

namespace Stabby.Game.Editor
{
    [InitializeOnLoad]
    public static class LanCheck
    {
        const string Key = "Stabby.LanCheck", StartKey = "Stabby.LanCheck.Start";
        const double TimeoutSeconds = 400, SampleSeconds = 4;
        const int Players = 3;
        const float MinMove = 0.5f;
        static Dictionary<int, float3> first;
        static double firstAt;
        static string last = "no view world synced";

        static LanCheck()
        {
            if (SessionState.GetBool(Key, false)) EditorApplication.update += Poll;
        }

        public static void Run()
        {
            GameCapture.BuildScene();
            SessionState.SetFloat(StartKey, (float)EditorApplication.timeSinceStartup);
            SessionState.SetBool(Key, true);
            EditorApplication.update += Poll;
            EditorApplication.EnterPlaymode();
        }

        static Dictionary<int, float3> RemotePlayers(Unity.Entities.World w, out int total)
        {
            using var all = w.EntityManager.CreateEntityQuery(typeof(Player), typeof(LocalTransform));
            total = all.CalculateEntityCount();
            using var remote = w.EntityManager.CreateEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(Player), typeof(LocalTransform), typeof(GhostInstance) },
                None = new ComponentType[] { typeof(GhostOwnerIsLocal) }
            });
            using var ghosts = remote.ToComponentDataArray<GhostInstance>(Allocator.Temp);
            using var poses = remote.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            var map = new Dictionary<int, float3>();
            for (int i = 0; i < ghosts.Length; i++) map[ghosts[i].ghostId] = poses[i].Position;
            return map;
        }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup - SessionState.GetFloat(StartKey, 0) > TimeoutSeconds) { Finish(1, "timed out: " + last); return; }
            if (!EditorApplication.isPlaying) return;
            if (GameStatus.Failure != null) { Finish(1, GameStatus.Failure); return; }
            if (!GameStatus.Synced.Contains(GameSettings.ViewClient)) { last = "view world not synced; synced: " + string.Join(",", GameStatus.Synced); return; }
            Unity.Entities.World w = null;
            var names = new List<string>();
            foreach (var x in Unity.Entities.World.All) { names.Add(x.Name); if (x.Name == GameSettings.ViewClient) w = x; }
            if (w == null) { last = "synced but no world " + GameSettings.ViewClient; return; }
            var now = RemotePlayers(w, out int total);
            last = $"{total} players in {w.Name}, {now.Count} remote, worlds {string.Join(",", names)}";
            if (total < Players) return;
            if (first == null) { first = now; firstAt = EditorApplication.timeSinceStartup; return; }
            if (EditorApplication.timeSinceStartup - firstAt < SampleSeconds) return;
            var moves = first.Where(kv => now.ContainsKey(kv.Key)).Select(kv => $"ghost {kv.Key} moved {math.distance(kv.Value, now[kv.Key]):F1} m").ToList();
            bool ok = moves.Count >= Players - 1 && first.All(kv => now.ContainsKey(kv.Key) && math.distance(kv.Value, now[kv.Key]) >= MinMove);
            string mode = GameSettings.Joining ? $"joined {GameSettings.Join}" : "host";
            Finish(ok ? 0 : 1, $"{mode}: {total} players in {GameSettings.ViewClient}, {first.Count} remote; " + string.Join(", ", moves));
        }

        static void Finish(int code, string detail)
        {
            EditorApplication.update -= Poll;
            SessionState.EraseBool(Key);
            string sync = string.Join("\n", GameStatus.Lines.Where(kv => kv.Key.StartsWith("Client")).OrderBy(kv => kv.Key).Select(kv => kv.Value));
            string text = $"LanCheck {(code == 0 ? "passed" : "failed")}\n{detail}\n{sync}";
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "out", "unity"));
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "lan-check.txt"), text.Replace("\r", "") + "\n");
            Debug.Log(text);
            EditorApplication.Exit(code);
        }
    }
}
