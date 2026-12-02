using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator SurfacesTour(Camera cam, string dir)
        {
            for (var c = CliffStripesTour(cam, dir, 9f, "surfaces-cliff-"); c.MoveNext();) yield return c.Current;
            for (var b = BoulderTour(cam, dir, true); b.MoveNext();) yield return b.Current;
            for (int k = 0; k < 2; k++)
            {
                string name = k == 0 ? "surfaces-beach-mid" : "surfaces-beach-close";
                if (!AimBeach(cam, 0, k == 0)) { GameStatus.Lines["~" + name] = "no " + name + " found"; continue; }
                for (var w = Settle(180); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, name);
            }
        }
    }
}
