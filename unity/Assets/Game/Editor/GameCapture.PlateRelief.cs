using System.IO;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator PlateReliefTour(Camera cam, string dir)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../out/pr-poses-seed" + GameSettings.ActiveSeed + ".txt"));
            if (!File.Exists(path)) { GameStatus.Lines["~platerelief"] = GameStatus.Failure = "platerelief: no poses at " + path; yield break; }
            GameStatus.Lines["~platerelief"] = "platerelief: GV " + WorldConfig.GeneratorVersion + ", poses " + path;
            for (var w = PoseReplay(cam, dir, path, 15f); w.MoveNext();) yield return null;
        }
    }
}
