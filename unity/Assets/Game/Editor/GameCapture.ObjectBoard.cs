using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Stabby.Viewer;
using Stabby.World;
using Unity.Mathematics;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float BoardUpM = 30f, BoardEdgeM = 24f, BoardLapM = 0.3f, BoardSkirtM = 4f, BoardCoverMin = 0.9f;
        static readonly float[] boardSeeds = { 0.12f, 0.35f, 0.5f, 0.7f, 0.9f };
        static readonly MethodInfo boardColor = typeof(ObjectViewSystem).GetMethod("ColorBase", BindingFlags.NonPublic | BindingFlags.Static);
        static GameObject boardRoot;
        static Vector3 boardAt;

        static bool Boarded(string s) => s == "board" || s.StartsWith("object-") || s.StartsWith("surface-");

        static bool BoardAsked(string name) => !string.IsNullOrEmpty(LayersSet) && System.Array.Exists(LayersSet.Split(','), s => name == "" ? Boarded(s) : s == "board" || s == name);

        static Vector4 BoardColor(ObjectPart part) => (float4)boardColor.Invoke(null, new object[] { part });

        static System.Collections.IEnumerator BoardSpots(Ground ground, GeneratedWorld map, MaterialLibrary lib, List<LayerSpot> spots)
        {
            ObjectField field = null;
            foreach (var w in Unity.Entities.World.All)
                if (w.Name == GameSettings.ViewClient) field = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field ?? field;
            if (field == null) { GameStatus.Lines["~layers"] = GameStatus.Failure = "layers: no object field for the board"; yield break; }
            boardRoot = new GameObject("object-board");
            boardAt = new Vector3(BoardEdgeM, Mathf.Max(ground.HeightAt(BoardEdgeM, BoardEdgeM), WaterQuery.SeaLevel) + BoardUpM, BoardEdgeM);
            BoardPanels(ground, field, lib, spots);
            BoardPieces(ground, map, field, spots);
            var job = System.Threading.Tasks.Task.Run(() => (field.Roads(), field.TownPlans()));
            while (!job.IsCompleted) yield return null;
            if (job.IsFaulted) { GameStatus.Lines["~layers"] = GameStatus.Failure = "layers: " + job.Exception; yield break; }
            BoardGround(ground, field, job.Result.Item1, job.Result.Item2, spots);
        }

        static void BoardPanels(Ground ground, ObjectField field, MaterialLibrary lib, List<LayerSpot> spots)
        {
            void Panel(string id, string shader, float metres, Vector3 up, Quaternion turn, System.Func<Vector2, float, Vector4> tone, string from, params (string name, Vector4 v)[] props)
            {
                bool asked = BoardAsked("object-" + id);
                float side = metres + BoardLapM;
                for (int i = 0; i < boardSeeds.Length; i++, boardAt.x += side + 1f)
                {
                    if (!asked) continue;
                    float seed = boardSeeds[i];
                    var place = i * new Vector2(3.7f, 2.3f);
                    BoardPart(BoardQuad(side, up, p => tone(p, seed), place), shader, boardAt - turn * (place.x * Vector3.right + place.y * up), turn, Vector3.one, boardAt.y - 0.5f * side - BoardSkirtM, 1, props);
                    spots.Add(new LayerSpot { Name = "object-" + id + (i > 0 ? "." + i : ""), Target = boardAt, Normal = Vector3.back, Metres = metres, Slab = 0.1f, Bark = shader == "Stabby/Foliage", From = from });
                }
            }
            foreach (var (id, slot, metres) in new[] { ("hewn-timber", Structures.Timber, 0.5f), ("burnt-wood", Structures.Charred, 1f), ("lime-plaster", Structures.Plaster, 1f), ("sun-mud", Structures.Adobe, 1f), ("wrought-iron", Structures.Iron, 0.3f), ("undyed-cloth", Structures.Cloth, 0.2f), ("agate-rust", Structures.Petrified, 0.2f) })
                Panel(id, "Stabby/Object", metres, Vector3.up, Quaternion.identity, (p, seed) => new Vector4(2 * slot + 1, 0, 0, slot == Structures.Cloth ? -0.9f : -seed), slot == Structures.Petrified ? "flat panel, side face of petrified wood; one patch holds one or two of its colour fields, so its colour is luck" : "flat panel", ("_BaseColor", new Vector4(1, 1, 1, -512)));
            var ice = lib.Find("ice");
            Panel("ice", "Stabby/Object", 1f, Vector3.up, Quaternion.identity, (p, _) => Vector4.zero, "flat panel", ("_BaseColor", BoardColor(new ObjectPart { Color = ice.Color, Translucency = ice.Translucency })));
            foreach (var (id, shape) in new[] { ("oak-bark", ObjectPart.Broadleaf), ("beech-bark", ObjectPart.Broadleaf), ("spruce-bark", ObjectPart.Conifer) })
                Panel(id, "Stabby/Foliage", 1f, Vector3.up, Quaternion.identity, (p, _) => new Vector4(p.x, p.y, 1f, shape == ObjectPart.Conifer ? 0.25f : 0), "flat panel, without the crown shade", ("_BaseColor", BoardColor(new ObjectPart { Color = lib.Find(id).Color, Shape = shape })), ("_Leaf", Vector4.zero), ("_Imp", Vector4.zero));
            Panel("rufous-fur", "Stabby/Creature", 0.3f, Vector3.forward, Quaternion.LookRotation(Vector3.up, Vector3.back), (p, _) => Vector4.zero, "flat panel, plain body fur", ("_FurBase", BoardColor(new ObjectPart { Color = lib.Find("rufous-fur").Color, Shape = ObjectPart.Log })));
            if (!BoardAsked("object-mossy-stone")) return;
            var wet = BoardNearest(field, o => field.Library.Objects[o.Def].Id == "wet-stone");
            if (wet == null) return;
            var at = new Vector3(wet.Value.X, 0, wet.Value.Z);
            at.y = BoardTop(ground, at.x, at.z) + 1.5f;
            BoardPart(BoardQuad(1f + BoardLapM, Vector3.forward, p => Vector4.zero), "Stabby/Object", at, Quaternion.identity, Vector3.one, at.y - 1.5f, 1, ("_BaseColor", BoardColor(new ObjectPart { Color = lib.Find("mossy-stone").Color, Own = true })));
            spots.Add(new LayerSpot { Name = "object-mossy-stone", Target = at, Normal = Vector3.up, Metres = 1f, Slab = 0.1f, From = "flat panel facing up, over a real wet stone" });
        }

        static void BoardPieces(Ground ground, GeneratedWorld map, ObjectField field, List<LayerSpot> spots)
        {
            void Masonry(string id, int style)
            {
                if (!BoardAsked("object-" + id)) return;
                int def = field.Library.Objects.FindIndex(o => o.Id == "pad-work");
                var real = BoardNearest(field, o => o.Def == def && o.Variant / Structures.PadPieces == style && !Structures.PadCoped(o.Variant));
                if (real == null) return;
                var (o, part) = (real.Value, field.Library.Objects[def].Parts[0]);
                var turn = new Quaternion(o.Qx, o.Qy, o.Qz, o.Qw);
                float wide = Structures.PadWide(0) * o.Size;
                int cols = Mathf.CeilToInt(3f / wide), rows = Mathf.CeilToInt(3f / o.Size);
                var mid = new Vector3(o.X, 0, o.Z) + turn * Vector3.forward * 1.5f;
                for (int k = -2; k <= 2; k++) mid.y = Mathf.Max(mid.y, BoardTop(ground, mid.x + k * 0.75f * (turn * Vector3.right).x, mid.z + k * 0.75f * (turn * Vector3.right).z));
                float foot = mid.y + 0.3f;
                mid.y = foot + 0.5f * rows * o.Size;
                for (int k = 0; k < cols * rows; k++)
                {
                    int variant = Structures.PadPiece(style, false, (k % cols + k / cols) % 2);
                    var at = mid + turn * new Vector3((k % cols - 0.5f * (cols - 1)) * wide, (0.5f * rows - k / cols) * o.Size, 0);
                    BoardPart(DungeonMesh(ObjectMeshes.Build(part, ObjectMeshes.Key("pad-work", 0, variant), 0)), "Stabby/Object", at, turn, o.Size * Vector3.one, foot - 1.5f, o.Size, ("_BaseColor", BoardColor(part)));
                }
                float cm = map.Config.CellMeters;
                var rock = RockMass.Of(map).RockAt((int)(o.Z / cm) * map.Config.Size + (int)(o.X / cm), mid.y);
                spots.Add(new LayerSpot { Name = "object-" + id, Target = mid, Normal = turn * Vector3.forward, Metres = 2f, Slab = 0.25f, From = $"real {Structures.StyleIds[style]} pad wall pieces of {o.Size:F1} m, next to a real wall, in {rock}" });
            }
            void Piece(string id, string from, int variant, int slot, System.Predicate<Vector3> facing, float slab, string say)
            {
                var def = field.Library.Objects.Find(d => d.Id == from);
                var part = def.Parts[0];
                float size = 0.5f * (def.Placement.SizeMinM + def.Placement.SizeMaxM);
                boardAt.x += size;
                var at = boardAt + new Vector3(part.OffsetX, part.OffsetY, part.OffsetZ) * size;
                boardAt.x += size;
                if (!BoardAsked("object-" + id)) return;
                var scale = new Vector3(part.ScaleX, part.ScaleY, part.ScaleZ) * size;
                var go = BoardPart(DungeonMesh(ObjectMeshes.Build(part, ObjectMeshes.Key(def.Id, 0, variant), 0)), "Stabby/Object", at, Quaternion.identity, scale, boardAt.y, size, ("_BaseColor", BoardColor(part)));
                var (cover, open) = BoardPatch(go, slot, facing, out var target, out var normal);
                Debug.Log($"board: {id} covers {cover:F2} of its patch on {from} {variant}, open {open:F2}, facing {normal}");
                if (cover >= BoardCoverMin) spots.Add(new LayerSpot { Name = "object-" + id, Target = target, Normal = normal, Metres = 1f, Slab = slab, From = $"{say}, {100 * cover:F0}% of the patch, {100 * (1 - open):F0}% joint shade" });
            }
            Masonry("dressed-masonry", 0);
            Masonry("rough-masonry", 1);
            Piece("straw-thatch", "house", Structures.HouseVariant(0, 0), Structures.Thatch, n => n.y > 0.3f && n.y < 0.95f, 1f, "sloped side of a real house roof");
            Piece("sawn-plank", "house", Structures.HouseVariant(3, 0), Structures.Plank, n => Mathf.Abs(n.y) < 0.3f, 0.2f, "wall panel of a real stilt house");
        }

        static void BoardGround(Ground ground, ObjectField field, RoadSegment[] roads, TownPlan[] plans, List<LayerSpot> spots)
        {
            var near = new List<ObjectInstance>();
            bool Clear(float x, float z, float metres)
            {
                int cx = (int)(x / field.ChunkMeters), cz = (int)(z / field.ChunkMeters), last = field.ChunksAcross - 1;
                for (int k = 0; k < 9; k++)
                {
                    field.PlaceInto(Mathf.Clamp(cx + k % 3 - 1, 0, last), Mathf.Clamp(cz + k / 3 - 1, 0, last), near);
                    if (near.Exists(o => new Vector2(o.X - x, o.Z - z).magnitude < 0.75f * metres + 0.3f * o.Size)) return false;
                }
                return true;
            }
            LayerSpot Spot(string name, float metres, float x, float z, string from)
            {
                var up = new Vector3(BoardTop(ground, x - 0.5f, z) - BoardTop(ground, x + 0.5f, z), 1, BoardTop(ground, x, z - 0.5f) - BoardTop(ground, x, z + 0.5f));
                return new LayerSpot { Name = "surface-" + name, Target = new Vector3(x, BoardTop(ground, x, z), z), Normal = up.normalized, Metres = metres, Slab = 0.3f, From = from };
            }
            LayerSpot Road(string name, string from, System.Predicate<RoadSegment> pick)
            {
                if (!BoardAsked("surface-" + name)) return null;
                var found = new List<(float score, float x, float z, float half)>();
                foreach (var s in roads)
                    for (float t = 0.25f; pick(s) && t < 1; t += 0.25f)
                    {
                        float x = Mathf.Lerp(s.X0, s.X1, t), z = Mathf.Lerp(s.Z0, s.Z1, t);
                        float slope = new Vector2(BoardTop(ground, x + 1, z) - BoardTop(ground, x - 1, z), BoardTop(ground, x, z + 1) - BoardTop(ground, x, z - 1)).magnitude;
                        found.Add((1000 * slope + 0.1f * new Vector2(x - home.x, z - home.z).magnitude - 100 * Mathf.Min(s.HalfWidth, 2.5f), x, z, s.HalfWidth));
                    }
                found.Sort((a, b) => a.score.CompareTo(b.score));
                foreach (var f in found)
                    if (Clear(f.x, f.z, 2f))
                    {
                        var spot = Spot(name, 2f, f.x, f.z, $"{from}, {2 * f.half:F1} m wide");
                        spots.Add(spot);
                        return spot;
                    }
                return null;
            }
            System.Predicate<RoadSegment> street = s => s.Kind == RoadSegment.Lane && !ObjectField.IsSquare(s) && s.Steps == 0 && s.HalfWidth >= 1.2f;
            Road("town-lane", "real town street", street);
            Road("cart-road", "real country road", s => s.Kind == RoadSegment.Dirt && !ObjectField.IsTrail(s) && System.Array.TrueForAll(plans, p => new Vector2(s.X0 - p.X, s.Z0 - p.Z).magnitude > p.Radius + 150f));
            var flagged = Road("flagged-square", "real town street with its surface swapped for flagged-square, which no street uses yet", street);
            if (flagged != null)
            {
                string[] names = { "_StabbyRoadA", "_StabbyRoadB", "_StabbyRoadC", "_StabbyRoadD" };
                var was = System.Array.ConvertAll(names, Shader.GetGlobalVectorArray);
                var def = field.Library.Roads.Surfaces.Find(s => s.Id == "flagged-square");
                Vector4 Tint(uint c, float w) { var l = TerrainLook.ToLinear(TerrainLook.Unpack(c)); return new Vector4(l.x, l.y, l.z, w); }
                var flags = new[] { Tint(def.GroundColor, def.Wear), Tint(def.RutColor, def.Ruts), Tint(def.StoneColor, def.Strength), new Vector4(Mathf.Max(def.PatternIndex, 0), def.RutSpacingM * 0.5f, def.Centre, def.Fray) };
                int lane = System.Array.IndexOf(RoadDef.ClassNames, "lane");
                flagged.Before = () => { for (int k = 0; k < names.Length; k++) { var v = (Vector4[])was[k].Clone(); v[lane] = flags[k]; Shader.SetGlobalVectorArray(names[k], v); } };
                flagged.After = () => { for (int k = 0; k < names.Length; k++) Shader.SetGlobalVectorArray(names[k], was[k]); };
            }
            if (!BoardAsked("surface-sinter-crust")) return;
            var vents = new List<ObjectInstance>(field.Discoveries()).FindAll(o => field.IsVent(o) && field.VentKind(o) == ObjectField.Geyser);
            var crusts = System.Array.FindAll(field.SpringEdits(), f => f.Crusts);
            if (vents.Count == 0 || crusts.Length == 0) return;
            vents.Sort((a, b) => new Vector2(a.X - home.x, a.Z - home.z).sqrMagnitude.CompareTo(new Vector2(b.X - home.x, b.Z - home.z).sqrMagnitude));
            var pools = new List<float>();
            field.SpringPoolsAt(vents[0], pools);
            LayerSpot crust = null;
            for (int k = 0; k < 256; k++)
            {
                float turn = k * Mathf.PI / 8, reach = pools[2] + 1.5f + 0.5f * (k / 16), x = pools[0] + reach * Mathf.Cos(turn), z = pools[1] + reach * Mathf.Sin(turn), cover = 1;
                for (int c = 0; c < 4; c++) cover = Mathf.Min(cover, crusts.Max(f => f.Crust(x + c % 2 - 0.5f, z + c / 2 - 0.5f)));
                var s = Spot("sinter-crust", 1f, x, z, $"real geyser crust, {reach:F1} m from the vent, {100 * cover:F0}% cover, between eruptions");
                if (cover >= BoardCoverMin && (crust == null || s.Normal.y > crust.Normal.y)) crust = s;
            }
            Debug.Log($"board: sinter-crust {(crust == null ? "has no covered spot" : crust.From)}, vent {pools[2]:F1} m, pools to {pools[3]:F1} m, {crusts.Length} crusts");
            if (crust == null) return;
            Structures.GeyserCycle(field.VentSeed(vents[0]), out float interval, out float duration, out float offset);
            crust.Before = () => TerrainViewSystem.ClockOverride = offset + duration + 0.5f * (interval - duration);
            crust.After = () => TerrainViewSystem.ClockOverride = null;
            spots.Add(crust);
        }

        static float BoardTop(Ground ground, float x, float z)
        {
            float h = ground.HeightAt(x, z), y = Walk.Surface(ground, ground.Cell(x, z), Features.LatticeStepM, x, z, h + 4f, h - 4f);
            return float.IsFinite(y) ? y : h;
        }

        static ObjectInstance? BoardNearest(ObjectField field, System.Predicate<ObjectInstance> pick)
        {
            var list = new List<ObjectInstance>();
            ObjectInstance? best = null;
            float chunk = field.ChunkMeters, near = float.MaxValue;
            int hx = (int)(home.x / chunk), hz = (int)(home.z / chunk), across = field.ChunksAcross;
            for (int r = 0; r < across && (r - 1) * chunk < near; r++)
                for (int cz = hz - r; cz <= hz + r; cz++)
                    for (int cx = hx - r; cx <= hx + r; cx += r == 0 || cz == hz - r || cz == hz + r ? 1 : 2 * r)
                    {
                        if (cx < 0 || cz < 0 || cx >= across || cz >= across) continue;
                        field.PlaceInto(cx, cz, list);
                        foreach (var o in list)
                        {
                            float d = new Vector2(o.X - home.x, o.Z - home.z).magnitude;
                            if (d >= near || !pick(o)) continue;
                            near = d;
                            best = o;
                        }
                    }
            return best;
        }

        static Mesh BoardQuad(float side, Vector3 up, System.Func<Vector2, Vector4> tone, Vector2 place = default)
        {
            var at = new List<Vector3>();
            var tones = new List<Vector4>();
            foreach (var c in new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) })
            {
                var p = place + 0.5f * side * c;
                at.Add(p.x * Vector3.right + p.y * up);
                tones.Add(tone(p));
            }
            var n = Vector3.Cross(up, Vector3.right);
            var mesh = new Mesh();
            mesh.SetVertices(at);
            mesh.SetNormals(new[] { n, n, n, n });
            mesh.SetUVs(0, tones);
            mesh.SetUVs(1, new Vector4[4]);
            mesh.SetUVs(2, new Vector4[4]);
            mesh.SetIndices(new[] { 0, 1, 2, 0, 2, 3 }, MeshTopology.Triangles, 0);
            return mesh;
        }

        static GameObject BoardPart(Mesh mesh, string shader, Vector3 at, Quaternion turn, Vector3 scale, float foot, float size, params (string name, Vector4 v)[] props)
        {
            var go = new GameObject("board-part");
            go.transform.SetParent(boardRoot.transform, false);
            go.transform.SetPositionAndRotation(at, turn);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = new Material(Shader.Find(shader));
            var block = new MaterialPropertyBlock();
            block.SetVector("_Fade", new Vector4(1, 1, foot, size));
            foreach (var (name, v) in props) block.SetVector(name, v);
            r.SetPropertyBlock(block);
            return go;
        }

        static (float cover, float open) BoardPatch(GameObject part, int slot, System.Predicate<Vector3> facing, out Vector3 target, out Vector3 normal)
        {
            const int Across = 20;
            var mesh = part.GetComponent<MeshFilter>().sharedMesh;
            var body = part.AddComponent<MeshCollider>();
            body.sharedMesh = mesh;
            var at = System.Array.ConvertAll(mesh.vertices, v => Vector3.Scale(v, part.transform.localScale));
            var tris = mesh.GetIndices(0);
            var tones = new List<Vector4>();
            mesh.GetUVs(0, tones);
            bool Is(int t) => (int)(0.5f * tones[tris[3 * t]].x) == slot;
            target = normal = default;
            var faces = new Dictionary<Vector3Int, Vector3>();
            for (int t = 0; t < tris.Length / 3; t++)
            {
                var face = Vector3.Cross(at[tris[3 * t + 1]] - at[tris[3 * t]], at[tris[3 * t + 2]] - at[tris[3 * t]]);
                if (!Is(t) || !facing(face.normalized)) continue;
                var key = Vector3Int.RoundToInt(6 * face.normalized);
                faces.TryGetValue(key, out var sum);
                faces[key] = sum += face;
                if (sum.sqrMagnitude > normal.sqrMagnitude) normal = sum;
            }
            if (faces.Count == 0) return default;
            normal.Normalize();
            Vector3 n = normal, right = Vector3.Cross(n.y > 0.9f ? Vector3.forward : Vector3.up, -n).normalized, rise = Vector3.Cross(-n, right), mid = body.bounds.center;
            int side = 2 * Mathf.CeilToInt(body.bounds.extents.magnitude * Across);
            Vector3 On(float x, float y) => mid + ((x - 0.5f * side) * right + (y - 0.5f * side) * rise) / Across;
            float[] depth = new float[side * side], open = new float[side * side];
            for (int i = 0; i < depth.Length; i++)
            {
                depth[i] = body.Raycast(new Ray(On(i % side + 0.5f, i / side + 0.5f) + 50 * n, -n), out var hit, 100) && Is(hit.triangleIndex) ? 50 - hit.distance : float.NaN;
                for (int c = 0; c < 3 && !float.IsNaN(depth[i]); c++) open[i] += hit.barycentricCoordinate[c] * (2 * tones[tris[3 * hit.triangleIndex + c]].x - 4 * slot - 1);
            }
            float best = float.MinValue;
            (float, float) got = default;
            for (int y = 0; y + Across <= side; y += 2)
                for (int x = 0; x + Across <= side; x += 2)
                {
                    int count = 0;
                    float sum = 0, square = 0, lit = 0;
                    for (int k = 0; k < Across * Across; k++)
                    {
                        int cell = (y + k / Across) * side + x + k % Across;
                        float d = depth[cell];
                        if (float.IsNaN(d)) continue;
                        count++;
                        lit += open[cell];
                        sum += d;
                        square += d * d;
                    }
                    if (count == 0) continue;
                    var spot = On(x + 0.5f * Across, y + 0.5f * Across);
                    float mean = sum / count, share = count / (float)(Across * Across), score = share + lit / count - Mathf.Sqrt(Mathf.Max(0, square / count - mean * mean)) - 0.003f * (spot - mid).magnitude;
                    if (score > best) (best, got, target) = (score, (share, lit / count), spot + mean * n);
                }
            return got;
        }
    }
}
