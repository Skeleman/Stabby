using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class NpcSite
    {
        public const int Work = 0, Rest = 1, Watch = 2, Kinds = 3;
        public int Graph, Kind;
        public CaveNode At;
    }

    public static class NpcSites
    {
        public const float SideM = 1.1f, HeadM = 2f, FloorM = 0.2f, LevelM = 0.5f, InsetM = 2.5f, BodyM = 0.3f, RoomNodeM = 1f, SpaceM = 2f;

        struct Spot
        {
            public int Kind;
            public float X, Y, Z, Hx, Hz;
        }

        public static bool Hosts(CaveGraph g) => Mines.IsMine(g) || ObjectField.IsTunnel(g);

        public static EditArray Rock(FeatureEdit[] edits, CaveGraph g, float cm)
        {
            var near = new List<FeatureEdit>();
            foreach (var q in edits) if (Features.TileOf(q, cm) == g.Tile) near.Add(q);
            return new EditArray { Items = near.ToArray() };
        }

        public static NpcSite[] Build(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] caves)
        {
            var list = new List<NpcSite>();
            if (caves == null || edits == null) return list.ToArray();
            var r = Rng.Stream(w.Config.Seed, "npc-sites");
            float cm = w.Config.CellMeters;
            var ground = new DetailGround { Detail = detail };
            var spots = new List<Spot>();
            for (int k = 0; k < caves.Length; k++)
            {
                var g = caves[k];
                if (!Hosts(g)) continue;
                var rock = Rock(edits, g, cm);
                spots.Clear();
                if (Mines.IsMine(g)) MineSpots(g, spots); else TunnelSpots(g, rock.Items, spots);
                int first = list.Count;
                for (int kind = 0; kind < NpcSite.Kinds; kind++)
                {
                    int count = 0;
                    foreach (var s in spots) if (s.Kind == kind) count++;
                    if (count == 0) continue;
                    int start = (int)(r.NextFloat() * count);
                    for (int t = 0; t < count; t++)
                    {
                        var s = Nth(spots, kind, (start + t) % count);
                        float y = Walk.Surface(ground, rock, Features.LatticeStepM, s.X, s.Z, s.Y + HeadM, s.Y - 3f);
                        if (Crowded(list, first, s.X, s.Z) || Fault(ground, rock, s.X, y, s.Z) != null) continue;
                        list.Add(new NpcSite { Graph = k, Kind = kind, At = new CaveNode { X = s.X, Y = y, Z = s.Z, Hx = s.Hx, Hz = s.Hz } });
                        break;
                    }
                }
            }
            return list.ToArray();
        }

        public static bool Crowded(IList<NpcSite> list, int first, float x, float z)
        {
            for (int k = first; k < list.Count; k++)
            {
                float dx = list[k].At.X - x, dz = list[k].At.Z - z;
                if (dx * dx + dz * dz < SpaceM * SpaceM) return true;
            }
            return false;
        }

        static Spot Nth(List<Spot> spots, int kind, int n)
        {
            foreach (var s in spots) if (s.Kind == kind && n-- == 0) return s;
            return default;
        }

        public static string Fault(DetailGround ground, EditArray rock, float x, float y, float z)
        {
            float s = Features.LatticeStepM;
            if (float.IsNaN(y) || ground.HeightAt(x, z) < y + HeadM) return "is not under rock";
            bool carved = false;
            foreach (var q in rock.Items)
                carved |= q.Kind == FeatureEdit.Carve && x >= q.MinX && x <= q.MaxX && z >= q.MinZ && z <= q.MaxZ && y + 1f >= q.MinY && y + 1f <= q.MaxY;
            if (!carved) return "lies outside the carved volume";
            if (Walk.Solid(ground, rock, s, x, y - FloorM, z) < 0) return "has no floor under it";
            float rr = Walk.Radius;
            for (int p = 0; p < 5; p++)
            {
                float px = x + (p == 1 ? rr : p == 2 ? -rr : 0f), pz = z + (p == 3 ? rr : p == 4 ? -rr : 0f);
                for (float h = y + BodyM; h <= y + HeadM + 1e-3f; h += 0.25f)
                    if (Walk.Solid(ground, rock, s, px, h, pz) >= 0) return $"lacks {HeadM:F0} m clearance at {h - y:F1} m";
                if (p == 0) continue;
                float f = Walk.Surface(ground, rock, s, px, pz, y + BodyM, y - 2f * LevelM);
                if (Math.Abs(f - y) > LevelM) return "is not on level floor";
            }
            return null;
        }

        static void Add(List<Spot> spots, int kind, float x, float y, float z, float hx, float hz) =>
            spots.Add(new Spot { Kind = kind, X = x, Y = y, Z = z, Hx = hx, Hz = hz });

        static void MineSpots(CaveGraph g, List<Spot> spots)
        {
            var degree = new int[g.Nodes.Count];
            foreach (var e in g.Edges) { degree[e.A]++; degree[e.B]++; }
            foreach (var e in g.Edges)
            {
                var a = g.Nodes[e.A];
                var b = g.Nodes[e.B];
                float dx = b.X - a.X, dz = b.Z - a.Z, len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len < 2f * InsetM) continue;
                float ux = dx / len, uz = dz / len, lx = -uz, lz = ux;
                for (int side = -1; side <= 1; side += 2)
                {
                    float ox = lx * side * SideM, oz = lz * side * SideM;
                    if (a.Entrance)
                        for (float d = 8f; d <= 20f; d += 4f)
                            Add(spots, NpcSite.Watch, a.X + ux * d + ox, a.Y, a.Z + uz * d + oz, -ux, -uz);
                    else
                        for (float t = 0.3f; t <= 0.71f; t += 0.2f)
                            Add(spots, NpcSite.Rest, a.X + dx * t + ox, a.Y + (b.Y - a.Y) * t, a.Z + dz * t + oz, -lx * side, -lz * side);
                    if (degree[e.B] == 1 && !b.Entrance)
                        for (float d = InsetM; d <= InsetM + 4.1f; d += 2f)
                            Add(spots, NpcSite.Work, b.X - ux * d + ox, b.Y, b.Z - uz * d + oz, ux, uz);
                }
            }
        }

        static void TunnelSpots(CaveGraph g, FeatureEdit[] rock, List<Spot> spots)
        {
            foreach (var q in rock)
            {
                if (q.Shape != FeatureEdit.CaveRoom || q.Kind != FeatureEdit.Carve) continue;
                CaveNode at = null;
                foreach (var n in g.Nodes)
                    if (!n.Entrance && Math.Abs(n.X - q.Ax) < RoomNodeM && Math.Abs(n.Z - q.Az) < RoomNodeM) { at = n; break; }
                if (at == null) continue;
                float dx = q.Bx - q.Ax, dz = q.Bz - q.Az, len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len < 1f) continue;
                float ux = dx / len, uz = dz / len, px = at.Hx, pz = at.Hz, y = at.Y;
                for (float d = 0f; d <= 4.1f; d += 2f)
                    Add(spots, NpcSite.Rest, q.Bx + ux * d, y, q.Bz + uz * d, -ux, -uz);
                for (int side = -1; side <= 1; side += 2)
                {
                    for (float d = 3f; d <= 7.1f; d += 2f)
                        Add(spots, NpcSite.Work, q.Ax + dx * 0.5f + px * side * d, y, q.Az + dz * 0.5f + pz * side * d, ux, uz);
                    for (float d = 3f; d <= 5.1f; d += 1f)
                        Add(spots, NpcSite.Watch, q.Ax + ux * d + px * side * 3f, y, q.Az + uz * d + pz * side * 3f, px * side, pz * side);
                }
            }
        }
    }
}
