using System.Collections.Generic;
using System.IO;
using Stabby.Viewer;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static readonly float[] FarShadeSunDeg = { 12f, 8f };

        static System.Collections.IEnumerator FarShadeTour(Camera cam, string dir)
        {
            var server = ServerWorld();
            var lines = new List<string>();
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            PrecipSystem.PinnedPrecip = 0f;
            PrecipSystem.PinnedCover = 0.2f;
            string tag = !ShadowViewSystem.FarShade ? "fs0" : ShadowViewSystem.FarReach ? "fr1" : "fr0";
            var stand = new Vector3(12670f, 0f, 11002f);
            float peak = float.MinValue;
            var centre = stand;
            for (float x = -3000f; x <= 3000f; x += 125f)
                for (float z = -3000f; z <= 3000f; z += 125f)
                {
                    float h = GroundHeight(centre.x + x, centre.z + z);
                    if (h > peak) { peak = h; stand = new Vector3(centre.x + x, 0, centre.z + z); }
                }
            if (server != null) PlaceServerPlayers(server, new Vector2(stand.x, stand.z));
            stand.y = peak + 250f;
            var sun = RenderSettings.sun;
            var hours = new float[FarShadeSunDeg.Length];
            for (int i = 0; i < hours.Length; i++)
            {
                float best = float.MaxValue;
                for (float h = 14f; h <= 19f; h += 0.05f)
                {
                    for (var w = ShowHour(h); w.MoveNext();) yield return null;
                    if (sun == null) sun = RenderSettings.sun;
                    float el = sun == null ? 0 : Mathf.Asin(Mathf.Clamp(-sun.transform.forward.y, -1, 1)) * Mathf.Rad2Deg;
                    float gap = Mathf.Abs(el - FarShadeSunDeg[i]);
                    if (gap < best) { best = gap; hours[i] = h; }
                    if (el < FarShadeSunDeg[i] - 1f) break;
                }
            }
            for (var w = ShowHour(hours[0]); w.MoveNext();) yield return null;
            var toSun = -sun.transform.forward;
            var sunFlat = new Vector3(toSun.x, 0, toSun.z).normalized;
            var d = Vector3.forward;
            float top = float.MinValue;
            for (int a = 0; a < 64; a++)
            {
                var td = Quaternion.Euler(0, a * 5.625f, 0) * Vector3.forward;
                if (Mathf.Abs(Vector3.Dot(td, sunFlat)) > 0.35f) continue;
                float rise = float.MinValue;
                for (float r = 50f; r <= 1000f; r += 25f) rise = Mathf.Max(rise, (GroundHeight(stand.x + td.x * r, stand.z + td.z * r) - stand.y) / r);
                if (rise > -0.02f) continue;
                float score = 0, prev = GroundHeight(stand.x + td.x * 950f, stand.z + td.z * 950f);
                for (float r = 1000f; r <= 5000f; r += 50f)
                {
                    float h = GroundHeight(stand.x + td.x * r, stand.z + td.z * r);
                    if (h > 2f && prev > 2f) score += Mathf.Abs(h - prev);
                    prev = h;
                }
                if (score > top) { top = score; d = td; }
            }
            var aim = stand + d * 2500f;
            float pitch = Mathf.Atan2(stand.y - GroundHeight(aim.x, aim.z), 2500f) * Mathf.Rad2Deg;
            cam.transform.SetPositionAndRotation(stand, Quaternion.LookRotation(d) * Quaternion.Euler(pitch, 0, 0));
            var asset = UniversalRenderPipeline.asset;
            lines.Add($"farshade {tag}: eye {stand.x:F0},{stand.y:F0},{stand.z:F0} along {d.x:F2},{d.z:F2} pitch {pitch:F1}, relief score {top:F0}, sun flat {sunFlat.x:F2},{sunFlat.z:F2}");
            for (int i = 0; i < hours.Length; i++)
            {
                for (var w = ShowHour(hours[i]); w.MoveNext();) yield return null;
                for (var w = Settle(360); w.MoveNext();) yield return null;
                for (int k = 0; k < 1800 && ObjectViewSystem.Pending > 0; k++) yield return null;
                for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 3f * FarShadeSystem.MinGapS;) yield return null;
                for (var w = Settle(120); w.MoveNext();) yield return null;
                float el = Mathf.Asin(-sun.transform.forward.y) * Mathf.Rad2Deg;
                string name = $"farshade-sun{FarShadeSunDeg[i]:F0}-{tag}";
                Shot(cam, null, "warmup");
                Shot(cam, dir, name, 1280, 720);
                var fl = new List<string>();
                foreach (var kv in GameStatus.Lines) if (kv.Key.EndsWith("~farshade") || kv.Key.EndsWith("~farreach")) fl.Add(kv.Value);
                lines.Add($"{name}: hour {hours[i]:F2}, sun elevation {el:F1}, shadow distance {asset.shadowDistance:F0} m, far range {ShadowViewSystem.FarRange:F0} m, reach range {ShadowViewSystem.ReachRange:F0} m, {string.Join("; ", fl)}");
            }
            PrecipSystem.PinnedPrecip = null;
            PrecipSystem.PinnedCover = null;
            GameStatus.Lines["~farshade-tour"] = string.Join("\n", lines);
        }
    }
}
