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
                ("a-roofs", 14f, Above(9560, 11300, 40), Quaternion.Euler(29, Bearing(9560, 11300, 9496, 11252), 0)),
                ("b-street", 14f, Above(9507.1f, 11262.8f, 1.7f), Quaternion.Euler(12, Bearing(9507.1f, 11262.8f, 9548, 11291), 0)),
                ("b-paving", 14f, Above(9507.1f, 11262.8f, 1.7f), Quaternion.Euler(48, Bearing(9507.1f, 11262.8f, 9548, 11291), 0)),
                ("c-cliff", 14f, Above(3461, 8904, 28), Quaternion.Euler(12, 60, 0)),
                ("d-cliff", 14f, Above(12453, 11601, 12), Quaternion.Euler(4, Bearing(12453, 11601, 12548, 11627), 0)),
                ("e-road", 14f, Above(9575, 11305, 20), Quaternion.Euler(30, 60, 0)),
                ("f-meadow", 14f, Above(16845, 14040, 1.7f), Quaternion.Euler(8, 90, 0)),
                ("g-mountain", 14f, Above(15167, 14319, 1.7f), Quaternion.Euler(-4, 308, 0)),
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
                        foreach (var trial in new[] { null, "share", "paving", null })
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
    }
}
