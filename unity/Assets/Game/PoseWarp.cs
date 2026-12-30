using System.Collections.Generic;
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

        List<ViewPose> poses;
        int at = -1;
        bool held;
        Vector3 eye;
        Quaternion look;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        static ViewPose? asked;
        public static string Refused { get; private set; }
        public static bool Asked => asked != null;

        public static void Ask(ViewPose pose) => (asked, Refused) = (pose, null);

        void Answer()
        {
            if (asked == null) return;
            Refused = Go(asked.Value);
            asked = null;
        }
#endif

        string Go(ViewPose pose)
        {
            if (!SystemAPI.TryGetSingletonEntity<NetworkId>(out var conn) || !SystemAPI.TryGetSingleton<Ground>(out var ground)) return "world not ready";
            var to = pose.Eye(ground);
            string blocked = ViewPose.Blocked(ground, to);
            if (blocked != null) return blocked;
            eye = to;
            look = pose.Rotation;
            var fwd = look * Vector3.forward;
            var spot = new float2(eye.x, eye.z);
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            Rpc.Send(ecb, conn, new WarpRpc { At = spot, Face = spot + new float2(fwd.x, fwd.z) });
            ecb.Playback(EntityManager);
            ecb.Dispose();
            held = true;
            GameStatus.HoldCamera = true;
            return null;
        }

        protected override void OnCreate() => Enabled = World.Name == GameSettings.ViewClient;

        static List<ViewPose> Load(out string bad)
        {
            string path = System.Environment.GetEnvironmentVariable(PosesVariable);
            if (string.IsNullOrEmpty(path))
                path = Path.Combine(Path.GetDirectoryName(Application.dataPath), "..", "perf", $"density-poses-seed{GameSettings.ActiveSeed}.txt");
            return ViewPose.Read(path, out bad);
        }

        protected override void OnUpdate()
        {
            var kb = Keyboard.current;
            if (kb != null && DebugKeys.PoseRelease.Down(kb) && held)
            {
                held = false;
                GameStatus.HoldCamera = false;
                WarpHud.Show("pose: camera released");
            }
            if (kb != null && DebugKeys.Pose.Down(kb))
            {
                string bad = null;
                poses ??= Load(out bad);
                if (bad != null) { poses = null; WarpHud.Show(bad); }
                else if (poses.Count == 0) WarpHud.Show("pose: no poses file");
                else
                {
                    int n = poses.Count;
                    at = at < 0 ? (kb.shiftKey.isPressed ? n - 1 : 0) : (at + (kb.shiftKey.isPressed ? n - 1 : 1)) % n;
                    var pose = poses[at];
                    string refused = Go(pose);
                    if (refused != null) WarpHud.Show($"pose {pose.Name}  {at + 1}/{n}: {refused}");
                    else
                    {
                        var spot = new float2(eye.x, eye.z);
                        var map = World.GetExistingSystemManaged<ClientMapSystem>().Map;
                        WarpLanding.Expect($"Pose {pose.Name}, {(map == null ? "" : WarpLanding.Biome(map, spot))}   {at + 1} of {n}   (F8 releases camera)", spot);
                    }
                }
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Answer();
#endif
            if (!held) return;
            var cam = Camera.main;
            if (cam != null) cam.transform.SetPositionAndRotation(eye, look);
        }
    }
}
