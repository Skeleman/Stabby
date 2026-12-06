using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator SandStepsTour(Camera cam, string dir)
        {
            var server = ServerWorld();
            if (server == null || ViewWorld() == null) { GameStatus.Lines["~sandsteps"] = GameStatus.Failure = "sandsteps: no worlds"; yield break; }
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            var eye = new Vector3(15032f, 20.9f, 12242f);
            var at = new Vector3(15013f, 0.8f, 12223f);
            PlaceServerPlayers(server, new Vector2(at.x, at.z));
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
            for (var w = Settle(240); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, "sandsteps-trail");
            GameStatus.Lines["~sandsteps"] = $"sandsteps: eye {eye.x:F0},{eye.y:F1},{eye.z:F0} at {at.x:F0},{at.y:F1},{at.z:F0}";
        }
    }
}
