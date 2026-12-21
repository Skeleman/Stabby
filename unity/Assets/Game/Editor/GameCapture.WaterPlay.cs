using System.Collections.Generic;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float PlayHour = 15.5f;

        static System.Collections.IEnumerator WaterPlayTour(Camera cam, string dir)
        {
            ClientMapSystem sys = null;
            Ground ground = default;
            foreach (var w in Unity.Entities.World.All)
            {
                var s = w.GetExistingSystemManaged<ClientMapSystem>();
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (s?.Map == null || q.CalculateEntityCount() != 1) continue;
                sys = s;
                ground = q.GetSingleton<Ground>();
                break;
            }
            if (sys == null) { GameStatus.Lines["~waterplay"] = GameStatus.Failure = "waterplay: no map"; yield break; }
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            for (var h = ShowHour(PlayHour); h.MoveNext();) yield return null;
            var map = sys.Map;
            int n = map.Config.Size;
            float cm = map.Config.CellMeters;
            Vector2 Cell(int i) => new Vector2(i % n, i / n) * cm;
            float HomeD(int i) => (Cell(i) - new Vector2(home.x, home.z)).magnitude;

            RiverSegment river = null;
            int at = -1;
            float score = float.MinValue;
            foreach (var r in map.Water.Rivers)
                for (int k = 6; k < r.Cells.Count - 6; k += 3)
                {
                    if (LakeAt(map, r.Cells[k]) || map.Sea[r.Cells[k]]) continue;
                    float drop = map.Surface(r.Cells[k - 6]) - map.Surface(r.Cells[k + 6]);
                    if (drop <= 0.5f) continue;
                    float sc = Mathf.Log(1 + r.Discharge[k]) - HomeD(r.Cells[k]) * 0.0005f;
                    if (sc > score) { score = sc; river = r; at = k; }
                }
            if (river != null)
            {
                var a = new Vector2(river.X[at - 4], river.Y[at - 4]) * cm;
                var b = new Vector2(river.X[at + 4], river.Y[at + 4]) * cm;
                var along = new Vector3(b.x - a.x, 0, b.y - a.y).normalized;
                var side = new Vector3(-along.z, 0, along.x);
                var mid = new Vector3(river.X[at] * cm, river.Surface[at], river.Y[at] * cm);
                float half = 0.5f * river.Width[at];
                var eye = mid - along * 30f + side * 8f;
                eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z), mid.y) + 9f;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(mid + along * 15f - eye));
                GameStatus.Lines["~waterplay river"] = $"river {river.Id} at {mid.x:F0},{mid.y:F1},{mid.z:F0}, Q {river.Discharge[at]:F1}, width {river.Width[at]:F1}";
                for (var e = PlayPair(cam, dir, "waterplay-river"); e.MoveNext();) yield return null;
                var bank = mid + side * (half + 2.5f) - along * 6f;
                bank.y = Mathf.Max(ground.HeightAt(bank.x, bank.z), mid.y) + 1.7f;
                var aim = mid + side * half + along * 5f;
                aim.y = mid.y;
                cam.transform.SetPositionAndRotation(bank, Quaternion.LookRotation(aim - bank));
                for (var e = PlayPair(cam, dir, "waterplay-bank"); e.MoveNext();) yield return null;
                var stand = mid + side * (half + 0.5f) - along * 3f;
                stand.y = mid.y + 1.7f;
                var low = mid + along * 3f - side * (0.2f * half);
                low.y = mid.y;
                cam.transform.SetPositionAndRotation(stand, Quaternion.LookRotation(low - stand));
                for (var e = PlayPair(cam, dir, "waterplay-river-near"); e.MoveNext();) yield return null;
            }
            else GameStatus.Lines["~waterplay river"] = "no river";

            RiverSegment mouth = null;
            foreach (var r in map.Water.Rivers)
                if (r.End == RiverEnd.Sea && r.Cells.Count >= 8 && (mouth == null || r.Discharge[r.Cells.Count - 2] > mouth.Discharge[mouth.Cells.Count - 2])) mouth = r;
            if (mouth != null)
            {
                int m = mouth.Cells.Count;
                var end = new Vector3(mouth.X[m - 1] * cm, 0, mouth.Y[m - 1] * cm);
                var up = new Vector3(mouth.X[m - 6] * cm, 0, mouth.Y[m - 6] * cm);
                var along = (end - up).normalized;
                var side = new Vector3(along.z, 0, -along.x);
                var eye = end - along * 90f + side * 40f;
                eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z), 0) + 70f;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(end + along * 20f - eye));
                GameStatus.Lines["~waterplay mouth"] = $"river {mouth.Id} meets the sea at {end.x:F0},{end.z:F0}, Q {mouth.Discharge[m - 2]:F0}, width {mouth.Width[m - 2]:F1}";
                for (var e = PlayPair(cam, dir, "waterplay-mouth-above"); e.MoveNext();) yield return null;
                float half = 0.5f * mouth.Width[m - 2];
                var beach = end - along * 10f + side * (half + 14f);
                for (int k = 0; k < 12 && ground.HeightAt(beach.x, beach.z) < 0.3f; k++) beach += side * 4f - along * 2f;
                beach.y = Mathf.Max(ground.HeightAt(beach.x, beach.z), 0) + 1.8f;
                var aim = end + along * 15f;
                aim.y = 0;
                cam.transform.SetPositionAndRotation(beach, Quaternion.LookRotation(aim - beach));
                GameStatus.Lines["~waterplay mouth beach"] = $"beach eye {beach.x:F0},{beach.y:F1},{beach.z:F0}";
                for (var e = PlayPair(cam, dir, "waterplay-mouth-beach"); e.MoveNext();) yield return null;
            }
            else GameStatus.Lines["~waterplay mouth"] = "no mouth";

            if (AimBeach(cam, 0, false))
            {
                var p = cam.transform.position;
                var fwd = cam.transform.forward;
                fwd.y = 0;
                fwd.Normalize();
                for (var e = PlayPair(cam, dir, "waterplay-sea-near"); e.MoveNext();) yield return null;
                var wade = p;
                for (int k = 0; k < 60 && ground.HeightAt(wade.x, wade.z) > -2.5f; k++) wade += fwd * 2f;
                wade.y = 1.7f;
                cam.transform.SetPositionAndRotation(wade, Quaternion.LookRotation(fwd) * Quaternion.Euler(14f, 0, 0));
                for (var e = PlayPair(cam, dir, "waterplay-sea-stand"); e.MoveNext();) yield return null;
                var hi = p + Vector3.up * 30f;
                cam.transform.SetPositionAndRotation(hi, Quaternion.LookRotation(fwd) * Quaternion.Euler(6f, 0, 0));
                for (var e = PlayPair(cam, dir, "waterplay-sea-far"); e.MoveNext();) yield return null;
            }
            else GameStatus.Lines["~waterplay sea"] = "no beach";

            var f = default(FallCurtain);
            bool found = false;
            foreach (var l in NearField.Lines(map))
                for (int k = 1; k < l.X.Length; k++)
                    if (WaterGeometry.FallAt(l, k, out var c, out _) && c.Drop >= 3f && (!found || c.Discharge > f.Discharge)) { f = c; found = true; }
            if (found)
            {
                var fd = new Vector3(f.DirX, 0, f.DirZ);
                var lip = new Vector3(f.LipX, f.LipY, f.LipZ);
                if (ground.HeightAt(lip.x + fd.x * 8f, lip.z + fd.z * 8f) > ground.HeightAt(lip.x - fd.x * 8f, lip.z - fd.z * 8f)) fd = -fd;
                var fside = new Vector3(-fd.z, 0, fd.x);
                var foot = new Vector3(f.BaseX, f.BaseY, f.BaseZ);
                float h = f.Drop, wd = f.Width;
                var look = foot + Vector3.up * (0.35f * h);
                var eye = look;
                float worst = float.MaxValue;
                for (int c = 0; c < 4; c++)
                {
                    float sx = (c & 1) == 0 ? 1 : -1, far = 1 + 0.5f * (c >> 1);
                    var e = foot + fd * (1.5f * h + 0.6f * wd + 8f) * far + fside * (sx * (0.4f * wd + 3f)) + Vector3.up * (0.3f * h + 2f);
                    e.y = Mathf.Max(e.y, ground.HeightAt(e.x, e.z) + 1.8f);
                    float block = 0;
                    for (int k = 1; k < 10; k++)
                    {
                        var p = Vector3.Lerp(e, look, k / 10f);
                        block = Mathf.Max(block, ground.HeightAt(p.x, p.z) - p.y);
                    }
                    if (block < worst) { worst = block; eye = e; }
                }
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                GameStatus.Lines["~waterplay fall"] = $"fall at {lip.x:F0},{lip.y:F0},{lip.z:F0}, drop {h:F1} m, width {wd:F1} m, pool {f.PoolRadius:F1} m, discharge {f.Discharge:F1}, eye {eye.x:F0},{eye.y:F0},{eye.z:F0}, block {worst:F1}";
                for (var e = PlayPair(cam, dir, "waterplay-fall"); e.MoveNext();) yield return null;
                var close = foot + fd * (0.5f * h + 0.4f * wd + 3f) + fside * (0.3f * wd + 1.5f);
                close.y = Mathf.Max(foot.y + 1.2f, ground.HeightAt(close.x, close.z) + 1.5f);
                cam.transform.SetPositionAndRotation(close, Quaternion.LookRotation(foot + Vector3.up * 0.5f - close));
                for (var e = PlayPair(cam, dir, "waterplay-fall-foot"); e.MoveNext();) yield return null;
            }
            else GameStatus.Lines["~waterplay fall"] = "no fall";
        }

        static System.Collections.IEnumerator PlayPair(Camera cam, string dir, string name)
        {
            for (var s = Settle(240); s.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, name);
            for (var s = Settle(15); s.MoveNext();) yield return null;
            Shot(cam, dir, name + "-later");
        }
    }
}
