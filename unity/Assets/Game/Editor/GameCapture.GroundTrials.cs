using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator GroundTrialsTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            var views = new List<(string name, float hour, Vector3 at, Quaternion look)>
            {
                ("a-roofs", 12.5f, Above(9560, 11300, 40), Quaternion.Euler(29, Bearing(9560, 11300, 9496, 11252), 0)),
                ("b-street", 12.5f, Above(9507.1f, 11262.8f, 1.7f), Quaternion.Euler(0, Bearing(9507.1f, 11262.8f, 9548, 11291), 0)),
                Cliff("c-cliff", 12.5f, 3461, 8904, Below(3461, 8904)),
                Cliff("d-cliff", 12.5f, 12548, 11627, new Vector2(12453, 11601)),
                Cliff("d-shade", 8f, 12548, 11627, new Vector2(12453, 11601)),
                ("e-road", 12.5f, Above(9575, 11305, 20), Quaternion.Euler(30, 60, 0)),
            };
            var lines = new List<string>();
            bool waits = ShaderUtil.allowAsyncCompilation;
            bool warm = false;
            try
            {
                ShaderUtil.allowAsyncCompilation = true;
                foreach (var v in views)
                {
                    for (var w = ShowHour(v.hour); w.MoveNext();) yield return null;
                    cam.transform.SetPositionAndRotation(v.at, v.look);
                    for (var w = Settle(180); w.MoveNext();) yield return null;
                    if (!warm)
                    {
                        foreach (var trial in new[] { null, "lamps", "border", "shade", null })
                        {
                            lines.Add(GroundTrials.Only(trial));
                            double since = EditorApplication.timeSinceStartup;
                            Shot(cam, null, "warmup");
                            yield return null;
                            while (ShaderUtil.anythingCompiling) yield return null;
                            lines.Add($"compiled in {EditorApplication.timeSinceStartup - since:F0} s");
                            Progress();
                        }
                        ShaderUtil.allowAsyncCompilation = false;
                        warm = true;
                        for (var w = Settle(30); w.MoveNext();) yield return null;
                    }
                    var sun = RenderSettings.sun;
                    lines.Add(PoseLine(v.name, v.at, v.look) + $" hour {v.hour} sun strength {(sun != null ? sun.shadowStrength : -1)} shadows {(sun != null ? sun.shadows.ToString() : "none")} from {(sun != null ? -sun.transform.forward : Vector3.zero)}");
                    int frame = Time.frameCount;
                    Shot(cam, dir, v.name + "-main");
                    Shot(cam, dir, v.name + "-again");
                    foreach (var trial in GroundTrials.Names)
                    {
                        GroundTrials.Only(trial);
                        Shot(cam, dir, v.name + "-" + trial);
                    }
                    GroundTrials.Only(null);
                    Shot(cam, dir, v.name + "-last");
                    lines.Add($"{v.name}: frames {frame} to {Time.frameCount}, render scale {GraphicsSwitches.RenderScale:F2}, quality {GameSettings.GraphicsLevel}");
                    GameStatus.Lines["~groundtrials"] = string.Join("\n", lines);
                }
            }
            finally
            {
                GroundTrials.Only(null);
                ShaderUtil.allowAsyncCompilation = waits;
            }
        }

        static Vector3 Above(float x, float z, float up) => new Vector3(x, GroundHeight(x, z) + up, z);

        static float Bearing(float x, float z, float tx, float tz) => Mathf.Atan2(tx - x, tz - z) * Mathf.Rad2Deg;

        static Vector2 Below(float x, float z)
        {
            var best = new Vector2(x, z - 98);
            float low = float.MaxValue;
            for (int k = 0; k < 16; k++)
            {
                float a = k * Mathf.PI / 8, sum = 0;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                for (int r = 14; r <= 98; r += 14) sum += GroundHeight(x + r * d.x, z + r * d.y);
                if (sum < low) { low = sum; best = new Vector2(x, z) + 98 * d; }
            }
            return best;
        }

        static (string, float, Vector3, Quaternion) Cliff(string name, float hour, float x, float z, Vector2 from)
        {
            var at = Above(from.x, from.y, 28);
            return (name, hour, at, Quaternion.LookRotation(Above(x, z, 0) - at));
        }
    }
}
