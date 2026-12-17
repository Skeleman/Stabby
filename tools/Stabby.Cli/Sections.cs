using Stabby.World;

namespace Stabby.Cli;

static class Sections
{
    public const float SpanM = 4000f, PxM = 5f, ApartM = 3000f, FlatM = 1f, CutM = 6f;
    const int Strip = 12, MaxH = 420, MinH = 140;

    public static List<(float X, float Y)> Pick(GeneratedWorld w, int count)
    {
        int n = w.Config.Size, r = 4, edge = (int)(0.5f * SpanM / w.Config.CellMeters) + r;
        var fall = Ledger.Map(w, s => s.FallMap);
        var score = new float[n * n];
        Parallel.For(edge, n - edge, y =>
        {
            for (int x = edge; x < n - edge; x++)
            {
                float sum = 0;
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++) sum += fall[(y + dy) * n + x + dx];
                score[y * n + x] = sum;
            }
        });
        var order = Enumerable.Range(0, n * n).Where(i => score[i] > 0).OrderByDescending(i => score[i]).ToList();
        var at = new List<(float X, float Y)>();
        float cm = w.Config.CellMeters;
        foreach (int i in order)
        {
            float x = (i % n + 0.5f) * cm, y = (i / n + 0.5f) * cm;
            if (at.Any(p => Math.Abs(p.X - x) + Math.Abs(p.Y - y) < ApartM)) continue;
            at.Add((x, y));
            if (at.Count == count) break;
        }
        return at;
    }

    public static (int w, int h, uint[] px) Draw(GeneratedWorld[] worlds, (float X, float Y) at)
    {
        int wide = (int)(SpanM / PxM);
        var fall = worlds.Select(w => Ledger.Map(w, s => s.FallMap)).ToArray();
        var under = worlds.Select(w =>
        {
            var u = new Dictionary<int, float>();
            if (w.UndercutCells != null) for (int k = 0; k < w.UndercutCells.Length; k++) u[w.UndercutCells[k]] = w.UndercutM[k];
            return u;
        }).ToArray();
        int Cell(GeneratedWorld w, int px)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            int x = Math.Clamp((int)((at.X - 0.5f * SpanM + (px + 0.5f) * PxM) / cm), 0, n - 1), y = Math.Clamp((int)(at.Y / cm), 0, n - 1);
            return y * n + x;
        }
        float lo = float.MaxValue, hi = float.MinValue;
        for (int k = 0; k < worlds.Length; k++)
            for (int p = 0; p < wide; p++)
            {
                int i = Cell(worlds[k], p);
                float s = worlds[k].Sea[i] ? 0 : worlds[k].Height[i];
                lo = Math.Min(lo, s); hi = Math.Max(hi, s);
            }
        lo -= 20; hi += 30;
        int tall = Math.Clamp((int)(hi - lo), MinH, MaxH);
        float mpp = (hi - lo) / tall;
        int panel = tall + Strip + 4, height = panel * worlds.Length;
        var px = new uint[wide * height];
        Array.Fill(px, 0xFFFFFFu);
        for (int k = 0; k < worlds.Length; k++)
        {
            var w = worlds[k];
            var rock = w.Rock;
            int top = k * panel;
            for (int p = 0; p < wide; p++)
            {
                int i = Cell(w, p), j = p > 0 ? Cell(w, p - 1) : i;
                float s = w.Sea[i] ? 0 : w.Height[i];
                if (p > 0 && rock.Blocks.Parent(rock.Block(i)) != rock.Blocks.Parent(rock.Block(j)))
                    for (int y = 0; y < Strip; y++) px[(top + y) * wide + p] = 0x2050D0u;
                else if (p > 0 && rock.Block(i) != rock.Block(j))
                    for (int y = Strip / 2; y < Strip; y++) px[(top + y) * wide + p] = 0x30A040u;
                for (int y = 0; y < tall; y++)
                {
                    float z = hi - (y + 0.5f) * mpp;
                    uint col;
                    if (z < s)
                    {
                        if (w.Sea[i]) col = 0x6080B0u;
                        else
                        {
                            float hard = rock.Hardness(i, z);
                            int v = (int)(235 - 190 * hard);
                            col = RockMass.Hold(w.Config, hard) >= w.Config.StandHold ? (uint)(v << 16 | v << 8 | v) : (uint)(Math.Min(255, v + 20) << 16 | Math.Min(255, v) << 8 | v / 2);
                        }
                    }
                    else col = z < s + fall[k][i] ? 0xF4B0B0u : 0xFFFFFFu;
                    if (Math.Abs(z - s) < 0.6f * mpp) col = 0x000000u;
                    px[(top + Strip + y) * wide + p] = col;
                }
                if (under[k].TryGetValue(i, out float u) && u > 0)
                {
                    int ys = (int)((hi - s) / mpp), depth = Math.Max(2, (int)(u / 2));
                    for (int y = ys + 1; y <= ys + depth && y < tall; y++) px[(top + Strip + y) * wide + p] = 0x9020A0u;
                }
            }
            for (int p = 0; p < wide; p++) px[(top + panel - 2) * wide + p] = 0x202020u;
        }
        return (wide, height, px);
    }

    public static string Stats(GeneratedWorld w)
    {
        int n = w.Config.Size, cut = 0, flat = 0, cells = 0;
        var fall = Ledger.Map(w, s => s.FallMap);
        for (int y = 1; y < n - 1; y++)
            for (int x = 1; x < n - 1; x++)
            {
                int i = y * n + x;
                if (w.Sea[i] || fall[i] < CutM) continue;
                cut++;
                bool even = true;
                for (int d = 0; d < 8 && even; d++) even = !w.Sea[i + Grid.DY[d] * n + Grid.DX[d]] && Math.Abs(w.Height[i + Grid.DY[d] * n + Grid.DX[d]] - w.Height[i]) < FlatM;
                if (even) flat++;
            }
        foreach (var s in w.Ledger.Stages) cells += s.FallMap.Count(v => v > 0);
        var stages = string.Join(", ", w.Ledger.Stages.Select(s => $"{s.Name} {s.CellM:F1} m cells: falls {s.Cut[ErosionLedger.Falls] / 1e9:F2} km3 over {s.FallMap.Count(v => v > 0)} cells"));
        return $"size {n}: {stages}; final cells cut >= {CutM} m by falls {cut}, even (8 neighbours within {FlatM} m) {flat} ({(cut > 0 ? 100.0 * flat / cut : 0):F1}%)";
    }
}
