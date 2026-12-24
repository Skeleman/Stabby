using System.Globalization;
using Stabby.World;

namespace Stabby.Cli;

static class Ledger
{
    const float TallM = 60f;

    public static void Print(GeneratedWorld w, Action<string> o)
    {
        foreach (var line in w.Ledger.Report()) o(line);
        var stages = w.Ledger.Stages;
        for (int k = 1; k < stages.Count; k++)
        {
            ErosionLedger.Stage a = stages[k - 1], b = stages[k];
            o($"  loose ground at {a.Name} end: {a.LooseM3 / 1e9:F4} km3 (deposited {a.Deposited / 1e9:F4}), at {b.Name} end: {b.LooseM3 / 1e9:F4} km3");
            if (a.Size != b.Size) o($"  upsample: {a.Name} net {(a.Fill.Sum() - a.Cut.Sum()) / 1e9:F4} km3 with uplift, {b.Name} got {(b.Fill[ErosionLedger.Upsample] - b.Cut[ErosionLedger.Upsample]) / 1e9:F4} km3");
        }
    }

    public static IEnumerable<string> Costs(List<ErosionCost.Stage> stages)
    {
        foreach (var s in stages)
        {
            var per = Enumerable.Range(1, ErosionCost.Kinds - 1).Select(k => $"{ErosionCost.Names[k]} {(s.Steps > 0 ? s.Ms(k) / s.Steps : 0).ToString("F1", CultureInfo.InvariantCulture)}");
            double step = Enumerable.Range(1, ErosionCost.Kinds - 1).Sum(k => s.Ms(k));
            yield return $"erosion {s.Name} {s.Size} at {s.CellM.ToString("F2", CultureInfo.InvariantCulture)} m: {s.Steps} steps in {step:F0} ms, setup {s.Ms(ErosionCost.Setup):F0} ms, heap peak {s.PeakBytes >> 20} MB, ms per step: {string.Join(", ", per)}";
        }
    }

    public static float[] Slopes(GeneratedWorld w)
    {
        int n = w.Config.Size;
        float cm = w.Config.CellMeters;
        var s = new float[n * n];
        Parallel.For(1, n - 1, y =>
        {
            for (int x = 1; x < n - 1; x++)
            {
                int i = y * n + x;
                if (w.Sea[i]) continue;
                float most = 0;
                for (int d = 0; d < 8; d++)
                {
                    int j = i + Grid.DY[d] * n + Grid.DX[d];
                    most = Math.Max(most, (w.Height[i] - (w.Sea[j] ? 0 : w.Height[j])) / (Grid.Dist[d] * cm));
                }
                s[i] = most;
            }
        });
        return s;
    }

    public static string Landforms(GeneratedWorld w, float[] slope)
    {
        int n = w.Config.Size, needles = 0, steep = 0, walls = 0, flats = 0, land = 0, tall = 0;
        float cm = w.Config.CellMeters;
        float Level(int j) => w.Sea[j] ? 0 : w.Height[j];
        for (int y = 1; y < n - 1; y++)
            for (int x = 1; x < n - 1; x++)
            {
                int i = y * n + x;
                if (w.Sea[i]) continue;
                land++;
                if (slope[i] >= 1) steep++;
                if (slope[i] >= 2) walls++;
                if (slope[i] < 0.05f) flats++;
                if (w.Height[i] - Math.Min(Math.Min(Level(i - 1), Level(i + 1)), Math.Min(Level(i - n), Level(i + n))) > TallM) tall++;
                bool needle = true;
                for (int d = 0; d < 8 && needle; d++)
                {
                    int j = i + Grid.DY[d] * n + Grid.DX[d];
                    needle = w.Height[i] - (w.Sea[j] ? 0 : w.Height[j]) >= Grid.Dist[d] * cm;
                }
                if (needle) needles++;
            }
        return $"needles {needles}, steep (>=1) {100.0 * steep / land:F2}%, walls (>=2) {100.0 * walls / land:F2}%, flats (<0.05) {100.0 * flats / land:F1}%, peak {w.Height.Max():F0} m, {tall} cells fall more than {TallM:F0} m to the next";
    }

    public static IEnumerable<string> SlopeByRock(GeneratedWorld w, float[] slope)
    {
        int n = w.Config.Size, kinds = Enum.GetValues<RockKind>().Length;
        var all = new List<float>[kinds];
        for (int k = 0; k < kinds; k++) all[k] = new List<float>();
        for (int i = 0; i < n * n; i++)
            if (!w.Sea[i] && slope[i] > 0) all[(int)w.Rock.RockAt(i, w.Height[i])].Add(slope[i]);
        for (int k = 0; k < kinds; k++)
        {
            var v = all[k];
            if (v.Count == 0) { yield return $"  {(RockKind)k,-10} no cells"; continue; }
            v.Sort();
            yield return $"  {(RockKind)k,-10} {v.Count,8} cells, median {v[v.Count / 2]:F2}, p90 {v[v.Count * 9 / 10]:F2}, p99 {v[v.Count * 99 / 100]:F2}, steep {100.0 * v.Count(s => s >= 1) / v.Count:F1}%";
        }
    }

    public static float[] Map(GeneratedWorld w, Func<ErosionLedger.Stage, float[]> pick)
    {
        int n = w.Config.Size;
        var v = new float[n * n];
        foreach (var s in w.Ledger.Stages)
        {
            var m = pick(s);
            int f = n / s.Size;
            for (int i = 0; i < n * n; i++) v[i] += m[(i / n / f) * s.Size + i % n / f];
        }
        return v;
    }

    public static void Maps(GeneratedWorld w, string dir, int scale, Action<string, (int w, int h, uint[] px)> save)
    {
        int n = w.Config.Size;
        var hard = new float[n * n];
        for (int i = 0; i < n * n; i++) if (!w.Sea[i]) hard[i] = w.Rock.Hardness(i, w.Height[i]);
        save(Path.Combine(dir, "ledger-hardness.png"), Render.Scalar(w, scale, i => hard[i], 0xF4F0E6, 0x2A2A2A));
        var cut = Map(w, s => s.CutMap);
        save(Path.Combine(dir, "ledger-cutting.png"), Render.Scalar(w, scale, i => (float)Math.Log10(1 + cut[i]) / 3, 0xF6F1E0, 0x8A1C10));
        var fill = Map(w, s => s.FillMap);
        save(Path.Combine(dir, "ledger-deposits.png"), Render.Scalar(w, scale, i => (float)Math.Log10(1 + fill[i]) / 2.5f, 0xF6F1E0, 0x1C4F8A));
        var q = w.Water.DischargeM3s;
        save(Path.Combine(dir, "ledger-drainage.png"), Render.Scalar(w, scale, i => q == null ? 0 : (float)Math.Log10(1 + q[i]) / 3, 0xF6F1E0, 0x0A3A9A));
        var under = new float[n * n];
        if (w.UndercutCells != null) for (int k = 0; k < w.UndercutCells.Length; k++) under[w.UndercutCells[k]] = w.UndercutM[k];
        save(Path.Combine(dir, "ledger-undercut.png"), Render.Scalar(w, scale, i => under[i] / 20f, 0xF6F1E0, 0x6A1A8A));
        var falls = new float[n * n];
        if (w.Falls != null) foreach (var f in w.Falls) falls[f.Cell] += f.VolumeM3;
        save(Path.Combine(dir, "ledger-falls.png"), Render.Scalar(w, scale, i => falls[i] > 0 ? 0.3f + (float)Math.Log10(1 + falls[i]) / 8 : 0, 0xF6F1E0, 0xB04000));
    }
}
