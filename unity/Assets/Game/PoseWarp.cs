#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Stabby.Game
{
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(ClientViewSystem))]
    public partial class PoseWarpSystem : SystemBase
    {
        public const string PosesVariable = "STABBY_POSES";

        struct Pose
        {
            public string Name;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        List<Pose> poses;
        int at = -1;
        bool held;

        protected override void OnCreate() => Enabled = World.Name == GameSettings.ViewClient;

        static List<Pose> Load()
        {
            var list = new List<Pose>();
            string path = System.Environment.GetEnvironmentVariable(PosesVariable);
            if (string.IsNullOrEmpty(path))
                path = Path.Combine(Path.GetDirectoryName(Application.dataPath), "..", "perf", $"density-poses-seed{GameSettings.ActiveSeed}.txt");
            if (!File.Exists(path)) return list;
            var inv = CultureInfo.InvariantCulture;
            foreach (var line in File.ReadAllLines(path))
            {
                var p = line.Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);
                if (p.Length != 9) continue;
                var f = new float[8];
                bool ok = true;
                for (int i = 0; i < 8; i++) ok &= float.TryParse(p[i + 1], NumberStyles.Float, inv, out f[i]);
                if (ok) list.Add(new Pose { Name = p[0], Position = new Vector3(f[1], f[2], f[3]), Rotation = new Quaternion(f[4], f[5], f[6], f[7]) });
            }
            return list;
        }

        protected override void OnUpdate()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f8Key.wasPressedThisFrame && held)
            {
                held = false;
                GameStatus.HoldCamera = false;
                WarpHud.Show("pose: camera released");
            }
            if (kb != null && kb.f7Key.wasPressedThisFrame)
            {
                poses ??= Load();
                if (poses.Count == 0) WarpHud.Show("pose: no poses file");
                else if (!SystemAPI.TryGetSingletonEntity<NetworkId>(out var conn)) WarpHud.Show("pose: world not ready");
                else
                {
                    int n = poses.Count;
                    at = at < 0 ? (kb.shiftKey.isPressed ? n - 1 : 0) : (at + (kb.shiftKey.isPressed ? n - 1 : 1)) % n;
                    var pose = poses[at];
                    var fwd = pose.Rotation * Vector3.forward;
                    var spot = new float2(pose.Position.x, pose.Position.z);
                    var ecb = new EntityCommandBuffer(Allocator.Temp);
                    Rpc.Send(ecb, conn, new WarpRpc { At = spot, Face = spot + new float2(fwd.x, fwd.z) });
                    ecb.Playback(EntityManager);
                    ecb.Dispose();
                    held = true;
                    GameStatus.HoldCamera = true;
                    WarpHud.Show($"pose {pose.Name}  {at + 1}/{n}  (F8 releases camera)");
                }
            }
            if (!held) return;
            var cam = Camera.main;
            if (cam != null) cam.transform.SetPositionAndRotation(poses[at].Position, poses[at].Rotation);
        }
    }
}
#endif
