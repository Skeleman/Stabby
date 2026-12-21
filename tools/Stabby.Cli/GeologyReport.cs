using System.Reflection;
using Stabby.World;

namespace Stabby.Cli;

static class GeologyReport
{
    const float SteepSlope = 1f, HighFaceM = 100f, FaceReachM = 150f, ScanStepM = 0.5f;

    static T Field<T>(RockMass m, string name) =>
        (T)typeof(RockMass).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(m)!;

    public static void Print(GeneratedWorld w, Action<string> say)
    {
        var c = w.Config;
        int n = c.Size;
        float cm = c.CellMeters;
        var m = RockMass.Of(w);
        var lib = w.Materials;
        float period = lib.PeriodM;
        var bands = lib.Bands(ScanStepM);
        var off = Field<float[]>(m, "off");
        var lift = Field<float[]>(m, "lift");
        var fold = Field<float[]>(m, "fold");
        float rate = Field<float>(m, "rate"), years = m.Years;
        var up = w.Sketch.Uplift;
        say($"seed {c.Seed} size {n} cell {cm:F1} m, period {period:F1} m over {lib.Strata.Count} strata, years {years:F0}, plate rate {rate:G3}");

        int Stratum(float u) => bands[Math.Min(bands.Length - 1, (int)((u - MathF.Floor(u)) * bands.Length))];
        float Wrap(float d) => d - period * MathF.Round(d / period);

        int steep = 0, country = 0, idMiss = 0, kindMiss = 0;
        var phase = new List<float>();
        var gradNew = new List<float>(); var gradOld = new List<float>();
        var hardGap = new List<float>();
        var reliefs = new List<float>();
        var changes = new List<int>();
        var diff = new List<float>();
        var diffHigh = new List<float>();
        float top = 0;
        int reach = Math.Max(1, (int)MathF.Ceiling(FaceReachM / cm));
        for (int y = 1; y < n - 1; y++)
            for (int x = 1; x < n - 1; x++)
            {
                int i = y * n + x;
                if (w.Sea[i]) continue;
                float h = w.HeightOf(i);
                top = Math.Max(top, h);
                if (lift != null && up != null)
                {
                    float d = (up[i] - lift[i]) * rate * years;
                    diff.Add(d);
                    if (lift[i] * rate * years > 300f) diffHigh.Add(d);
                }
                float gx = (w.HeightOf(i + 1) - w.HeightOf(i - 1)) / (2 * cm), gy = (w.HeightOf(i + n) - w.HeightOf(i - n)) / (2 * cm);
                if (gx * gx + gy * gy < SteepSlope * SteepSlope) continue;
                steep++;
                float lo = h, hi = h;
                for (int dy = -reach; dy <= reach; dy++)
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        int xx = Math.Clamp(x + dx, 0, n - 1), yy = Math.Clamp(y + dy, 0, n - 1);
                        float v = w.HeightOf(yy * n + xx);
                        lo = Math.Min(lo, v); hi = Math.Max(hi, v);
                    }
                if (hi - lo >= HighFaceM)
                {
                    reliefs.Add((hi - lo) / period);
                    int k = 0;
                    var last = m.RockAt(i, lo);
                    for (float z = lo + ScanStepM; z <= hi; z += ScanStepM)
                    {
                        var r = m.RockAt(i, z);
                        if (r != last) k++;
                        last = r;
                    }
                    changes.Add(k);
                }
                if (m.MassRock(i, h) >= 0 || lift == null) continue;
                country++;
                if (i + n + 1 < n * n)
                {
                    float cmv = w.Config.CellMeters;
                    gradNew.Add(MathF.Max(MathF.Abs(m.Offset(i + 1) - m.Offset(i)), MathF.Abs(m.Offset(i + n) - m.Offset(i))) / cmv);
                    gradOld.Add(MathF.Max(MathF.Abs(off[i + 1] - off[i]), MathF.Abs(off[i + n] - off[i])) / cmv);
                }
                float ut = (h + m.Offset(i)) / period;
                float us = (h - lift[i] * rate * years + fold[i] + off[i]) / period;
                int a = Stratum(ut), b = Stratum(us);
                if (a != b) idMiss++;
                if (MaterialLibrary.RockOf(lib.Strata[a]) != MaterialLibrary.RockOf(lib.Strata[b])) kindMiss++;
                phase.Add(MathF.Abs(Wrap((ut - us) * period)));
                hardGap.Add(MathF.Abs(lib.Strata[a].Hardness * c.StrataContrast - m.Hardness(i, h)));
            }
        say($"steep land cells (slope >= {SteepSlope}): {steep}; plain strata country among them: {country} ({Pct(country, steep)})");
        say($"  drawn stratum (RockAt) != strength stratum (Lithology): {idMiss} ({Pct(idMiss, country)}); rock kind differs: {kindMiss} ({Pct(kindMiss, country)})");
        say($"  phase gap m: {Q(phase)}; |drawn hardness - used hardness|: {Q(hardGap)}");
        say($"  bed dip as offset change per metre across a cell, steep faces: now {Q(gradNew)}; old offset only {Q(gradOld)}");
        say($"high faces (steep, relief >= {HighFaceM} m within {FaceReachM} m): {reliefs.Count}");
        say($"  sequence repeats (relief / period): {Q(reliefs)}");
        say($"  rock-kind changes up the face (RockAt column): {Q(changes.Select(v => (float)v).ToList())}");
        say($"highest land {top:F0} m = {top / period:F1} periods");
        if (diff.Count > 0)
        {
            say($"uplift used by terrain (sketch) - uplift used by RockMass (plates), metres over {years:F0} y, land: {Q(diff)}; |.| {Q(diff.Select(MathF.Abs).ToList())}");
            say($"  where plate uplift > 300 m ({diffHigh.Count} cells): {Q(diffHigh)}; |.| {Q(diffHigh.Select(MathF.Abs).ToList())}");
        }
    }

    static string Pct(int a, int b) => b == 0 ? "-" : $"{100.0 * a / b:F1}%";

    static string Q(List<float> v)
    {
        if (v.Count == 0) return "none";
        v.Sort();
        float At(float q) => v[Math.Min(v.Count - 1, (int)(q * v.Count))];
        return $"p10 {At(0.1f):F1} median {At(0.5f):F1} p90 {At(0.9f):F1} max {v[^1]:F1}";
    }
}
