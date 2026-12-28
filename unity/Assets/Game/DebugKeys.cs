using System.Collections.Generic;
using System.Globalization;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Stabby.Game
{
    public sealed class DebugKey
    {
        public readonly Key Key;
        public readonly string Label, Help;
        public DebugKey(Key key, string label, string help) { Key = key; Label = label; Help = help; }
        public bool Down(Keyboard kb) => kb[Key].wasPressedThisFrame;
        public bool Held(Keyboard kb) => kb[Key].isPressed;
    }

    public static class DebugKeys
    {
        public static readonly DebugKey Help = new DebugKey(Key.F1, "F1", "show or hide this list");
        public static readonly DebugKey CopyPos = new DebugKey(Key.F2, "F2", "copy a position line to the clipboard");
        public static readonly DebugKey Caves = new DebugKey(Key.F3, "F3", "warp to cave entrances (Shift = back)");
        public static readonly DebugKey Features = new DebugKey(Key.F4, "F4", "warp to rock features (Shift = back)");
        public static readonly DebugKey Biomes = new DebugKey(Key.F5, "F5", "warp to biomes (Shift = back)");
        public static readonly DebugKey Towns = new DebugKey(Key.F6, "F6", "warp to towns (Shift = back)");
        public static readonly DebugKey Pose = new DebugKey(Key.F7, "F7", "warp to next bench pose (Shift = back)");
        public static readonly DebugKey PoseRelease = new DebugKey(Key.F8, "F8", "release the pose camera");
        public static readonly DebugKey GoPos = new DebugKey(Key.F9, "F9", "warp to the position line on the clipboard");
        public static readonly DebugKey Noon = new DebugKey(Key.F10, "F10", "jump to noon and pin the time");
        public static readonly DebugKey HourBack = new DebugKey(Key.LeftBracket, "[", "hold: scrub time of day back");
        public static readonly DebugKey HourFwd = new DebugKey(Key.RightBracket, "]", "hold: scrub time of day forward");
        public static readonly DebugKey HourPin = new DebugKey(Key.Backslash, "\\", "pin or unpin the time of day");
        public static readonly DebugKey Light = new DebugKey(Key.L, "L", "test light on your character, on or off");

        public static readonly DebugKey[] All = { Help, CopyPos, Caves, Features, Biomes, Towns, Pose, PoseRelease, GoPos, Noon, HourBack, HourFwd, HourPin, Light };
        public static bool HelpOn;

        public static string HelpText()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var k in All) sb.Append(k.Label).Append("   ").Append(k.Help).Append('\n');
            return sb.ToString();
        }

        public static string Line(ulong seed, int size, float3 pos, float yaw, float hour)
        {
            var c = CultureInfo.InvariantCulture;
            return string.Format(c, "seed {0} size {1} pos {2:F1} {3:F1} {4:F1} yaw {5:F0} hour {6:F1}", seed, size, pos.x, pos.y, pos.z, yaw, hour);
        }

        public static bool TryParse(string line, out ulong seed, out int size, out float3 pos, out float yaw, out float? hour)
        {
            seed = 0; size = 0; pos = default; yaw = 0; hour = null;
            if (string.IsNullOrWhiteSpace(line)) return false;
            var t = line.Split(new[] { ' ', '\t', '\r', '\n' }, System.StringSplitOptions.RemoveEmptyEntries);
            var c = CultureInfo.InvariantCulture;
            bool gotPos = false;
            for (int i = 0; i < t.Length; i++)
            {
                if (t[i] == "seed" && i + 1 < t.Length) ulong.TryParse(t[i + 1], out seed);
                else if (t[i] == "size" && i + 1 < t.Length) int.TryParse(t[i + 1], out size);
                else if (t[i] == "yaw" && i + 1 < t.Length) float.TryParse(t[i + 1], NumberStyles.Float, c, out yaw);
                else if (t[i] == "hour" && i + 1 < t.Length && float.TryParse(t[i + 1], NumberStyles.Float, c, out float h)) hour = h;
                else if (t[i] == "pos" && i + 3 < t.Length)
                    gotPos = float.TryParse(t[i + 1], NumberStyles.Float, c, out pos.x) & float.TryParse(t[i + 2], NumberStyles.Float, c, out pos.y) & float.TryParse(t[i + 3], NumberStyles.Float, c, out pos.z);
            }
            return gotPos;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class DebugReadoutSystem : SystemBase
    {
        public static bool Have;
        public static float3 Position;

        protected override void OnCreate()
        {
            Enabled = World.Name == GameSettings.ViewClient;
            if (Enabled) GameStatus.Live["pos"] = () => Have ? Line() : "no player yet";
        }

        protected override void OnUpdate()
        {
            Have = false;
            foreach (var t in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<Player, GhostOwnerIsLocal>())
            {
                Position = t.ValueRO.Position;
                Have = true;
            }
            WarpHud.Ensure();
            WarpHud.Readout = Have ? Text() : null;
            var kb = Keyboard.current;
            if (kb == null) return;
            if (DebugKeys.Help.Down(kb)) DebugKeys.HelpOn = !DebugKeys.HelpOn;
            if (DebugKeys.CopyPos.Down(kb) && Have)
            {
                string line = Line();
                GUIUtility.systemCopyBuffer = line;
                WarpHud.Show("copied: " + line);
            }
        }

        public static float Hour => DayNightSystem.PinnedHour ?? DayNightSystem.ShownHour;

        public static string Line() => DebugKeys.Line(GameSettings.ActiveSeed, GameSettings.Size, Position, Mathf.Repeat(PlayerControls.Yaw, 360f), Hour);

        static string Text()
        {
            float h = Hour;
            string hour = float.IsNaN(h) ? "" : $"   hour {h:F1}{(DayNightSystem.PinnedHour.HasValue ? " pinned" : "")}";
            return $"x {Position.x:F1}  y {Position.y:F1}  z {Position.z:F1}   yaw {Mathf.Repeat(PlayerControls.Yaw, 360f):F0}{hour}   (F1 keys)";
        }
    }
}
