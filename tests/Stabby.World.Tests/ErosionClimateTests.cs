using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Terrain")]
[Trait("Area", "Water")]
public class ErosionClimateTests
{
    [Fact]
    public void BlockFallsPileUpOnlyTheRockThatFell()
    {
        const float SpanM = 1080f, ScarpM = 700f, BenchM = 200f, FootM = 1300f;
        foreach (float cell in new[] { 45f, 22.5f, 11.25f, 5.625f })
            foreach (var (near, far) in new[] { (0.3f, 0.3f), (1.2f, 1.2f), (1.2f, 0.1f), (0.1f, 1.2f) })
            {
                int n = (int)(SpanM / cell);
                var c = new WorldConfig { Size = n, CellMeters = cell };
                var rock = new RockMass(c, 1, new List<RockBody>(), TestWorlds.Materials, null);
                float[] h = new float[n * n], slope = new float[n * n], flux = new float[n * n], still = new float[n * n], fall = new float[n * n];
                for (int i = 0; i < n * n; i++)
                {
                    float below = 0.6f * SpanM - i % n * cell;
                    h[i] = below < 0 ? FootM + ScarpM : FootM - near * Math.Min(below, BenchM) - far * Math.Max(0, below - BenchM);
                    slope[i] = near;
                }
                var before = (float[])h.Clone();
                var sed = new Sediment(n * n);
                var fail = new BlockFailure(c, rock, new bool[n * n], slope, new bool[n * n], new float[n * n]);
                double lost = fail.Pass(h, new float[n * n], still, still, c.ErosionSteps - 1, true, flux, fall, sed);
                double area = cell * cell, fell = 0, laid = 0, loose = 0;
                float steepest = 0;
                for (int i = 0; i < n * n; i++)
                {
                    loose += flux[i];
                    laid += sed.Depth[i] * area;
                    fell += (before[i] - h[i] + sed.Depth[i]) * area;
                    for (int d = 0; d < 8 && sed.Depth[i] > 0.01f; d++)
                    {
                        int x = i % n + Grid.DX[d], y = i / n + Grid.DY[d];
                        if (x >= 0 && y >= 0 && x < n && y < n) steepest = Math.Max(steepest, (h[i] - h[y * n + x]) / (Grid.Dist[d] * cell));
                    }
                }
                string at = $"{cell} m cells, grade {near} then {far}: {fell / 1e6:F2} Mm3 fell, {laid / 1e6:F2} piled, {loose / 1e6:F2} loose, steepest pile {steepest:F2}";
                bool single = !Blocks.Clusters(cell), holds = !single && near > 1;
                Assert.True((holds ? fell == 0 : fell > 1e6) && lost == 0, at);
                Assert.True(Math.Abs(fell - laid - loose - fail.HeldM3) <= 1e-5 * fell, at);
                Assert.True(steepest <= c.ReposeSlope + 0.01f, at);
                Assert.All(fail.Falls, f => Assert.True(sed.Depth[f.Cell] >= 0.5f, at));
                int spur = n * (n / 2) + (int)(0.6f * SpanM / cell);
                if (single) h[spur] += (WorldChecks.NeedleCells + 0.5f) * cell;
                var poured = (float[])h.Clone();
                double sunk = fail.Walls(h, flux, fall, sed), cut = 0, carried = -loose;
                float tallest = 0;
                for (int i = 0; i < n * n; i++)
                {
                    cut += (poured[i] - h[i]) * area;
                    carried += flux[i];
                    if (i % n > 0) tallest = Math.Max(tallest, Math.Abs(h[i] - h[i - 1]));
                    if (i >= n) tallest = Math.Max(tallest, Math.Abs(h[i] - h[i - n]));
                }
                at += $"; walls lost {cut / 1e6:F2} Mm3, {carried / 1e6:F2} carried, the tallest left in one cell {tallest:F0} m";
                Assert.True(cut > 1e6 == single && sunk == 0 && Math.Abs(cut - carried) <= 1e-5 * cut, at);
                Assert.True(tallest < ScarpM / 3 || !single, at);
                float[] ring = Enumerable.Range(0, 8).Select(d => h[spur + Grid.DX[d] + n * Grid.DY[d]]).OrderBy(v => v).ToArray();
                Assert.True(h[spur] - ring[6] <= BlockFailure.TopSlender * BlockFailure.StandHi * cell, at + $"; the spur before the wall still stands {h[spur] - ring[6]:F1} m above all but one neighbour");
                List<string> scarp = new(), failed = new(), ramp = new();
                WorldChecks.CheckWalls(c, rock, before, new CellBits(n * n), scarp);
                WorldChecks.CheckWalls(c, rock, h, new CellBits(n * n), failed);
                for (int i = 0; i < n * n; i++) before[i] = 40f * (i % n);
                WorldChecks.CheckWalls(c, rock, before, new CellBits(n * n), ramp);
                List<string> stub = new(), needle = new();
                Array.Clear(before, 0, n * n);
                before[n * (n / 2) + n / 2] = (WorldChecks.NeedleCells - 0.5f) * cell;
                WorldChecks.CheckWalls(c, rock, before, new CellBits(n * n), stub);
                before[n * (n / 2) + n / 2] += cell;
                WorldChecks.CheckWalls(c, rock, before, new CellBits(n * n), needle);
                Assert.True(scarp.Count == (single ? 1 : 0) && failed.Count == 0 && ramp.Count == 0 && stub.Count == 0 && needle.Count == 1, at + $"; the wall check finds {string.Join(" | ", scarp)} before and {string.Join(" | ", failed)} after the failure");
            }
        {
            const float Cell = 5.625f, HillM = 30f, HillGrade = 1.3f, Firm = 20f, Cracked = 0.2f;
            int n = (int)(SpanM / Cell), room = (int)(HillM / Cell), side = 2 * room + 1, at = -1;
            var c = new WorldConfig { Size = n, CellMeters = Cell };
            var rock = new RockMass(c, 1, new List<RockBody>(), TestWorlds.Materials, null);
            var joints = new Joints(c.Seed);
            float dipX = 0, dipZ = 0, grade = 0, turnX = 0, turnZ = 0, low = 0;
            for (int i = 0; i < n * n && at < 0; i++)
            {
                int x = i % n, y = i / n;
                if (x <= 2 * room || y <= 2 * room || x >= n - 2 * room - 1 || y >= n - 2 * room - 1) continue;
                bool one = true;
                for (int k = 0; k < side * side && one; k++) one = rock.Block(i + (k / side - room) * n + k % side - room) == rock.Block(i);
                if (!one) continue;
                for (low = FootM; low < FootM + ScarpM; low += 20f)
                {
                    var form = rock.FormationAt(i, low);
                    float flattest = 0, left = -1, right = -1;
                    var sets = new List<JointSet>();
                    for (int k = 0; k < Math.Min(RockRelief.MostSets, form.Fractures.Count); k++)
                        if (!form.Fractures[k].Gentle) sets.Add(joints.Set(rock.Block(i), form.Fractures[k], k));
                    foreach (var set in sets)
                        if (Math.Abs(set.Lean) > flattest)
                        {
                            flattest = Math.Abs(set.Lean);
                            dipX = set.Lean < 0 ? set.Z : -set.Z;
                            dipZ = set.Lean < 0 ? -set.X : set.X;
                        }
                    foreach (var set in sets)
                    {
                        float across = (set.Lean < 0 ? set.Z : -set.Z) * -dipZ + (set.Lean < 0 ? -set.X : set.X) * dipX;
                        left = Math.Max(left, across);
                        right = Math.Max(right, -across);
                    }
                    grade = 1 / flattest;
                    if (HillGrade * HillM < 2 * Cell * grade || Math.Min(left, right) > 0.5f || rock.Fracture(i, low + 0.25f * HillGrade * HillM).Density < Cracked) continue;
                    bool firm = true;
                    for (int k = 0; k < side * side && firm; k++)
                    {
                        int j = i + (k / side - room) * n + k % side - room;
                        for (float up = 0; up <= 0.5f * HillGrade * HillM && firm; up++) firm = rock.FormationAt(j, low + up) == form && RockMass.Hold(c, rock.Hardness(j, low + up)) >= c.StandHold;
                    }
                    if (!firm) continue;
                    turnX = left < right ? -dipZ : dipZ;
                    turnZ = left < right ? dipX : -dipX;
                    at = i;
                    break;
                }
            }
            Assert.True(at >= 0, "no firm, cracked rock body holds the hill");
            foreach (bool faces in new[] { true, false })
            {
                float fx = faces ? dipX : turnX, fz = faces ? dipZ : turnZ;
                float[] h = new float[n * n], slope = new float[n * n], flux = new float[n * n], fall = new float[n * n];
                for (int i = 0; i < n * n; i++)
                {
                    float px = (i % n - at % n) * Cell, pz = (i / n - at / n) * Cell;
                    h[i] = low + (px * fx + pz * fz < 0 ? HillGrade * Math.Max(0, HillM - MathF.Sqrt(px * px + pz * pz)) : 0);
                    slope[i] = Firm;
                }
                var before = (float[])h.Clone();
                var fail = new BlockFailure(c, rock, new bool[n * n], slope, new bool[n * n], new float[n * n]);
                double sunk = fail.Walls(h, flux, fall, null), cut = 0, carried = 0;
                int sx = dipX > 0 ? 1 : -1, sz = dipZ > 0 ? 1 : -1;
                float under = 0, rest = 0, ax = Math.Abs(dipX), az = Math.Abs(dipZ), far = Math.Max(ax, az);
                for (int i = 0; i < n * n; i++)
                {
                    carried += flux[i];
                    if (before[i] == h[i]) continue;
                    cut += (before[i] - h[i]) * Cell * Cell;
                    float skew = Math.Min(ax, az) / far, sum = 0, all = 0, off = float.MaxValue;
                    for (int part = 0; part < 2; part++)
                        for (int o = -1; o <= 2; o++)
                        {
                            float w = 1.5f - Math.Abs(o - skew);
                            if (w <= 0 || (o < 0 || o >= skew + 1) != (part == 1)) continue;
                            sum += w * (h[ax >= az ? i + sx + o * sz * n : i + sz * n + o * sx] + grade * Cell * (far + o * Math.Min(ax, az)));
                            all += w;
                            if (part == 1 || o == 1 || skew == 0) off = Math.Min(off, Math.Abs(h[i] - sum / all));
                        }
                    under = Math.Max(under, low + grade * Cell * ((at % n - i % n) * dipX + (at / n - i / n) * dipZ) - h[i]);
                    rest = Math.Max(rest, off);
                }
                string hill = $"hill facing {fx:F2},{fz:F2} on joints dipping {dipX:F2},{dipZ:F2} at grade {grade:F2}: {cut:F0} m3 cut, {carried:F0} carried" + (faces ? $", at most {under:F2} m under the joint plane through the hill's foot and at most {rest:F3} m off the joint grade above the ground down the dip" : "");
                Assert.True(sunk == 0 && Math.Abs(cut - carried) <= 1e-4 * cut, hill);
                Assert.True(faces ? cut > 1000 && under <= 0.01f && rest <= 0.011f : cut == 0, hill);
            }
        }
    }

    [Fact]
    public void AridCellsErodeLessAndHoldSteeperSlopes()
    {
        var c = new WorldConfig();
        Erosion.ClimateFactors(c, 250f, 8f, out float ae, out float ad, out float aslope, out float aq);
        Erosion.ClimateFactors(c, 3000f, 4f, out float he, out float hd, out float hslope, out float hq);
        Assert.True(ae < he && ad < hd, $"erodibility {ae} vs {he}, diffusion {ad} vs {hd}");
        Assert.True(aslope > hslope && aq > hq, $"slope {aslope} vs {hslope}, threshold {aq} vs {hq}");
    }

    [Fact]
    public void CrackedRockErodesTheSameTwice()
    {
        var c = new WorldConfig { Seed = TestWorlds.DefaultSeed, Size = 256, CellMeters = WorldConfig.CellMetersFor(4096), UniformRainMm = 1200f, ErosionStages = new[] { new ErosionStage(45f, 2e6f), new ErosionStage(22.5f, 5e5f), new ErosionStage(11.25f, 3e5f), new ErosionStage(5.625f, 2e5f) } };
        var a = WorldBudget.Generate(c, TestWorlds.Biomes, TestWorlds.Materials);
        int land = 0, cracked = 0;
        for (int i = 0; i < a.Height.Length; i++)
        {
            if (a.Sea[i]) continue;
            land++;
            if (a.Rock.Fracture(i, a.Height[i]).Density > 0.1f) cracked++;
        }
        Assert.True(cracked > land / 20 && cracked > 500, $"{cracked} of {land} land cells lie in a fracture zone");
        for (int again = 0; again < 2; again++)
        {
            var b = WorldBudget.Generate(c, TestWorlds.Biomes, TestWorlds.Materials);
            int moved = 0;
            for (int i = 0; i < a.Height.Length; i++) if (a.Height[i] != b.Height[i]) moved++;
            Assert.True(moved == 0, $"{moved} cells differ between two builds of one seed");
        }
    }

    [Fact]
    public void CreepLeavesTheShoreAboveTheLeastLandHeight()
    {
        var c = new WorldConfig { Size = 16 };
        int n = c.Size;
        var sea = new bool[n * n];
        var h = new float[n * n];
        var rate = new float[n * n];
        var soil = new Sediment(n * n);
        for (int i = 0; i < n * n; i++)
        {
            sea[i] = i % n < 6;
            h[i] = sea[i] ? -1f : Erosion.MinLandHeight + 0.2f * (i % n - 6);
            rate[i] = 1f;
            if (!sea[i]) soil.Add(i, 5f, 0f);
        }
        float before = h.Sum();
        double gone = 0;
        for (int step = 0; step < 6; step++) gone += new Regolith(c, null, sea).Creep(h, soil, rate);
        Assert.True(h.Sum() < before && gone > 0, "nothing crept");
        Assert.True(h.Where((v, i) => !sea[i]).Min() >= Erosion.MinLandHeight - 1e-4f, $"land at {h.Where((v, i) => !sea[i]).Min()} m");
    }

    [Fact]
    public void LedgesFadeAcrossTheWholeCellBesideOneHugeSlip()
    {
        const int steps = 1000;
        float most = 0, last = NearField.LedgeKeep(0f, 765f, 0f, 8.7f, 0f, 0.3f), first = last;
        for (int k = 1; k <= steps; k++)
        {
            float keep = NearField.LedgeKeep(0f, 765f, 0f, 8.7f, k / (float)steps, 0.3f);
            most = Math.Max(most, Math.Abs(keep - last) * steps);
            last = keep;
        }
        Assert.True(first > 0.99f && last < 0.3f, $"ledge keeps {first} then {last}");
        Assert.True(most < 1.5f, $"the ledge fades at {most} per cell");
    }

    [Fact]
    public void ShoreTheCoarseStageMissedGoesWithTheCoastBehindIt()
    {
        const int n = 96, m = n / 2, shore = 33, first = 10, end = 30;
        var c = new WorldConfig { Size = n, CellMeters = WorldConfig.CellMetersFor(2048) };
        var cc = new WorldConfig { Size = m, CellMeters = 2 * c.CellMeters };
        var rock = new RockMass(c, 1, new List<RockBody>(), TestWorlds.Materials, null);
        var coarseRock = new RockMass(cc, 2, new List<RockBody>(), TestWorlds.Materials, null, rock.Blocks);
        var coarseSea = new bool[m * m];
        for (int i = 0; i < m * m; i++) coarseSea[i] = 2 * (i % m) < shore;
        var coarse = new BlockFailure(cc, coarseRock, coarseSea, new float[m * m], new bool[m * m], new float[m * m]);
        Array.Fill(coarse.Heap, true);
        for (int y = first; y < end; y++) coarseSea[y * m + shore / 2 + 1] = coarseSea[y * m + shore / 2 + 2] = true;
        var sea = new bool[n * n];
        var h = new float[n * n];
        for (int i = 0; i < n * n; i++)
        {
            sea[i] = i % n < shore;
            h[i] = sea[i] ? -1.5f : 20f;
        }
        new BlockFailure(c, rock, sea, new float[n * n], new bool[n * n], new float[n * n]).Enter(coarse, h);
        int stood = 0, lost = 0;
        for (int y = 0; y < n; y++)
        {
            bool behind = y >= 2 * first && y < 2 * end;
            if (behind && !sea[y * n + shore]) stood++;
            if (!behind && sea[y * n + shore]) lost++;
        }
        Assert.True(stood == 0, $"{stood} shore cells the coarse stage never held stand in front of the coast it drowned");
        Assert.True(lost == 0, $"{lost} shore cells drowned in front of a coast that stands");
    }

    [Fact]
    public void WaveSandLiesNoHigherThanTheWavesLeaveIt()
    {
        const int n = 96, shore = 64, brink = 58;
        var c = new WorldConfig { Size = n, CellMeters = WorldConfig.CellMetersFor(2048) };
        var rock = new RockMass(c, 1, new List<RockBody>(), TestWorlds.Materials, null);
        var sea = new bool[n * n];
        var h = new float[n * n];
        for (int i = 0; i < n * n; i++)
        {
            sea[i] = i % n < shore;
            h[i] = i % n < brink ? -30f : sea[i] ? -1.5f : 20f;
        }
        var open = (bool[])sea.Clone();
        float before = h.Where((_, i) => open[i]).Sum();
        var blocks = new BlockFailure(c, rock, sea, new float[n * n], new bool[n * n], new float[n * n]);
        var start = (float[])h.Clone();
        for (int step = 0; step < 40; step++) blocks.Waves(h, null, step);
        float top = h.Where((_, i) => open[i]).Max(), laid = h.Where((_, i) => open[i]).Sum() - before;
        Assert.True(laid > n, $"only {laid} m of sand settled in {n} columns of sea floor");
        Assert.True(top <= -1f, $"{h.Where((v, i) => open[i] && v > -1f).Count()} sea floor cells stand above the waves' -1 m, the highest at {top} m");
        float Bend(int i, int step)
        {
            float a = h[i - 2 * step] + h[i] - 2 * h[i - step], b = h[i - step] + h[i + step] - 2 * h[i], d = h[i] + h[i + 2 * step] - 2 * h[i + step];
            return a * b >= 0 || b * d >= 0 ? 0 : Math.Min(Math.Abs(b), Math.Min(Math.Abs(a), Math.Abs(d)));
        }
        int bent = 0, moved = 0;
        float worst = 0;
        for (int y = 3; y < n - 3; y++)
            for (int x = 3; x < shore - 2; x++)
            {
                int i = y * n + x;
                if (Math.Abs(h[i] - start[i]) <= WorldChecks.BeachRippleBend) continue;
                float bend = Math.Max(Bend(i, 1), Bend(i, n));
                worst = Math.Max(worst, bend);
                moved++;
                if (bend > WorldChecks.BeachRippleBend) bent++;
            }
        Assert.True(bent <= moved * WorldChecks.BeachRippleShare, $"{bent} of the {moved} sea floor cells the waves moved stand in a zig-zag against their neighbours, the worst by {worst} m");
    }
}
