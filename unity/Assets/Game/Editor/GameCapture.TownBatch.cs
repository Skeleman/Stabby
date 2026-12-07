using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator TownBatchTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ObjectField field = null;
            Ground ground = default;
            foreach (var w in Unity.Entities.World.All)
            {
                var f = w.Name == GameSettings.ViewClient ? w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field : null;
                var q = f == null ? default : w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (f == null || q.CalculateEntityCount() != 1) continue;
                field = f;
                ground = q.GetSingleton<Ground>();
                break;
            }
            if (field == null) { GameStatus.Lines["~townbatch"] = GameStatus.Failure = "townbatch: no object field"; yield break; }
            var plans = System.Threading.Tasks.Task.Run(() => field.TownPlans());
            while (!plans.IsCompleted) yield return null;
            if (plans.IsFaulted) { GameStatus.Lines["~townbatch"] = GameStatus.Failure = "townbatch: " + plans.Exception; yield break; }
            string tag = "townbatch-s" + (System.Environment.GetEnvironmentVariable("STABBY_SEED") ?? "x") + "-";
            float Far(float x, float z) => new Vector2(x - home.x, z - home.z).sqrMagnitude;
            cam.fieldOfView = 60f;
            for (var w = ShowHour(TownShotHour); w.MoveNext();) yield return null;
            GameStatus.Lines["~townbatch"] = $"townbatch: {plans.Result.Length} towns, GV {WorldConfig.GeneratorVersion}";

            if (ScarPad(ground, out var p, out int side, out int crowd))
            {
                var u = new Vector3(p.Bx - p.Ax, 0, p.Bz - p.Az);
                float half = 0.5f * u.magnitude;
                u /= Mathf.Max(half * 2f, 1e-3f);
                var perp = new Vector3(-u.z, 0, u.x);
                var n = side == 0 ? -perp : side == 1 ? perp : side == 2 ? -u : u;
                float extent = side < 2 ? p.W : half;
                var c = new Vector3(0.5f * (p.Ax + p.Bx), p.Ay, 0.5f * (p.Az + p.Bz));
                var face = c + n * extent + Vector3.up * 1f;
                var near = c - n * (extent * 0.3f + 6f);
                near.y = Mathf.Max(ground.HeightAt(near.x, near.z), p.Ay) + 2.2f;
                var mid = c - n * 70f;
                mid.y = Mathf.Max(ground.HeightAt(mid.x, mid.z), p.Ay) + 24f;
                GameStatus.Lines["~townbatch scar"] = $"scar: mask {(int)p.F & 255} side {side}, {crowd} cut pads within 60 m, at {c.x:F0},{c.y:F1},{c.z:F0} W {p.W:F1} half {half:F1}";
                for (var w = Pose(cam, near, face, dir, tag + "scar-near"); w.MoveNext();) yield return null;
                for (var w = Pose(cam, mid, face, dir, tag + "scar-mid"); w.MoveNext();) yield return null;
            }
            else GameStatus.Lines["~townbatch scar"] = "scar: no cut pad";

            TownPlan streetTown = null;
            int streetSeg = -1, streetHouses = 0;
            foreach (var plan in plans.Result.OrderBy(t => Far(t.X, t.Z)))
            {
                for (int k = 0; k + 3 < plan.Lanes.Length; k += 4)
                {
                    float ax = plan.Lanes[k], az = plan.Lanes[k + 1], bx = plan.Lanes[k + 2], bz = plan.Lanes[k + 3];
                    int count = plan.Members.Count(m => field.IsHouse(m.Def) && SegmentGap(m.X, m.Z, ax, az, bx, bz) < 14f);
                    if (count > streetHouses) { streetHouses = count; streetTown = plan; streetSeg = k; }
                }
                if (streetHouses >= 5) break;
            }
            if (streetTown != null)
            {
                var a = new Vector3(streetTown.Lanes[streetSeg], 0, streetTown.Lanes[streetSeg + 1]);
                var b = new Vector3(streetTown.Lanes[streetSeg + 2], 0, streetTown.Lanes[streetSeg + 3]);
                var d = (b - a).normalized;
                var eye = a - d * 4f;
                eye.y = ground.HeightAt(eye.x, eye.z) + 3.5f;
                var look = Vector3.Lerp(a, b, 0.6f);
                look.y = ground.HeightAt(look.x, look.z) + 2f;
                GameStatus.Lines["~townbatch street"] = $"street: {streetHouses} houses along lane {a.x:F0},{a.z:F0} -> {b.x:F0},{b.z:F0}, town tier {streetTown.Tier}";
                for (var w = Pose(cam, eye, look, dir, tag + "street"); w.MoveNext();) yield return null;
            }
            else GameStatus.Lines["~townbatch street"] = "street: no lane with houses";

            foreach (var (def, name, dist, up) in new[] { (field.TownQuay, "quay", 26f, 8f), (field.TownMill, "mill", 22f, 6f), (field.TownWindmill, "windmill", 30f, 6f), (field.TownGin, "gin", 24f, 10f) })
            {
                var works = plans.Result.SelectMany(t => t.Works).Where(o => def >= 0 && o.Def == def).OrderBy(o => Far(o.X, o.Z)).ToList();
                if (works.Count == 0) { GameStatus.Lines["~townbatch " + name] = name + ": none in this world"; continue; }
                var o = works[0];
                var at = new Vector3(o.X, o.Y + 1.5f, o.Z);
                var eye = ClearEye(ground, at, dist, at.y + up, out _);
                GameStatus.Lines["~townbatch " + name] = $"{name}: {works.Count} in world, at {o.X:F0},{o.Y:F1},{o.Z:F0}";
                for (var w = Pose(cam, eye, at, dir, tag + name); w.MoveNext();) yield return null;
            }

            var mine = plans.Result.Where(t => t.Resource == TownPlan.Mine).OrderBy(t => Far(t.X, t.Z)).FirstOrDefault();
            if (mine != null)
            {
                var at = new Vector3(0.5f * (mine.X + mine.MineX), 0, 0.5f * (mine.Z + mine.MineZ));
                at.y = ground.HeightAt(at.x, at.z) + 2f;
                var eye = ClearEye(ground, at, mine.Radius * 0.8f + 25f, at.y + 20f, out _);
                GameStatus.Lines["~townbatch mine"] = $"mine: town {mine.X:F0},{mine.Z:F0} tier {mine.Tier}, mine {mine.MineX:F0},{mine.MineZ:F0}";
                for (var w = Pose(cam, eye, at, dir, tag + "mine"); w.MoveNext();) yield return null;
            }
            else GameStatus.Lines["~townbatch mine"] = "mine: no mine town";

            var inns = plans.Result.SelectMany(t => t.Members).Where(m => field.Library.Objects[m.Def].Id == "inn").OrderBy(m => Far(m.X, m.Z)).ToList();
            if (inns.Count > 0)
            {
                var inn = inns[0];
                var at = new Vector3(inn.X, inn.Y + 3f, inn.Z);
                var roof = new Vector3(inn.X, inn.Y + 6f, inn.Z);
                GameStatus.Lines["~townbatch inn"] = $"inn: {inns.Count} in world, at {inn.X:F0},{inn.Y:F1},{inn.Z:F0}";
                for (var w = Pose(cam, ClearEye(ground, at, 32f, at.y + 10f, out _), at, dir, tag + "inn"); w.MoveNext();) yield return null;
                for (var w = Pose(cam, ClearEye(ground, roof, 9f, roof.y + 10f, out _), roof, dir, tag + "inn-roof"); w.MoveNext();) yield return null;
            }
            else GameStatus.Lines["~townbatch inn"] = "inn: none in this world";
        }

        static System.Collections.IEnumerator MillSailsTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ObjectField field = null;
            Ground ground = default;
            foreach (var w in Unity.Entities.World.All)
            {
                var f = w.Name == GameSettings.ViewClient ? w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field : null;
                var q = f == null ? default : w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (f == null || q.CalculateEntityCount() != 1) continue;
                field = f;
                ground = q.GetSingleton<Ground>();
                break;
            }
            if (field == null) { GameStatus.Lines["~millsails"] = GameStatus.Failure = "millsails: no object field"; yield break; }
            var plans = System.Threading.Tasks.Task.Run(() => field.TownPlans());
            while (!plans.IsCompleted) yield return null;
            if (plans.IsFaulted) { GameStatus.Lines["~millsails"] = GameStatus.Failure = "millsails: " + plans.Exception; yield break; }
            string tag = "millsails-s" + (System.Environment.GetEnvironmentVariable("STABBY_SEED") ?? "x") + "-";
            cam.fieldOfView = 60f;
            for (var w = ShowHour(TownShotHour); w.MoveNext();) yield return null;
            var mills = plans.Result.SelectMany(t => t.Works).Where(o => field.TownWindmill >= 0 && o.Def == field.TownWindmill).OrderBy(o => new Vector2(o.X - home.x, o.Z - home.z).sqrMagnitude).ToList();
            if (mills.Count == 0) { GameStatus.Lines["~millsails"] = GameStatus.Failure = "millsails: no windmill in this world"; yield break; }
            var m = mills[0];
            var fwd = new Quaternion(m.Qx, m.Qy, m.Qz, m.Qw) * Vector3.forward;
            var hub = new Vector3(m.X, m.Y + 0.75f * m.Size, m.Z) + fwd * (0.283f * m.Size);
            var near = hub + fwd * 20f;
            near.y = Mathf.Max(ground.HeightAt(near.x, near.z) + 1.7f, hub.y - 3f);
            GameStatus.Lines["~millsails"] = $"millsails: {mills.Count} in world, at {m.X:F0},{m.Y:F1},{m.Z:F0}";
            for (var w = Pose(cam, ClearEye(ground, new Vector3(m.X, m.Y + 1.5f, m.Z), 30f, m.Y + 7.5f, out _), new Vector3(m.X, m.Y + 1.5f, m.Z), dir, tag + "still"); w.MoveNext();) yield return null;
            cam.transform.SetPositionAndRotation(near, Quaternion.LookRotation(hub - near));
            for (var w = Settle(300); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            for (int k = 0; k < 4; k++)
            {
                Shader.SetGlobalVector(TimePinId, new Vector4(1, 100f + 1.25f * k, 0, 0));
                for (var w = Settle(4); w.MoveNext();) yield return null;
                Shot(cam, dir, tag + "angle" + k);
            }
            Shader.SetGlobalVector(TimePinId, Vector4.zero);
        }

        static System.Collections.IEnumerator PadWallTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            Ground ground = default;
            bool found = false;
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() != 1) continue;
                ground = q.GetSingleton<Ground>();
                found = true;
                break;
            }
            if (!found) { GameStatus.Lines["~padwalls"] = GameStatus.Failure = "padwalls: no ground"; yield break; }
            float best = WallPad(ground, out FeatureEdit p, out int walls);
            string tag = "padwalls-s" + (System.Environment.GetEnvironmentVariable("STABBY_SEED") ?? "x") + "-";
            cam.fieldOfView = 60f;
            for (var w = ShowHour(TownShotHour); w.MoveNext();) yield return null;
            if (best == float.MinValue) { GameStatus.Lines["~padwalls"] = GameStatus.Failure = $"padwalls: no pad with both cut and fill, {walls} filled pads"; yield break; }
            int fills = ((int)p.F >> 4) & 15, side = (fills & 1) != 0 ? 0 : (fills & 2) != 0 ? 1 : (fills & 4) != 0 ? 2 : 3;
            var u = new Vector3(p.Bx - p.Ax, 0, p.Bz - p.Az);
            float half = 0.5f * u.magnitude;
            u /= Mathf.Max(half * 2f, 1e-3f);
            var perp = new Vector3(-u.z, 0, u.x);
            var n = side == 0 ? -perp : side == 1 ? perp : side == 2 ? -u : u;
            var t = side < 2 ? u : perp;
            float extent = side < 2 ? p.W : half, across = side < 2 ? half : p.W;
            var c = new Vector3(0.5f * (p.Ax + p.Bx), p.Ay, 0.5f * (p.Az + p.Bz));
            var face = c + n * extent + Vector3.up * -0.3f;
            var eye = c + n * (extent + 6f) + t * 2.5f;
            eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z), p.Ay - 2f) + 1.8f;
            GameStatus.Lines["~padwalls"] = $"padwalls: {walls} filled pads, mask {(int)p.F & 255} wall side {side}, at {c.x:F0},{c.y:F1},{c.z:F0} W {p.W:F1} half {half:F1}, GV {WorldConfig.GeneratorVersion}";
            for (var w = Pose(cam, eye, face, dir, tag + "wall"); w.MoveNext();) yield return null;
            var side2 = c + t * (across + 10f) + n * 2f;
            side2.y = Mathf.Max(ground.HeightAt(side2.x, side2.z), p.Ay) + 3f;
            for (var w = Pose(cam, side2, c + Vector3.up * 0.5f, dir, tag + "profile"); w.MoveNext();) yield return null;
        }

        static float WallPad(Ground ground, out FeatureEdit p, out int walls)
        {
            ref var g = ref ground.Blob.Value;
            p = default;
            float best = float.MinValue;
            walls = 0;
            for (int k = 0; k < g.Edits.Length; k++)
            {
                var e = g.Edits[k];
                int mask = (int)e.F & 255;
                if (e.Shape != FeatureEdit.Pad || e.Kind != FeatureEdit.Carve || (mask >> 4) == 0) continue;
                walls++;
                if ((mask & 15) == 0) continue;
                float cx = 0.5f * (e.Ax + e.Bx), cz = 0.5f * (e.Az + e.Bz);
                float score = System.Math.Abs(e.Ay - ground.HeightAt(cx + e.W + 1f, cz)) + System.Math.Abs(e.Ay - ground.HeightAt(cx - e.W - 1f, cz)) - 1e-4f * new Vector2(cx - home.x, cz - home.z).magnitude;
                if (score > best) { best = score; p = e; }
            }
            return best;
        }

        static System.Collections.IEnumerator Pose(Camera cam, Vector3 eye, Vector3 at, string dir, string name)
        {
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
            for (var w = Settle(300); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            GameStatus.Lines["~" + name] = $"{name}: eye {eye.x:F0},{eye.y:F1},{eye.z:F0} at {at.x:F0},{at.y:F1},{at.z:F0}";
            Shot(cam, dir, name);
        }

        static float SegmentGap(float x, float z, float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
            float t = l2 > 1e-9f ? Mathf.Clamp01(((x - ax) * dx + (z - az) * dz) / l2) : 0f;
            float px = ax + t * dx - x, pz = az + t * dz - z;
            return Mathf.Sqrt(px * px + pz * pz);
        }

        static bool ScarPad(Ground ground, out FeatureEdit pad, out int side, out int crowd)
        {
            ref var g = ref ground.Blob.Value;
            pad = default;
            side = -1;
            crowd = 0;
            float bestScore = float.MinValue;
            for (int k = 0; k < g.Edits.Length; k++)
            {
                var e = g.Edits[k];
                int mask = (int)e.F & 15;
                if (e.Shape != FeatureEdit.Pad || mask == 0) continue;
                float cx = 0.5f * (e.Ax + e.Bx), cz = 0.5f * (e.Az + e.Bz);
                int around = 0;
                for (int j = 0; j < g.Edits.Length; j++)
                {
                    var o = g.Edits[j];
                    if (o.Shape != FeatureEdit.Pad || ((int)o.F & 15) == 0) continue;
                    float ox = 0.5f * (o.Ax + o.Bx) - cx, oz = 0.5f * (o.Az + o.Bz) - cz;
                    if (ox * ox + oz * oz < 60f * 60f) around++;
                }
                float score = around * 4f + ((mask & 1) + (mask >> 1 & 1) + (mask >> 2 & 1) + (mask >> 3)) - 1e-4f * Mathf.Sqrt(new Vector2(cx - home.x, cz - home.z).sqrMagnitude);
                if (score <= bestScore) continue;
                bestScore = score;
                pad = e;
                crowd = around;
                side = (mask & 1) != 0 ? 0 : (mask & 2) != 0 ? 1 : (mask & 4) != 0 ? 2 : 3;
            }
            return side >= 0;
        }
    }
}
