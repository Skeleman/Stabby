using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator PoseReplay(Camera cam, string dir, string path, float hour)
        {
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            for (var w = ShowHour(hour); w.MoveNext();) yield return null;
            bool warm = false;
            var home = SpawnEye();
            foreach (var line in File.ReadAllLines(path))
            {
                var p = line.Split(' ');
                if (p.Length != 8) continue;
                float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
                var at = new Vector3(F(1), F(2), F(3)) + (p[0].StartsWith("spawn-") ? home : Vector3.zero);
                cam.transform.SetPositionAndRotation(at, new Quaternion(F(4), F(5), F(6), F(7)));
                for (var w = Settle(180); w.MoveNext();) yield return null;
                if (!warm) { Shot(cam, null, "warmup"); warm = true; }
                Shot(cam, dir, p[0]);
            }
        }

        static Vector3 SpawnEye()
        {
            var server = ServerWorld();
            if (server == null) return Vector3.zero;
            using var pq = server.EntityManager.CreateEntityQuery(typeof(Player), typeof(Unity.Transforms.LocalTransform));
            using var gq = server.EntityManager.CreateEntityQuery(typeof(Ground));
            if (pq.CalculateEntityCount() < 1 || gq.CalculateEntityCount() != 1) return Vector3.zero;
            using var ps = pq.ToComponentDataArray<Unity.Transforms.LocalTransform>(Unity.Collections.Allocator.Temp);
            var at = ps[0].Position;
            return new Vector3(at.x, gq.GetSingleton<Ground>().HeightAt(at.x, at.z), at.z);
        }

        static string PoseLine(string name, Vector3 at, Quaternion q) => name + " " + string.Join(" ",
            new[] { at.x, at.y, at.z, q.x, q.y, q.z, q.w }.Select(v => v.ToString("R", CultureInfo.InvariantCulture)));
    }
}
