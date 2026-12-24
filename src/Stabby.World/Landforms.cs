using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static class Landforms
    {
        public const float TorChance = 0.45f, HoodooChance = 0.55f;
        public const float TorMinR = 14f, TorMaxR = 18f, TorRound = 0.15f, TorWide = 0.62f, TorCore = 0.1f, TorDome = 0.06f, TorTaper = 0.4f, TorLump = 0.35f, TorShrink = 0.16f, TorShift = 0.26f, TorTurn = 0.3f, TorFuse = 0.3f, TorSink = 0.3f, TorJoint = 0.18f, TorDrop = 0.6f, TorShoulder = 0.3f, TorCrestM = 11.25f;
        public const float HoodooMinR = 6f, HoodooMaxR = 7.5f, HoodooMinRise = 8f, HoodooMaxRise = 14f, HoodooMinPinch = 0.2f, HoodooMaxPinch = 0.38f, HoodooCap = 1.15f, HoodooSpread = 5f, HoodooGap = 2.8f, HoodooCapR = 0.78f, HoodooMinBands = 2.2f, HoodooMaxBands = 3.4f, HoodooBand = 0.32f, HoodooLump = 0.12f, HoodooCapLump = 0.3f;
        public const float HoodooFoot = 1f / (1f - FeatureEdit.Flare);
        public const int TorLayers = 5, HoodooCount = 6, SeatLevel = 3;
        public const float MaxRiseM = 110f;

        public const float ButteChance = 0.4f, ButteMinCap = 28f, ButteMaxCap = 40f, ButteMinRise = 50f, ButteMaxRise = 80f, ButteMinSlope = 0.35f, ButteMaxSlope = 0.45f, ButteApron = 0.9f, ButteSink = 4f, ButteReliefM = 14f, ButteClearM = 600f, ButteGrooveGap = 8f, ButteDryM = 22.5f;

        public static bool Of(int shape) => shape == FeatureEdit.Tor || shape == FeatureEdit.Hoodoo || shape == FeatureEdit.Butte || shape == FeatureEdit.Cenote;

        public const int TileBudget = 12;

        public static string Name(int shape) => shape == FeatureEdit.Tor ? "tor" : shape == FeatureEdit.Butte ? "butte" : shape == FeatureEdit.Cenote ? "cenote" : "hoodoo";

        public static bool Fits(List<FeatureEdit> tile, List<FeatureEdit> list, int from)
        {
            int used = tile.Count;
            for (int q = from; q < list.Count; q++) if (Of(list[q].Shape)) used++;
            if (used > TileBudget) { Fallbacks.Add(Fallbacks.TileBudgetFull); return false; }
            foreach (var e in tile) if (Features.Overlaps(e, list, from)) return false;
            return true;
        }

        public static bool TileFull(List<FeatureEdit> list, FeatureEdit e, float cm)
        {
            int tile = Features.TileOf(e, cm), used = 0;
            foreach (var x in list) if (Of(x.Shape) && Features.TileOf(x, cm) == tile) used++;
            if (used >= TileBudget) Fallbacks.Add(Fallbacks.TileBudgetFull);
            return used >= TileBudget;
        }

        internal static int Pad(GeneratedWorld w, float reachM) => Features.MarginCells(w.Config.CellMeters) + (int)Math.Ceiling(reachM / w.Config.CellMeters);

        internal static bool DryAround(GeneratedWorld w, int x, int y, int reach)
        {
            int n = w.Config.Size;
            for (int dy = -reach; dy <= reach; dy++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    int px = x + dx, py = y + dy;
                    if (px < 0 || py < 0 || px >= n || py >= n || !Features.Dry(w, py * n + px)) return false;
                }
            return true;
        }

        public static int TorSite(GeneratedWorld w, TerrainDetail detail, RockMass mass, bool[] biomes, int tx, int ty, float size, float ux, float uz)
        {
            float cm = w.Config.CellMeters, score = float.MinValue;
            int n = w.Config.Size, pad = Pad(w, (1.5f + TorJoint) * TorMaxR), best = -1, t = Features.TileCells(cm);
            int step = WorldConfig.StrideFor(cm, TorCrestM), dry = Math.Max(1, (int)(TorMaxR / cm));
            for (int y = ty * t + pad; y < (ty + 1) * t - pad; y++)
                for (int x = tx * t + pad; x < (tx + 1) * t - pad; x++)
                {
                    int i = y * n + x, b = w.Biome[i];
                    if (b < 0 || !biomes[b] || !Features.Dry(w, i)) continue;
                    bool crest = true;
                    for (int k = 0; k < 8 && crest; k++) crest = w.Height[i + step * (Grid.DY[k] * n + Grid.DX[k])] <= w.Height[i] + TorShoulder * size;
                    if (!crest || !DryAround(w, x, y, dry)) continue;
                    float lo = TorBase(detail, x, y, size, ux, uz, cm, out float hi);
                    if (hi - lo > TorDrop * size) continue;
                    float v = mass.Hardness(i, w.Height[i]);
                    if (v > score) { score = v; best = i; }
                }
            return best;
        }

        public static int HoodooSite(GeneratedWorld w, RockMass mass, bool[] biomes, int tx, int ty)
        {
            int n = w.Config.Size, pad = Pad(w, (HoodooSpread + 1.5f * HoodooCap) * HoodooMaxR), best = -1, t = Features.TileCells(w.Config.CellMeters);
            float score = float.MinValue, rise = 0.5f * (HoodooMinRise + HoodooMaxRise) * HoodooMaxR;
            int reach = Math.Max(1, (int)Math.Ceiling(HoodooSpread * HoodooMaxR / w.Config.CellMeters));
            for (int y = ty * t + pad; y < (ty + 1) * t - pad; y++)
                for (int x = tx * t + pad; x < (tx + 1) * t - pad; x++)
                {
                    int i = y * n + x, b = w.Biome[i];
                    if (b < 0 || !biomes[b] || !Features.Dry(w, i)) continue;
                    float h = w.Height[i], v = mass.Hardness(i, h + rise) - mass.Hardness(i, h + 0.5f * rise);
                    if (v <= score || !DryAround(w, x, y, reach)) continue;
                    score = v; best = i;
                }
            return best;
        }

        public static float ButteWall(float cap) => cap * (1f + FeatureEdit.ButteLobe + FeatureEdit.ButteBay) + FeatureEdit.ButteSwellM + 0.5f * FeatureEdit.ButteLeanM + FeatureEdit.ButteBlockOutM;

        public static float ButteFoot(float cap, float apron) => cap * (1f + FeatureEdit.ButteLobe) + apron + FeatureEdit.ButteLumpM + FeatureEdit.ButteBand + 1f;

        public static float ButteReach(float cap, float apron) => ButteWall(cap) + apron + FeatureEdit.ButteLumpM + FeatureEdit.ButteBand + 1f;

        public static int ButteSite(GeneratedWorld w, RockMass mass, bool[] biomes, int tx, int ty, float reachM, float footM, float rise)
        {
            float cm = w.Config.CellMeters, score = float.MinValue;
            int n = w.Config.Size, pad = Pad(w, reachM), best = -1, t = Features.TileCells(cm);
            int reach = Math.Max(1, (int)Math.Ceiling(footM / cm)), dry = reach + WorldConfig.StrideFor(cm, ButteDryM, 2);
            for (int y = ty * t + pad; y < (ty + 1) * t - pad; y++)
                for (int x = tx * t + pad; x < (tx + 1) * t - pad; x++)
                {
                    int i = y * n + x, b = w.Biome[i];
                    if (b < 0 || !biomes[b] || !Features.Dry(w, i)) continue;
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int dy = -reach; dy <= reach; dy++)
                        for (int dx = -reach; dx <= reach; dx++)
                        {
                            float h = w.Height[i + dy * n + dx];
                            lo = Math.Min(lo, h); hi = Math.Max(hi, h);
                        }
                    if (hi - lo > ButteReliefM) continue;
                    float v = mass.Hardness(i, w.Height[i] + 0.8f * rise) - (hi - lo) / ButteReliefM;
                    if (v <= score || Crowded(w, x * cm, y * cm, footM) || !DryAround(w, x, y, dry)) continue;
                    score = v; best = i;
                }
            return best;
        }

        internal static bool Crowded(GeneratedWorld w, float x, float z, float reachM)
        {
            var sketch = w.Sketch;
            if (sketch == null) return false;
            float cm = w.Config.CellMeters;
            foreach (var l in sketch.Landmarks)
            {
                float dx = l.X * cm - x, dz = l.Y * cm - z;
                if (dx * dx + dz * dz < ButteClearM * ButteClearM) return true;
            }
            foreach (var m in sketch.Mesas) if (Mesas.Dist(m, x, z) - reachM < Mesas.Toe(m, 0.8f)) return true;
            return Volcanoes.Near(sketch, x, z) < reachM;
        }

        public static void Butte(GeneratedWorld w, TerrainDetail detail, RockMass mass, bool[] biomes, int tx, int ty, ref Rng r, List<FeatureEdit> output)
        {
            float roll = r.NextFloat(), cap = r.Range(ButteMinCap, ButteMaxCap), rise = r.Range(ButteMinRise, ButteMaxRise), slope = r.Range(ButteMinSlope, ButteMaxSlope), seed = r.NextFloat();
            if (roll >= ButteChance) return;
            float apron = ButteApron * slope * rise, reach = ButteReach(cap, apron);
            int site = ButteSite(w, mass, biomes, tx, ty, reach, ButteFoot(cap, apron), rise);
            if (site < 0) return;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, cx = site % n, cz = site / n, foot = float.MaxValue;
            for (int ring = 0; ring <= 4; ring++)
                for (int k = 0; k < 16; k++)
                {
                    float a = k * (float)Math.PI / 8f, d = reach * ring / 4f / cm;
                    foot = Math.Min(foot, detail.HeightAt(cx + d * (float)Math.Cos(a), cz + d * (float)Math.Sin(a)));
                }
            int pick = (int)(slope * rise), lo = (int)(ButteMinSlope * rise), hi = (int)(ButteMaxSlope * rise);
            float jump = float.MinValue;
            for (int v = lo; v <= hi; v++)
            {
                float j = mass.Hardness(site, foot + v + 3f) - mass.Hardness(site, foot + v - 3f);
                if (j > jump) { jump = j; pick = v; }
            }
            float soft = float.MaxValue, second = float.MaxValue, p = pick + 0.5f * (rise - pick), q = p;
            for (float v = pick + 6f; v <= rise - 6f; v += 1f)
            {
                float h = mass.Hardness(site, foot + v);
                if (h < soft) { soft = h; p = v; }
            }
            for (float v = pick + 6f; v <= rise - 6f; v += 1f)
            {
                float h = mass.Hardness(site, foot + v);
                if (Math.Abs(v - p) >= ButteGrooveGap && h < second) { second = h; q = v; }
            }
            output.Add(new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Butte, R = reach, H = ButteSink, W = mass.Hardness(site, foot + 0.5f * rise), Bed = mass.Offset(site), D = cap, F = pick, P = p, T = q, N = apron * pick / (slope * rise), S = seed, Ax = cx * cm, Bx = cx * cm, Az = cz * cm, Bz = cz * cm, Ay = foot, By = foot + rise });
        }

        static float Foot(TerrainDetail detail, float cx, float cz, float r, float cm)
        {
            float lo = detail.HeightAt(cx, cz), q = r / cm;
            for (int k = 0; k < 8; k++) lo = Math.Min(lo, detail.HeightAt(cx + Grid.DX[k] * q, cz + Grid.DY[k] * q));
            return lo;
        }

        public static float TorBase(TerrainDetail detail, float cx, float cz, float size, float ux, float uz, float cm, out float hi)
        {
            float round = TorRound * size, along = (size - 0.5f * round) / cm, across = (TorWide * size - round) / cm, lo = float.MaxValue;
            hi = float.MinValue;
            for (int a = -2; a <= 2; a++)
                for (int b = -1; b <= 1; b++)
                {
                    float h = detail.HeightAt(cx + ux * along * 0.5f * a - uz * across * b, cz + uz * along * 0.5f * a + ux * across * b);
                    lo = Math.Min(lo, h);
                    hi = Math.Max(hi, h);
                }
            return lo;
        }

        static void Unit(ref float x, ref float z)
        {
            float l = (float)Math.Sqrt(x * x + z * z);
            if (l < 0.2f) { x = 1f; z = 0f; return; }
            x /= l; z /= l;
        }

        public static void Tor(GeneratedWorld w, TerrainDetail detail, RockMass mass, bool[] biomes, int tx, int ty, ref Rng r, List<FeatureEdit> output)
        {
            float roll = r.NextFloat(), r0 = r.Range(TorMinR, TorMaxR), layerRoll = r.NextFloat(), splitRoll = r.NextFloat(), dx = r.Range(-1f, 1f), dz = r.Range(-1f, 1f), seed = r.NextFloat();
            var shift = new float[TorLayers * 6];
            for (int k = 0; k < shift.Length; k++) shift[k] = r.Range(-1f, 1f);
            if (roll >= TorChance) return;
            Unit(ref dx, ref dz);
            float bx = dx - dz * TorTurn * Away(shift[2]), bz = dz + dx * TorTurn * Away(shift[2]), bs = r0 * (1f + 0.08f * shift[3]);
            Unit(ref bx, ref bz);
            int site = TorSite(w, detail, mass, biomes, tx, ty, bs, bx, bz);
            if (site < 0) return;
            int n = w.Config.Size, layers = 3 + (int)(layerRoll * (TorLayers - 2));
            float cm = w.Config.CellMeters, cx = site % n, cz = site / n;
            float foot = TorBase(detail, cx, cz, bs, bx, bz, cm, out _), crest = detail.HeightAt(cx, cz), px = cx * cm, pz = cz * cm, y = foot, last = 0f;
            int first = output.Count;
            for (int k = 0; k < layers; k++)
            {
                int o = k * 6;
                float size = r0 * (1f - TorShrink * k) * (1f + 0.08f * shift[o + 3]);
                float round = TorRound * size, len = size - round, wide = TorWide * size - round, core = TorCore * size, half = round + core;
                if (k == 0)
                {
                    float top = crest + 2f * half * (1f - TorSink), bottom = foot - round;
                    core = Math.Max(core, 0.5f * (top - bottom) - round);
                    half = round + core;
                    y = 0.5f * (top + bottom);
                }
                else y = y + last + half - TorFuse * round;
                if (k > 0) { px += Away(shift[o]) * TorShift * size; pz += Away(shift[o + 1]) * TorShift * size; }
                float ux = dx - dz * TorTurn * Away(shift[o + 2]), uz = dz + dx * TorTurn * Away(shift[o + 2]);
                Unit(ref ux, ref uz);
                var rock = new Rock { Round = round, Core = core, Dome = k == 0 ? 0f : Math.Min(TorDome * size, core), Taper = k == 0 ? 0f : TorTaper * shift[o + 4], Lump = TorLump * round, Seed = seed };
                bool split = k == 0 && splitRoll < 0.6f || k == 1 && splitRoll < 0.25f && layers < TorLayers;
                if (split)
                {
                    float joint = TorJoint * size * (1f + 0.6f * shift[o + 5]), piece = 0.5f * (len - joint), off = 0.5f * (len + joint) + 0.5f * round;
                    Slab(output, rock, wide, px - ux * off, y, pz - uz * off, ux, uz, piece);
                    rock.Taper = k == 0 ? 0f : -TorTaper * shift[o + 5];
                    Slab(output, rock, wide * (0.85f + 0.1f * shift[o + 3]), px + ux * off, y + 0.15f * core * shift[o], pz + uz * off, ux, uz, piece);
                }
                else Slab(output, rock, wide, px, y, pz, ux, uz, len);
                last = half;
            }
            for (int k = first; k < output.Count; k++)
                if (WorldChecks.TorOverhangs(detail, output[k], cm, out _)) { output.RemoveRange(first, output.Count - first); return; }
        }

        static float Seat(float cells, float cm)
        {
            float step = NearField.NodeStep(SeatLevel);
            return (float)Math.Round(cells * cm / step) * step / cm;
        }

        static float Away(float s) => s < 0f ? -0.4f + 0.6f * s : 0.4f + 0.6f * s;

        struct Rock
        {
            public float Round, Core, Dome, Taper, Lump, Seed;
        }

        static void Slab(List<FeatureEdit> output, Rock k, float wide, float x, float y, float z, float ux, float uz, float len)
            => output.Add(new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Tor, R = k.Round, W = Math.Max(wide, 0.01f), H = k.Core, T = k.Taper, D = k.Dome, N = k.Lump, S = k.Seed, Ax = x - ux * len, Ay = y, Az = z - uz * len, Bx = x + ux * len, By = y, Bz = z + uz * len });

        public static void Hoodoo(GeneratedWorld w, TerrainDetail detail, RockMass mass, bool[] biomes, int tx, int ty, ref Rng r, List<FeatureEdit> output)
        {
            float roll = r.NextFloat();
            int count = 3 + (int)(r.NextFloat() * (HoodooCount - 2));
            var pick = new float[HoodooCount * 12];
            for (int k = 0; k < pick.Length; k++) pick[k] = r.Range(-1f, 1f);
            if (roll >= HoodooChance) return;
            int site = HoodooSite(w, mass, biomes, tx, ty);
            if (site < 0) return;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, bx = site % n, bz = site / n;
            int start = output.Count;
            for (int q = 0; q < Math.Min(count, HoodooCount); q++)
            {
                int o = q * 12;
                float u = 0.5f + 0.5f * pick[o + 2], v = 0.5f + 0.5f * pick[o + 3], f = 0.5f + 0.5f * pick[o + 6];
                float rad = HoodooMinR + (HoodooMaxR - HoodooMinR) * u;
                float rise = Math.Min((HoodooMinRise + (HoodooMaxRise - HoodooMinRise) * v) * rad, MaxRiseM - rad);
                float spread = q == 0 ? 0f : HoodooSpread * HoodooMaxR / cm;
                float cx = Seat(bx + pick[o] * spread, cm), cz = Seat(bz + pick[o + 1] * spread, cm);
                bool clear = true;
                for (int p = start; p < output.Count && clear; p += 2)
                {
                    float gx = output[p].Ax - cx * cm, gz = output[p].Az - cz * cm, gap = HoodooGap * Math.Max(rad, output[p].R / HoodooFoot);
                    clear = gx * gx + gz * gz >= gap * gap;
                }
                if (!clear) continue;
                float pinch = HoodooMinPinch + (HoodooMaxPinch - HoodooMinPinch) * f, neck = 0.72f + 0.12f * pick[o + 7];
                float foot = Foot(detail, cx, cz, rad, cm), top = foot + rise;
                float capR = HoodooCapR * rad * (1f + 0.12f * pick[o + 10]), reach = HoodooCap * rad + 0.1f * rad, len = Math.Max(0f, reach - capR), mid = top - capR;
                float dx = pick[o + 4], dz = pick[o + 5];
                Unit(ref dx, ref dz);
                float x = cx * cm, z = cz * cm, shaft = rad * HoodooFoot, tilt = 0.25f * capR * pick[o + 11], lean = 0.3f * pick[o + 10], s = 0.5f + 0.5f * pick[o + 9];
                float bands = HoodooMinBands + (HoodooMaxBands - HoodooMinBands) * (0.5f + 0.5f * pick[o + 8]);
                output.Add(new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Hoodoo, R = shaft, P = pinch * rad / shaft, T = neck, D = HoodooBand * rad / shaft, F = bands, N = HoodooLump * rad, S = s, Ax = x, Ay = foot - 0.5f * rad, Az = z, Bx = x, By = mid - capR, Bz = z });
                output.Add(new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Hoodoo, R = capR, N = HoodooCapLump * capR, S = 1f - s, Ax = x - dx * len * (1f + lean), Ay = mid - tilt, Az = z - dz * len * (1f + lean), Bx = x + dx * len * (1f - lean), By = mid + tilt, Bz = z + dz * len * (1f - lean) });
            }
        }
    }
}
