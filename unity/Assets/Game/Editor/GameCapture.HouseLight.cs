namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static readonly float[] HouseLightHours = { 8f, 12f, 17f, DuskHour };

        static System.Collections.IEnumerator HouseLightTour(UnityEngine.Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            foreach (float hour in HouseLightHours)
            {
                for (var s = ShowHour(hour); s.MoveNext();) yield return null;
                if (!AimInn(cam, 3)) { GameStatus.Lines["~houselight"] = GameStatus.Failure = "houselight: no inn placed"; yield break; }
                for (var s = Settle(180); s.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, $"houselight-inn-{hour:00}");
            }
            if (!AimInn(cam, 1)) yield break;
            for (var s = Settle(180); s.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, "houselight-inn-outside");
        }
    }
}
