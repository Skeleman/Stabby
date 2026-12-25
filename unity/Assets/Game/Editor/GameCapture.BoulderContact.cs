using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const int ContactTries = 60;
        const float ContactShotHour = 12f, ContactClearM = 60f;
        static readonly float[] ContactOut = { 0.05f, 0.15f, 0.25f, 0.4f, 0.6f, 0.9f, 1.3f, 1.8f, 2.4f }, ContactUp = { 0.1f, 0.2f, 0.35f, 0.5f, 0.8f, 1.2f };
        static readonly string[] ContactKinds = { "grass", "rock", "fall", "slope" };

        static System.Collections.IEnumerator BoulderContactTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            Ground ground = default;
            ObjectField field = null;
            ClientMapSystem maps = null;
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                field = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field;
                maps = w.GetExistingSystemManaged<ClientMapSystem>();
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() == 1) ground = q.GetSingleton<Ground>();
            }
            var map = maps?.Map;
            if (field == null || map == null || !ground.Blob.IsCreated) { GameStatus.Lines["~contact edits"] = GameStatus.Failure = "boulder-contact: no world"; yield break; }
            var ci = CultureInfo.InvariantCulture;
            var edits = Boulders(ground);
            var info = new List<(List<FeatureEdit> set, float grade, string zone, bool fall)>();
            foreach (var set in edits)
            {
                var b = set[0];
                float mx = 0.5f * (b.Ax + b.Bx), mz = 0.5f * (b.Az + b.Bz);
                int cell = (int)(mz / map.Config.CellMeters) * map.Config.Size + (int)(mx / map.Config.CellMeters);
                float grade = Grade(ground, mx, mz, out _, out _);
                string zone = map.Zones[BiomeBorder.ZoneAt(map, cell)];
                info.Add((set, grade, zone, b.Bed != 0f));
            }
            GameStatus.Lines["~contact edits"] = $"boulder-contact: {edits.Count} boulder edits";
            cam.fieldOfView = 60f;
            for (var w = ShowHour(ContactShotHour); w.MoveNext();) yield return null;
            var sun = RenderSettings.sun != null ? RenderSettings.sun : Object.FindObjectsByType<Light>().First(l => l.type == LightType.Directional);
            var points = new StringBuilder("shot,kind,offset,x,y\n");
            foreach (string kind in ContactKinds)
            {
                bool Fits((List<FeatureEdit> set, float grade, string zone, bool fall) e) =>
                    kind == "fall" ? e.fall
                    : kind == "slope" ? !e.fall && e.grade > 0.35f
                    : kind == "rock" ? !e.fall && e.grade < 0.35f && (e.zone.Contains("scree") || e.zone.Contains("hamada") || e.zone.Contains("reg"))
                    : !e.fall && e.grade < 0.2f && (e.zone.Contains("meadow") || e.zone.StartsWith("steppe") || e.zone.StartsWith("savanna"));
                var from = new Vector2(home.x, home.z);
                List<FeatureEdit> pick = null;
                ObjectInstance stone = default;
                string zone = "";
                float best = float.MaxValue, slope = 0;
                foreach (var e in info.Where(Fits).OrderBy(e => (new Vector2(e.set[0].Ax, e.set[0].Az) - from).sqrMagnitude).Take(ContactTries))
                {
                    float x = 0.5f * (e.set[0].Ax + e.set[0].Bx), z = 0.5f * (e.set[0].Az + e.set[0].Bz), span = field.ChunkMeters;
                    foreach (var o in field.Chunk((int)(x / span), (int)(z / span)))
                    {
                        var def = field.Library.Objects[o.Def];
                        if (def.Parts[0].Shape != ObjectPart.Rock || def.Parts.Count > 1 || o.Size < 0.6f || o.Size > 3.6f || o.Y < 2f) continue;
                        float gap = new Vector2(o.X - x, o.Z - z).magnitude - 2.5f * e.set[0].R;
                        if (gap < 1f || gap + 2f * Mathf.Abs(o.Size - 1.2f) >= best) continue;
                        best = gap + 2f * Mathf.Abs(o.Size - 1.2f);
                        pick = e.set; stone = o; zone = e.zone; slope = e.grade;
                    }
                }
                if (pick == null) { GameStatus.Lines["~contact " + kind] = kind + ": no boulder with a stamped rock beside it"; continue; }
                var bm = pick[0];
                var mid = new Vector3(0.5f * (bm.Ax + bm.Bx), 0.5f * (bm.Ay + bm.By), 0.5f * (bm.Az + bm.Bz));
                var at = new Vector3(stone.X, stone.Y, stone.Z);
                var light = -sun.transform.forward;
                light.y = 0;
                light = light.normalized;
                GameStatus.Lines["~contact " + kind] = $"{kind}: boulder R {bm.R:F2} at {mid.x:F0},{mid.y:F0},{mid.z:F0} in {zone}, grade {slope:F2}; rock {field.Library.Objects[stone.Def].Id} size {stone.Size:F2} at {at.x:F0},{at.y:F0},{at.z:F0}";
                var join = new Vector3(at.x - mid.x, 0, at.z - mid.z);
                var wide = Vector3.Cross(Vector3.up, join).normalized;
                if (Vector3.Dot(wide, light) < 0) wide = -wide;
                float reach = Mathf.Max(3.2f * bm.R, 0.8f * join.magnitude + 1.5f);
                foreach (var (view, target, side, back, rise, onStone) in new[]
                {
                    ("wide", mid + 0.4f * join, wide, reach, 0.35f * reach, false),
                    ("boulder", mid + light * 1.2f * bm.R, light, 2.6f, 1.5f, false),
                    ("rock", at, light, 0.5f * stone.Size + 2.2f, 1.5f, true),
                })
                {
                    var aim = target;
                    aim.y = ground.HeightAt(aim.x, aim.z) + (view == "wide" ? 0.3f * bm.R : 0.1f);
                    var eye = aim + side * back;
                    eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z) + 1.5f, aim.y + rise);
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim - eye));
                    for (var w = Settle(180); w.MoveNext();) yield return null;
                    string name = kind + "-" + view;
                    var proj = Matrix4x4.Perspective(cam.fieldOfView, 16f / 9f, 0.05f, 1000f) * cam.worldToCameraMatrix;
                    void Mark(string what, float off, Vector3 p)
                    {
                        var c = proj * new Vector4(p.x, p.y, p.z, 1);
                        if (c.w <= 0.1f) return;
                        float px = (0.5f + 0.5f * c.x / c.w) * ShotLines * 16 / 9, py = (0.5f - 0.5f * c.y / c.w) * ShotLines;
                        if (px >= 0 && py >= 0 && px < ShotLines * 16 / 9 && py < ShotLines) points.AppendLine(string.Format(ci, "{0},{1},{2:F2},{3:F1},{4:F1}", name, what, off, px, py));
                    }
                    var columns = new List<ObjectColumn>();
                    field.ContactsOf(stone, columns);
                    var centre = onStone ? new Vector3(columns[0].X, 0, columns[0].Z) : mid;
                    float face = Mathf.Atan2(eye.z - centre.z, eye.x - centre.x);
                    for (int k = -12; k <= 12; k++)
                    {
                        float a = face + k * 0.08f, dx = Mathf.Cos(a), dz = Mathf.Sin(a);
                        Vector3 rim;
                        if (onStone) rim = centre + new Vector3(dx, 0, dz) * columns[0].R;
                        else if (!Outline(ground, pick, centre.x, centre.z, dx, dz, 0, out rim)) continue;
                        foreach (float d in ContactOut)
                        {
                            var p = rim + new Vector3(dx, 0, dz) * d;
                            p.y = ground.Surface(p.x, p.z);
                            Mark("ground", d, p);
                        }
                        if (onStone) continue;
                        foreach (float h in ContactUp)
                            if (Outline(ground, pick, centre.x, centre.z, dx, dz, h, out var q)) Mark("body", h, q);
                    }
                    Shot(cam, null, "warmup");
                    Shot(cam, dir, name + "-on");
                    var keep = Shader.GetGlobalVector("_StabbyContactUV");
                    Shader.SetGlobalVector("_StabbyContactUV", Vector4.zero);
                    Shot(cam, null, "warmup");
                    Shot(cam, dir, name + "-off");
                    Shader.SetGlobalVector("_StabbyContactUV", keep);
                }
            }
            File.WriteAllText(Path.Combine(dir, "points.csv"), points.ToString());
            for (var w = ContactCave(cam, dir, ground, maps, edits); w.MoveNext();) yield return null;
        }

        static System.Collections.IEnumerator ContactCave(Camera cam, string dir, Ground ground, ClientMapSystem maps, List<List<FeatureEdit>> edits)
        {
            CaveGraph graph = null;
            int at = -1;
            float best = float.MaxValue;
            foreach (var g in maps.Parts.Caves)
                for (int k = 0; k < g.Nodes.Count; k++)
                {
                    var c = g.Nodes[k];
                    if (!c.Entrance || !CaveBrooks.Open(maps.Map, c) || !g.Edges.Any(x => x.A == k || x.B == k)) continue;
                    if (edits.Any(e => new Vector2(e[0].Ax - c.X, e[0].Az - c.Z).magnitude < ContactClearM)) continue;
                    float d = new Vector2(c.X - home.x, c.Z - home.z).magnitude;
                    if (d < best) { best = d; graph = g; at = k; }
                }
            if (graph == null) { GameStatus.Lines["~contact cave"] = "cave: no open entrance clear of boulders"; yield break; }
            var edge = graph.Edges.First(x => x.A == at || x.B == at);
            var p = edge.Points;
            int inner = edge.A == at ? Mathf.Min(6, p.Length / 3 - 1) * 3 : Mathf.Max(0, p.Length / 3 - 7) * 3;
            var m = new Vector3(graph.Nodes[at].X, graph.Nodes[at].Y, graph.Nodes[at].Z);
            var din = new Vector3(p[inner] - m.x, 0, p[inner + 2] - m.z).normalized;
            var eye = m - din * 10f;
            eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z) + 1.7f, m.y + 1.5f);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(m + din * 3f - eye));
            for (var w = Settle(180); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, "contact-cave");
            Shot(cam, dir, "contact-cave-again");
            Shader.EnableKeyword(Stabby.Viewer.Editor.TerrainColour.Keyword);
            Shader.SetGlobalFloat("_StabbyTerrainDebug", 13);
            for (var w = Settle(30); w.MoveNext();) yield return null;
            Shot(cam, dir, "contact-cave-albedo");
            Shot(cam, dir, "contact-cave-albedo-again");
            Shader.SetGlobalFloat("_StabbyTerrainDebug", 0);
            Shader.DisableKeyword(Stabby.Viewer.Editor.TerrainColour.Keyword);
            GameStatus.Lines["~contact cave"] = $"cave: entrance {m.x:F0},{m.y:F0},{m.z:F0}, {best:F0} m from home";
        }

        static List<List<FeatureEdit>> Boulders(Ground ground)
        {
            ref var g = ref ground.Blob.Value;
            var sets = new List<List<FeatureEdit>>();
            for (int k = 0; k < g.Edits.Length; k++)
            {
                var e = g.Edits[k];
                if (e.Shape != FeatureEdit.Boulder || e.Kind != FeatureEdit.Add || e.S != 0f) continue;
                if (e.Ax != e.Bx || e.Az != e.Bz) sets.Add(new List<FeatureEdit> { e });
                else if (sets.Count > 0) sets[sets.Count - 1].Add(e);
            }
            return sets;
        }

        static bool Outline(Ground ground, List<FeatureEdit> set, float cx, float cz, float dx, float dz, float up, out Vector3 at)
        {
            float far = 0;
            foreach (var e in set) far = Mathf.Max(far, new Vector2(0.5f * (e.Ax + e.Bx) - cx, 0.5f * (e.Az + e.Bz) - cz).magnitude + new Vector2(e.Bx - e.Ax, e.Bz - e.Az).magnitude * 0.5f + 1.5f * e.R);
            for (float r = far; r > 0; r -= 0.03f)
            {
                float x = cx + dx * r, z = cz + dz * r, y = ground.Surface(x, z) + up;
                foreach (var e in set)
                    if (e.BoulderDistance(x, y, z) < e.R) { at = new Vector3(x, y, z); return true; }
            }
            at = default;
            return false;
        }
    }
}
