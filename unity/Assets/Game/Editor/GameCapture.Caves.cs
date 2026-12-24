using System.Collections.Generic;
using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEditor;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float CaveShotHour = PinnedMidday, CaveDebugExposure = 3f;

        static Vector3 OpenGround(Ground ground, CaveGraph[] graphs, float dist, float span)
        {
            for (int a = 0; a < 64; a++)
            {
                float t = a * (2f * Mathf.PI / 64f);
                var p = home + new Vector3(Mathf.Cos(t), 0, Mathf.Sin(t)) * dist;
                if (p.x < 500f || p.z < 500f || p.x > span - 500f || p.z > span - 500f) continue;
                float h = ground.HeightAt(p.x, p.z);
                if (h < 20f) continue;
                bool clear = true;
                foreach (var g in graphs)
                    foreach (var n in g.Nodes)
                        if (new Vector2(n.X - p.x, n.Z - p.z).magnitude < 800f) clear = false;
                if (clear) return new Vector3(p.x, h + 1.7f, p.z);
            }
            return home;
        }

        static System.Collections.IEnumerator SettleWhy(int frames, double[] why)
        {
            double last = EditorApplication.timeSinceStartup;
            for (int k = 0; k < frames || Loading(); k++)
            {
                yield return null;
                double now = EditorApplication.timeSinceStartup, dt = now - last;
                last = now;
                bool columns = true;
                foreach (var w in Unity.Entities.World.All)
                    if (w.Name == GameSettings.ViewClient) columns = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Settled ?? false;
                var cam = Camera.main;
                if (GameStatus.TerrainBehind > 0) why[0] += dt;
                if (!columns) why[1] += dt;
                if (cam != null && !ObjectViewSystem.SettledAround(cam.transform.position, ReadyWithin)) why[2] += dt;
            }
        }

        static void GeometryShot(Camera cam, string dir, string name)
        {
            Shader.SetGlobalFloat("_StabbyCaveDarkOff", 1f);
            Shot(cam, dir, name);
            Shader.SetGlobalFloat("_StabbyCaveDarkOff", 0f);
        }

        static void UndimmedShot(Camera cam, string dir, string name, float ev)
        {
            var min = Shader.GetGlobalVector("_StabbyCaveDarkMin");
            Shader.SetGlobalVector("_StabbyCaveDarkMin", new Vector4(min.x, min.y, min.z, 0));
            ExposedShot(cam, dir, name, ev);
            Shader.SetGlobalVector("_StabbyCaveDarkMin", min);
        }

        static void ExposedShot(Camera cam, string dir, string name, float ev)
        {
            if (!RequireOpenEye(cam, name)) return;
            GameStatus.ToolFrame = Time.frameCount;
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            float gain = Mathf.Pow(2f, ev);
            var px = tex.GetPixels();
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                px[i] = new Color(Mathf.LinearToGammaSpace(Mathf.Min(1f, Mathf.GammaToLinearSpace(c.r) * gain)), Mathf.LinearToGammaSpace(Mathf.Min(1f, Mathf.GammaToLinearSpace(c.g) * gain)), Mathf.LinearToGammaSpace(Mathf.Min(1f, Mathf.GammaToLinearSpace(c.b) * gain)));
            }
            tex.SetPixels(px);
            tex.Apply();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            cam.targetTexture = null;
            RenderTexture.active = null;
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        static System.Collections.IEnumerator IceCaveTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ClientMapSystem sys = null;
            Ground ground = default;
            ObjectColumns cols = default;
            foreach (var w in Unity.Entities.World.All)
            {
                var s = w.GetExistingSystemManaged<ClientMapSystem>();
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (s?.Map == null || q.CalculateEntityCount() != 1) continue;
                sys = s;
                ground = q.GetSingleton<Ground>();
                var oq = w.EntityManager.CreateEntityQuery(typeof(ObjectColumns));
                if (oq.CalculateEntityCount() == 1) cols = oq.GetSingleton<ObjectColumns>();
                break;
            }
            if (sys == null) { GameStatus.Lines["~caveice"] = GameStatus.Failure = "caveice: no map"; yield break; }
            var caves = ContentFiles.Caves();
            var full = System.Threading.Tasks.Task.Run(() =>
            {
                var g = WorldGenerator.Generate(sys.Map.Config, sys.Defs, sys.Materials);
                g.Objects = sys.Objects;
                g.Caves = caves;
                MapGen.RaiseMound(g);
                var placed = Features.Place(g, new TerrainDetail(g), out var gs);
                return (g, placed, gs);
            });
            while (!full.IsCompleted) yield return null;
            if (full.IsFaulted) { GameStatus.Lines["~caveice"] = GameStatus.Failure = "caveice: " + full.Exception; yield break; }
            var (map, edits, graphs) = full.Result;
            int pick = -1, iced = 0;
            for (int q = 0; q < edits.Length; q++)
            {
                if (!edits[q].Ice || !edits[q].CaveCarve) continue;
                iced++;
                bool room = FeatureEdit.IsRoom(edits[q].Shape), best = pick >= 0 && FeatureEdit.IsRoom(edits[pick].Shape);
                if (pick < 0 || room && !best || room == best && edits[q].R > edits[pick].R) pick = q;
            }
            if (pick < 0) { GameStatus.Lines["~caveice"] = GameStatus.Failure = $"caveice: no ice cave in this world, GV {WorldConfig.GeneratorVersion}"; yield break; }
            cam.fieldOfView = 60f;
            for (var w = ShowHour(CaveShotHour); w.MoveNext();) yield return null;
            var ie = edits[pick];
            var ic = new Vector3(ie.Ax, ie.Ay - ie.R * Features.CaveHollow, ie.Az);
            var ia = new Vector3(ie.Bx - ie.Ax, 0, ie.Bz - ie.Az);
            ia = ia.sqrMagnitude > 1f ? ia.normalized : Vector3.forward;
            float gx = ic.x - ia.x * ie.R * 0.5f, gy = ic.y, gz = ic.z - ia.z * ie.R * 0.5f;
            Walk.Step(ground, ground.EditsNear(gx, gz, Walk.Radius), cols, ground.WalkStep, ref gx, ref gy, ref gz, 0, 0, Walk.Reach);
            var eye = new Vector3(gx, gy + 1.7f, gz);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(ic + ia * ie.R * 0.5f + Vector3.up * ie.R * 0.3f - eye));
            double waited = LoadWaitTotal();
            for (var w = Settle(120); w.MoveNext();) yield return null;
            var shown = DayNightSystem.Shown;
            var graph = graphs.FirstOrDefault(g => g.Ice && g.Tile == Features.TileOf(ie, map.Config.CellMeters));
            float temp = graph != null ? Underground.EntranceTempC(map, graph) : float.NaN;
            var lines = new List<string>
            {
                $"caveice: GV {WorldConfig.GeneratorVersion}, {graphs.Count(g => g.Ice)} ice graphs of {graphs.Length}, {iced} ice carves, shot {(FeatureEdit.IsRoom(ie.Shape) ? "room" : "tunnel")} R {ie.R:F0} m at {ic.x:F0},{ic.y:F0},{ic.z:F0}, entrance {temp:F1} C, eye {eye.x:F0},{eye.y:F1},{eye.z:F0}, pinned hour {shown.Hour:F2}, moon phase {shown.Phase:F2}: stream wait {LoadWaitTotal() - waited:F2} s"
            };
            Shot(cam, null, "warmup");
            Shot(cam, dir, "caves-ice");
            ExposedShot(cam, dir, "caves-ice-debug-exposure", CaveDebugExposure);
            GeometryShot(cam, dir, "caves-ice-debug-unlit");
            GameStatus.Lines["~caveice"] = string.Join("\n", lines);
        }

        static System.Collections.IEnumerator LavaCaveTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ClientMapSystem sys = null;
            Ground ground = default;
            ObjectColumns cols = default;
            foreach (var w in Unity.Entities.World.All)
            {
                var s = w.GetExistingSystemManaged<ClientMapSystem>();
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (s?.Map == null || q.CalculateEntityCount() != 1) continue;
                sys = s;
                ground = q.GetSingleton<Ground>();
                var oq = w.EntityManager.CreateEntityQuery(typeof(ObjectColumns));
                if (oq.CalculateEntityCount() == 1) cols = oq.GetSingleton<ObjectColumns>();
                break;
            }
            if (sys == null) { GameStatus.Lines["~cavelava"] = GameStatus.Failure = "cavelava: no map"; yield break; }
            var caves = ContentFiles.Caves();
            var full = System.Threading.Tasks.Task.Run(() =>
            {
                var g = WorldGenerator.Generate(sys.Map.Config, sys.Defs, sys.Materials);
                g.Objects = sys.Objects;
                g.Caves = caves;
                MapGen.RaiseMound(g);
                var placed = Features.Place(g, new TerrainDetail(g), out var gs);
                return (g, placed, gs);
            });
            while (!full.IsCompleted) yield return null;
            if (full.IsFaulted) { GameStatus.Lines["~cavelava"] = GameStatus.Failure = "cavelava: " + full.Exception; yield break; }
            var (map, edits, graphs) = full.Result;
            int pick = -1, pools = 0;
            for (int q = 0; q < edits.Length; q++)
            {
                if (!ObjectField.LavaBasin(edits[q])) continue;
                pools++;
                if (pick < 0) pick = q;
            }
            if (pick < 0) { GameStatus.Lines["~cavelava"] = GameStatus.Failure = $"cavelava: no lava pool in seed {map.Config.Seed}, GV {WorldConfig.GeneratorVersion}"; yield break; }
            var le = edits[pick];
            var lc = new Vector3(le.Ax, Underground.BasinLevel(le), le.Az);
            int tunnel = -1;
            float near = float.MaxValue;
            for (int q = 0; q < edits.Length; q++)
            {
                var t = edits[q];
                if (!t.Obsidian || t.Shape != FeatureEdit.Cave || t.Kind != FeatureEdit.Carve) continue;
                var a = new Vector2(t.Ax, t.Az);
                var ab = new Vector2(t.Bx, t.Bz) - a;
                float u = ab.sqrMagnitude > 0.01f ? Mathf.Clamp01(Vector2.Dot(new Vector2(lc.x, lc.z) - a, ab) / ab.sqrMagnitude) : 0f;
                float d = (a + ab * u - new Vector2(lc.x, lc.z)).magnitude;
                if (d < near) { near = d; tunnel = q; }
            }
            var axis = tunnel >= 0 ? new Vector3(edits[tunnel].Bx - edits[tunnel].Ax, 0, edits[tunnel].Bz - edits[tunnel].Az) : Vector3.forward;
            axis = axis.sqrMagnitude > 1f ? axis.normalized : Vector3.forward;
            cam.fieldOfView = 60f;
            for (var w = ShowHour(CaveShotHour); w.MoveNext();) yield return null;
            float back = Underground.BasinReach(le) + 2.5f;
            float gx = lc.x - axis.x * back, gy = lc.y + Underground.PoolDipM + 0.5f, gz = lc.z - axis.z * back;
            Walk.Step(ground, ground.EditsNear(gx, gz, Walk.Radius), cols, ground.WalkStep, ref gx, ref gy, ref gz, 0, 0, Walk.Reach);
            var eye = new Vector3(gx, gy + 1.7f, gz);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(lc + axis * 0.5f - eye));
            double waited = LoadWaitTotal();
            for (var w = Settle(120); w.MoveNext();) yield return null;
            var shown = DayNightSystem.Shown;
            var graph = graphs.FirstOrDefault(g => g.Obsidian && g.Tile == Features.TileAt(le.Ax, le.Az, map.Config.CellMeters));
            float temp = graph != null ? Underground.EntranceTempC(map, graph) : float.NaN;
            var lines = new List<string>
            {
                $"cavelava: GV {WorldConfig.GeneratorVersion}, seed {map.Config.Seed}, {graphs.Count(g => g.Obsidian)} obsidian graphs of {graphs.Length}, {pools} lava pools, shot pool reach {Underground.BasinReach(le):F1} m at {lc.x:F0},{lc.y:F1},{lc.z:F0}, entrance {temp:F1} C, eye {eye.x:F0},{eye.y:F1},{eye.z:F0}, pinned hour {shown.Hour:F2}, moon phase {shown.Phase:F2}: stream wait {LoadWaitTotal() - waited:F2} s"
            };
            Shot(cam, null, "warmup");
            Shot(cam, dir, "caves-lava");
            GeometryShot(cam, dir, "caves-lava-debug-unlit");
            GameStatus.Lines["~cavelava"] = string.Join("\n", lines);
        }

        static System.Collections.IEnumerator CavesTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ClientMapSystem sys = null;
            Ground ground = default;
            ObjectColumns cols = default;
            foreach (var w in Unity.Entities.World.All)
            {
                var s = w.GetExistingSystemManaged<ClientMapSystem>();
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (s?.Map == null || q.CalculateEntityCount() != 1) continue;
                sys = s;
                ground = q.GetSingleton<Ground>();
                var oq = w.EntityManager.CreateEntityQuery(typeof(ObjectColumns));
                if (oq.CalculateEntityCount() == 1) cols = oq.GetSingleton<ObjectColumns>();
                break;
            }
            if (sys == null) { GameStatus.Lines["~caves"] = GameStatus.Failure = "caves: no map"; yield break; }
            var lines = new List<string>();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var caves = ContentFiles.Caves();
            var full = System.Threading.Tasks.Task.Run(() =>
            {
                var g = WorldGenerator.Generate(sys.Map.Config, sys.Defs, sys.Materials);
                g.Objects = sys.Objects;
                g.Caves = caves;
                MapGen.RaiseMound(g);
                long gen = watch.ElapsedMilliseconds;
                var placed = Features.Place(g, new TerrainDetail(g), out var gs);
                return (g, placed, gs, gen, watch.ElapsedMilliseconds - gen);
            });
            while (!full.IsCompleted) yield return null;
            if (full.IsFaulted) { GameStatus.Lines["~caves"] = GameStatus.Failure = "caves: " + full.Exception; yield break; }
            var (map, edits, graphs, genMs, placeMs) = full.Result;
            lines.Add($"caves: {graphs.Length} graphs ({string.Join(", ", graphs.GroupBy(g => g.Class).Select(g => g.Key + " " + g.Count()))}) placed in {placeMs} ms after a {genMs} ms full regeneration, both in a task, GV {WorldConfig.GeneratorVersion}");
            var hall = Nearest(graphs, "hall");
            var lab = Nearest(graphs, "labyrinth");
            int room = -1;
            if (hall == null)
                for (int q = 0; q < edits.Length; q++)
                    if (edits[q].Shape == FeatureEdit.CaveRoom && (room < 0 || edits[q].R > edits[room].R)) room = q;
            if (lab == null) { GameStatus.Lines["~caves"] = GameStatus.Failure = lines[0] + "; no labyrinth in this world"; yield break; }
            cam.fieldOfView = 60f;
            for (var w = ShowHour(CaveShotHour); w.MoveNext();) yield return null;

            int ei = lab.Nodes.FindIndex(n => n.Entrance);
            var mouth = lab.Nodes[ei];
            var edge = lab.Edges.Find(x => x.A == ei || x.B == ei);
            var p = edge.Points;
            int inner = edge.A == ei ? Mathf.Min(6, p.Length / 3 - 1) * 3 : Mathf.Max(0, p.Length / 3 - 7) * 3;
            var m = new Vector3(mouth.X, mouth.Y, mouth.Z);
            var din = new Vector3(p[inner] - m.x, 0, p[inner + 2] - m.z).normalized;
            var eye = m - din * 10f;
            eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z) + 1.7f, m.y + 1.5f);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(m + din * 3f - eye));
            cam.transform.GetPositionAndRotation(out var keepP, out var keepR);
            var open = OpenGround(ground, graphs, Vector3.Distance(m, home), map.Config.Size * map.Config.CellMeters);
            cam.transform.SetPositionAndRotation(open, Quaternion.LookRotation(din));
            var why = new double[3];
            double waited = LoadWaitTotal();
            for (var w = SettleWhy(120, why); w.MoveNext();) yield return null;
            lines.Add($"open ground control {open.x:F0},{open.y:F0},{open.z:F0}, {Vector3.Distance(open, home):F0} m from home: stream wait {LoadWaitTotal() - waited:F2} s (terrain {why[0]:F1}, object columns {why[1]:F1}, objects {why[2]:F1})");
            cam.transform.SetPositionAndRotation(keepP, keepR);
            why = new double[3];
            double wall = EditorApplication.timeSinceStartup;
            waited = LoadWaitTotal();
            for (var w = SettleWhy(120, why); w.MoveNext();) yield return null;
            lines.Add($"labyrinth busy: terrain {why[0]:F1} s, object columns {why[1]:F1} s, objects {why[2]:F1} s");
            lines.Add($"labyrinth {lab.Nodes.Count} chambers {lab.Edges.Count} tunnels, mouth {m.x:F0},{m.y:F0},{m.z:F0}, {Vector3.Distance(m, home):F0} m from home: stream wait {LoadWaitTotal() - waited:F2} s, settle {EditorApplication.timeSinceStartup - wall:F2} s");
            Shot(cam, null, "warmup");
            Shot(cam, dir, "caves-labyrinth-entrance");
            lines.Add(CollisionBench(ground, cols, lab, home));

            var reach = CaveLight.Distances(edits, graphs);
            int deep = -1;
            for (int q = 0; q < edits.Length; q++)
                if (CaveLight.Lit(edits[q]) && edits[q].Shape == FeatureEdit.Cave && Features.TileOf(edits[q], map.Config.CellMeters) == lab.Tile && reach[2 * q] < CaveLight.Unlit && (deep < 0 || Mathf.Min(reach[2 * q], reach[2 * q + 1]) > Mathf.Min(reach[2 * deep], reach[2 * deep + 1])))
                    deep = q;
            if (deep >= 0)
            {
                var de = edits[deep];
                bool fromA = reach[2 * deep] <= reach[2 * deep + 1];
                var da = fromA ? new Vector3(de.Ax, de.Ay, de.Az) : new Vector3(de.Bx, de.By, de.Bz);
                var db = fromA ? new Vector3(de.Bx, de.By, de.Bz) : new Vector3(de.Ax, de.Ay, de.Az);
                var at = Vector3.Lerp(da, db, 0.3f);
                float tx = at.x, ty = at.y, tz = at.z;
                Walk.Step(ground, ground.EditsNear(tx, tz, Walk.Radius), cols, ground.WalkStep, ref tx, ref ty, ref tz, 0, 0, Walk.Reach);
                eye = new Vector3(tx, ty + 1.7f, tz);
                var ahead = db - da;
                ahead.y = 0;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(ahead.normalized));
                waited = LoadWaitTotal();
                for (var w = Settle(120); w.MoveNext();) yield return null;
                float walked = Mathf.Lerp(reach[2 * deep], reach[2 * deep + 1], fromA ? 0.3f : 0.7f);
                lines.Add($"deep tunnel at {eye.x:F0},{eye.y:F0},{eye.z:F0}: {walked:F0} m of tunnel from the nearest mouth, tunnel R {de.R:F0} m: stream wait {LoadWaitTotal() - waited:F2} s");
                Shot(cam, null, "warmup");
                Shot(cam, dir, "caves-deep-tunnel");
                ExposedShot(cam, dir, "caves-deep-tunnel-debug-exposure", CaveDebugExposure);
                GeometryShot(cam, dir, "caves-deep-tunnel-debug-unlit");
            }
            else lines.Add("deep tunnel: no labyrinth tunnel reachable from a mouth");
            int gem = -1, gems = 0;
            for (int q = 0; q < edits.Length; q++)
                if (edits[q].Shape == FeatureEdit.CrystalCell && ++gems > 0 && (gem < 0 || edits[q].R > edits[gem].R)) gem = q;
            if (gem >= 0)
            {
                var ge = edits[gem];
                var gc = new Vector3(ge.Ax, ge.Ay - ge.R * Features.CaveHollow, ge.Az);
                var ga = new Vector3(ge.Bx - ge.Ax, 0, ge.Bz - ge.Az);
                ga = ga.sqrMagnitude > 1f ? ga.normalized : Vector3.forward;
                float gx = gc.x - ga.x * ge.R * 0.5f, gy = gc.y, gz = gc.z - ga.z * ge.R * 0.5f;
                Walk.Step(ground, ground.EditsNear(gx, gz, Walk.Radius), cols, ground.WalkStep, ref gx, ref gy, ref gz, 0, 0, Walk.Reach);
                eye = new Vector3(gx, gy + 1.7f, gz);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(gc + ga * ge.R * 0.5f + Vector3.up * ge.R * 0.3f - eye));
                waited = LoadWaitTotal();
                for (var w = Settle(120); w.MoveNext();) yield return null;
                var gs = DayNightSystem.Shown;
                lines.Add($"crystal chamber: {gems} crystal cells in this world, {graphs.Count(g => g.Crystal)} crystal graphs, shot cell R {ge.R:F0} m at {gc.x:F0},{gc.y:F0},{gc.z:F0}, eye {eye.x:F0},{eye.y:F1},{eye.z:F0}, pinned hour {gs.Hour:F2}, moon phase {gs.Phase:F2}: stream wait {LoadWaitTotal() - waited:F2} s");
                Shot(cam, null, "warmup");
                Shot(cam, dir, "caves-crystal");
                GeometryShot(cam, dir, "caves-crystal-debug-unlit");
            }
            else lines.Add("crystal chamber: no crystal cell in this world");
            if (hall == null && room < 0) { lines.Add("hall: no hall or chamber in this world, hall shots skipped"); GameStatus.Lines["~caves"] = string.Join("\n", lines); yield break; }

            Vector3 hc, toward;
            float rh = 0f;
            var bridge = Vector3.zero;
            int bridges = 0;
            if (hall != null)
            {
                var hn = hall.Nodes.Find(n => n.Hall);
                hc = new Vector3(hn.X, hn.Y, hn.Z);
                foreach (var e in edits)
                {
                    if (Features.TileOf(e, map.Config.CellMeters) != hall.Tile) continue;
                    if (FeatureEdit.IsRoom(e.Shape) && new Vector2(e.Ax - hc.x, e.Az - hc.z).magnitude < 4f) rh = Mathf.Max(rh, e.R);
                    if (e.Shape == FeatureEdit.Bridge && bridges++ == 0) bridge = new Vector3((e.Ax + e.Bx) * 0.5f, (e.Ay + e.By) * 0.5f, (e.Az + e.Bz) * 0.5f);
                }
                toward = bridges > 0 ? new Vector3(bridge.x - hc.x, 0, bridge.z - hc.z).normalized : Vector3.forward;
            }
            else
            {
                var re = edits[room];
                rh = re.R;
                hc = new Vector3(re.Ax, re.Ay - re.R * Features.CaveHollow, re.Az);
                toward = new Vector3(re.Bx - re.Ax, 0, re.Bz - re.Az).normalized;
                hall = graphs.FirstOrDefault(g => g.Tile == Features.TileOf(re, map.Config.CellMeters)) ?? lab;
            }
            string what = room < 0 ? "hall" : "largest chamber (no hall in this world)";
            string shotName = room < 0 ? "caves-hall" : "caves-chamber";
            float fx = hc.x - toward.x * rh * 0.3f, fy = hc.y, fz = hc.z - toward.z * rh * 0.3f;
            Walk.Step(ground, ground.EditsNear(fx, fz, Walk.Radius), cols, ground.WalkStep, ref fx, ref fy, ref fz, 0, 0, Walk.Reach);
            eye = new Vector3(fx, fy + 1.7f, fz);
            var look = bridges > 0 ? bridge : hc + toward * rh;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
            waited = LoadWaitTotal();
            for (var w = Settle(120); w.MoveNext();) yield return null;
            lines.Add($"{what}: {hall.Class} graph, {hall.Nodes.Count(n => n.Entrance)} entrances, {bridges} rock bridges, room R {rh:F0} m, hollow R {rh * Features.CaveHollow:F0} m, centre {hc.x:F0},{hc.y:F0},{hc.z:F0}, floor at eye {fy:F1}: stream wait {LoadWaitTotal() - waited:F2} s");
            Shot(cam, null, "warmup");
            Shot(cam, dir, shotName);
            ExposedShot(cam, dir, shotName + "-debug-exposure", CaveDebugExposure);
            GeometryShot(cam, dir, shotName + "-debug-unlit");
            var probe = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(probe.GetComponent<Collider>());
            var probeMat = new Material(Shader.Find("Stabby/Object"));
            probe.GetComponent<MeshRenderer>().sharedMaterial = probeMat;
            probe.transform.position = eye + (look - eye).normalized * 4f - Vector3.up * 0.5f;
            probe.transform.localScale = Vector3.one * 1.5f;
            ExposedShot(cam, dir, shotName + "-debug-probe", CaveDebugExposure);
            UndimmedShot(cam, dir, shotName + "-debug-probe-undimmed", CaveDebugExposure);
            Object.DestroyImmediate(probe);
            Object.DestroyImmediate(probeMat);
            var rooms = edits.Where(e => FeatureEdit.IsRoom(e.Shape)).ToList();
            int pool = -1;
            for (int q = 0; q < edits.Length; q++)
                if (Underground.PoolBasin(rooms, edits[q]) && (pool < 0 || edits[q].W > edits[pool].W)) pool = q;
            if (pool >= 0)
            {
                var pe = edits[pool];
                var pc = new Vector3(pe.Ax, pe.Ay + pe.H + pe.R - Underground.PoolTopM, pe.Az);
                var near = rooms.OrderBy(e => new Vector2(e.Ax - pc.x, e.Az - pc.z).sqrMagnitude).First();
                var back = new Vector3(near.Ax - pc.x, 0, near.Az - pc.z);
                back = back.sqrMagnitude > 1f ? back.normalized : Vector3.forward;
                float px = pc.x + back.x * (pe.W + 3f), py = pc.y + 1f, pz = pc.z + back.z * (pe.W + 3f);
                Walk.Step(ground, ground.EditsNear(px, pz, Walk.Radius), cols, ground.WalkStep, ref px, ref py, ref pz, 0, 0, Walk.Reach);
                eye = new Vector3(px, py + 1.7f, pz);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(pc - back * pe.W * 0.3f - eye));
                waited = LoadWaitTotal();
                for (var w = Settle(120); w.MoveNext();) yield return null;
                lines.Add($"cave pool {pool}: reach {pe.W:F1} m, floor {pc.y:F1}, centre {pc.x:F0},{pc.z:F0}, eye {eye.x:F0},{eye.y:F1},{eye.z:F0}: stream wait {LoadWaitTotal() - waited:F2} s");
                Shot(cam, null, "warmup");
                Shot(cam, dir, "caves-pool");
                ExposedShot(cam, dir, "caves-pool-debug-exposure", CaveDebugExposure);
                GeometryShot(cam, dir, "caves-pool-debug-unlit");
            }
            else lines.Add("cave pool: none in this world");
            var brooks = CaveBrooks.Build(map, new TerrainDetail(map), edits, graphs);
            CaveBrook brook = null;
            foreach (var b in brooks) if (brook == null || b.Rows > brook.Rows) brook = b;
            if (brook != null)
            {
                int st = CaveBrook.Stride, at = brook.Rows / 3, to = Mathf.Min(brook.Rows - 1, at + 6);
                var q = brook.Points;
                var bp = new Vector3(q[at * st], q[at * st + 1], q[at * st + 2]);
                var bt = new Vector3(q[to * st], q[to * st + 1], q[to * st + 2]);
                float px = bp.x, py = bp.y + 0.5f, pz = bp.z;
                Walk.Step(ground, ground.EditsNear(px, pz, Walk.Radius), cols, ground.WalkStep, ref px, ref py, ref pz, 0, 0, Walk.Reach);
                eye = new Vector3(px, py + 1.7f, pz);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(bt - eye));
                waited = LoadWaitTotal();
                for (var w = Settle(120); w.MoveNext();) yield return null;
                string[] kinds = { "spring", "pool", "sink" };
                lines.Add($"cave brooks: {brooks.Length} ({string.Join(", ", brooks.GroupBy(b => b.End).Select(g => kinds[g.Key] + " " + g.Count()))}); shot brook in {graphs[brook.Graph].Class} graph {brook.Graph}, {brook.Rows} rows, {brook.Flow * 1000f:F2} L/s, ends at a {kinds[brook.End]}, eye {eye.x:F0},{eye.y:F1},{eye.z:F0}: stream wait {LoadWaitTotal() - waited:F2} s");
                Shot(cam, null, "warmup");
                Shot(cam, dir, "caves-brook");
                ExposedShot(cam, dir, "caves-brook-debug-exposure", CaveDebugExposure);
                GeometryShot(cam, dir, "caves-brook-debug-unlit");
                int near = Mathf.Min(brook.Rows - 1, at + 4);
                var bn = new Vector3(q[near * st], q[near * st + 1], q[near * st + 2]);
                eye = bp + Vector3.up * 0.4f;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(bn - eye));
                for (var w = Settle(60); w.MoveNext();) yield return null;
                lines.Add($"brook close: eye {eye.x:F0},{eye.y:F2},{eye.z:F0}, 0.4 m over the water, half width {q[at * st + 3]:F2} m");
                Shot(cam, null, "warmup");
                ExposedShot(cam, dir, "caves-brook-close-debug-exposure", CaveDebugExposure);
                GeometryShot(cam, dir, "caves-brook-close-debug-unlit");
                CaveBrook steep = null;
                int lip = 0;
                float drop = 0;
                foreach (var b in brooks)
                    for (int r = 3; r + 2 < b.Rows; r++)
                    {
                        if (b != brook && drop > 0.5f) break;
                        var rp = b.Points;
                        float dx = rp[(r + 1) * st] - rp[r * st], dz = rp[(r + 1) * st + 2] - rp[r * st + 2], dy = rp[r * st + 1] - rp[(r + 1) * st + 1];
                        float g = dy / Mathf.Max(0.25f, Mathf.Sqrt(dx * dx + dz * dz));
                        if (g > drop && (b == brook || drop < 0.5f)) { drop = g; steep = b; lip = r; }
                    }
                if (steep != null)
                {
                    var lq = steep.Points;
                    var up = new Vector3(lq[(lip - 3) * st], lq[(lip - 3) * st + 1], lq[(lip - 3) * st + 2]);
                    var lp = new Vector3(lq[lip * st], lq[lip * st + 1], lq[lip * st + 2]);
                    eye = up + Vector3.up * 0.5f;
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(lp + Vector3.down * 0.5f - eye));
                    for (var w = Settle(120); w.MoveNext();) yield return null;
                    lines.Add($"brook lip: drop {drop:F2} m per m at {lp.x:F0},{lp.y:F1},{lp.z:F0}, eye {eye.x:F0},{eye.y:F1},{eye.z:F0}");
                    Shot(cam, null, "warmup");
                    ExposedShot(cam, dir, "caves-brook-lip-debug-exposure", CaveDebugExposure);
                    GeometryShot(cam, dir, "caves-brook-lip-debug-unlit");
                }
                CaveBrook spring = null;
                foreach (var b in brooks) if (b.End == CaveBrook.Spring && (spring == null || b.Rows > spring.Rows)) spring = b;
                if (spring != null)
                {
                    int sa = Mathf.Max(0, spring.Rows - 40), sb = spring.Rows - 1;
                    var sq = spring.Points;
                    var sp = new Vector3(sq[sa * st], sq[sa * st + 1], sq[sa * st + 2]);
                    var se = new Vector3(sq[sb * st], sq[sb * st + 1], sq[sb * st + 2]);
                    px = sp.x; py = sp.y + 0.5f; pz = sp.z;
                    Walk.Step(ground, ground.EditsNear(px, pz, Walk.Radius), cols, ground.WalkStep, ref px, ref py, ref pz, 0, 0, Walk.Reach);
                    eye = new Vector3(px, py + 1.7f, pz);
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(se - Vector3.up * 0.5f - eye));
                    waited = LoadWaitTotal();
                    for (var w = Settle(120); w.MoveNext();) yield return null;
                    lines.Add($"spring brook in {graphs[spring.Graph].Class} graph {spring.Graph}, {spring.Rows} rows, mouth {se.x:F0},{se.y:F1},{se.z:F0}, eye {eye.x:F0},{eye.y:F1},{eye.z:F0} looking out: stream wait {LoadWaitTotal() - waited:F2} s");
                    Shot(cam, null, "warmup");
                    Shot(cam, dir, "caves-brook-spring");
                    GeometryShot(cam, dir, "caves-brook-spring-debug-unlit");
                }
                CaveBrook sink = null;
                foreach (var b in brooks)
                {
                    if (b.End != CaveBrook.Sink || (sink != null && b.Rows <= sink.Rows)) continue;
                    int ba = Mathf.Max(0, b.Rows - 30) * st, bb = (b.Rows - 1) * st;
                    var bq = b.Points;
                    if (ground.HeightAt(bq[ba], bq[ba + 2]) < Mathf.Max(20f, bq[ba + 1] + 8f) || ground.HeightAt(bq[bb], bq[bb + 2]) < Mathf.Max(20f, bq[bb + 1] + 8f)) continue;
                    sink = b;
                }
                if (sink != null)
                {
                    int ka = Mathf.Max(0, sink.Rows - 30), kb = sink.Rows - 1;
                    var kq = sink.Points;
                    var kp = new Vector3(kq[ka * st], kq[ka * st + 1], kq[ka * st + 2]);
                    var ke = new Vector3(kq[kb * st], kq[kb * st + 1], kq[kb * st + 2]);
                    eye = kp + Vector3.up * 1.7f;
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(ke - eye));
                    waited = LoadWaitTotal();
                    for (var w = Settle(120); w.MoveNext();) yield return null;
                    lines.Add($"sink brook in {graphs[sink.Graph].Class} graph {sink.Graph}, {sink.Rows} rows, drops to {ke.y:F1} at {ke.x:F0},{ke.z:F0}, eye {eye.x:F0},{eye.y:F1},{eye.z:F0}: stream wait {LoadWaitTotal() - waited:F2} s");
                    Shot(cam, null, "warmup");
                    Shot(cam, dir, "caves-brook-sink");
                    GeometryShot(cam, dir, "caves-brook-sink-debug-unlit");
                }
            }
            else lines.Add("cave brooks: none in this world");
            var sky = DayNightSystem.Shown;
            lines.Add($"pinned hour {sky.Hour:F2}, moon phase {sky.Phase:F2}; each debug-exposure inspection shot is the same frame with +{CaveDebugExposure:F0} EV applied to the saved pixels, no lights added; the debug-probe pair adds a 1.5 m Stabby/Object sphere 4 m ahead in the hall or chamber, dimmed by the cave volume and then undimmed; each debug-unlit shot turns cave darkness off to show the geometry and is never the look");
            GameStatus.Lines["~caves"] = string.Join("\n", lines);
        }

        static CaveGraph Nearest(CaveGraph[] graphs, string cls)
        {
            CaveGraph best = null;
            float bd = float.MaxValue;
            foreach (var g in graphs)
            {
                if (g.Class != cls) continue;
                var n = g.Nodes[0];
                float d = new Vector2(n.X - home.x, n.Z - home.z).sqrMagnitude;
                if (d < bd) { bd = d; best = g; }
            }
            return best;
        }

        static string CollisionBench(Ground ground, ObjectColumns cols, CaveGraph lab, Vector3 open)
        {
            var cave = new List<Vector3>();
            foreach (var e in lab.Edges)
                for (int k = 0; k + 2 < e.Points.Length; k += 15) cave.Add(new Vector3(e.Points[k], e.Points[k + 1], e.Points[k + 2]));
            var plain = new List<Vector3>();
            for (int k = 0; k < cave.Count; k++)
            {
                float a = k * 2.399963f, r = 20f + k % 7 * 15f;
                float x = open.x + Mathf.Sin(a) * r, z = open.z + Mathf.Cos(a) * r;
                plain.Add(new Vector3(x, ground.HeightAt(x, z) + 1f, z));
            }
            double us(List<Vector3> at, out float edits)
            {
                long ticks = 0;
                int calls = 0;
                edits = 0;
                float s = ground.WalkStep, fall = Walk.FallSpeed / 60f;
                foreach (var q in at)
                {
                    float x = q.x, y = q.y, z = q.z;
                    Walk.Step(ground, ground.EditsNear(x, z, Walk.Radius), cols, s, ref x, ref y, ref z, 0, 0, Walk.Reach);
                    edits += ground.EditsNear(x, z, Walk.Radius).N;
                    long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    for (int i = 0; i < 200; i++)
                    {
                        float px = x, py = y, pz = z, dx = 0.09f * Mathf.Sin(i * 0.7f), dz = 0.09f * Mathf.Cos(i * 0.7f);
                        Walk.Step(ground, ground.EditsNear(px, pz, 0.1f + Walk.Radius), cols, s, ref px, ref py, ref pz, dx, dz, fall);
                    }
                    ticks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                    calls += 200;
                }
                edits /= Mathf.Max(1, at.Count);
                return ticks * 1e6 / System.Diagnostics.Stopwatch.Frequency / Mathf.Max(1, calls);
            }
            us(plain, out _);
            double c = us(cave, out float ce), o = us(plain, out float oe);
            return $"collision (managed Walk.Step, one 60 Hz stride): labyrinth {c:F2} us over {cave.Count} spots with {ce:F0} edits per cell, open ground near home {o:F2} us with {oe:F0}; ratio {c / System.Math.Max(o, 1e-6):F2}";
        }
    }
}
