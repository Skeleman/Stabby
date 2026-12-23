using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class CaveClass
    {
        public string Id = "", Fallback = "";
        public float Weight = 1f;
        public int MinNodes = 1, MaxNodes = 1, Loops, Entrances = 1, Bridges;
        public float RadiusMin = 30f, RadiusMax = 38f, EdgeMin = 70f, EdgeMax = 120f, Turn = 0.5f;
        public float ChamberChance, ChamberMin = 1.3f, ChamberMax = 1.6f;
        public float HallMin, HallMax, BridgeMin = 9f, BridgeMax = 12f;
        public float Warp = 0.1f, Lumps = 0.03f, RoomLumps = 0.06f;

        public bool Hall => HallMax > 0f;
    }

    public sealed class CaveLibrary
    {
        public float Chance = 0.35f, CrystalChance, CellMin = 14f, CellMax = 22f, IceChance, IceMaxTempC, ObsidianChance, ObsidianMinTempC, ObsidianMaxRainMm;
        public float LightChance, SkylightChance, SkylightDepthM = 48f, SkylightRadiusM = 2.5f;
        public int LightMost;
        public List<CaveClass> Classes = new List<CaveClass>();

        public CaveClass Find(string id)
        {
            foreach (var c in Classes) if (c.Id == id) return c;
            return null;
        }

        public static List<string> Validate(CaveLibrary l)
        {
            var e = new List<string>();
            if (!(l.Chance >= 0f && l.Chance <= 1f)) e.Add("chance must be within 0..1");
            if (!(l.CrystalChance >= 0f && l.CrystalChance <= 1f)) e.Add("crystalChance must be within 0..1");
            if (!(l.IceChance >= 0f && l.IceChance <= 1f)) e.Add("iceChance must be within 0..1");
            if (!(l.IceMaxTempC >= -60f && l.IceMaxTempC <= 10f)) e.Add("iceMaxTempC must be within -60..10");
            if (!(l.ObsidianChance >= 0f && l.ObsidianChance <= 1f)) e.Add("obsidianChance must be within 0..1");
            if (!(l.ObsidianMinTempC >= 0f && l.ObsidianMinTempC <= 50f && l.ObsidianMaxRainMm >= 0f && l.ObsidianMaxRainMm <= 4000f)) e.Add("obsidianMinTempC must be within 0..50 and obsidianMaxRainMm 0..4000");
            if (l.ObsidianChance > 0f && !(l.ObsidianMinTempC > l.IceMaxTempC)) e.Add("obsidianMinTempC must exceed iceMaxTempC");
            if (!(l.CellMax >= l.CellMin) || l.Classes.Exists(c => !(l.CellMin > c.RadiusMax))) e.Add("crystalCell needs tunnel radius < min <= max");
            if (l.Classes.Count == 0) e.Add("classes must not be empty");
            if (!(l.LightChance >= 0f && l.LightChance <= 1f && l.SkylightChance >= 0f && l.SkylightChance <= 1f)) e.Add("lights chance and skylightChance must be within 0..1");
            if (l.LightMost < 0 || l.LightMost > 8) e.Add("lights most must be within 0..8");
            if (!(l.SkylightDepthM >= Underground.SkylightMinRockM && l.SkylightDepthM <= 80f && l.SkylightRadiusM >= 1f && l.SkylightRadiusM <= 6f)) e.Add($"lights skylightDepthM must be {Underground.SkylightMinRockM}..80 and skylightRadiusM 1..6");
            var ids = new HashSet<string>();
            foreach (var c in l.Classes)
            {
                string at = $"cave class '{c.Id}'";
                if (string.IsNullOrEmpty(c.Id) || !ids.Add(c.Id)) e.Add($"{at} needs a unique id");
                if (!(c.Weight > 0f)) e.Add($"{at} weight must be positive");
                if (c.MinNodes < 1 || c.MaxNodes < c.MinNodes) e.Add($"{at} nodes must be 1 <= min <= max");
                if (c.Entrances < 1 || c.Loops < 0 || c.Bridges < 0) e.Add($"{at} needs entrances >= 1 and loops, bridges >= 0");
                if (!(c.RadiusMin >= Underground.MinRadius && c.RadiusMax >= c.RadiusMin)) e.Add($"{at} radius must be {Underground.MinRadius} <= min <= max");
                if (!(c.EdgeMin > 0f && c.EdgeMax >= c.EdgeMin)) e.Add($"{at} edge length must be 0 < min <= max");
                if (!(c.ChamberChance >= 0f && c.ChamberChance <= 1f && c.ChamberMin > c.RadiusMax && c.ChamberMax >= c.ChamberMin)) e.Add($"{at} chamber needs chance 0..1 and tunnel radius < min <= max");
                if (c.Hall && !(c.HallMin > c.RadiusMax && c.HallMax >= c.HallMin)) e.Add($"{at} hall radius must exceed the tunnel radius and min <= max");
                if (c.Bridges > 0 && (!c.Hall || !(c.BridgeMin > 0f && c.BridgeMax >= c.BridgeMin))) e.Add($"{at} bridges need a hall and 0 < bridge min <= max");
                if (!(c.Warp >= 0f && c.Warp <= 0.3f && c.Lumps >= 0f && c.Lumps <= 0.05f && c.RoomLumps >= 0f && c.RoomLumps <= 0.1f)) e.Add($"{at} warp must be 0..0.3, lumps 0..0.05, room lumps 0..0.1");
            }
            foreach (var c in l.Classes)
            {
                if (c.Fallback.Length == 0) continue;
                var f = l.Find(c.Fallback);
                if (f == null || f == c || f.Fallback.Length > 0) e.Add($"cave class '{c.Id}' fallback must name another class without a fallback");
            }
            return e;
        }
    }

    public sealed class CaveNode
    {
        public float X, Y, Z, Hx, Hz;
        public bool Entrance, Hall;
    }

    public sealed class CaveEdge
    {
        public int A, B;
        public float R;
        public float[] Points;
    }

    public sealed class CaveSketch
    {
        public string Class;
        public bool Crystal, Ice, Obsidian;
        public List<CaveNode> Nodes = new List<CaveNode>();
        public List<int> Edges = new List<int>();
        public List<int> Chambers = new List<int>();
    }

    public sealed class CaveGraph
    {
        public string Class;
        public int Tile;
        public bool Crystal, Ice, Obsidian;
        public List<CaveNode> Nodes = new List<CaveNode>();
        public List<CaveEdge> Edges = new List<CaveEdge>();
    }

    public static class Underground
    {
        public const float MinRadius = 5f, PieceM = 40f, Grade = 0.17f, PorchM = 45f, MouthM = 15f, SiteM = 2f * PieceM, BridgeClearM = 2f, BridgeReachM = 150f;
        public const int Tries = 6;

        public static void Tile(GeneratedWorld w, TerrainDetail detail, CaveLibrary lib, int tx, int ty, ref Rng r, ref Rng width, ulong rock, ulong drip, ulong flow, ulong pools, ulong crystal, ulong ice, ulong obsidian, ulong sky, List<FeatureEdit> prior, List<FeatureEdit> output, out CaveGraph graph)
        {
            graph = null;
            if (lib == null || lib.Classes.Count == 0) return;
            float roll = r.NextFloat(), pick = r.NextFloat();
            var sites = Sites(w, tx, ty);
            if (sites.Count == 0) return;
            var kind = GeoFields.BestCaveRock(sites, out float pull);
            if (roll >= lib.Chance * pull) return;
            float total = 0f;
            foreach (var c in lib.Classes) total += c.Weight * GeoFields.CaveKindWeight(kind, c);
            CaveClass cls = lib.Classes[lib.Classes.Count - 1];
            float acc = 0f;
            foreach (var c in lib.Classes)
            {
                acc += c.Weight * GeoFields.CaveKindWeight(kind, c);
                if (pick * total < acc) { cls = c; break; }
            }
            int start = output.Count;
            float grain = new Rng(rock).NextFloat();
            bool gem = new Rng(crystal).NextFloat() < lib.CrystalChance;
            while (cls != null)
            {
                for (int a = cls.Fallback.Length > 0 ? Tries : 1; a > 0; a--)
                {
                    var b = new Builder { W = w, Detail = detail, Cm = w.Config.CellMeters, Out = output, Start = start, C = cls, R = r, Width = width, Sites = sites, Grain = grain, CellMin = lib.CellMin, CellMax = lib.CellMax, RoomShape = gem ? FeatureEdit.CrystalCell : FeatureEdit.CaveRoom };
                    b.G = new CaveGraph { Class = cls.Id, Tile = ty * 65536 + tx };
                    bool ok = b.Build() && Sound(detail, Near(prior, output, start), b.G);
                    r = b.R;
                    width = b.Width;
                    if (ok)
                    {
                        graph = b.G;
                        for (int j = start; j < output.Count && gem; j++) if (output[j].Shape == FeatureEdit.CrystalCell) { graph.Crystal = true; break; }
                        bool cold = !graph.Crystal && EntranceTempC(w, graph) <= lib.IceMaxTempC && new Rng(ice).NextFloat() < lib.IceChance;
                        bool hot = !cold && !graph.Crystal && Volcanic(w, lib, graph) && new Rng(obsidian).NextFloat() < lib.ObsidianChance * GeoFields.LavaTubeShare(kind);
                        Finish(w, detail, lib, graph, cold, hot, drip, flow, pools, sky, prior, output, start);
                        return;
                    }
                    output.RemoveRange(start, output.Count - start);
                }
                cls = cls.Fallback.Length > 0 ? lib.Find(cls.Fallback) : null;
            }
        }

        static void Finish(GeneratedWorld w, TerrainDetail detail, CaveLibrary lib, CaveGraph graph, bool ice, bool obsidian, ulong drip, ulong flow, ulong pools, ulong sky, List<FeatureEdit> prior, List<FeatureEdit> output, int start)
        {
            if (ice) graph.Ice = Lined(detail, prior, output, start, graph, true);
            else if (obsidian) graph.Obsidian = Lined(detail, prior, output, start, graph, false);
            var q = new Rng(pools);
            Pools(detail, graph, ref q, output, start);
            var k = new Rng(sky);
            Skylight(w, detail, lib, graph, ref k, output, start);
            var d = new Rng(drip);
            var f = new Rng(flow);
            Speleothems(w, detail, ref d, ref f, output, start);
        }

        public static void Lay(GeneratedWorld w, TerrainDetail detail, CaveLibrary lib, CaveSketch s, ref Rng r, ref Rng width, ulong rock, ulong drip, ulong flow, ulong pools, ulong sky, List<FeatureEdit> prior, List<FeatureEdit> output, out CaveGraph graph)
        {
            graph = null;
            var cls = lib?.Find(s.Class);
            if (cls == null || s.Nodes.Count == 0) return;
            int start = output.Count;
            float grain = new Rng(rock).NextFloat();
            Builder b = null;
            bool ok = false;
            for (int t = 0; t < Tries && !ok; t++)
            {
                b = new Builder { W = w, Detail = detail, Cm = w.Config.CellMeters, Out = output, Start = start, C = cls, R = r, Width = width, Sites = new List<CaveSite>(), Grain = grain, CellMin = lib.CellMin, CellMax = lib.CellMax, RoomShape = s.Crystal ? FeatureEdit.CrystalCell : FeatureEdit.CaveRoom };
                b.G = new CaveGraph { Class = cls.Id, Tile = Features.TileAt(s.Nodes[0].X, s.Nodes[0].Z, w.Config.CellMeters) };
                ok = b.Lay(s) && Sound(detail, Near(prior, output, start), b.G);
                r = b.R;
                width = b.Width;
                if (!ok) output.RemoveRange(start, output.Count - start);
            }
            if (!ok) return;
            graph = b.G;
            for (int j = start; j < output.Count && s.Crystal; j++) if (output[j].Shape == FeatureEdit.CrystalCell) { graph.Crystal = true; break; }
            Finish(w, detail, lib, graph, s.Ice && !graph.Crystal, s.Obsidian && !graph.Crystal, drip, flow, pools, sky, prior, output, start);
        }

        public static bool Breach(GeneratedWorld w, TerrainDetail detail, CaveClass c, CaveNode start, float seal, float roof, float grain, ref Rng r, ref Rng width, ref Rng drip, ref Rng flow, List<FeatureEdit> output, out CaveGraph graph)
        {
            int mark = output.Count;
            var b = new Builder { W = w, Detail = detail, Cm = w.Config.CellMeters, Out = output, Start = mark, C = c, R = r, Width = width, Sites = new List<CaveSite>(), Grain = grain, RoomShape = FeatureEdit.CaveRoom, Roof = roof, Seal = seal, Shallow = true };
            b.G = new CaveGraph { Class = c.Id };
            bool ok = b.Breach(start);
            r = b.R;
            width = b.Width;
            graph = ok ? b.G : null;
            if (!ok) output.RemoveRange(mark, output.Count - mark);
            else Speleothems(w, detail, ref drip, ref flow, output, mark);
            return ok;
        }

        public static float EntranceTempC(GeneratedWorld w, CaveGraph g)
        {
            if (w.Climate == null) return float.PositiveInfinity;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, t = float.NegativeInfinity;
            foreach (var m in g.Nodes)
            {
                if (!m.Entrance) continue;
                int x = Math.Min(n - 1, Math.Max(0, (int)Math.Round(m.X / cm))), z = Math.Min(n - 1, Math.Max(0, (int)Math.Round(m.Z / cm)));
                t = Math.Max(t, w.Climate.TemperatureC[z * n + x]);
            }
            return float.IsNegativeInfinity(t) ? float.PositiveInfinity : t;
        }

        public static bool Volcanic(GeneratedWorld w, CaveLibrary lib, CaveGraph g)
        {
            if (w.Climate == null || lib.ObsidianChance <= 0f) return false;
            int n = w.Config.Size, seen = 0;
            float cm = w.Config.CellMeters;
            foreach (var m in g.Nodes)
            {
                if (!m.Entrance) continue;
                int x = Math.Min(n - 1, Math.Max(0, (int)Math.Round(m.X / cm))), z = Math.Min(n - 1, Math.Max(0, (int)Math.Round(m.Z / cm)));
                if (w.Climate.TemperatureC[z * n + x] < lib.ObsidianMinTempC || w.Climate.PrecipitationMm[z * n + x] > lib.ObsidianMaxRainMm) return false;
                seen++;
            }
            return seen > 0;
        }

        static FeatureEdit[] Near(List<FeatureEdit> prior, List<FeatureEdit> output, int start)
        {
            var all = new List<FeatureEdit>(prior);
            all.AddRange(output.GetRange(start, output.Count - start));
            return all.ToArray();
        }

        static List<CaveSite> Sites(GeneratedWorld w, int tx, int ty)
        {
            var list = new List<CaveSite>();
            var geo = GeoFields.Of(w);
            float cm = w.Config.CellMeters;
            int n = w.Config.Size, t = Features.TileCells(cm), m = Features.MarginCells(cm);
            for (int y = ty * t + m; y < (ty + 1) * t - m; y++)
                for (int x = tx * t + m; x < (tx + 1) * t - m; x++)
                {
                    int i = y * n + x, dir = Features.Steepest(w, i);
                    if (dir < 0) continue;
                    Foot(i * 8 + dir, n, cm, out float fx, out float fz, out float hx, out float hz);
                    list.Add(geo.CaveAt(i * 8 + dir, fx + hx * SiteM, w.HeightOf(NearField.CellOf(fx, fz, cm, n)) + CaveRock.FootM, fz + hz * SiteM));
                }
            return list;
        }

        static void Foot(int mouth, int n, float cm, out float x, out float z, out float hx, out float hz)
        {
            int i = mouth / 8, dir = mouth % 8;
            float inv = 1f / Grid.Dist[dir], back = Math.Max(0.5f, 0.5f * Features.ReferenceCellM / cm);
            hx = -Grid.DX[dir] * inv;
            hz = -Grid.DY[dir] * inv;
            x = (i % n - back * hx) * cm;
            z = (i / n - back * hz) * cm;
        }

        sealed class Builder
        {
            public GeneratedWorld W;
            public TerrainDetail Detail;
            public float Cm;
            public List<FeatureEdit> Out;
            public int Start;
            public CaveClass C;
            public Rng R, Width;
            public List<CaveSite> Sites;
            public CaveGraph G;
            public float Grain;
            public int RoomShape;
            public float CellMin, CellMax;
            public float Roof = Features.CaveRoof, Seal = float.NaN;
            public bool Shallow;
            readonly List<int> parents = new List<int>();
            CaveRock rock;

            float Ground(float x, float z) => Detail.HeightAt(x / Cm, z / Cm);

            bool Covered(float x, float cy, float z, float r) => Ground(x, z) >= cy + r + Roof;

            public bool Build()
            {
                if (Sites.Count == 0) return false;
                int first = GeoFields.PickCaveSite(Sites, R.NextFloat());
                if (!Mouth(Sites[first].Mouth, out var m)) return false;
                Sites.RemoveAt(first);
                G.Nodes.Add(m);
                float len = R.Range(C.EdgeMin, C.EdgeMax), grade = R.Range(-0.3f, 1f) * Grade;
                len = Math.Max(len, C.RadiusMax + Roof + MouthM + PieceM * 0.5f);
                var n1 = new CaveNode { X = m.X + m.Hx * len, Z = m.Z + m.Hz * len, Y = m.Y - len * grade, Hx = m.Hx, Hz = m.Hz };
                if (!Link(0, n1, true)) return false;
                if (C.Hall) return BuildHall();
                return Branch(true);
            }

            public bool Breach(CaveNode m)
            {
                G.Nodes.Add(m);
                float len = Math.Max(R.Range(C.EdgeMin, C.EdgeMax), C.RadiusMax + Roof + MouthM + PieceM * 0.5f);
                var n1 = new CaveNode { X = m.X + m.Hx * len, Z = m.Z + m.Hz * len, Y = m.Y - len * 0.95f * Grade, Hx = m.Hx, Hz = m.Hz };
                return Link(0, n1, true) && Branch(false);
            }

            public bool Bore(float ax, float az, float bx, float bz, float socketM, float spanM)
            {
                float dx = bx - ax, dz = bz - az, len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len <= 1f) return false;
                float hx = dx / len, hz = dz / len, sink = 0.05f * (C.RadiusMin + C.RadiusMax) * Features.CaveHollow;
                float ya = Ground(ax, az) - sink, yb = Ground(bx, bz) - sink;
                int seg = Math.Max(2, (int)Math.Round(len / spanM));
                for (int k = 0; k <= seg; k++)
                {
                    float t = k / (float)seg;
                    G.Nodes.Add(new CaveNode { X = ax + dx * t, Y = ya + (yb - ya) * t, Z = az + dz * t, Hx = k == seg ? -hx : hx, Hz = k == seg ? -hz : hz, Entrance = k == 0 || k == seg });
                }
                if (!Edge(0, 1, true)) return false;
                for (int k = 1; k + 1 < seg; k++) if (!Edge(k, k + 1, false)) return false;
                if (!Edge(seg, seg - 1, true)) return false;
                if (len < socketM) return true;
                for (int k = 1; k < seg; k++)
                {
                    float side = k % 2 == 0 ? 1f : -1f, big = R.Range(C.ChamberMin, C.ChamberMax);
                    Room(G.Nodes[k], -hz * side, hx * side, big * 0.6f, big);
                }
                return true;
            }

            bool Branch(bool entrances)
            {
                int want = C.MinNodes + (int)(R.NextFloat() * (C.MaxNodes - C.MinNodes + 1));
                var kids = new List<int> { 0, 0 };
                for (int tries = want * Tries; G.Nodes.Count - 1 < want && tries > 0; tries--)
                {
                    int p = 1 + (int)(R.NextFloat() * (G.Nodes.Count - 1));
                    var a = G.Nodes[p];
                    float hx = a.Hx, hz = a.Hz;
                    Turn(ref hx, ref hz, R.Range(-1f, 1f) * C.Turn * (kids[p] > 0 ? 2.5f : 1f));
                    float l = R.Range(C.EdgeMin, C.EdgeMax), g = R.Range(-0.6f, 1f) * Grade;
                    var b = new CaveNode { X = a.X + hx * l, Z = a.Z + hz * l, Y = a.Y - l * g, Hx = hx, Hz = hz };
                    if (Near(b, 0.6f * C.EdgeMin)) continue;
                    if (!Link(p, b, false)) continue;
                    kids[p]++;
                    kids.Add(0);
                }
                if (G.Nodes.Count - 1 < C.MinNodes) return false;
                for (int k = 1; k < G.Nodes.Count; k++)
                    if (R.NextFloat() < C.ChamberChance) Chamber(G.Nodes[k]);
                for (int tries = C.Loops * Tries, made = 0; made < C.Loops && tries > 0; tries--)
                {
                    int i = 1 + (int)(R.NextFloat() * (G.Nodes.Count - 1)), j = 1 + (int)(R.NextFloat() * (G.Nodes.Count - 1));
                    if (i == j || Linked(i, j)) continue;
                    var a = G.Nodes[i];
                    var b = G.Nodes[j];
                    float d = Plan(a, b);
                    if (d < 0.6f * C.EdgeMin || d > 1.6f * C.EdgeMax || Math.Abs(a.Y - b.Y) > 0.9f * Grade * d) continue;
                    if (Edge(i, j, false)) made++;
                }
                for (int tries = entrances ? (C.Entrances - 1) * Tries : 0, made = 1; made < C.Entrances && tries > 0 && Sites.Count > 0; tries--)
                    if (Entrance(false)) made++;
                return true;
            }

            bool BuildHall()
            {
                float rh = R.Range(C.HallMin, C.HallMax), hole = rh * Features.CaveHollow;
                var porch = G.Nodes[1];
                float l = rh + PorchM, g = R.Range(0f, 1f) * Grade;
                var hall = new CaveNode { X = porch.X + porch.Hx * l, Z = porch.Z + porch.Hz * l, Y = porch.Y - l * g, Hx = porch.Hx, Hz = porch.Hz, Hall = true };
                if (!Covered(hall.X, hall.Y + hole, hall.Z, rh)) return false;
                if (!Link(1, hall, false)) return false;
                int mark = Out.Count;
                if (!Hollow(hall, rh)) return false;
                int made = 1;
                for (int tries = (C.Entrances - 1) * Tries; made < C.Entrances && tries > 0 && Sites.Count > 0; tries--)
                    if (Entrance(true)) made++;
                if (made < 2) return false;
                Bridges(hall, rh, hole, mark);
                return true;
            }

            bool Hollow(CaveNode hall, float rh)
            {
                float hx = hall.Hx, hz = hall.Hz, px = -hz, pz = hx;
                return Room(hall, hx, hz, 0.9f * rh, rh) && Room(hall, -hx, -hz, 0.9f * rh, rh) && Room(hall, px, pz, 0.4f * rh, rh) && Room(hall, -px, -pz, 0.4f * rh, rh);
            }

            void Bridges(CaveNode hall, float rh, float hole, int mark)
            {
                int bridges = 0;
                for (int tries = C.Bridges * Tries; bridges < C.Bridges && tries > 0; tries--)
                    if (Bridge(hall, rh, hole, mark)) bridges++;
            }

            public bool Lay(CaveSketch s)
            {
                foreach (var n in s.Nodes) G.Nodes.Add(new CaveNode { X = n.X, Y = n.Y, Z = n.Z, Hx = n.Hx, Hz = n.Hz, Entrance = n.Entrance, Hall = n.Hall });
                for (int k = 0; k + 1 < s.Edges.Count; k += 2)
                {
                    int a = s.Edges[k], b = s.Edges[k + 1];
                    if (G.Nodes[b].Entrance) { int t = a; a = b; b = t; }
                    if (!Edge(a, b, G.Nodes[a].Entrance)) return false;
                }
                foreach (var hall in G.Nodes)
                {
                    if (!hall.Hall) continue;
                    float rh = R.Range(C.HallMin, C.HallMax), hole = rh * Features.CaveHollow;
                    if (!Covered(hall.X, hall.Y + hole, hall.Z, rh)) return false;
                    int mark = Out.Count;
                    if (!Hollow(hall, rh)) return false;
                    Bridges(hall, rh, hole, mark);
                }
                foreach (int k in s.Chambers) Chamber(G.Nodes[k]);
                return true;
            }

            bool Bridge(CaveNode hall, float rh, float hole, int hallFrom)
            {
                float rb = R.Range(C.BridgeMin, C.BridgeMax), o = R.Range(0.45f, 0.85f) * rh, lift = R.Range(0.85f, 1.1f), sag = R.Range(-0.08f, 0.08f) * rb;
                float half = hole + 2f * rb, hx = hall.Hx, hz = hall.Hz, px = -hz, pz = hx;
                float cx = hall.X + hx * o, cz = hall.Z + hz * o, cy = hall.Y + hole * lift;
                var e = new FeatureEdit
                {
                    Kind = FeatureEdit.Add, Shape = FeatureEdit.Bridge, R = rb, N = 0.1f * rb, S = R.NextFloat(),
                    Ax = cx - px * half, Ay = cy + sag, Az = cz - pz * half,
                    Bx = cx + px * half, By = cy - sag, Bz = cz + pz * half,
                };
                if (!Features.Inside(e, Cm)) return false;
                float clear = rb + Walk.Height + BridgeClearM;
                for (int q = Start; q < Out.Count; q++)
                {
                    var c = Out[q];
                    if (c.Kind != FeatureEdit.Carve || (q >= hallFrom && q < hallFrom + 4)) continue;
                    for (int t = 1; t < 8; t++)
                    {
                        float f = t / 8f;
                        if (SegmentDistance(c, e.Ax + (e.Bx - e.Ax) * f, e.Ay + (e.By - e.Ay) * f, e.Az + (e.Bz - e.Az) * f) < clear + c.R * Features.CaveHollow) return false;
                    }
                }
                Out.Add(e);
                var items = Out.GetRange(Start, Out.Count - Start).ToArray();
                if (Array.TrueForAll(items, x => x.Shape != FeatureEdit.Bridge || BridgeFault(Detail, items, x) == null)) return true;
                Out.RemoveAt(Out.Count - 1);
                return false;
            }

            bool Entrance(bool hall)
            {
                float rh = 0f;
                if (hall) for (int q = Start; q < Out.Count; q++) if (FeatureEdit.IsRoom(Out[q].Shape)) rh = Math.Max(rh, Out[q].R);
                var fit = new List<int>();
                for (int q = 0; q < Sites.Count; q++)
                    if (Aim(Sites[q].Mouth, hall, rh, out _, out _, out _)) fit.Add(q);
                if (fit.Count == 0) { Sites.Clear(); return false; }
                int k = fit[(int)(R.NextFloat() * fit.Count)];
                Aim(Sites[k].Mouth, hall, rh, out var m, out int target, out var porch);
                Sites.RemoveAt(k);
                var to = G.Nodes[target];
                if (hall)
                {
                    int mark = Out.Count, nodes = G.Nodes.Count, edges = G.Edges.Count;
                    G.Nodes.Add(porch);
                    if (!Edge(nodes, target, false) || !EntranceEdge(m, nodes))
                    {
                        Out.RemoveRange(mark, Out.Count - mark);
                        G.Nodes.RemoveRange(nodes, G.Nodes.Count - nodes);
                        G.Edges.RemoveRange(edges, G.Edges.Count - edges);
                        return false;
                    }
                    return true;
                }
                return EntranceEdge(m, target);
            }

            bool Aim(int code, bool hall, float rh, out CaveNode m, out int target, out CaveNode porch)
            {
                Mouth(code, out m);
                porch = null;
                target = -1;
                float best = float.MaxValue;
                for (int q = 1; q < G.Nodes.Count; q++)
                {
                    var t = G.Nodes[q];
                    if (hall != t.Hall) continue;
                    float d = Plan(m, t);
                    if (d < best) { best = d; target = q; }
                }
                if (target < 0) return false;
                var to = G.Nodes[target];
                if (!hall) return Reachable(m, to);
                float dx = m.X - to.X, dz = m.Z - to.Z;
                if (best <= 0f) return false;
                float l = rh + PorchM;
                porch = new CaveNode { X = to.X + dx / best * l, Z = to.Z + dz / best * l, Y = to.Y, Hx = -dx / best, Hz = -dz / best };
                return Reachable(m, porch);
            }

            bool Reachable(CaveNode m, CaveNode t)
            {
                float d = Plan(m, t), dx = t.X - m.X, dz = t.Z - m.Z;
                if (d < C.EdgeMin || d > 3f * C.EdgeMax) return false;
                if (dx * m.Hx + dz * m.Hz < 0.3f * d) return false;
                return Math.Abs(m.Y - t.Y) <= 0.9f * Grade * d;
            }

            bool EntranceEdge(CaveNode m, int target)
            {
                int at = G.Nodes.Count;
                G.Nodes.Add(m);
                if (Edge(at, target, true)) return true;
                G.Nodes.RemoveAt(at);
                return false;
            }

            bool Mouth(int code, out CaveNode m)
            {
                Foot(code, W.Config.Size, Cm, out float x, out float z, out float hx, out float hz);
                m = new CaveNode { X = x, Z = z, Y = Ground(x, z) - 0.05f * (C.RadiusMin + C.RadiusMax) * Features.CaveHollow, Hx = hx, Hz = hz, Entrance = true };
                return true;
            }

            bool Near(CaveNode b, float d)
            {
                foreach (var o in G.Nodes) if (Plan(o, b) < d) return true;
                return false;
            }

            bool Linked(int i, int j)
            {
                foreach (var e in G.Edges) if ((e.A == i && e.B == j) || (e.A == j && e.B == i)) return true;
                return false;
            }

            static float Plan(CaveNode a, CaveNode b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

            bool Link(int from, CaveNode b, bool mouth)
            {
                int at = G.Nodes.Count;
                G.Nodes.Add(b);
                if (Edge(from, at, mouth)) return true;
                G.Nodes.RemoveAt(at);
                return false;
            }

            bool Edge(int ia, int ib, bool mouth)
            {
                var a = G.Nodes[ia];
                var b = G.Nodes[ib];
                float dx = b.X - a.X, dz = b.Z - a.Z, len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len <= 1f || Math.Abs(b.Y - a.Y) > Grade * len) return false;
                float r = Width.Range(C.RadiusMin, C.RadiusMax), px = -dz / len, pz = dx / len, open = r + Roof, ground = mouth ? (float.IsNaN(Seal) ? Ground(a.X, a.Z) : Seal) : 0f;
                var ts = new List<float> { 0f };
                float t0 = 0f;
                if (mouth)
                {
                    t0 = Math.Min(1f, (open + MouthM) / len);
                    ts.Add(t0);
                }
                int pieces = Math.Max(t0 < 1f ? 1 : 0, (int)Math.Ceiling((1f - t0) * len / PieceM));
                if (!mouth) pieces = Math.Max(2, pieces);
                for (int s = 1; s <= pieces; s++) ts.Add(t0 + (1f - t0) * s / pieces);
                var pts = new float[ts.Count * 3];
                for (int s = 0; s < ts.Count; s++)
                {
                    float t = ts[s], j = s == 0 || s == ts.Count - 1 || (mouth && s == 1) ? 0f : R.Range(-1f, 1f) * C.Warp * PieceM;
                    pts[s * 3] = a.X + dx * t + px * j;
                    pts[s * 3 + 1] = a.Y + (b.Y - a.Y) * t;
                    pts[s * 3 + 2] = a.Z + dz * t + pz * j;
                }
                int mark = Out.Count;
                for (int s = 0; s + 1 < ts.Count; s++)
                {
                    var e = Carve(FeatureEdit.Cave, r, pts[s * 3], pts[s * 3 + 1], pts[s * 3 + 2], pts[s * 3 + 3], pts[s * 3 + 4], pts[s * 3 + 5], C.Lumps * r).Finer();
                    if (!Fits(e, mouth && Shallow ? float.MaxValue : mouth && s == 0 ? open : 0f, ground) || mouth && Shallow && s == 0 && Ground(e.Bx, e.Bz) < e.By + e.R) { Out.RemoveRange(mark, Out.Count - mark); return false; }
                    Out.Add(e);
                }
                G.Edges.Add(new CaveEdge { A = ia, B = ib, R = r, Points = pts });
                return true;
            }

            void Chamber(CaveNode at)
            {
                float big = RoomShape == FeatureEdit.CrystalCell ? R.Range(CellMin, CellMax) : R.Range(C.ChamberMin, C.ChamberMax), reach = big * 0.6f;
                Room(at, at.Hx, at.Hz, reach, big);
            }

            bool Room(CaveNode at, float hx, float hz, float reach, float r)
            {
                var e = Carve(RoomShape, r, at.X, at.Y, at.Z, at.X + hx * reach, at.Y, at.Z + hz * reach, C.RoomLumps * r);
                if (!Covered(at.X, e.Ay, at.Z, r) || !Fits(e, 0f, 0f)) return false;
                Out.Add(e);
                return true;
            }

            FeatureEdit Carve(int shape, float r, float ax, float af, float az, float bx, float bf, float bz, float lumps)
            {
                float lift = r * Features.CaveHollow;
                var e = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = shape, R = r, Ax = ax, Ay = af + lift, Az = az, Bx = bx, By = bf + lift, Bz = bz, N = lumps, S = R.NextFloat(), F = Grain };
                (rock ??= new CaveRock(W, G.Nodes[0].X, G.Nodes[0].Z)).Set(ref e);
                return e;
            }

            bool Fits(FeatureEdit e, float open, float ground)
            {
                float ex = e.Bx - e.Ax, ez = e.Bz - e.Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
                int steps = Math.Max(2, (int)Math.Ceiling(len / Features.RoofSampleM));
                for (int t = 1; t <= steps; t++)
                {
                    float f = t / (float)steps, x = e.Ax + ex * f, z = e.Az + ez * f;
                    if (f * len < open && Ground(x, z) >= ground) continue;
                    if (!Covered(x, e.Ay + (e.By - e.Ay) * f, z, e.R)) return false;
                }
                if (!Features.Inside(e, Cm) || Wet(W, e)) return false;
                for (int q = Start; q < Out.Count; q++)
                {
                    var o = Out[q];
                    if (o.Kind != FeatureEdit.Carve || Joined(o, e)) continue;
                    if (Over(o, e) || Over(e, o)) return false;
                }
                return true;
            }
        }

        public const float DripPerM = 1f / 5f, DripClearM = 2.5f, PassM = 1.5f, BridgeKeepM = 6f, DripGapM = 4f, ColumnGapM = 14f, HeadroomM = 0.7f;
        public const float ColumnChance = 0.12f, FlowPerM = 1f / 8f, FlowReachM = 9f, FlowWallM = 1f;

        public const float DripSoluble = 0.3f, DripEditM = 2f, DripEditPerM = 1f / 6f, DripMiteMostM = 5f, DripHangMostM = 7f, DripRootM = 0.5f, DripTipM = 0.2f, DripNearM = 1f;
        public const float DripCurtainShare = 0.2f, DripMiteShare = 0.55f, DripPairShare = 0.4f, DripJoinShare = 0.35f, DripBrokenShare = 0.2f, DripLean = 0.15f, DripCurtainStepM = 0.7f, DripHallPerM2 = 1f / 12f, DripHallReach = 0.8f, DripMiteLean = 0.4f;
        public const int DripClusterMost = 3, DripCurtainMost = 7, DripCrackFew = 5, DripCrackMost = 13, DripLowTries = 5;
        public const float DripHangKeep = 0.5f, DripLowRoomM = 2.2f, DripCrackM = 6f, DripCrackWideM = 0.45f, DripSlim = 0.06f, DripSlimFat = 0.05f, DripSlimLeastM = 0.45f, DripSlimMostM = 1.1f, DripSharpShare = 0.15f, DripSharpP = 0.62f, DripStubP = 0.4f, DripBluntP = 0.2f, DripBluntVary = 0.15f;

        public static bool Dissolves(FeatureEdit c, float x, float y, float z) => c.Fabricked && c.FabricAt(x, y, z).Soluble >= DripSoluble;

        public static bool Touches(FeatureEdit c, float x, float y, float z) => Reach3(c, x, y, z) + c.HoleR - c.R <= DripNearM;

        public static bool Dissolves(IList<FeatureEdit> items, int from, int to, float x, float y, float z)
        {
            for (int q = from; q < to; q++)
                if (items[q].CaveCarve && Touches(items[q], x, y, z) && Dissolves(items[q], x, y, z)) return true;
            return false;
        }

        public static bool Dissolves(IList<FeatureEdit> items, int from, int to, FeatureEdit e) => Dissolves(items, from, to, e.Ax, e.Ay, e.Az) || Dissolves(items, from, to, 0.5f * (e.Ax + e.Bx), 0.5f * (e.Ay + e.By), 0.5f * (e.Az + e.Bz)) || Dissolves(items, from, to, e.Bx, e.By, e.Bz);

        public static int NearestCarve(IList<FeatureEdit> items, int from, int to, float x, float y, float z)
        {
            float best = float.MaxValue;
            int near = -1;
            for (int q = from; q < to; q++)
            {
                if (!items[q].CaveCarve) continue;
                float r = Reach3(items[q], x, y, z);
                if (r < best) { best = r; near = q; }
            }
            return near;
        }

        internal static float Reach3(FeatureEdit c, float x, float y, float z)
        {
            float ex = c.Bx - c.Ax, ey = c.By - c.Ay, ez = c.Bz - c.Az, ll = ex * ex + ey * ey + ez * ez;
            float px = x - c.Ax, py = y - c.Ay, pz = z - c.Az;
            float t = ll > 0 ? Math.Max(0f, Math.Min(1f, (px * ex + py * ey + pz * ez) / ll)) : 0f;
            float qx = px - t * ex, qy = py - t * ey, qz = pz - t * ez;
            return (float)Math.Sqrt(qx * qx + qy * qy + qz * qz) - c.HoleR;
        }

        static void Speleothems(GeneratedWorld w, TerrainDetail detail, ref Rng r, ref Rng f, List<FeatureEdit> output, int start)
        {
            float cm = w.Config.CellMeters;
            var ground = new DetailGround { Detail = detail };
            var rock = new EditArray { Items = output.GetRange(start, output.Count - start).ToArray() };
            float s = Features.LatticeStepM;
            int end = output.Count;
            var made = new List<FeatureEdit>();
            for (int q = start; q < end; q++)
            {
                var c = output[q];
                if (c.Kind != FeatureEdit.Carve) continue;
                float ex = c.Bx - c.Ax, ez = c.Bz - c.Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
                if (len < 1f) continue;
                float px = -ez / len, pz = ex / len, wf = c.FloorHalf, hole = c.HoleR;
                int tries = Math.Max(1, (int)((len + (FeatureEdit.IsRoom(c.Shape) ? 2f * c.R : 0f)) * DripPerM));
                for (int k = 0; k < tries; k++)
                {
                    float t = r.NextFloat(), u = r.Range(-0.9f, 0.9f) * wf, kind = r.NextFloat(), girth = r.NextFloat(), seed = r.NextFloat();
                    if (kind >= ColumnChance) continue;
                    float x = c.Ax + ex * t + px * u, z = c.Az + ez * t + pz * u, ay = c.Ay + (c.By - c.Ay) * t;
                    if (!Dissolves(c, x, ay, z) || Walk.Solid(ground, rock, s, x, ay - 0.2f * hole, z) >= 0) continue;
                    float floor = Walk.Surface(ground, rock, s, x, z, ay - 0.2f * hole, ay - hole - 6f);
                    if (floor <= ay - hole - 6f) continue;
                    float ceil = Ceiling(ground, rock, s, x, floor + 1f, z, floor + 3f * hole);
                    if (float.IsNaN(ceil)) continue;
                    float gap = ceil - floor;
                    if (gap < DripGapM || gap >= ColumnGapM) continue;
                    var e = new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Speleothem, Ax = x, Az = z, Bx = x, Bz = z, S = seed };
                    e.R = 1.4f + 1.2f * girth;
                    e.Ay = ceil + 1.5f; e.By = floor - 1f; e.T = 0.5f; e.P = 0.55f; e.N = 0.15f * e.R;
                    Drop(e, made, output, ground, rock, s, cm, start, end);
                }
            }
            for (int q = start; q < end; q++)
            {
                var c = output[q];
                if (c.Kind != FeatureEdit.Carve) continue;
                float ex = c.Bx - c.Ax, ez = c.Bz - c.Az, len = (float)Math.Sqrt(ex * ex + ez * ez), hole = c.HoleR;
                int tries = Math.Max(1, (int)((len + (FeatureEdit.IsRoom(c.Shape) ? 2f * c.R : 0f)) * FlowPerM));
                for (int k = 0; k < tries; k++)
                {
                    float t = f.NextFloat(), dx = f.Range(-1f, 1f), dz = f.Range(-1f, 1f), girth = f.NextFloat(), tall = f.NextFloat(), pinch = f.NextFloat(), seed = f.NextFloat();
                    float dl = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (dl < 0.2f) continue;
                    dx /= dl; dz /= dl;
                    float x = c.Ax + ex * t, z = c.Az + ez * t, ay = c.Ay + (c.By - c.Ay) * t;
                    if (!Dissolves(c, x, ay, z) || Walk.Solid(ground, rock, s, x, ay - 0.2f * hole, z) >= 0) continue;
                    float floor = Walk.Surface(ground, rock, s, x, z, ay - 0.2f * hole, ay - hole - 6f);
                    if (floor <= ay - hole - 6f) continue;
                    float ceil = Ceiling(ground, rock, s, x, floor + 1f, z, floor + 3f * hole);
                    if (float.IsNaN(ceil) || ceil - floor < DripGapM) continue;
                    float wall = -1f;
                    for (float d = 0.5f; d < FlowReachM; d += 0.25f)
                        if (Walk.Solid(ground, rock, s, x + dx * d, floor + FlowWallM, z + dz * d) >= 0) { wall = d; break; }
                    if (wall < 0f) continue;
                    var e = new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Speleothem, S = seed };
                    e.R = 0.9f + 0.9f * girth;
                    float wx = x + dx * (wall + 0.25f * e.R), wz = z + dz * (wall + 0.25f * e.R);
                    e.Ax = wx; e.Az = wz; e.Bx = wx; e.Bz = wz;
                    e.Ay = floor + Math.Min(0.8f * (ceil - floor), 2.5f + 3f * tall); e.By = floor - 0.5f;
                    e.T = 0f; e.P = 0.55f + 0.3f * pinch; e.N = 0.25f * e.R;
                    Drop(e, made, output, ground, rock, s, cm, start, end);
                }
            }
            ulong key = Rng.Stream(w.Config.Seed, "cave-dripstone").NextU64();
            for (int q = start; q < end; q++)
            {
                var c = output[q];
                if (c.Kind != FeatureEdit.Carve || !c.Fabricked) continue;
                float ex = c.Bx - c.Ax, ez = c.Bz - c.Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
                bool hall = FeatureEdit.IsRoom(c.Shape);
                if (len < 1f && !hall) continue;
                float px = len > 0f ? -ez / len : 0f, pz = len > 0f ? ex / len : 1f, wf = c.FloorHalf, hole = c.HoleR;
                var g = new Rng(Rng.Mix(key ^ ObjectField.CarveKey(c)));
                int tries = Math.Max(1, (int)(len * DripEditPerM + (hall ? c.R * c.R * DripHallPerM2 : 0f)));
                for (int k = 0; k < tries; k++)
                {
                    float t = g.NextFloat(), u = g.Range(-0.9f, 0.9f) * wf, kind = g.NextFloat(), grow = g.NextFloat(), fat = g.NextFloat(), pair = g.NextFloat(), join = g.NextFloat(), turn = g.Range(-1f, 1f), turn2 = g.Range(-1f, 1f);
                    int members = 1 + (int)(g.NextU32() % (uint)DripClusterMost);
                    float hx = g.Range(-1f, 1f), hz = g.Range(-1f, 1f);
                    float x = c.Ax + ex * t + (hall ? hx * DripHallReach * c.R : px * u), z = c.Az + ez * t + (hall ? hz * DripHallReach * c.R : pz * u), ay = c.Ay + (c.By - c.Ay) * t;
                    if (!Dissolves(c, x, ay, z) || !Gap(ground, rock, s, x, z, ay, hole, out float floor, out float ceil)) continue;
                    int mine = made.Count;
                    bool mites = hall && kind >= DripCurtainShare && kind < DripCurtainShare + DripMiteShare;
                    if (kind >= DripCurtainShare && !mites)
                    {
                        float keep = g.NextFloat();
                        bool fits = Hangs(output, start, end, x, z, floor, ceil);
                        for (int j = 0; j < DripLowTries; j++)
                        {
                            float t2 = g.NextFloat(), u2 = g.Range(-0.9f, 0.9f) * wf, hx2 = g.Range(-1f, 1f), hz2 = g.Range(-1f, 1f);
                            float x2 = c.Ax + ex * t2 + (hall ? hx2 * DripHallReach * c.R : px * u2), z2 = c.Az + ez * t2 + (hall ? hz2 * DripHallReach * c.R : pz * u2), ay2 = c.Ay + (c.By - c.Ay) * t2;
                            if (!Dissolves(c, x2, ay2, z2) || !Gap(ground, rock, s, x2, z2, ay2, hole, out float f2, out float c2) || (fits && c2 - ay2 >= ceil - ay) || !Hangs(output, start, end, x2, z2, f2, c2)) continue;
                            x = x2; z = z2; ay = ay2; floor = f2; ceil = c2; fits = true;
                        }
                        if (!fits || (!hall && keep >= DripHangKeep)) continue;
                        float dl = (float)Math.Sqrt(turn * turn + turn2 * turn2) + 1e-3f, cx = turn / dl, cz = turn2 / dl, half = 0.5f * DripCrackM * (0.5f + 0.5f * fat);
                        int crowd = DripCrackFew + (int)(g.NextU32() % (uint)(DripCrackMost - DripCrackFew + 1));
                        for (int m = 0; m < crowd; m++)
                        {
                            float along = g.Range(-1f, 1f) * half, across = g.Range(-1f, 1f) * DripCrackWideM, thin = g.NextFloat(), broken = g.NextFloat(), sharp = g.NextFloat(), lx = g.Range(-1f, 1f), lz = g.Range(-1f, 1f), seed = g.NextFloat();
                            float mx = x + cx * along - cz * across, mz = z + cz * along + cx * across;
                            if (!Gap(ground, rock, s, mx, mz, ay, hole, out float mf, out float mc)) continue;
                            float most = Math.Min(DripHangMostM, mc - mf - Walk.Height - HeadroomM - DripTipM);
                            float tilt = 0.5f * DripLean * DripHangMostM, bx = mx + tilt * lx, bz = mz + tilt * lz;
                            float h = Math.Min(Math.Min(most, PassRoom(output, start, end, bx, bz, mc, 1.12f * Slim(DripHangMostM, thin))), DripEditM + (most - DripEditM) * grow * (0.25f + 0.75f * thin) * (1f - 0.5f * Math.Abs(along) / half));
                            bool stub = broken < DripBrokenShare;
                            if (stub) h = Math.Max(DripEditM, 0.6f * h);
                            if (h < DripEditM) continue;
                            Drop(Drip(mx, mz, mc, -h, Slim(h, thin), 0.5f * DripLean * h * lx, 0.5f * DripLean * h * lz, stub ? DripStubP : sharp < DripSharpShare ? DripSharpP : DripBluntP + DripBluntVary * sharp, seed), made, output, ground, rock, s, cm, start, end, mine);
                        }
                        continue;
                    }
                    if (kind < DripCurtainShare)
                    {
                        float dl = (float)Math.Sqrt(turn * turn + turn2 * turn2) + 1e-3f, cx = turn / dl, cz = turn2 / dl, most = Math.Min(DripHangMostM, ceil - floor - Walk.Height - HeadroomM - DripTipM);
                        int folds = 3 + (int)(g.NextU32() % (uint)(DripCurtainMost - 2));
                        for (int i = 0; i < folds; i++)
                        {
                            float wave = g.NextFloat(), mx = x + cx * i * DripCurtainStepM, mz = z + cz * i * DripCurtainStepM;
                            float h = Math.Min(most, DripEditM + (most - DripEditM) * grow * (0.5f + 0.5f * wave) * (1f - Math.Abs(2f * i / (folds - 1f) - 1f) * 0.5f));
                            if (h < DripEditM || !Gap(ground, rock, s, mx, mz, ay, hole, out _, out float top)) continue;
                            Drop(Drip(mx, mz, top, -h, 0.5f + 0.15f * wave, 0f, 0f, DripSharpP, g.NextFloat()), made, output, ground, rock, s, cm, start, end, mine);
                        }
                        continue;
                    }
                    for (int m = 0; m < members; m++)
                    {
                        float ox = g.Range(-1f, 1f), oz = g.Range(-1f, 1f), lx = g.Range(-1f, 1f), lz = g.Range(-1f, 1f), thin = g.NextFloat(), broken = g.NextFloat(), seed = g.NextFloat(), seed2 = g.NextFloat();
                        float share = m == 0 ? 1f : 0.35f + 0.45f * thin, mx = x, mz = z;
                        if (m > 0)
                        {
                            float rr = 1.2f * (DripEditM + 2f) * (0.16f + 0.12f * fat);
                            mx += ox * rr; mz += oz * rr;
                            if (!Gap(ground, rock, s, mx, mz, ay, hole, out floor, out ceil)) continue;
                        }
                        float gap = ceil - floor;
                        float most = Math.Min(DripMiteMostM, 0.6f * gap), h = Math.Min(most, (DripEditM + (most - DripEditM) * grow * grow) * (m == 0 ? 1f : 0.6f + 0.4f * thin));
                        bool stub = broken < DripBrokenShare;
                        if (stub) h = Math.Max(DripEditM, 0.6f * h);
                        if (h < DripEditM) continue;
                        float rad = Math.Max(0.5f, Math.Min(2.2f, h * (0.16f + 0.12f * fat) * share));
                        float tilt = Math.Min(DripLean * h, DripMiteLean * rad), leanX = tilt * lx, leanZ = tilt * lz;
                        var e = Drip(mx, mz, floor, h, rad, leanX, leanZ, stub ? DripStubP : DripSharpP, seed);
                        if (!Drop(e, made, output, ground, rock, s, cm, start, end, mine) || m > 0 || pair >= DripPairShare) continue;
                        float reach = ceil - floor - h + (join < DripJoinShare ? 0.3f : -0.5f - 1.5f * join);
                        if (reach < DripEditM || reach > DripHangMostM) continue;
                        var above = Drip(e.Bx, e.Bz, ceil, -reach, Slim(reach, fat), 0f, 0f, DripBluntP + DripBluntVary * thin, seed2);
                        Drop(above, made, output, ground, rock, s, cm, start, end, mine);
                    }
                }
            }
            output.AddRange(made);
        }

        static bool Gap(DetailGround ground, EditArray rock, float s, float x, float z, float ay, float hole, out float floor, out float ceil)
        {
            ceil = float.NaN;
            floor = float.NaN;
            if (Walk.Solid(ground, rock, s, x, ay - 0.2f * hole, z) >= 0) return false;
            floor = Walk.Surface(ground, rock, s, x, z, ay - 0.2f * hole, ay - hole - 6f);
            if (floor <= ay - hole - 6f) return false;
            ceil = Ceiling(ground, rock, s, x, floor + 1f, z, floor + 3f * hole);
            return !float.IsNaN(ceil) && ceil - floor >= DripGapM;
        }

        static float Slim(float h, float fat) => Math.Max(DripSlimLeastM, Math.Min(DripSlimMostM, h * (DripSlim + DripSlimFat * fat)));

        static FeatureEdit Drip(float x, float z, float root, float h, float rad, float leanX, float leanZ, float taper, float seed)
        {
            float up = Math.Sign(h), len = Math.Abs(h);
            return new FeatureEdit
            {
                Kind = FeatureEdit.Add, Shape = FeatureEdit.Speleothem, S = seed, R = rad, T = 1f, P = taper, N = 0.12f * rad,
                D = 0.06f + 0.08f * seed, F = Math.Max(2f, len / 0.7f),
                Ax = x, Az = z, Ay = root - up * DripRootM, Bx = x + leanX, Bz = z + leanZ, By = root + h
            };
        }

        public const int PoolTries = 4, PoolHallMost = 2;
        public const float PoolChamberChance = 0.6f, PoolHallChance = 1f, PoolChamberMinR = 2.5f, PoolChamberMaxR = 5f, PoolHallMinR = 7f, PoolHallMaxR = 11f;
        public const float LavaMinR = 0.8f, LavaMaxR = 1.8f, LavaAlong = 0.6f;
        public const float PoolMinDepthM = 0.5f, PoolMaxDepthM = 1f, PoolDipM = 0.06f, PoolTopM = 1f, PoolBank = 1.5f, PoolRound = 0.3f, PoolFlatM = 0.6f, PoolSealM = 1f, PoolKeepM = 2f;

        public static float PoolReach(float r, float level, float top) => r + PoolBank * (top - PoolRound - level) + PoolRound;

        public const float SkylightMinRockM = 3f, SkylightLump = 0.05f, SkylightSinkM = 1f;
        public const int SkylightProbes = 10;

        public static float ShaftR(float open) => open / Features.CaveHollow;

        static void Skylight(GeneratedWorld w, TerrainDetail detail, CaveLibrary lib, CaveGraph g, ref Rng r, List<FeatureEdit> output, int start)
        {
            float roll = r.NextFloat(), seed = r.NextFloat();
            if (roll >= lib.SkylightChance) return;
            var ground = new DetailGround { Detail = detail };
            var items = output.GetRange(start, output.Count - start).ToArray();
            var rock = new EditArray { Items = items };
            float s = Features.LatticeStepM, cm = w.Config.CellMeters, R = ShaftR(lib.SkylightRadiusM), best = float.MaxValue;
            FeatureEdit pick = default;
            foreach (var n in g.Nodes)
            {
                if (n.Entrance) continue;
                foreach (var c in items)
                {
                    if (!FeatureEdit.IsRoom(c.Shape) || !Same(c.Ax, c.Az, n.X, n.Z)) continue;
                    float ex = c.Bx - c.Ax, ez = c.Bz - c.Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
                    if (len < 1f) continue;
                    for (int k = 0; k < SkylightProbes; k++)
                    {
                        float along = r.Range(0.1f, 0.9f), side = r.Range(-0.5f, 0.5f) * c.FloorHalf;
                        float x = c.Ax + ex * along - ez / len * side, z = c.Az + ez * along + ex / len * side;
                        float surface = ObjectField.GroundAt(detail, cm, x, z);
                        if (Walk.Solid(ground, rock, s, x, c.Ay, z) >= 0) continue;
                        float roof = Ceiling(ground, rock, s, x, c.Ay, z, surface + 1f), depth = surface - roof;
                        if (float.IsNaN(roof) || depth < SkylightMinRockM || depth > lib.SkylightDepthM || depth >= best) continue;
                        var e = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Shaft, R = R, Ax = x, Ay = roof - SkylightSinkM, Az = z, Bx = x, By = surface + R, Bz = z, N = SkylightLump * R, S = seed }.Finer();
                        if (!Features.Inside(e, cm) || !Features.DryAt(w, x / cm, z / cm) || !Features.DryAt(w, (x + R) / cm, z / cm) || !Features.DryAt(w, (x - R) / cm, z / cm)
                            || !Features.DryAt(w, x / cm, (z + R) / cm) || !Features.DryAt(w, x / cm, (z - R) / cm) || !InChamber(items, x, e.Ay, z)) continue;
                        best = depth;
                        pick = e;
                    }
                }
            }
            if (best < float.MaxValue) output.Add(pick);
        }

        public static bool SkylightOpen(GeneratedWorld w, TerrainDetail detail, FeatureEdit e, float depthM)
        {
            float cm = w.Config.CellMeters, surface = ObjectField.GroundAt(detail, cm, e.Ax, e.Az);
            return e.Shape == FeatureEdit.Shaft && e.By - e.R >= surface - 0.01f && surface - e.Ay <= depthM + SkylightSinkM + 0.01f && Features.DryAt(w, e.Ax / cm, e.Az / cm);
        }

        static void Pools(TerrainDetail detail, CaveGraph g, ref Rng r, List<FeatureEdit> output, int start)
        {
            var ground = new DetailGround { Detail = detail };
            var rock = new EditArray { Items = output.GetRange(start, output.Count - start).ToArray() };
            float s = Features.LatticeStepM;
            var rooms = new List<FeatureEdit>();
            var made = new List<FeatureEdit>();
            foreach (var n in g.Nodes)
            {
                float roll = r.NextFloat();
                ulong tries = r.NextU64();
                if (n.Entrance || roll >= (n.Hall ? PoolHallChance : PoolChamberChance)) continue;
                rooms.Clear();
                for (int q = start; q < output.Count; q++)
                    if (FeatureEdit.IsRoom(output[q].Shape) && Same(output[q].Ax, output[q].Az, n.X, n.Z)) rooms.Add(output[q]);
                if (rooms.Count == 0) continue;
                var t = new Rng(tries);
                int placed = 0, most = n.Hall ? PoolHallMost : 1;
                for (int k = 0; k < PoolTries && placed < most; k++)
                {
                    float size = t.NextFloat(), depth = t.Range(PoolMinDepthM, PoolMaxDepthM), along = t.Range(0.3f, 0.85f), side = t.Range(-1f, 1f), seed = t.NextFloat();
                    var c = rooms[t.Range(0, rooms.Count)];
                    float ex = c.Bx - c.Ax, ez = c.Bz - c.Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
                    if (len < 1f) continue;
                    float rp = g.Obsidian ? LavaMinR + (LavaMaxR - LavaMinR) * size : n.Hall ? PoolHallMinR + (PoolHallMaxR - PoolHallMinR) * size : PoolChamberMinR + (PoolChamberMaxR - PoolChamberMinR) * size;
                    if (g.Obsidian) along = LavaAlong + (1f - LavaAlong) * (along - 0.3f) / 0.55f * 0.85f;
                    float floor = c.Ay - c.HoleR, level = floor - PoolDipM, reach = PoolReach(rp, level, floor + PoolTopM);
                    float lateral = Math.Max(0f, 0.5f * c.FloorHalf - reach) * side;
                    float x = c.Ax + ex * along - ez / len * lateral, z = c.Az + ez * along + ex / len * lateral;
                    var e = PoolDisc(x, z, floor, rp, depth, seed);
                    e.Obsidian = g.Obsidian;
                    if (g.Obsidian && LavaFault(output, start, x, z, BasinReach(e)) != null) continue;
                    if (Seated(ground, rock, s, e, floor, reach, level - depth, output, start, made)) { made.Add(e); placed++; }
                }
            }
            output.AddRange(made);
        }

        public static string LavaFault(IList<FeatureEdit> items, int from, float x, float z, float reach)
        {
            for (int q = from; q < items.Count; q++)
                if (items[q].Shape == FeatureEdit.Cave && Plan(items[q], x, z) < reach + PassM) return $"lava pool at {x:F0},{z:F0} blocks a cave passage";
            return null;
        }

        public static FeatureEdit PoolDisc(float x, float z, float floor, float rp, float depth, float seed)
        {
            float level = floor - PoolDipM, top = floor + PoolTopM, reach = PoolReach(rp, level, top);
            return ObjectField.Disc(FeatureEdit.Carve, x, z, top, level - depth, reach - PoolRound, PoolRound, -PoolBank, 0f, 0f, seed, 0f, 0f).Finer();
        }

        internal static bool Seated(DetailGround ground, EditArray rock, float s, FeatureEdit e, float floor, float reach, float bottom, List<FeatureEdit> output, int start, List<FeatureEdit> made)
        {
            float keep = PoolKeepM;
            for (int q = start; q < output.Count; q++)
            {
                var o = output[q];
                if (o.Shape == FeatureEdit.Bridge && Plan(o, e.Ax, e.Az) < reach + o.R + BridgeKeepM) return false;
            }
            foreach (var o in made)
                if (o.MaxX >= e.MinX - keep && o.MinX <= e.MaxX + keep && o.MaxZ >= e.MinZ - keep && o.MinZ <= e.MaxZ + keep) return false;
            float top = floor + PoolTopM;
            for (int p = -1; p < 8; p++)
            {
                float ux = 0f, uz = 0f;
                if (p >= 0) ObjectField.FanDir(p, 0.70710678f, out ux, out uz);
                for (int ring = 0; ring < 2; ring++)
                {
                    float rr = ring == 0 ? reach + PoolSealM : e.W, x = e.Ax + ux * rr, z = e.Az + uz * rr;
                    if (Walk.Solid(ground, rock, s, x, bottom - PoolSealM, z) < 0) return false;
                    if (ring == 1) continue;
                    if (Walk.Solid(ground, rock, s, x, top, z) >= 0) return false;
                    float g = Walk.Surface(ground, rock, s, x, z, top, bottom - PoolSealM);
                    if (g < floor - 0.5f * PoolDipM || g > floor + PoolFlatM) return false;
                }
            }
            return true;
        }

        public static bool InChamber(IList<FeatureEdit> near, float x, float y, float z)
        {
            foreach (var c in near)
                if (c.Kind == FeatureEdit.Carve && FeatureEdit.IsRoom(c.Shape) && c.Reach(x, y, z, out float dist) && c.Hole(dist) < 0f) return true;
            return false;
        }

        public static bool InCave(IList<FeatureEdit> near, float x, float y, float z)
        {
            foreach (var c in near)
                if (c.Kind == FeatureEdit.Carve && (FeatureEdit.IsRoom(c.Shape) || c.Shape == FeatureEdit.Cave) && c.Reach(x, y, z, out float dist) && c.Hole(dist) < 0f) return true;
            return false;
        }

        public static float BasinTop(FeatureEdit e) => e.Ay + e.H + e.R;

        public static float BasinLevel(FeatureEdit e) => BasinTop(e) - PoolTopM - PoolDipM;

        public static float BasinReach(FeatureEdit e) => e.W - e.T * 2f * e.H + e.R * ((float)Math.Sqrt(1f + e.T * e.T) - 1f) + 2f * e.R;

        public static bool PoolBasin(IList<FeatureEdit> rooms, FeatureEdit e) => e.Kind == FeatureEdit.Carve && e.Shape == FeatureEdit.Spring && e.F == 0f && e.R == PoolRound && e.T == -PoolBank && InCave(rooms, e.Ax, e.Ay + e.H + e.R, e.Az);

        static bool Drop(FeatureEdit e, List<FeatureEdit> made, List<FeatureEdit> output, DetailGround ground, EditArray rock, float s, float cm, int start, int end, int mine = -1)
        {
            if (!Features.Inside(e, cm) || !Dissolves(output, start, end, e) || DripFault(ground, rock, s, e, output, start, end, DripClearM) != null) return false;
            for (int i = 0; i < made.Count; i++)
            {
                var o = made[i];
                if (mine >= 0 && i >= mine) continue;
                float dx = o.Ax - e.Ax, dz = o.Az - e.Az, keep = o.R + e.R;
                if (dx * dx + dz * dz < keep * keep) return false;
            }
            for (int q = start; q < end; q++)
                if (output[q].Shape == FeatureEdit.Spring && Math.Min(e.Ay, e.By) < BasinTop(output[q]) && Plan(output[q], e.Ax, e.Az) < e.R + e.N + PoolSealM) return false;
            made.Add(e);
            return true;
        }

        internal static float Ceiling<TE>(DetailGround g, TE list, float s, float x, float y, float z, float top) where TE : struct, IEditList
        {
            const float probe = 0.5f;
            for (; y < top; y += probe)
            {
                if (Walk.Solid(g, list, s, x, y + probe, z) < 0) continue;
                float lo = y, hi = y + probe;
                for (int i = 0; i < 6; i++)
                {
                    float mid = 0.5f * (lo + hi);
                    if (Walk.Solid(g, list, s, x, mid, z) < 0) lo = mid; else hi = mid;
                }
                return hi;
            }
            return float.NaN;
        }

        public static string DripFault(DetailGround g, EditArray rock, float s, FeatureEdit e, IList<FeatureEdit> items, int from, int to, float clear)
        {
            string at = $"speleothem at {e.Ax:F0},{e.Az:F0}";
            if (Walk.Solid(g, rock, s, e.Ax, e.Ay, e.Az) < 0) return at + " floats free of the rock";
            if (e.T == 1f && Walk.Solid(g, rock, s, e.Bx, e.By, e.Bz) >= 0) return at + " is buried in rock";
            if (e.T == 0f && Walk.Solid(g, rock, s, e.Bx, e.By + 0.5f + FlowWallM, e.Bz) < 0) return at + " stands off the wall";
            bool hangs = e.T == 1f && e.Ay > e.By;
            if (hangs && e.By - Walk.Surface(g, rock, s, e.Bx, e.Bz, e.By, e.By - 40f) < Walk.Height + HeadroomM) return at + " hangs into the walking headroom";
            float reach = e.R + e.N;
            for (int q = from; q < to; q++)
            {
                var c = items[q];
                if (!hangs && c.Shape == FeatureEdit.Cave && Plan(c, e.Ax, e.Az) < reach + clear) return at + " blocks a cave passage";
                if (hangs && c.Shape == FeatureEdit.Cave && Plan(c, e.Bx, e.Bz) < reach + clear && e.By - reach < AxisY(c, e.Bx, e.Bz) + PassM) return at + " hangs into a cave passage";
                if (c.Shape == FeatureEdit.Bridge && Plan(c, e.Ax, e.Az) < reach + c.R + BridgeKeepM) return at + " crowds a rock bridge";
            }
            return null;
        }

        static bool Hangs(List<FeatureEdit> items, int from, int to, float x, float z, float floor, float ceil) =>
            ceil - floor - Walk.Height - HeadroomM - DripTipM >= DripLowRoomM && PassRoom(items, from, to, x, z, ceil, DripSlimMostM) >= DripLowRoomM;

        static float PassRoom(List<FeatureEdit> items, int from, int to, float x, float z, float root, float reach)
        {
            float room = float.MaxValue;
            for (int q = from; q < to; q++)
            {
                var c = items[q];
                if (c.Shape == FeatureEdit.Cave && Plan(c, x, z) < reach + DripClearM) room = Math.Min(room, root - AxisY(c, x, z) - PassM - reach);
            }
            return room;
        }

        static float AxisY(FeatureEdit c, float x, float z)
        {
            float ex = c.Bx - c.Ax, ez = c.Bz - c.Az, ll = ex * ex + ez * ez;
            float t = ll > 0 ? Math.Max(0f, Math.Min(1f, ((x - c.Ax) * ex + (z - c.Az) * ez) / ll)) : 0f;
            return c.Ay + t * (c.By - c.Ay);
        }

        internal static float Plan(FeatureEdit c, float x, float z)
        {
            float ex = c.Bx - c.Ax, ez = c.Bz - c.Az, ll = ex * ex + ez * ez, px = x - c.Ax, pz = z - c.Az;
            float t = ll > 0 ? Math.Max(0f, Math.Min(1f, (px * ex + pz * ez) / ll)) : 0f;
            float qx = px - t * ex, qz = pz - t * ez;
            return (float)Math.Sqrt(qx * qx + qz * qz);
        }

        public const float SettledM = 0.5f, SettledShare = 0.5f, SettledLateral = 0.5f;

        public static void SettledFloor(TerrainDetail detail, FeatureEdit[] rock, ref int probes, ref int settled)
        {
            var g = new DetailGround { Detail = detail };
            var list = new EditArray { Items = rock };
            float s = Features.LatticeStepM;
            foreach (var c in rock)
            {
                if (c.Shape != FeatureEdit.Cave) continue;
                float ex = c.Bx - c.Ax, ez = c.Bz - c.Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
                if (len < 1f) continue;
                float px = -ez / len, pz = ex / len, hole = c.HoleR;
                for (int i = 1; i <= 3; i++)
                {
                    float t = 0.25f * i, cx = c.Ax + ex * t, cz = c.Az + ez * t;
                    float ay = c.Ay + (c.By - c.Ay) * t, top = ay - 0.5f * hole, bottom = ay - hole - 6f;
                    if (Walk.Solid(g, list, s, cx, top, cz) >= 0) continue;
                    float mid = Walk.Surface(g, list, s, cx, cz, top, bottom);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float x = cx + px * side * SettledLateral * hole, z = cz + pz * side * SettledLateral * hole;
                        probes++;
                        if (Walk.Solid(g, list, s, x, top, z) >= 0) continue;
                        if (Math.Abs(Walk.Surface(g, list, s, x, z, top, bottom) - mid) < SettledM) settled++;
                    }
                }
            }
        }

        static void Turn(ref float hx, ref float hz, float t)
        {
            float ox = -hz, oz = hx;
            hx += ox * t; hz += oz * t;
            float l = (float)Math.Sqrt(hx * hx + hz * hz);
            hx /= l; hz /= l;
        }

        internal static bool Same(float ax, float az, float bx, float bz) => Math.Abs(ax - bx) < 1e-2f && Math.Abs(az - bz) < 1e-2f;

        static bool Joined(FeatureEdit o, FeatureEdit e)
            => Same(o.Ax, o.Az, e.Ax, e.Az) || Same(o.Ax, o.Az, e.Bx, e.Bz) || Same(o.Bx, o.Bz, e.Ax, e.Az) || Same(o.Bx, o.Bz, e.Bx, e.Bz);

        static bool Over(FeatureEdit o, FeatureEdit e)
        {
            float ex = e.Bx - e.Ax, ez = e.Bz - e.Az, ox = o.Bx - o.Ax, oz = o.Bz - o.Az, ll = ox * ox + oz * oz;
            float reach = (1f - FeatureEdit.Blend * 0.25f) * o.R, tol = 0.25f * Math.Min(o.R, e.R);
            int steps = Math.Max(2, (int)Math.Ceiling(Math.Sqrt(ex * ex + ez * ez) / Features.RoofSampleM));
            for (int t = 0; t <= steps; t++)
            {
                float f = t / (float)steps, px = e.Ax + ex * f, pz = e.Az + ez * f;
                float u = ll > 0 ? Math.Max(0f, Math.Min(1f, ((px - o.Ax) * ox + (pz - o.Az) * oz) / ll)) : 0f;
                float dx = px - o.Ax - ox * u, dz = pz - o.Az - oz * u;
                if (dx * dx + dz * dz >= reach * reach) continue;
                float fe = e.Ay + (e.By - e.Ay) * f - e.R * Features.CaveHollow, fo = o.Ay + (o.By - o.Ay) * u - o.R * Features.CaveHollow;
                if (Math.Abs(fe - fo) > tol) return true;
            }
            return false;
        }

        static float SegmentDistance(FeatureEdit c, float x, float y, float z)
        {
            float ex = c.Bx - c.Ax, ey = c.By - c.Ay, ez = c.Bz - c.Az, px = x - c.Ax, py = y - c.Ay, pz = z - c.Az;
            float ll = ex * ex + ey * ey + ez * ez;
            float t = ll > 0 ? Math.Max(0f, Math.Min(1f, (px * ex + py * ey + pz * ez) / ll)) : 0f;
            float qx = px - t * ex, qy = py - t * ey, qz = pz - t * ez;
            return (float)Math.Sqrt(qx * qx + qy * qy + qz * qz);
        }

        public static bool Wet(GeneratedWorld w, FeatureEdit e)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, reach = e.R + 0.71f * cm;
            int i0 = Math.Max(0, (int)Math.Floor((Math.Min(e.Ax, e.Bx) - reach) / cm)), i1 = Math.Min(n - 1, (int)Math.Ceiling((Math.Max(e.Ax, e.Bx) + reach) / cm));
            int j0 = Math.Max(0, (int)Math.Floor((Math.Min(e.Az, e.Bz) - reach) / cm)), j1 = Math.Min(n - 1, (int)Math.Ceiling((Math.Max(e.Az, e.Bz) + reach) / cm));
            float fx = e.Bx - e.Ax, fz = e.Bz - e.Az, ll = fx * fx + fz * fz;
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    int c = j * n + i;
                    if (!w.Sea[c] && w.Water.Lake(c) < 0) continue;
                    float qx0 = i * cm - e.Ax, qz0 = j * cm - e.Az;
                    float t = ll > 0 ? Math.Max(0f, Math.Min(1f, (qx0 * fx + qz0 * fz) / ll)) : 0f;
                    float qx = qx0 - t * fx, qz = qz0 - t * fz;
                    if (qx * qx + qz * qz <= reach * reach) return true;
                }
            return false;
        }

        public const float FloorSlope = 0.6f;

        static bool Lined(TerrainDetail detail, List<FeatureEdit> prior, List<FeatureEdit> output, int start, CaveGraph g, bool ice)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                for (int j = start; j < output.Count; j++)
                {
                    if (!output[j].CaveCarve) continue;
                    var x = output[j];
                    if (ice) x.Ice = pass == 0;
                    else x.Obsidian = pass == 0;
                    output[j] = x;
                }
                if (pass == 0 && Sound(detail, Near(prior, output, start), g)) return true;
            }
            return false;
        }

        static bool Sound(TerrainDetail detail, FeatureEdit[] edits, CaveGraph g)
        {
            foreach (var p in edits) if (p.Shape == FeatureEdit.Cave && PathFault(detail, edits, p) != null) return false;
            foreach (var p in edits) if (p.Shape == FeatureEdit.Bridge && BridgeFault(detail, edits, p) != null) return false;
            foreach (var edge in g.Edges) if (Cramped(detail, edits, g, edge) != null) return false;
            return Unreached(detail, edits, g) == null;
        }

        public static string PathFault(TerrainDetail detail, FeatureEdit[] near, FeatureEdit p)
        {
            float s = NearField.NodeStep(1);
            var cols = new DetailColumns { Detail = detail, StepM = s };
            float run = (float)Math.Sqrt((p.Bx - p.Ax) * (p.Bx - p.Ax) + (p.Bz - p.Az) * (p.Bz - p.Az));
            var solid = new EditedSolid<DetailColumns, EditArray> { Columns = cols, Edits = new EditArray { Items = near }, StepM = s };
            int steps = Math.Max(1, (int)Math.Ceiling(run / s)), li = int.MinValue, lk = 0;
            float last = 0;
            for (int t = 0; t <= steps; t++)
            {
                float f = t / (float)steps;
                int i = (int)Math.Round((p.Ax + (p.Bx - p.Ax) * f) / s), k = (int)Math.Round((p.Az + (p.Bz - p.Az) * f) / s);
                if (i == li && k == lk) continue;
                float floor = CaveFloor(solid, i, k, p.Ay + (p.By - p.Ay) * f, s);
                if (float.IsNaN(floor)) return $"cave path at {p.Ax:F0},{p.Az:F0} is blocked at {i * s:F0},{k * s:F0}";
                if (li != int.MinValue)
                {
                    float d = (float)Math.Sqrt((i - li) * (i - li) + (k - lk) * (k - lk)) * s;
                    if (Math.Abs(floor - last) > FloorSlope * d) return $"cave path at {p.Ax:F0},{p.Az:F0} has a {Math.Abs(floor - last):F1} m step at {i * s:F0},{k * s:F0}";
                }
                li = i; lk = k; last = floor;
            }
            return null;
        }

        static float CaveFloor<TSolid>(TSolid solid, int i, int k, float centre, float s) where TSolid : struct, ISolidField
        {
            int j = (int)Math.Round(centre / s);
            if (solid.Density(i, j, k) >= 0) return float.NaN;
            for (int n = 0; n < 64; n++, j--)
            {
                float above = solid.Density(i, j, k), below = solid.Density(i, j - 1, k);
                if (below >= 0) return (j - 1 + below / (below - above)) * s;
            }
            return float.NaN;
        }

        public const float WalkStride = 0.5f, ClearSide = 0.75f, ClearStep = 0.4f, ClearProbe = 0.25f;

        internal static FeatureEdit[] Along(FeatureEdit[] edits, CaveEdge edge)
        {
            var p = edge.Points;
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            for (int q = 0; q + 2 < p.Length; q += 3)
            {
                x0 = Math.Min(x0, p[q]); x1 = Math.Max(x1, p[q]);
                z0 = Math.Min(z0, p[q + 2]); z1 = Math.Max(z1, p[q + 2]);
            }
            x0 -= ClearSide + 1f; z0 -= ClearSide + 1f; x1 += ClearSide + 1f; z1 += ClearSide + 1f;
            return Array.FindAll(edits, f => f.MaxX >= x0 && f.MinX <= x1 && f.MaxZ >= z0 && f.MinZ <= z1);
        }

        public static string Cramped(TerrainDetail detail, FeatureEdit[] edits, CaveGraph g, CaveEdge edge)
        {
            var ground = new DetailGround { Detail = detail };
            float s = Features.LatticeStepM;
            var p = edge.Points;
            var list = new EditArray { Items = Along(edits, edge) };
            for (int q = 3; q + 2 < p.Length; q += 3)
            {
                float ex = p[q] - p[q - 3], ey = p[q + 1] - p[q - 2], ez = p[q + 2] - p[q - 1], run = (float)Math.Sqrt(ex * ex + ez * ez);
                if (run <= 0f) continue;
                float sx = -ez / run * ClearSide, sz = ex / run * ClearSide;
                int steps = Math.Max(1, (int)Math.Ceiling(run));
                for (int t = q == 3 ? 0 : 1; t <= steps; t++)
                {
                    float f = t / (float)steps, x = p[q - 3] + ex * f, af = p[q - 2] + ey * f, z = p[q - 1] + ez * f;
                    float floor = af, y = af + Walk.StepUp;
                    var c = Walk.At(ground, list, x, z, s);
                    if (Walk.Density(list, c, y) >= 0) return $"{g.Class} cave tunnel is too narrow for the player at {x:F0},{y:F0},{z:F0}";
                    for (; y >= af - 2f; y -= ClearProbe)
                        if (Walk.Density(list, c, y) >= 0) { floor = y + ClearProbe; break; }
                    var l = Walk.At(ground, list, x + sx, z + sz, s);
                    var r = Walk.At(ground, list, x - sx, z - sz, s);
                    for (float h = floor + ClearStep * 1.5f; h <= floor + Walk.Height + 0.2f + 1e-3f; h += ClearStep)
                        if (Walk.Density(list, c, h) >= 0 || Walk.Density(list, l, h) >= 0 || Walk.Density(list, r, h) >= 0)
                            return $"{g.Class} cave tunnel is too narrow for the player at {x:F0},{h:F0},{z:F0}";
                }
            }
            return null;
        }

        public static string Unreached(TerrainDetail detail, FeatureEdit[] edits, CaveGraph g)
        {
            var ground = new DetailGround { Detail = detail };
            var list = new EditArray { Items = edits };
            var open = new List<int>[g.Nodes.Count];
            for (int k = 0; k < open.Length; k++) open[k] = new List<int>();
            string stop = null;
            foreach (var edge in g.Edges)
            {
                string why = WalkEdge(ground, list, Features.LatticeStepM, edge);
                if (why == null) { open[edge.A].Add(edge.B); open[edge.B].Add(edge.A); }
                else stop = stop ?? why;
            }
            var reached = new bool[g.Nodes.Count];
            var queue = new Queue<int>();
            for (int k = 0; k < g.Nodes.Count; k++) if (g.Nodes[k].Entrance) { reached[k] = true; queue.Enqueue(k); }
            while (queue.Count > 0)
                foreach (int k in open[queue.Dequeue()])
                    if (!reached[k]) { reached[k] = true; queue.Enqueue(k); }
            for (int k = 0; k < g.Nodes.Count; k++)
            {
                if (reached[k]) continue;
                var n = g.Nodes[k];
                return $"{g.Class} cave chamber at {n.X:F0},{n.Z:F0} is not walkable from an entrance ({stop ?? "no tunnel reaches it"})";
            }
            return null;
        }

        public static string Through(TerrainDetail detail, FeatureEdit[] edits, CaveGraph g)
        {
            var ground = new DetailGround { Detail = detail };
            var list = new EditArray { Items = edits };
            var open = new List<int>[g.Nodes.Count];
            for (int k = 0; k < open.Length; k++) open[k] = new List<int>();
            string stop = null;
            foreach (var edge in g.Edges)
            {
                string why = WalkEdge(ground, list, Features.LatticeStepM, edge);
                if (why == null) { open[edge.A].Add(edge.B); open[edge.B].Add(edge.A); }
                else stop = stop ?? why;
            }
            int first = g.Nodes.FindIndex(m => m.Entrance);
            if (first < 0) return $"{g.Class} tunnel has no portal";
            var reached = new bool[g.Nodes.Count];
            var queue = new Queue<int>();
            reached[first] = true;
            queue.Enqueue(first);
            while (queue.Count > 0)
                foreach (int k in open[queue.Dequeue()])
                    if (!reached[k]) { reached[k] = true; queue.Enqueue(k); }
            for (int k = 0; k < g.Nodes.Count; k++)
                if (!reached[k]) return $"{g.Class} tunnel at {g.Nodes[k].X:F0},{g.Nodes[k].Z:F0} is not walkable from its portal ({stop ?? "no edge reaches it"})";
            return null;
        }

        public static bool Bore(GeneratedWorld w, TerrainDetail detail, CaveClass c, float ax, float az, float bx, float bz, float roof, float socketM, float spanM, ref Rng r, List<FeatureEdit> output, out CaveGraph graph)
        {
            int mark = output.Count;
            var width = new Rng(r.NextU64());
            var drip = new Rng(r.NextU64());
            var flow = new Rng(r.NextU64());
            var b = new Builder { W = w, Detail = detail, Cm = w.Config.CellMeters, Out = output, Start = mark, C = c, R = r, Width = width, Sites = new List<CaveSite>(), Grain = r.NextFloat(), RoomShape = FeatureEdit.CaveRoom, Roof = roof, Shallow = true };
            b.G = new CaveGraph { Class = c.Id };
            bool ok = b.Bore(ax, az, bx, bz, socketM, spanM);
            r = b.R;
            graph = ok ? b.G : null;
            if (!ok) output.RemoveRange(mark, output.Count - mark);
            else Speleothems(w, detail, ref drip, ref flow, output, mark);
            return ok;
        }

        static string WalkEdge(DetailGround ground, EditArray list, float s, CaveEdge edge)
        {
            var p = edge.Points;
            float x = p[0], y = p[1] + 0.5f, z = p[2], fall = Walk.FallSpeed * WalkStride / 6f;
            Walk.Step(ground, list, s, ref x, ref y, ref z, 0, 0, Walk.Reach);
            for (int q = 3; q + 2 < p.Length; q += 3)
            {
                float ex = p[q] - p[q - 3], ez = p[q + 2] - p[q - 1];
                int steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(ex * ex + ez * ez) / WalkStride));
                float dx = ex / steps, dz = ez / steps;
                for (int t = 0; t < steps; t++)
                {
                    float px = x, pz = z;
                    Walk.Step(ground, list, s, ref x, ref y, ref z, dx, dz, fall);
                    if (Math.Abs(x - px - dx) > 1e-3f || Math.Abs(z - pz - dz) > 1e-3f) return $"walker stopped at {x:F0},{y:F0},{z:F0}";
                }
            }
            float floor = p[p.Length - 2];
            return Math.Abs(y - floor) > Math.Max(0.25f * edge.R, Walk.Height) ? $"walker ends at height {y:F1}, floor is {floor:F1}" : null;
        }

        public static string BridgeFault(TerrainDetail detail, FeatureEdit[] edits, FeatureEdit b)
        {
            var g = new DetailGround { Detail = detail };
            var list = new EditArray { Items = edits };
            float s = Features.LatticeStepM, ex = b.Bx - b.Ax, ey = b.By - b.Ay, ez = b.Bz - b.Az, len = (float)Math.Sqrt(ex * ex + ey * ey + ez * ez);
            string at = $"rock bridge at {b.Ax:F0},{b.Az:F0}";
            if (len <= 0f) return at + " has no span";
            float ux = ex / len, uy = ey / len, uz = ez / len;
            for (int t = 3; t <= 17; t++)
            {
                float f = t / 20f;
                if (Walk.Solid(g, list, s, b.Ax + ex * f, b.Ay + ey * f, b.Az + ez * f) < 0) return at + " has a gap in its deck";
            }
            float k = b.R + 2f;
            if (Walk.Solid(g, list, s, b.Ax - ux * k, b.Ay - uy * k, b.Az - uz * k) < 0 || Walk.Solid(g, list, s, b.Bx + ux * k, b.By + uy * k, b.Bz + uz * k) < 0) return at + " is not anchored in rock";
            float mx = b.Ax + 0.5f * ex, my = b.Ay + 0.5f * ey, mz = b.Az + 0.5f * ez;
            if (!Clear(g, list, s, mx, my, mz, -1f)) return at + " has no open floor under it";
            if (!Clear(g, list, s, mx, my, mz, 1f)) return at + " has no rock roof over it";
            return null;
        }

        static bool Clear(DetailGround g, EditArray list, float s, float x, float y, float z, float dir)
        {
            const float probe = 0.25f;
            float d = 0f;
            while (d < BridgeReachM && Walk.Solid(g, list, s, x, y + dir * d, z) >= 0) d += probe;
            float gap = d;
            while (d < BridgeReachM && Walk.Solid(g, list, s, x, y + dir * d, z) < 0) d += probe;
            return d < BridgeReachM && d - gap >= Walk.Height;
        }
    }
}
