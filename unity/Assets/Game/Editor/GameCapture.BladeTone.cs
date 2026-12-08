using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator BladeToneTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            for (var w = ShowHour(PinnedMidday); w.MoveNext();) yield return null;
            var start = new Vector3(11522f, 0f, 11515f);
            float best = float.MaxValue;
            for (float x = -120f; x <= 120f; x += 8f)
                for (float z = -120f; z <= 120f; z += 8f)
                {
                    float cx = 11522f + x, cz = 11515f + z, h = GroundHeight(cx, cz), rise = 0f;
                    for (int a = 0; a < 8; a++) rise = Mathf.Max(rise, Mathf.Abs(GroundHeight(cx + 20f * Mathf.Cos(a * 0.785f), cz + 20f * Mathf.Sin(a * 0.785f)) - h));
                    if (rise < best) { best = rise; start = new Vector3(cx, 0f, cz); }
                }
            var fwd = Vector3.right;
            string tag = "bladetone-" + (string.IsNullOrEmpty(variantOnly) ? "after" : variantOnly) + "-";
            var near = start;
            near.y = GroundHeight(near.x, near.z) + 1.7f;
            var nearAt = near + fwd * 6f;
            nearAt.y = GroundHeight(nearAt.x, nearAt.z);
            for (var w = Pose(cam, near, nearAt, dir, tag + "near"); w.MoveNext();) yield return null;
            var edge = start;
            edge.y = GroundHeight(edge.x, edge.z) + 4.5f;
            var edgeAt = edge + fwd * 40f;
            edgeAt.y = GroundHeight(edgeAt.x, edgeAt.z);
            for (var w = Pose(cam, edge, edgeAt, dir, tag + "edge"); w.MoveNext();) yield return null;
        }
    }
}
