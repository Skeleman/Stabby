using System.Collections;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static IEnumerator HairlinesTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            for (var h = ShowHour(11f); h.MoveNext();) yield return null;
            var target = new Vector3(12915f, 0, 8685f);
            target.y = GroundHeight(target.x, target.z);
            var dn = new Vector3(-0.86f, 0, -0.5f).normalized;
            var side = new Vector3(-dn.z, 0, dn.x);
            cam.fieldOfView = 60f;
            var views = new (string, Vector3)[] { ("mid", dn * 90f + Vector3.up * 45f), ("low", dn * 40f + Vector3.up * 5f), ("side", side * 45f + Vector3.up * 4f) };
            string sweep = System.Environment.GetEnvironmentVariable("STABBY_HAIR_SWEEP") ?? "0";
            GameStatus.Lines["~hairlines"] = $"hairlines target {target.x:F0},{target.y:F0},{target.z:F0}";
            foreach (var (name, off) in views)
            {
                var eye = target + off;
                eye.y = Mathf.Max(eye.y, GroundHeight(eye.x, eye.z) + 1.7f);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target + Vector3.up * 2f - eye));
                for (var w = Settle(240); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                foreach (var t in sweep.Split(','))
                {
                    int k = int.Parse(t);
                    Shader.SetGlobalFloat("_StabbyHairDbg", k);
                    Shot(cam, null, "warmup");
                    Shot(cam, dir, $"hair-{name}-{k}");
                }
                Shader.SetGlobalFloat("_StabbyHairDbg", 0);
            }
        }
    }
}
