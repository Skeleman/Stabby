using System.Reflection;
using Stabby.World;

namespace Stabby.Cli;

static class GeologyReport
{
    const float SteepSlope = 1f, HighFaceM = 100f, FaceReachM = 150f, ScanStepM = 0.5f;

    static T Field<T>(RockMass m, string name) =>
        (T)typeof(RockMass).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(m)!;

    public static void Print(GeneratedWorld w, Action<string> say, string? at = null)
    {
        var c = w.Config;
        int n = c.Size;
        float cm = c.CellMeters;
        var m = RockMass.Of(w);
        var lib = w.Materials;
        var geo = lib.Geology;
        float span = geo?.SpanM ?? 0;
        var off = Field<float[]>(m, "off");
        var lift = Field<float[]>(m, "lift");
        var fold = Field<float[]>(m, "fold");
        float rate = Field<float>(m, "rate"), years = m.Years;
        var up = w.Sketch.Uplift;
        say($"seed {c.Seed} size {n} cell {cm:F1} m, column {span:F0} m in {geo?.Beds.Count ?? 0} beds over {lib.Strata.Count} strata, years {years:F0}, plate rate {rate:G3}");

        int steep = 0, country = 0;
        var gradNew = new List<float>(); var gradOld = new List<float>();
                var reliefs = new List<float>();
        var changes = new List<int>();
        var repeats = new List<float>();
        var units = new List<float>();
        var forms = new List<float>();
        var cut = new List<float>();
        var cutBeds = new List<float>();
        var diff = new List<float>();
        var diffHigh = new List<float>();
        var surfZ = new List<float>();
        var faceZ = new List<float>();
        float top = 0;
        var faceForm = new Dictionary<string, int>();
        var faceTiles = new Dictionary<string, HashSet<int>>();
        int tileCells = Math.Max(1, (int)(2000f / cm));
        int reach = Math.Max(1, (int)MathF.Ceiling(FaceReachM / cm));
        for (int y = 1; y < n - 1; y++)
            for (int x = 1; x < n - 1; x++)
            {
                int i = y * n + x;
                if (w.Sea[i]) continue;
                float h = w.HeightOf(i);
                top = Math.Max(top, h);
                if (m.MassRock(i, h) < 0) surfZ.Add(m.RockZ(i, h));
                if (lift != null && up != null)
                {
                    float d = (up[i] - lift[i]) * rate * years;
                    diff.Add(d);
                    if (lift[i] * rate * years > 300f) diffHigh.Add(d);
                }
                float gx = (w.HeightOf(i + 1) - w.HeightOf(i - 1)) / (2 * cm), gy = (w.HeightOf(i + n) - w.HeightOf(i - n)) / (2 * cm);
                if (gx * gx + gy * gy < SteepSlope * SteepSlope) continue;
                steep++;
                float lo = h, hi = h, zlo = float.MaxValue, zhi = float.MinValue;
                for (int dy = -reach; dy <= reach; dy++)
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        int xx = Math.Clamp(x + dx, 0, n - 1), yy = Math.Clamp(y + dy, 0, n - 1);
                        float v = w.HeightOf(yy * n + xx);
                        lo = Math.Min(lo, v); hi = Math.Max(hi, v);
                        float rz = m.RockZ(yy * n + xx, v);
                        zlo = Math.Min(zlo, rz); zhi = Math.Max(zhi, rz);
                    }
                if (hi - lo >= HighFaceM)
                {
                    faceZ.Add(m.RockZ(i, h));
                    var gs = new GeoSample();
                    m.Geology.At(i, m.RockZ(i, h), ref gs);
                    string fk = m.MassRock(i, h) >= 0 ? BodyName(m, i, h) : geo!.Formations[gs.Formation].Id;
                    faceForm[fk] = faceForm.GetValueOrDefault(fk) + 1;
                    if (!faceTiles.TryGetValue(fk, out var ts)) faceTiles[fk] = ts = new HashSet<int>();
                    ts.Add(y / tileCells * 4096 + x / tileCells);
                    reliefs.Add(hi - lo);
                    cut.Add((zhi - zlo) / (hi - lo));
                    if (geo != null && geo.Beds.Count > 0) cutBeds.Add(BedOf(geo, zhi) - BedOf(geo, zlo) + 1);
                    int k = 0;
                    var last = m.RockAt(i, lo);
                    for (float z = lo + ScanStepM; z <= hi; z += ScanStepM)
                    {
                        var r = m.RockAt(i, z);
                        if (r != last) k++;
                        last = r;
                    }
                    changes.Add(k);
                    var seen = new HashSet<int>();
                    var fs = new HashSet<int>();
                    var g = new GeoSample();
                    int entries = 0, prev = -1;
                    for (float z = lo; z <= hi; z += ScanStepM)
                    {
                        m.Geology.At(i, m.RockZ(i, z), ref g);
                        int key = g.Formation * 64 + g.Member;
                        if (key != prev) { entries++; seen.Add(key); prev = key; }
                        fs.Add(g.Formation);
                    }
                    units.Add(entries);
                    repeats.Add(entries - seen.Count);
                    forms.Add(fs.Count);
                }
                if (m.MassRock(i, h) >= 0 || lift == null) continue;
                country++;
                if (i + n + 1 < n * n)
                {
                    float cmv = w.Config.CellMeters;
                    gradNew.Add(MathF.Max(MathF.Abs(m.Offset(i + 1) - m.Offset(i)), MathF.Abs(m.Offset(i + n) - m.Offset(i))) / cmv);
                    gradOld.Add(MathF.Max(MathF.Abs(off[i + 1] - off[i]), MathF.Abs(off[i + n] - off[i])) / cmv);
                }
            }
        say($"steep land cells (slope >= {SteepSlope}): {steep}; plain strata country among them: {country} ({Pct(country, steep)})");
        say($"  bed dip as offset change per metre across a cell, steep faces: now {Q(gradNew)}; old offset only {Q(gradOld)}");
        say($"high faces (steep, relief >= {HighFaceM} m within {FaceReachM} m): {reliefs.Count}");
        say($"  relief m: {Q(reliefs)}; column metres cut along the ground per metre of relief: {Q(cut)}; beds cut along the ground: {Q(cutBeds)}");
        say($"  beds crossed (formation member entries): {Q(units)}; member repeats (entries - distinct members): {Q(repeats)}; formations: {Q(forms)}");
        say($"  rock-kind changes up the face (RockAt column): {Q(changes.Select(v => (float)v).ToList())}");
        say($"rock coordinate at the land surface outside granite and bodies: {Q(surfZ)}; p1 {P(surfZ, 0.01f):F0} p99 {P(surfZ, 0.99f):F0}");
        say($"  on high faces: {Q(faceZ)}");
        say($"highest land {top:F0} m");
        say("  surface formation on high faces (share, 2 km tiles): " + string.Join(", ", faceForm.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {Pct(kv.Value, reliefs.Count)} {faceTiles[kv.Key].Count}")));
        if (at != null)
            foreach (var pt in at.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var xz = pt.Split(',');
                int px = Math.Clamp((int)(float.Parse(xz[0], System.Globalization.CultureInfo.InvariantCulture) / cm), 0, n - 1);
                int pz = Math.Clamp((int)(float.Parse(xz[1], System.Globalization.CultureInfo.InvariantCulture) / cm), 0, n - 1);
                int pi = pz * n + px;
                float ph = w.HeightOf(pi), plo = ph, phi = ph;
                for (int dy = -reach; dy <= reach; dy++)
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        float v = w.HeightOf(Math.Clamp(pz + dy, 0, n - 1) * n + Math.Clamp(px + dx, 0, n - 1));
                        plo = Math.Min(plo, v); phi = Math.Max(phi, v);
                    }
                var ps = new GeoSample();
                var seq = new List<string>();
                string? prevF = null;
                for (float z = plo; z <= phi; z += 5f)
                {
                    m.Geology.At(pi, m.RockZ(pi, z), ref ps);
                    string f = m.MassRock(pi, z) >= 0 ? BodyName(m, pi, z) : geo!.Formations[ps.Formation].Id;
                    if (f != prevF) seq.Add($"{f}@{z:F0}");
                    prevF = f;
                }
                m.Geology.At(pi, m.RockZ(pi, ph), ref ps);
                say($"at {pt}: cell {px},{pz} h {ph:F0} (local {plo:F0}..{phi:F0}) rockZ {m.RockZ(pi, ph):F0} {geo!.Formations[ps.Formation].Id} member {ps.Member} rock {m.RockAt(pi, ph)} mass {m.MassRock(pi, ph)}; up the face: {string.Join(" ", seq)}");
            }
        if (diff.Count > 0)
        {
            say($"raw sketch uplift - smoothed structure uplift used by RockMass, metres over {years:F0} y, land: {Q(diff)}; |.| {Q(diff.Select(MathF.Abs).ToList())}");
            say($"  where plate uplift > 300 m ({diffHigh.Count} cells): {Q(diffHigh)}; |.| {Q(diffHigh.Select(MathF.Abs).ToList())}");
        }
    }

    static string BodyName(RockMass m, int i, float h)
    {
        int b = m.Strongest(i, h);
        if (b < 0) return "pluton";
        var body = Field<List<RockBody>>(m, "bodies")[b];
        return RockBody.KindNames[body.Kind] + "-" + body.Rock.ToString().ToLowerInvariant();
    }

    static int BedOf(GeologyLibrary g, float z)
    {
        int b = 0;
        while (b < g.Beds.Count - 1 && z >= g.Beds[b].TopM) b++;
        return b;
    }

    static float P(List<float> v, float q) => v.Count == 0 ? 0 : v[Math.Min(v.Count - 1, (int)(q * v.Count))];

    static string Pct(int a, int b) => b == 0 ? "-" : $"{100.0 * a / b:F1}%";

    static string Q(List<float> v)
    {
        if (v.Count == 0) return "none";
        v.Sort();
        float At(float q) => v[Math.Min(v.Count - 1, (int)(q * v.Count))];
        return $"p10 {At(0.1f):F1} median {At(0.5f):F1} p90 {At(0.9f):F1} max {v[^1]:F1}";
    }
}
