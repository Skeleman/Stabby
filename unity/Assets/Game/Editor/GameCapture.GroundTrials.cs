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
                ("l-street", 23f, Above(9516.4f, 11215.9f, 1.7f), Quaternion.Euler(0, -45, 0)),
                ("l2-market", 23f, Above(9484.3f, 11249.3f, 1.7f), Quaternion.Euler(4, Bearing(9484.3f, 11249.3f, 9476.3f, 11241.3f), 0)),
                ("a-roofs", 23f, Above(9560, 11300, 40), Quaternion.Euler(29, Bearing(9560, 11300, 9496, 11252), 0)),
                ("b-street", 23f, Above(9507.1f, 11262.8f, 1.7f), Quaternion.Euler(0, Bearing(9507.1f, 11262.8f, 9548, 11291), 0)),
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
                        foreach (var trial in new[] { null, "early", null })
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
                    GroundTrials.Only("early");
                    Shot(cam, dir, v.name + "-early");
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
