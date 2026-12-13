using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static class Overhangs
    {
        public const float MinCutM = 6f, MaxCutM = 16f, CutSpanM = 22f, RoofM = 4f, EdgeM = 4f, StepM = 12f, ReachM = 14f, BedSeekM = 60f, BedDriftM = 5f, MinRiseM = 3.5f, RiseShare = 0.75f, TaperShare = 0.3f, OpenM = 6f, BendM = 4f, LongM = 60f;
        public const int PerTile = 2, MaxSteps = 9, MinNodes = 4;

        struct Node { public float X, Y, Z, Hx, Hz, Depth, Rise; }

        public static void Tile(GeneratedWorld w, TerrainDetail detail, RockMass mass, int tx, int ty, ref Rng r, List<FeatureEdit> output)
        {
            var cells = w.UndercutCells;
            if (cells == null || cells.Length == 0) return;
            int n = w.Config.Size, placed = 0;
            float cm = w.Config.CellMeters;
            var deep = new List<(float Cut, int Cell)>();
            for (int y = ty * Features.TileCells + Features.MarginCells; y < (ty + 1) * Features.TileCells - Features.MarginCells; y++)
            {
                int from = y * n + tx * Features.TileCells + Features.MarginCells, k = Array.BinarySearch(cells, from);
                for (k = k < 0 ? ~k : k; k < cells.Length && cells[k] < from + Features.TileCells - 2 * Features.MarginCells; k++)
                    if (w.UndercutM[k] >= MinCutM) deep.Add((-w.UndercutM[k], cells[k]));
            }
            deep.Sort();
            foreach (var (cut, cell) in deep)
            {
                uint seed = r.NextU32();
                var run = Run(w, detail, mass, cell % n * cm, cell / n * cm, Math.Min(MaxCutM, -cut / (1f - cut / CutSpanM)), seed);
                if (run == null) continue;
                int first = output.Count;
                for (int k = 0; k + 1 < run.Count; k++)
                {
                    Node a = run[k], b = run[k + 1];
                    var e = new FeatureEdit
                    {
                        Kind = FeatureEdit.Carve, Shape = FeatureEdit.Overhang, R = EdgeM,
                        Ax = a.X, Ay = a.Y, Az = a.Z, Bx = b.X, By = b.Y, Bz = b.Z,
                        W = Math.Max(a.Depth, b.Depth), H = 0.5f * (a.Rise + b.Rise), D = a.Depth, F = b.Depth, S = (seed >> 8) / 16777216f,
                    };
                    output.Add(e);
                }
                bool clash = false;
                for (int k = first; k < output.Count && !clash; k++) clash = !Features.Inside(output[k], cm) || first > 0 && Features.Overlaps(output[k], output.GetRange(0, first), 0);
                if (clash) { output.RemoveRange(first, output.Count - first); continue; }
                if (++placed == PerTile) return;
            }
        }

        static List<Node> Run(GeneratedWorld w, TerrainDetail detail, RockMass mass, float x, float z, float depth, uint seed)
        {
            float top = detail.Sample(x, z);
            if (!Outward(detail, x, z, out float hx, out float hz)) return null;
            float foot = detail.Sample(x + hx * 2f * StepM, z + hz * 2f * StepM), best = float.MinValue, y = 0;
            float bx = x - hx * 0.5f * depth, bz = z - hz * 0.5f * depth;
            for (float v = top + 0.5f * BedSeekM; v > foot + MinRiseM; v -= 1f)
            {
                if (!Seat(w, mass, bx, bz, v)) continue;
                float score = -Math.Abs(v - (foot + 0.4f * (top - foot)));
                if (score > best && At(w, detail, mass, x, z, v, depth, out _)) { best = score; y = v; }
            }
            if (best == float.MinValue || !At(w, detail, mass, x, z, y, depth, out var start)) return null;
            var run = new List<Node> { start };
            for (int side = -1; side <= 1; side += 2)
            {
                var at = start;
                for (int k = 1; k <= MaxSteps; k++)
                {
                    float d = depth * (0.55f + 0.9f * Grid.Smoothstep(-0.5f, 0.5f, Noise.Fbm(seed, side * k * 0.45f + 7.3f, 1.7f, 2)));
                    float px = at.X + side * at.Hz * StepM, pz = at.Z - side * at.Hx * StepM;
                    if (!Follow(w, mass, px - at.Hx * 0.5f * d, pz - at.Hz * 0.5f * d, at.Y, out float v) || !At(w, detail, mass, px, pz, v, Math.Min(MaxCutM, d), out var next)) break;
                    if (next.Hx * at.Hx + next.Hz * at.Hz < 0.5f || !(side < 0 ? Covered(detail, next, at) && Covered(detail, Tapered(next), at) : Covered(detail, at, next) && Covered(detail, at, Tapered(next)))) break;
                    if (side < 0) run.Insert(0, next); else run.Add(next);
                    at = next;
                }
            }
            if (run.Count < MinNodes) return null;
            run[0] = Tapered(run[0]);
            run[run.Count - 1] = Tapered(run[run.Count - 1]);
            return Covered(detail, run[0], run[1]) && Covered(detail, run[run.Count - 2], run[run.Count - 1]) ? Merged(detail, run) : null;
        }

        static List<Node> Merged(TerrainDetail detail, List<Node> run)
        {
            var kept = new List<Node> { run[0] };
            for (int from = 0; from + 1 < run.Count;)
            {
                int to = from + 1;
                while (to + 1 < run.Count && Straight(run, from, to + 1) && Covered(detail, run[from], run[to + 1])) to++;
                kept.Add(run[to]);
                from = to;
            }
            return kept;
        }

        static bool Straight(List<Node> run, int from, int to)
        {
            Node a = run[from], b = run[to];
            float ex = b.X - a.X, ez = b.Z - a.Z, l2 = ex * ex + ez * ez;
            if (l2 > LongM * LongM) return false;
            for (int k = from + 1; k < to; k++)
            {
                Node m = run[k];
                float t = Math.Max(0f, Math.Min(1f, ((m.X - a.X) * ex + (m.Z - a.Z) * ez) / l2)), dx = a.X + ex * t - m.X, dz = a.Z + ez * t - m.Z;
                if (dx * dx + dz * dz > BendM * BendM || Math.Abs(a.Y + (b.Y - a.Y) * t - m.Y) > 0.5f * BendM || Math.Abs(a.Depth + (b.Depth - a.Depth) * t - m.Depth) > BendM) return false;
            }
            return true;
        }

        static Node Tapered(Node a)
        {
            a.Depth *= TaperShare;
            return a;
        }

        static bool Covered(TerrainDetail detail, Node a, Node b) => Covered(detail, a.X, a.Y, a.Z, a.Depth, b.X, b.Y, b.Z, b.Depth);

        static bool Firm(GeneratedWorld w, RockMass mass, float x, float z, float y)
        {
            int n = w.Config.Size, i = Math.Max(0, Math.Min(n - 1, (int)Math.Round(x / w.Config.CellMeters))), j = Math.Max(0, Math.Min(n - 1, (int)Math.Round(z / w.Config.CellMeters)));
            return RockMass.Hold(w.Config, mass.Hardness(j * n + i, y)) >= w.Config.StandHold;
        }

        static bool Seat(GeneratedWorld w, RockMass mass, float x, float z, float y) => Firm(w, mass, x, z, y + 0.5f) && !Firm(w, mass, x, z, y - 0.5f);

        static bool Follow(GeneratedWorld w, RockMass mass, float x, float z, float near, out float y)
        {
            for (int k = 0; k <= 2 * BedDriftM; k++)
            {
                y = near + ((k & 1) == 0 ? -0.5f : 0.5f) * k;
                if (Seat(w, mass, x, z, y)) return true;
            }
            y = 0;
            return false;
        }

        static bool Outward(TerrainDetail detail, float x, float z, out float hx, out float hz)
        {
            hx = detail.Sample(x - StepM, z) - detail.Sample(x + StepM, z);
            hz = detail.Sample(x, z - StepM) - detail.Sample(x, z + StepM);
            float l = (float)Math.Sqrt(hx * hx + hz * hz);
            if (l < StepM) return false;
            hx /= l; hz /= l;
            return true;
        }

        static bool At(GeneratedWorld w, TerrainDetail detail, RockMass mass, float x, float z, float y, float depth, out Node node)
        {
            node = default;
            if (!Outward(detail, x, z, out float hx, out float hz)) return false;
            float t = -ReachM;
            if (detail.Sample(x + hx * t, z + hz * t) < y) return false;
            while (t < ReachM && detail.Sample(x + hx * t, z + hz * t) >= y) t += 0.5f;
            if (t >= ReachM) return false;
            x += hx * t; z += hz * t;
            if (!Outward(detail, x, z, out hx, out hz)) return false;
            int n = w.Config.Size, cell = (int)Math.Round(z / w.Config.CellMeters) * n + (int)Math.Round(x / w.Config.CellMeters);
            if (!Features.Dry(w, cell)) return false;
            float bx = x - hx * 0.5f * depth, bz = z - hz * 0.5f * depth, rise = 1f, most = RiseShare * depth;
            while (rise < most && !Firm(w, mass, bx, bz, y - rise - 0.5f)) rise += 0.5f;
            if (rise < MinRiseM) return false;
            if (detail.Sample(x + hx * OpenM, z + hz * OpenM) > y - 0.6f * rise) return false;
            if (!Firm(w, mass, bx, bz, y + 0.5f * RoofM)) return false;
            for (int k = 2; k <= 5; k++)
                if (detail.Sample(x - hx * 0.25f * k * depth, z - hz * 0.25f * k * depth) < y + RoofM) return false;
            node = new Node { X = x, Y = y, Z = z, Hx = hx, Hz = hz, Depth = depth, Rise = rise };
            return true;
        }

        public static bool Roofed(TerrainDetail detail, FeatureEdit e) => Covered(detail, e.Ax, e.Ay, e.Az, e.D, e.Bx, e.By, e.Bz, e.F);

        static bool Covered(TerrainDetail detail, float ax, float ay, float az, float da, float bx, float by, float bz, float db)
        {
            float ex = bx - ax, ez = bz - az, l = (float)Math.Sqrt(ex * ex + ez * ez) + 1e-6f, least = 0.5f * Math.Max(da, db);
            for (int k = 0; k <= 4; k++)
            {
                float t = 0.25f * k, back = Math.Max(least, da + (db - da) * t);
                if (detail.Sample(ax + ex * t + ez / l * back, az + ez * t - ex / l * back) < ay + (by - ay) * t + 0.5f * RoofM) return false;
            }
            return true;
        }
    }
}
