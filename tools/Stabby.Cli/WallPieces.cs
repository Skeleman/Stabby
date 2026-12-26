using System;
using System.Collections.Generic;
using Stabby.World;

sealed class WallPieces
{
    const float WholeM = 16.5f, LeastM = 13f, MostM = 18.5f, Uneven = 0.3f, MinDropM = 6f, SoftFaceM = 12f, StepM = 2f, PileShare = 0.35f, CrossLeast = 0.5f, SeatReachM = 8f, FloorGrade = 0.3f;
    const int Hops = 64;

    readonly WorldConfig c;
    readonly RockMass rock;
    readonly bool[] sea;
    readonly float[] slope, h, loose, was;
    readonly int n;
    readonly int[] label, start, cells;
    readonly float[] cut;
    readonly Dictionary<int, Net> nets = new Dictionary<int, Net>();
    readonly Dictionary<(int, int, int), int> ids = new Dictionary<(int, int, int), int>();
    readonly uint seed;
    readonly Joints joints;
    double leftM3, fellM3;
    long fell;

    public int Count { get; }
    public long Fell => fell;
    public double FellM3 => fellM3;
    public double LeftM3 => leftM3;
    public double LaidM3 => fellM3 - leftM3;

    struct Net
    {
        public float Ax, Az, Bx, Bz, A, B;
        public uint Key;
    }

    struct Verdict
    {
        public bool Falls;
        public float Low, Seat, Drop;
        public int Foot;
    }

    public WallPieces(WorldConfig c, RockMass rock, bool[] sea, float[] slope, float[] h)
    {
        this.c = c; this.rock = rock; this.sea = sea; this.slope = slope; this.h = h;
        n = c.Size;
        joints = new Joints(c.Seed);
        seed = Rng.Stream(c.Seed, "wall-pieces").NextU32();
        loose = new float[n * n];
        was = (float[])h.Clone();
        var peak = new Dictionary<int, int>();
        for (int i = 0; i < n * n; i++)
        {
            int b = rock.Block(i);
            if (!sea[i] && (!peak.TryGetValue(b, out int p) || h[i] > h[p])) peak[b] = i;
        }
        foreach (var (b, i) in peak) nets[b] = Cast(b, i);
        label = new int[n * n];
        for (int i = 0; i < n * n; i++) label[i] = sea[i] ? -1 : Id(Piece((i % n + 0.5f) * c.CellMeters, (i / n + 0.5f) * c.CellMeters), true);
        Count = ids.Count;
        start = new int[Count + 1];
        for (int i = 0; i < n * n; i++) if (label[i] >= 0) start[label[i] + 1]++;
        for (int k = 0; k < Count; k++) start[k + 1] += start[k];
        cells = new int[start[Count]];
        var at = (int[])start.Clone();
        for (int i = 0; i < n * n; i++) if (label[i] >= 0) cells[at[label[i]]++] = i;
        cut = new float[Count];
    }

    int Id((int, int, int) key, bool add)
    {
        if (ids.TryGetValue(key, out int v)) return v;
        if (!add) return -1;
        ids[key] = v = ids.Count;
        return v;
    }

    static float Fit(float spacing)
    {
        float s = spacing > WholeM ? spacing / MathF.Round(spacing / WholeM) : spacing * MathF.Round(WholeM / spacing);
        return Math.Clamp(s, LeastM, MostM);
    }

    Net Cast(int block, int i)
    {
        var t = new Net { Key = Noise.Hash(seed, block, 0) };
        var list = rock.FormationAt(i, h[i])?.Fractures;
        int found = 0;
        if (list != null)
            for (int s = 0; s < list.Count && found < 2; s++)
            {
                if (list[s].Gentle) continue;
                var j = joints.Set(block, list[s], s);
                if (found == 0) { t.Ax = -j.Z; t.Az = j.X; t.A = Fit(j.SpacingM); found = 1; }
                else if (Math.Abs(t.Ax * j.X + t.Az * j.Z) > CrossLeast) { t.Bx = -j.Z; t.Bz = j.X; t.B = Fit(j.SpacingM); found = 2; }
            }
        if (found == 0) { joints.Strike(0, out float x, out float z); t.Ax = -z; t.Az = x; t.A = WholeM; }
        if (found < 2) { t.Bx = -t.Az; t.Bz = t.Ax; t.B = t.A; }
        return t;
    }

    static int Course(uint key, int row, float u)
    {
        int k = (int)MathF.Floor(u);
        for (int d = 1; d >= 0; d--) if (u >= k + d + Uneven * (Noise.Hash(key, k + d, row) * (1f / uint.MaxValue) - 0.5f)) return k + d;
        return k - 1;
    }

    (int, int, int) Piece(float x, float z)
    {
        x += rock.OriginX; z += rock.OriginY;
        int b = rock.Blocks.At(x, z);
        if (!nets.TryGetValue(b, out var t)) return (b, 0, 0);
        int u = Course(t.Key, 0, (x * t.Ax + z * t.Az) / t.A);
        return (b, u, Course(t.Key ^ 0x9E3779B1u, u, (x * t.Bx + z * t.Bz) / t.B + Noise.Hash(t.Key, u, 77) * (1f / uint.MaxValue)));
    }

    float Level(int i) => sea[i] ? 0 : h[i];

    public void Pass(float[] power, int step, bool first)
    {
        var verdict = new Verdict[Count];
        Workers.For(0, Count, k => verdict[k] = Judge(k, power, step, first));
        for (int k = 0; k < Count; k++) if (verdict[k].Falls) Fall(k, verdict[k]);
    }

    Verdict Judge(int k, float[] power, int step, bool first)
    {
        var v = new Verdict { Low = float.MaxValue, Foot = -1 };
        float top = float.MinValue;
        int peak = -1, sides = 0, free = 0;
        for (int m = start[k]; m < start[k + 1]; m++)
        {
            int i = cells[m], x = i % n, y = i / n;
            if (x < 1 || y < 1 || x >= n - 1 || y >= n - 1) return default;
            if (h[i] - loose[i] > top) { top = h[i] - loose[i]; peak = i; }
            for (int d = 0; d < 8; d += 2)
            {
                int j = i + Grid.DY[d] * n + Grid.DX[d];
                if (label[j] != k && Level(j) < v.Low) { v.Low = Level(j); v.Foot = j; }
            }
        }
        v.Drop = top - v.Low;
        if (peak < 0 || v.Drop < MinDropM) { cut[k] = 0; return default; }
        float soft = 0, need = 0, dz = v.Drop / MathF.Ceiling(v.Drop / StepM);
        bool roof = false, done = false;
        v.Seat = v.Low;
        for (float z = v.Low + 0.5f * dz; z < top; z += dz)
        {
            float hard = rock.Hardness(peak, z);
            bool firm = RockMass.Hold(c, hard) >= c.StandHold;
            need += dz / (slope[peak] * RockMass.SlopeFactor(c, hard));
            if (done) continue;
            if (!firm) { if (soft == 0) v.Seat = z - 0.5f * dz; soft += RockMass.Erodible(hard) * dz; }
            else if (soft > 0) { roof = true; done = true; }
        }
        for (int m = start[k]; m < start[k + 1]; m++)
            for (int d = 0, i = cells[m]; d < 8; d += 2)
            {
                int j = i + Grid.DY[d] * n + Grid.DX[d];
                if (label[j] == k) continue;
                sides++;
                if (Level(j) < v.Seat + MinDropM) free++;
            }
        if (free == 0) return default;
        float width = MathF.Sqrt(start[k + 1] - start[k]) * c.CellMeters, strength = 1.4f + 1.6f * Math.Clamp(0.5f + 0.5f * rock.Jointing(peak), 0, 1);
        float open = roof ? Math.Min(1, soft / SoftFaceM) : 0, held = Math.Clamp(0.5f * sides / free, 0.5f, 2f);
        if (first) cut[k] += c.YearsOf(step) * open * c.WeatherCut + (sea[v.Foot] ? 0 : c.UndercutRate * Math.Max(open, RockMass.Erodible(rock.Hardness(peak, v.Low))) * power[v.Foot]);
        v.Falls = cut[k] > c.BlockHold * width * strength * held;
        if (v.Falls || need <= width * strength * held && v.Drop <= c.MassRockSlope * slope[peak] * width * strength * held) return v;
        v.Seat = v.Low;
        v.Falls = true;
        return v;
    }

    float Floor(int i, float seat)
    {
        bool Firm(float z) => RockMass.Hold(c, rock.Hardness(i, z)) >= c.StandHold;
        float z0 = seat;
        if (Firm(z0)) { while (z0 < seat + SeatReachM && Firm(z0 + 0.5f)) z0 += 0.5f; }
        else while (z0 > seat - SeatReachM && !Firm(z0)) z0 -= 0.5f;
        return z0;
    }

    void Fall(int k, Verdict v)
    {
        float area = c.CellMeters * c.CellMeters, sum = 0, draw = Noise.Hash(seed, k, 5) * (1f / uint.MaxValue);
        for (int m = start[k]; m < start[k + 1]; m++)
        {
            int i = cells[m];
            float dx = (i % n - v.Foot % n) * c.CellMeters, dy = (i / n - v.Foot / n) * c.CellMeters;
            float to = Math.Max(v.Low, v.Seat > v.Low + 0.1f ? Floor(i, v.Seat) : v.Low + FloorGrade * draw * MathF.Sqrt(dx * dx + dy * dy));
            if (to >= h[i]) continue;
            sum += h[i] - to;
            h[i] = to;
            loose[i] = 0;
        }
        cut[k] = 0;
        if (sum <= 0) return;
        fell++;
        fellM3 += sum * area;
        var feet = new List<int>();
        for (int m = start[k]; m < start[k + 1]; m++)
            for (int d = 0; d < 8; d += 2)
            {
                int j = cells[m] + Grid.DY[d] * n + Grid.DX[d];
                if (label[j] != k && Level(j) < v.Low + MinDropM && !feet.Contains(j)) feet.Add(j);
            }
        if (feet.Count == 0) feet.Add(v.Foot);
        foreach (int f in feet) leftM3 += Lay(f, sum / feet.Count, v.Drop) * area;
    }

    int Roll(int i)
    {
        while (!sea[i])
        {
            int x = i % n, y = i / n, to = i;
            float most = c.ReposeSlope;
            for (int d = 0; d < 8; d++)
            {
                int u = x + Grid.DX[d], v = y + Grid.DY[d], j = v * n + u;
                if (u < 0 || v < 0 || u >= n || v >= n) return -1;
                float grade = (h[i] - Level(j)) / (Grid.Dist[d] * c.CellMeters);
                if (grade > most) { most = grade; to = j; }
            }
            if (to == i) return i;
            i = to;
        }
        return -1;
    }

    float Lay(int f, float left, float drop)
    {
        for (int hop = 0; hop < Hops && left > 0; hop++)
        {
            f = Roll(f);
            if (f < 0) return left;
            left = Heap(ref f, left, drop);
        }
        return left;
    }

    float Heap(ref int f, float left, float drop)
    {
        var toe = new PriorityQueue<int, float>();
        var met = new HashSet<int> { f };
        var pile = new List<(int I, float Key)>();
        float grade = c.ReposeSlope * c.CellMeters, top = h[f], most = top + PileShare * drop;
        int from = f;
        toe.Enqueue(f, top);
        while (toe.TryDequeue(out int i, out float key))
        {
            if (key < top) { f = i; break; }
            float to = Math.Min(key, most), need = pile.Count * (to - top);
            if (need >= left) { top += left / pile.Count; left = 0; break; }
            left -= need;
            top = to;
            if (key >= most) { f = i; break; }
            pile.Add((i, key));
            for (int d = 0; d < 8; d++)
            {
                int x = i % n + Grid.DX[d], y = i / n + Grid.DY[d], j = y * n + x, dx = x - from % n, dy = y - from / n;
                if (x < 0 || y < 0 || x >= n || y >= n || sea[j] || !met.Add(j)) continue;
                toe.Enqueue(j, h[j] + grade * MathF.Sqrt(dx * dx + dy * dy));
            }
        }
        foreach (var (i, key) in pile) if (top > key) { h[i] += top - key; loose[i] += top - key; }
        return left;
    }

    public double Balance()
    {
        double d = 0;
        for (int i = 0; i < n * n; i++) d += was[i] - h[i];
        return d * c.CellMeters * c.CellMeters - leftM3;
    }

    public void Edges()
    {
        var from = (float[])h.Clone();
        Workers.For(1, n - 1, y =>
        {
            for (int x = 1; x < n - 1; x++)
            {
                int i = y * n + x;
                if (sea[i]) continue;
                bool edge = false;
                for (int d = 0; d < 8; d++) { int j = i + Grid.DY[d] * n + Grid.DX[d]; edge |= label[j] != label[i] && Math.Abs(from[j] - from[i]) > 1.5f * c.CellMeters; }
                if (!edge) continue;
                float sum = 0;
                for (int s = 0; s < 25; s++)
                {
                    int id = Id(Piece((x + (s % 5 + 0.5f) / 5) * c.CellMeters, (y + (s / 5 + 0.5f) / 5) * c.CellMeters), false), num = 0;
                    float mean = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++) { int j = i + dy * n + dx; if (label[j] == id && id >= 0) { mean += from[j]; num++; } }
                    sum += num > 0 ? mean / num : from[i];
                }
                h[i] = sum / 25;
            }
        });
    }
}
