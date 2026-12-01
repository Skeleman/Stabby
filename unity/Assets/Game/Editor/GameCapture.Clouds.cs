using System.Collections.Generic;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static readonly int CloudsOffId = Shader.PropertyToID("_StabbyCloudsOff");

        static System.Collections.IEnumerator CloudsTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            var lines = new List<string>();
            PrecipSystem.PinnedPrecip = 0f;
            PrecipSystem.PinnedCover = 0.45f;
            var eye = PeakEye();
            for (var w = SkyView(cam, dir, lines, eye, PinnedMidday, Stabby.World.SkyDef.FullMoon, "clouds-noon", false, 90f, -0.05f); w.MoveNext();) yield return null;
            lines.Add(BenchClouds(cam, "noon"));
            for (var w = SkyView(cam, dir, lines, eye, DuskHour, Stabby.World.SkyDef.FullMoon, "clouds-dusk", false, -25f, -0.12f); w.MoveNext();) yield return null;
            lines.Add(BenchClouds(cam, "dusk"));
            cam.transform.rotation = Quaternion.LookRotation(Vector3.up * 0.6f + cam.transform.forward);
            for (var w = Settle(30); w.MoveNext();) yield return null;
            lines.Add(BenchClouds(cam, "dusk sky-filled"));
            cam.fieldOfView = 35f;
            for (var w = SkyView(cam, dir, lines, eye, PinnedMidday, Stabby.World.SkyDef.FullMoon, "clouds-close", false, 120f, -0.75f); w.MoveNext();) yield return null;
            cam.fieldOfView = 60f;
            PrecipSystem.PinnedCover = 0.25f;
            for (var w = SkyView(cam, dir, lines, eye, PinnedMidday, Stabby.World.SkyDef.FullMoon, "clouds-clear", false, 90f, -0.3f); w.MoveNext();) yield return null;
            lines.Add(BenchClouds(cam, "clear"));
            PrecipSystem.PinnedCover = 0.9f;
            for (var w = SkyView(cam, dir, lines, eye, PinnedMidday, Stabby.World.SkyDef.FullMoon, "clouds-overcast", false, 90f, -0.3f); w.MoveNext();) yield return null;
            lines.Add(BenchClouds(cam, "overcast"));
            for (var w = DeckView(cam, dir, lines, "clouds-deckfog"); w.MoveNext();) yield return null;
            lines.Add(BenchClouds(cam, "deckfog overcast"));
            lines.Add(BenchClouds(cam, "deckfog overcast", 3840, 2160));
            var deckEye = cam.transform.position;
            for (var w = CrossView(cam, dir, lines, deckEye, -30f, "clouds-cross-below"); w.MoveNext();) yield return null;
            for (var w = CrossView(cam, dir, lines, deckEye, 0f, "clouds-cross-mid"); w.MoveNext();) yield return null;
            for (var w = CrossView(cam, dir, lines, deckEye, 30f, "clouds-cross-above"); w.MoveNext();) yield return null;
            PrecipSystem.PinnedCover = 0.25f;
            for (var w = DeckView(cam, dir, lines, "clouds-deckfog-clear"); w.MoveNext();) yield return null;
            lines.Add(BenchClouds(cam, "deckfog clear"));
            for (var w = ShowHour(PinnedMidday); w.MoveNext();) yield return null;
            PrecipSystem.PinnedPrecip = null;
            PrecipSystem.PinnedCover = null;
            GameStatus.Lines["~clouds"] = string.Join("\n", lines);
        }

        static System.Collections.IEnumerator DeckView(Camera cam, string dir, List<string> lines, string name)
        {
            for (var w = ShowHour(PinnedMidday); w.MoveNext();) yield return null;
            float deck = Shader.GetGlobalVectorArray("_StabbySheetShape") is { Length: > 1 } shapes && shapes[1].x > 0 ? shapes[1].x : 1200f, top = float.MinValue;
            var peak = Vector3.zero;
            for (float x = 0; x <= 24000f; x += 300f)
                for (float z = 0; z <= 24000f; z += 300f)
                {
                    float h = GroundHeight(x, z);
                    if (h > top && h < 1e6f) { top = h; peak = new Vector3(x, h, z); }
                }
            var flank = peak;
            var away = Vector3.forward;
            float best = float.MaxValue;
            for (int a = 0; a < 16; a++)
            {
                var d = Quaternion.Euler(0, a * 22.5f, 0) * Vector3.forward;
                for (float r = 0f; r <= 3000f; r += 25f)
                {
                    float h = GroundHeight(peak.x + d.x * r, peak.z + d.z * r);
                    if (h >= deck) continue;
                    float low = GroundHeight(peak.x + d.x * (r + 1500f), peak.z + d.z * (r + 1500f));
                    if (low < best) { best = low; away = d; flank = new Vector3(peak.x + d.x * r, h, peak.z + d.z * r); }
                    break;
                }
            }
            var eye = flank + away * 1500f;
            eye.y = Mathf.Max(GroundHeight(eye.x, eye.z) + 40f, deck - 300f);
            deckFlank = new Vector3(flank.x, deck, flank.z);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(new Vector3(flank.x, deck + 60f, flank.z) - eye));
            for (var w = Settle(240); w.MoveNext();) yield return null;
            lines.Add($"{name}: peak {peak.x:F0},{peak.y:F0},{peak.z:F0}, flank {flank.x:F0},{flank.y:F0},{flank.z:F0}, eye {eye.x:F0},{eye.y:F0},{eye.z:F0}");
            Shot(cam, null, "warmup");
            Shot(cam, dir, name);
        }

        static Vector3 deckFlank;

        static System.Collections.IEnumerator CrossView(Camera cam, string dir, List<string> lines, Vector3 from, float offset, string name)
        {
            var away = new Vector3(from.x - deckFlank.x, 0, from.z - deckFlank.z).normalized;
            var eye = deckFlank + away * 400f;
            eye.y = deckFlank.y + offset;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(deckFlank - eye));
            for (var w = Settle(60); w.MoveNext();) yield return null;
            lines.Add($"{name}: eye {eye.x:F0},{eye.y:F0},{eye.z:F0}, ground {GroundHeight(eye.x, eye.z):F0}");
            Shot(cam, null, "warmup");
            Shot(cam, dir, name);
        }

        static string BenchClouds(Camera cam, string label, int w = 1920, int h = 1080)
        {
            var ms = new double[2];
            for (int k = 0; k < 6; k++)
            {
                Shader.SetGlobalFloat(CloudsOffId, (k & 1) == 0 ? 1 : 0);
                ms[k & 1] += BenchAt(cam, w, h) / 3;
            }
            Shader.SetGlobalFloat(CloudsOffId, 0);
            return $"bench {label} clouds {h}p (ms, off/on): {ms[0]:F2}/{ms[1]:F2}, cost {ms[1] - ms[0]:F2}";
        }
    }
}
