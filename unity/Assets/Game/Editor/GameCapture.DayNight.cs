using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        public const float PinnedMidday = 12f, NightHour = 0f, DuskHour = 18.15f, DawnHour = 24f - DuskHour, PinnedShaderTime = 100f;
        static readonly int TimePinId = Shader.PropertyToID("_StabbyTimePin");

        static readonly float[] ShaderTimes = (System.Environment.GetEnvironmentVariable("STABBY_SHADER_TIME") ?? "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries).Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).DefaultIfEmpty(PinnedShaderTime).ToArray();
        static float shaderTime = ShaderTimes[0];

        static void PinClock(bool on) => Shader.SetGlobalVector(TimePinId, on ? new Vector4(1, shaderTime, 0, 0) : Vector4.zero);

        static void ShowTime(float seconds)
        {
            shaderTime = seconds;
            PinClock(true);
        }

        public static void PinTime()
        {
            if (System.Environment.GetEnvironmentVariable(DayNightSystem.HourVariable) == null)
                System.Environment.SetEnvironmentVariable(DayNightSystem.HourVariable, PinnedMidday.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (System.Environment.GetEnvironmentVariable(DayNightSystem.PhaseVariable) == null)
                System.Environment.SetEnvironmentVariable(DayNightSystem.PhaseVariable, Stabby.World.SkyDef.FullMoon.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        public static void RequirePinnedTime(string what)
        {
            if (DayNightSystem.ShownPinned || GameStatus.Failure != null) return;
            GameStatus.Failure = $"{what} ran without a pinned time of day and moon phase; set {DayNightSystem.HourVariable} and {DayNightSystem.PhaseVariable}, or DayNightSystem.PinnedHour and PinnedPhase";
        }

        static bool RequireOpenEye(Camera cam, string name)
        {
            string blocked = FindGround(out var ground) ? ViewPose.Blocked(ground, cam.transform.position) : null;
            if (blocked == null) return true;
            GameStatus.Failure ??= $"capture {name}: {blocked}";
            return false;
        }

        static System.Collections.IEnumerator ShowHour(float hour, float phase = Stabby.World.SkyDef.FullMoon)
        {
            DayNightSystem.PinnedHour = hour;
            DayNightSystem.PinnedPhase = phase;
            for (int k = 0; k < 600 && !(DayNightSystem.ShownPinned && Mathf.Abs(DayNightSystem.ShownHour - hour) < 1e-3f && Mathf.Abs(DayNightSystem.Shown.Phase - phase) < 1e-3f); k++) yield return null;
        }

        static System.Collections.IEnumerator NightTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            var lines = new List<string>();
            float homeY = GroundHeight(home.x, home.z);
            Vector3 low = home, high = home;
            float lowest = float.MaxValue;
            for (int a = 0; a < 32; a++)
            {
                var d = Quaternion.Euler(0, a * 11.25f, 0) * Vector3.forward;
                for (float r = 400f; r <= 2400f; r += 100f)
                {
                    float h = GroundHeight(home.x + d.x * r, home.z + d.z * r);
                    if (h < lowest) { lowest = h; low = new Vector3(home.x + d.x * r, h, home.z + d.z * r); }
                }
            }
            var toLow = Vector3.ProjectOnPlane(low - home, Vector3.up).normalized;
            float tallest = float.MinValue;
            for (float r = -1200f; r <= 0f; r += 50f)
            {
                float h = GroundHeight(home.x + toLow.x * r, home.z + toLow.z * r);
                if (h > tallest) { tallest = h; high = new Vector3(home.x + toLow.x * r, h, home.z + toLow.z * r); }
            }
            var eye = high + Vector3.up * 60f;
            var focus = Vector3.Lerp(high, low, 0.75f);
            focus.y = Mathf.Max(GroundHeight(focus.x, focus.z), low.y);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye));
            for (var w = ShowHour(NightHour); w.MoveNext();) yield return null;
            for (var w = Settle(360); w.MoveNext();) yield return null;
            var s = DayNightSystem.Shown;
            lines.Add($"night hour {s.Hour:F2}, full moon: {(s.Moon ? "moon" : "sun")} light {s.Intensity:F3}, lit {s.Illumination:F2}, ambient sky {s.AmbientSky.B:F3}, sun height {s.SunHeight:F2}, moon height {s.MoonHeight:F2}");
            lines.Add($"eye {eye.x:F0},{eye.y:F0},{eye.z:F0} over valley floor {low.y:F0} m (home ground {homeY:F0} m), {Vector3.Distance(eye, focus):F0} m to focus");
            Shot(cam, null, "warmup");
            Shot(cam, dir, "night");
            for (var w = ShowHour(NightHour, 0f); w.MoveNext();) yield return null;
            for (var w = Settle(30); w.MoveNext();) yield return null;
            s = DayNightSystem.Shown;
            lines.Add($"night hour {s.Hour:F2}, new moon: {(s.Moon ? "moon" : "sun")} light {s.Intensity:F4}, lit {s.Illumination:F2}, ambient sky {s.AmbientSky.B:F4}, sky {s.Sky.R:F3},{s.Sky.G:F3},{s.Sky.B:F3}");
            Shot(cam, null, "warmup");
            Shot(cam, dir, "night-newmoon");
            var peakEye = PeakEye();
            for (var w = SkyView(cam, dir, lines, peakEye, NightHour, Stabby.World.SkyDef.FullMoon, "night-moon", true, 0f, 0.05f); w.MoveNext();) yield return null;
            for (var w = SkyView(cam, dir, lines, peakEye, NightHour, 0f, "night-newmoon-sky", true, 0f, 0.05f); w.MoveNext();) yield return null;
            for (var w = SkyView(cam, dir, lines, peakEye, DawnHour, Stabby.World.SkyDef.FullMoon, "dawn", false, 25f, -0.12f); w.MoveNext();) yield return null;
            for (var w = SkyView(cam, dir, lines, peakEye, PinnedMidday, Stabby.World.SkyDef.FullMoon, "noon", false, 90f, -0.05f); w.MoveNext();) yield return null;
            for (var w = SkyView(cam, dir, lines, peakEye, DuskHour, Stabby.World.SkyDef.FullMoon, "dusk", false, -25f, -0.12f); w.MoveNext();) yield return null;
            for (var w = ShowHour(PinnedMidday); w.MoveNext();) yield return null;
            GameStatus.Lines["~daynight"] = string.Join("\n", lines);
        }
        static Vector3 PeakEye()
        {
            var peakEye = home;
            float peak = float.MinValue;
            for (int a = 0; a < 32; a++)
            {
                var d = Quaternion.Euler(0, a * 11.25f, 0) * Vector3.forward;
                for (float r = 0f; r <= 1500f; r += 100f)
                {
                    float h = GroundHeight(home.x + d.x * r, home.z + d.z * r);
                    if (h > peak) { peak = h; peakEye = new Vector3(home.x + d.x * r, h + 60f, home.z + d.z * r); }
                }
            }
            return peakEye;
        }

        static System.Collections.IEnumerator SkyView(Camera cam, string dir, List<string> lines, Vector3 eye, float hour, float phase, string name, bool moon, float turn, float pitch)
        {
            for (var w = ShowHour(hour, phase); w.MoveNext();) yield return null;
            var s = DayNightSystem.Shown;
            var toward = Vector3.ProjectOnPlane(moon ? new Vector3(s.MoonX, s.MoonY, s.MoonZ) : new Vector3(s.SunX, s.SunY, s.SunZ), Vector3.up).normalized;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(Quaternion.AngleAxis(turn, Vector3.up) * toward + Vector3.down * pitch));
            for (var w = Settle(240); w.MoveNext();) yield return null;
            s = DayNightSystem.Shown;
            lines.Add($"{name} hour {s.Hour:F2} phase {s.Phase:F2}: {(s.Moon ? "moon" : "sun")} light {s.Intensity:F4}, sun height {s.SunHeight:F3}, moon height {s.MoonHeight:F3}, ambient sky {s.AmbientSky.R:F4},{s.AmbientSky.G:F4},{s.AmbientSky.B:F4}, horizon {s.Sky.R:F3},{s.Sky.G:F3},{s.Sky.B:F3}, zenith {s.Zenith.R:F3},{s.Zenith.G:F3},{s.Zenith.B:F3}, glow {s.Glow.R:F3},{s.Glow.G:F3},{s.Glow.B:F3}, moon glow {s.MoonGlow:F4}, stars {s.Stars:F4}, eye {eye.x:F0},{eye.y:F0},{eye.z:F0}");
            Shot(cam, null, "warmup");
            Shot(cam, dir, name);
        }
    }
}
