#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;

namespace Stabby.Game
{
    public struct ViewSettling
    {
        public bool Camera, Terrain, Columns, Objects, Shade;
        public int Behind;
        public bool Done => Camera && Terrain && Columns && Objects && Shade && Behind == 0;

        public override string ToString() => $"camera {Camera}, ground pieces behind {Behind}, ground detail {(Terrain ? "ready" : "building")}, object regions {(Columns ? "ready" : "building")}, objects {(Objects ? "ready" : "pending " + ObjectViewSystem.Pending)}, distant shadow {(Shade ? "ready" : "building")}";
    }

    public static class FixedView
    {
        public const float ShaderTime = 100f, ReadyWithin = 2f, FieldOfView = 60f, ClearCover = 0.45f;
        static readonly int TimePinId = Shader.PropertyToID("_StabbyTimePin");

        public static void PinClock(bool on, float seconds = ShaderTime) => Shader.SetGlobalVector(TimePinId, on ? new Vector4(1, seconds, 0, 0) : Vector4.zero);

        public static void PinDryWeather(bool on)
        {
            PrecipSystem.PinnedPrecip = on ? 0f : (float?)null;
            PrecipSystem.PinnedCover = on ? ClearCover : (float?)null;
        }

        public static double Tail(double[] sorted, double part) => sorted[System.Math.Min(sorted.Length - 1, System.Math.Max(0, (int)System.Math.Ceiling(part * sorted.Length) - 1))];

        public static IEnumerator ShowHour(float hour, float phase)
        {
            DayNightSystem.PinnedHour = hour;
            DayNightSystem.PinnedPhase = phase;
            for (int k = 0; k < 600 && !(DayNightSystem.ShownPinned && Mathf.Abs(DayNightSystem.ShownHour - hour) < 1e-3f && Mathf.Abs(DayNightSystem.Shown.Phase - phase) < 1e-3f); k++) yield return null;
        }

        public static ViewSettling Settling(Camera cam)
        {
            var s = new ViewSettling { Camera = cam != null, Terrain = true, Columns = true, Shade = true, Behind = GameStatus.TerrainBehind };
            foreach (var w in Unity.Entities.World.All)
                if (w.Name == GameSettings.ViewClient)
                {
                    s.Columns = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Settled ?? false;
                    s.Terrain = cam != null && (w.GetExistingSystemManaged<TerrainViewSystem>()?.Settled(cam) ?? true);
                    s.Shade = cam != null && (w.GetExistingSystemManaged<FarShadeSystem>()?.Settled(cam) ?? true);
                }
            s.Objects = cam != null && ObjectViewSystem.SettledAround(cam.transform.position, ReadyWithin);
            return s;
        }
    }
}
#endif
