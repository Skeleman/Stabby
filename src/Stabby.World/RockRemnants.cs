using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static class RockRemnants
    {
        public const float RimM = 34f, RimDrop = 12f, RimBack = 0.25f, RimFace = 0.35f, FrontM = 62f, WideFrontM = 100f, SnapM = 10f;
        public const float HardMin = 0.5f, SoftMax = 0.35f, BedMinM = 3f, BedStepM = 0.5f, TopRotM = 4f, TorLayering = 0.3f, TorHard = 0.6f;
        public const float SteepMax = 0.5f, WideSteepMax = 0.6f, DryM = 8f, SlotM = 3.5f, LevelM = 0.5f;
        public const float BlockLo = 0.28f, BlockHi = 0.62f, MinR = 6f, SlimMaxR = 16f, WideMinR = 20f, WideMaxR = 36f, SlimRise = 1.6f, SlimMost = 10f, WideRise = 0.8f, MaxRiseM = 110f;
        public const float BlocksPerSlim = 2.5f, BlocksPerTor = 14f, WearLo = 0.01f, WearHi = 0.1f, Overhang = 0.45f, CapMost = 1.3f, CapRound = 0.16f;
        public const float SpanCaps = 1.5f, SpanMinCapM = 8f, SpanLevelM = 3f, SpanCrown = 0.72f, OutlineStepM = 0.5f;
        public const int TorLayers = 4;

        struct Spot { public int Cell; public float Edge, Off; public uint Draw; }

        struct Member { public float X, Z, R, Reach, Top, Neck; public int First; }

        public static bool Rim(GeneratedWorld w, int x, int y, out int dir, out float drop)
        {
            int n = w.Config.Size, i = y * n + x;
            float cm = w.Config.CellMeters, h = w.Height[i], least = h;
            dir = -1;
            drop = RimDrop;
            if (h <= 0f || w.Sea[i]) return false;
            int pad = WorldConfig.StrideFor(cm, RimM);
            if (x < pad || y < pad || x >= n - pad || y >= n - pad) return false;
            for (int k = 0; k < 8; k++) least = Math.Min(least, w.Height[i + Grid.DY[k] * n + Grid.DX[k]]);
            if (h - least <= RimFace * cm) return false;
            for (int k = 0; k < 8; k++)
            {
                float cell = cm * Grid.Dist[k];
                if (h - w.Height[i + Grid.DY[k] * n + Grid.DX[k]] <= RimFace * cell) continue;
                int s = Math.Max(1, (int)Math.Round(RimM / cell)), step = s * (Grid.DY[k] * n + Grid.DX[k]);
                float fall = h - w.Height[i + step];
                if (fall < drop || Math.Abs(w.Height[i - step] - h) >= RimBack * s * cell) continue;
                drop = fall;
                dir = k;
            }
            return dir >= 0;
        }

        public static bool Edge(GeneratedWorld w, float x, float z, float reachM, out float level)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            level = float.MinValue;
            int x0 = Math.Max(0, (int)Math.Floor((x - reachM) / cm)), x1 = Math.Min(n - 1, (int)Math.Ceiling((x + reachM) / cm));
            int y0 = Math.Max(0, (int)Math.Floor((z - reachM) / cm)), y1 = Math.Min(n - 1, (int)Math.Ceiling((z + reachM) / cm));
            for (int j = y0; j <= y1; j++)
                for (int i = x0; i <= x1; i++)
                {
                    float dx = x - i * cm, dz = z - j * cm;
                    if (dx * dx + dz * dz > reachM * reachM || w.Height[j * n + i] <= level || !Rim(w, i, j, out int k, out _)) continue;
                    if (dx * Grid.DX[k] + dz * Grid.DY[k] > 0f) level = w.Height[j * n + i];
                }
            return level > float.MinValue;
        }

        public static bool Beds(RockMass mass, int i, float top, float ground, out float neckTop, out float neckFoot)
        {
            float v = top;
            neckTop = neckFoot = ground;
            while (v > top - TopRotM && mass.Bulk(i, v) < HardMin) v -= BedStepM;
            if (mass.Bulk(i, v) < HardMin || mass.Bulk(i, v - BedStepM) < HardMin) return false;
            while (v > ground && mass.Bulk(i, v) > SoftMax) v -= BedStepM;
            if (top - v < BedMinM || v <= ground) return false;
            neckTop = v;
            while (v > ground && mass.Bulk(i, v) <= SoftMax) v -= BedStepM;
            neckFoot = v;
            return neckTop - neckFoot >= BedMinM;
        }

        static bool Jointed(RockMass mass, int i, float top, float ground, out GeoSample at)
        {
            at = default;
            float mid = 0.5f * (top + ground);
            mass.Geology.At(i, mass.RockZ(i, mid), ref at);
            if (at.Layering > TorLayering && mass.KindAt(i, mid) == Fall.Strata) return false;
            for (float v = ground; v <= top; v += 2f) if (mass.Bulk(i, v) < TorHard) return false;
            return true;
        }

        static bool Stands(GeneratedWorld w, TerrainDetail detail, float x, float z, float reach, float steep, out float lo, out float hi)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, dry = reach + DryM;
            lo = hi = detail.Sample(x, z);
            int x0 = (int)Math.Floor((x - dry) / cm), x1 = (int)Math.Ceiling((x + dry) / cm), y0 = (int)Math.Floor((z - dry) / cm), y1 = (int)Math.Ceiling((z + dry) / cm);
            if (x0 < 0 || y0 < 0 || x1 >= n || y1 >= n) return false;
            for (int j = y0; j <= y1; j++)
                for (int i = x0; i <= x1; i++)
                {
                    float dx = i * cm - x, dz = j * cm - z, d = dx * dx + dz * dz;
                    if (d <= dry * dry && !Features.Dry(w, j * n + i)) return false;
                }
            for (int ring = 1; ring <= 2; ring++)
                for (int k = 0; k < 8; k++)
                {
                    float d = 0.5f * ring * reach / Grid.Dist[k], h = detail.Sample(x + Grid.DX[k] * d, z + Grid.DY[k] * d);
                    lo = Math.Min(lo, h);
                    hi = Math.Max(hi, h);
                }
            return hi - lo <= steep * 2f * reach;
        }

        static bool DryUnder(GeneratedWorld w, in FeatureEdit e)
        {
            float cm = w.Config.CellMeters;
            for (int y = (int)Math.Round(e.MinZ / cm); y <= (int)Math.Round(e.MaxZ / cm); y++)
                for (int x = (int)Math.Round(e.MinX / cm); x <= (int)Math.Round(e.MaxX / cm); x++)
                    if (!Features.Dry(w, y * w.Config.Size + x)) return false;
            return true;
        }

        static List<Spot> Spots(GeneratedWorld w, int tx, int ty, ulong stream)
        {
            int n = w.Config.Size, t = Features.TileCells(w.Config.CellMeters), pad = Landforms.Pad(w, 0f);
            float cm = w.Config.CellMeters;
            int x0 = tx * t, y0 = ty * t;
            float[] edge = null, off = null;
            for (int y = y0; y < y0 + t; y++)
                for (int x = x0; x < x0 + t; x++)
                {
                    if (!Rim(w, x, y, out int k, out _)) continue;
                    if (edge == null) { edge = new float[t * t]; off = new float[t * t]; }
                    float cell = cm * Grid.Dist[k], h = w.Height[y * n + x];
                    for (int s = 1; s * cell <= WideFrontM; s++)
                    {
                        int px = x + s * Grid.DX[k] - x0, py = y + s * Grid.DY[k] - y0;
                        if (px < pad || py < pad || px >= t - pad || py >= t - pad) continue;
                        int c = py * t + px;
                        if (off[c] > 0f && off[c] <= s * cell) continue;
                        off[c] = s * cell;
                        edge[c] = h;
                    }
                }
            var spots = new List<Spot>();
            if (edge == null) return spots;
            for (int c = 0; c < edge.Length; c++)
            {
                if (off[c] <= 0f) continue;
                int i = (y0 + c / t) * n + x0 + c % t;
                spots.Add(new Spot { Cell = i, Edge = edge[c], Off = off[c], Draw = new Rng(Rng.Mix(stream + (ulong)i)).NextU32() });
            }
            spots.Sort((a, b) => a.Draw != b.Draw ? a.Draw.CompareTo(b.Draw) : a.Cell.CompareTo(b.Cell));
            return spots;
        }

        public static void Tile(GeneratedWorld w, TerrainDetail detail, RockMass mass, Joints sets, int tx, int ty, ulong sites, ulong shapes, List<FeatureEdit> list, int from, List<FeatureEdit> output)
        {
            var spots = Spots(w, tx, ty, sites);
            if (spots.Count == 0) return;
            float cm = w.Config.CellMeters;
            int n = w.Config.Size;
            var kept = new List<Member>();
            var made = new List<FeatureEdit>();
            foreach (var p in spots)
            {
                var r = new Rng(Rng.Mix(shapes + (ulong)p.Cell));
                float live = r.NextFloat(), wear = r.Range(WearLo, WearHi), size = r.Range(BlockLo, BlockHi), blocks = r.NextFloat();
                float top = p.Edge - wear * p.Off, ground = w.Height[p.Cell];
                if (top - ground < RimDrop * 0.75f || top - ground > MaxRiseM) continue;
                var at = new GeoSample();
                mass.Geology.At(p.Cell, mass.RockZ(p.Cell, top - BedMinM), ref at);
                float space = at.FractureSpacingM, share = cm * cm / (space * space);
                if (live >= share / BlocksPerSlim) continue;
                bool bedded = Beds(mass, p.Cell, top, ground, out float neckTop, out float neckFoot);
                if (!bedded && (live >= share / BlocksPerTor || !Jointed(mass, p.Cell, top, ground, out at))) continue;
                float block = size * space, rad = block * ((float)Math.Ceiling(MinR / block) + (!bedded || blocks < 0.65f ? 0f : blocks < 0.88f ? 1f : 2f));
                made.Clear();
                Member m;
                if (!bedded) m = Tor(w, detail, mass, sets, p, top, Math.Min(rad, SlimMaxR), ref r, made);
                else if (rad >= WideMinR) m = Butte(w, detail, mass, p, top, neckTop, neckFoot, Math.Min(rad, WideMaxR), ref r, made);
                else m = Pillar(w, detail, mass, sets, p, top, Math.Min(rad, SlimMaxR), at, ref r, made);
                if (made.Count == 0 || output.Count + made.Count > Landforms.TileBudget) continue;
                bool clear = true;
                foreach (var e in made) clear &= Features.Inside(e, cm) && DryUnder(w, e) && !Features.Overlaps(e, list, from);
                foreach (var o in kept)
                {
                    float dx = o.X - m.X, dz = o.Z - m.Z, gap = o.Reach + m.Reach + SlotM;
                    clear &= dx * dx + dz * dz >= gap * gap;
                }
                if (!clear) continue;
                m.First = output.Count;
                kept.Add(m);
                output.AddRange(made);
            }
            Spans(w, kept, shapes, list, from, output);
        }

        static Member Pillar(GeneratedWorld w, TerrainDetail detail, RockMass mass, Joints sets, Spot p, float top, float rad, in GeoSample at, ref Rng r, List<FeatureEdit> made)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, x = Seat(p.Cell % n * cm + r.Range(-0.5f, 0.5f) * cm), z = Seat(p.Cell / n * cm + r.Range(-0.5f, 0.5f) * cm);
            float pinch = r.NextFloat(), lap = r.NextFloat(), band = r.NextFloat(), s = r.NextFloat(), wide = r.Range(0.72f, 1f), slide = r.Range(-0.18f, 0.18f), split = r.NextFloat(), tilt = r.Range(-0.5f, 0.5f);
            var m = new Member { X = x, Z = z, Top = top };
            int cell = (int)Math.Round(z / cm) * n + (int)Math.Round(x / cm);
            rad = Math.Min(SlimMaxR, Math.Max(rad, (top - w.Height[p.Cell]) / SlimMost));
            float shaft = rad / (1f - FeatureEdit.Flare);
            if (p.Off > FrontM || p.Off < shaft || !Stands(w, detail, x, z, shaft, SteepMax, out float lo, out float hi) || top - lo < SlimRise * rad || top - lo > MaxRiseM) return m;
            if (!Beds(mass, cell, top, hi, out float neckTop, out float neckFoot)) return m;
            float cap = top - neckTop, ay = lo - 0.5f * rad, by = top - 1.1f * rad, neck = Math.Min(neckTop - Math.Min(0.5f * (neckTop - neckFoot), rad), by - 0.2f * rad);
            if (neck <= neckFoot || neck <= hi) return m;
            float soft = mass.Bulk(cell, neck), bite = Math.Max(0f, Math.Min(1f, (HardMin - soft) / HardMin));
            sets.Body(mass.Block(cell), out float ux, out float uz, out float vx, out float vz, out _, out _);
            if (split < 0.5f) { ux = vx; uz = vz; }
            float half = rad * (1.02f + Overhang * (1f - Math.Min(1f, cap / (2.5f * rad))) + 0.12f * lap), tall = 0.5f * Math.Max(BedMinM, Math.Min(cap, CapMost * rad));
            float round = Math.Min(CapRound * half, 0.45f * tall), lump = 0.35f * round, core = tall - round, mid = top - tall;
            float across = Math.Max(0.01f, wide * half - round), along = half - round, ox = ux * slide * rad, oz = uz * slide * rad;
            made.Add(new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Hoodoo, R = shaft, P = (0.16f + 0.16f * bite + 0.08f * pinch) * rad / shaft, T = (neck - ay) / (by - ay), D = 0.4f * at.Layering * rad / shaft, F = 1.8f + 2.4f * band, N = 0.12f * rad, S = s, Ax = x, Ay = ay, Az = z, Bx = x, By = by, Bz = z });
            made.Add(new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Tor, R = round, W = across, H = core, T = tilt, D = Math.Min(0.05f * half, core), N = lump, S = 1f - s, Ax = x + ox - ux * along, Ay = mid, Az = z + oz - uz * along, Bx = x + ox + ux * along, By = mid, Bz = z + oz + uz * along });
            m.R = rad;
            m.Neck = neckTop;
            m.Reach = Math.Max(shaft, half * (float)Math.Sqrt(1f + wide * wide) + Math.Abs(slide) * rad);
            return m;
        }

        static Member Tor(GeneratedWorld w, TerrainDetail detail, RockMass mass, Joints sets, Spot p, float top, float rad, ref Rng r, List<FeatureEdit> made)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, x = (p.Cell % n + r.Range(-0.5f, 0.5f)) * cm, z = (p.Cell / n + r.Range(-0.5f, 0.5f)) * cm, s = r.NextFloat();
            var m = new Member { X = x, Z = z, Top = top, Neck = top, R = rad, Reach = 1.45f * rad };
            if (p.Off > FrontM || p.Off < rad || !Stands(w, detail, x, z, rad, SteepMax, out float lo, out float hi) || top - hi < 0.6f * rad || top - lo > 2.6f * rad) return m;
            int layers = Math.Min(TorLayers, Math.Max(1, (int)((top - lo) / (r.Range(0.5f, 0.9f) * rad))));
            sets.Body(mass.Block(p.Cell), out float ax, out float az, out float bx, out float bz, out _, out _);
            float round0 = CapRound * rad, foot = lo - round0, y = foot, sum = 0f;
            var share = new float[layers];
            for (int k = 0; k < layers; k++) sum += share[k] = (k == 0 ? 1.3f : 1f) * r.Range(0.6f, 1.4f);
            for (int k = 0; k < layers; k++)
            {
                float size = rad * (1f - 0.15f * k) * r.Range(0.9f, 1.05f), round = CapRound * size, next = k == layers - 1 ? top : y + (top - foot) * share[k] / sum;
                float under = k == 0 ? y : y - 0.3f * round, tall = Math.Max(0.5f * (next - under), 1.05f * round), core = tall - round, wide = Math.Max(0.01f, r.Range(0.6f, 0.85f) * size - round), len = size - round;
                bool turn = r.NextFloat() < 0.35f;
                float ux = turn ? bx : ax, uz = turn ? bz : az, ox = k == 0 ? 0f : r.Range(-0.2f, 0.2f) * size, oz = k == 0 ? 0f : r.Range(-0.2f, 0.2f) * size, taper = k == 0 ? 0f : r.Range(-0.4f, 0.4f), mid = next - tall;
                made.Add(new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Tor, R = round, W = wide, H = core, T = taper, D = k == 0 ? 0f : Math.Min(0.06f * size, core), N = 0.35f * round, S = s, Ax = x + ox - ux * len, Ay = mid, Az = z + oz - uz * len, Bx = x + ox + ux * len, By = mid, Bz = z + oz + uz * len });
                y = next;
            }
            foreach (var e in made)
                if (WorldChecks.TorOverhangs(detail, e, cm, out _)) { made.Clear(); break; }
            return m;
        }

        static Member Butte(GeneratedWorld w, TerrainDetail detail, RockMass mass, Spot p, float top, float neckTop, float neckFoot, float cap, ref Rng r, List<FeatureEdit> made)
        {
            int n = w.Config.Size;
            float x = p.Cell % n * w.Config.CellMeters, z = p.Cell / n * w.Config.CellMeters, slope = r.Range(0.35f, 0.45f), s = r.NextFloat();
            float by = top - FeatureEdit.ButteCapM - FeatureEdit.ButteCapTilt * FeatureEdit.CliffDip * 2f * cap, rise = by - w.Height[p.Cell];
            float fall = Math.Max(slope * rise * 0.6f, Math.Min(0.6f * rise, 0.5f * (neckTop + neckFoot) - w.Height[p.Cell])), apron = Landforms.ButteApron * fall;
            var m = new Member { X = x, Z = z, R = cap, Top = top, Neck = neckTop, Reach = Landforms.ButteFoot(cap, apron) };
            if (p.Off < cap || !Stands(w, detail, x, z, m.Reach, WideSteepMax, out float lo, out float hi) || by - hi < 0.5f * WideRise * cap || by - lo < WideRise * cap || by - lo > MaxRiseM) return m;
            if (!Beds(mass, p.Cell, top, hi, out neckTop, out neckFoot)) return m;
            rise = by - lo;
            float neck = 0.5f * (neckTop + neckFoot) - lo;
            fall = Math.Max(0.2f * rise, Math.Min(0.6f * rise, neck));
            float soft = float.MaxValue, second = neck;
            for (float v = fall + 4f; v <= rise - 4f; v += 1f)
            {
                float h = mass.Hardness(p.Cell, lo + v);
                if (Math.Abs(v - neck) >= Landforms.ButteGrooveGap && h < soft) { soft = h; second = v; }
            }
            made.Add(new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Butte, R = Landforms.ButteReach(cap, Landforms.ButteApron * fall), H = Landforms.ButteSink, W = mass.Hardness(p.Cell, lo + 0.5f * rise), Bed = mass.Offset(p.Cell), D = cap, F = fall, P = neck, T = second, N = Landforms.ButteApron * fall, S = s, Ax = x, Ay = lo, Az = z, Bx = x, By = by, Bz = z });
            m.Reach = Landforms.ButteFoot(cap, Landforms.ButteApron * fall);
            return m;
        }

        static void Spans(GeneratedWorld w, List<Member> kept, ulong shapes, List<FeatureEdit> list, int from, List<FeatureEdit> output)
        {
            for (int a = 0; a < kept.Count; a++)
                for (int b = a + 1; b < kept.Count; b++)
                {
                    var p = kept[a];
                    var q = kept[b];
                    if (output[p.First].Shape != FeatureEdit.Hoodoo || output[q.First].Shape != FeatureEdit.Hoodoo || Math.Abs(p.Top - q.Top) > SpanLevelM) continue;
                    float level = Math.Min(p.Top, q.Top), cap = level - Math.Max(p.Neck, q.Neck), dx = q.X - p.X, dz = q.Z - p.Z, len = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (cap < SpanMinCapM || len - p.R - q.R > SpanCaps * cap || output.Count + 2 > Landforms.TileBudget) continue;
                    var r = new Rng(Rng.Mix(shapes ^ ((ulong)(uint)output[p.First].S.GetHashCode() << 32)));
                    float foot = Math.Min(0.5f * cap, 0.8f * Math.Min(p.R, q.R)), crown = SpanCrown * foot, t = r.Range(0.38f, 0.62f), sway = r.Range(-0.12f, 0.12f), s = r.NextFloat();
                    float mx = p.X + t * dx - sway * dz, mz = p.Z + t * dz + sway * dx, lump = 0.12f * foot, y = level - foot, my = level - crown;
                    var one = new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Arch, R = foot, P = 1f - SpanCrown, T = 1f, N = lump, S = s, F = foot, Ax = p.X, Ay = y, Az = p.Z, Bx = mx, By = my, Bz = mz };
                    var two = new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Arch, R = foot, P = 1f - SpanCrown, T = 0f, N = lump, S = s, F = foot, Ax = mx, Ay = my, Az = mz, Bx = q.X, By = y, Bz = q.Z };
                    if (Features.Overlaps(one, list, from) || Features.Overlaps(two, list, from)) continue;
                    output.Add(one);
                    output.Add(two);
                    return;
                }
        }

        static float Seat(float m)
        {
            float step = NearField.NodeStep(Landforms.SeatLevel);
            return (float)Math.Round(m / step) * step;
        }

        public static float TopOf(in FeatureEdit e) => e.Shape == FeatureEdit.Butte ? e.By + FeatureEdit.ButteCapM + FeatureEdit.ButteCapTilt * FeatureEdit.CliffDip * 2f * e.D : e.Shape == FeatureEdit.Tor ? e.Ay + e.H + e.R : e.Shape == FeatureEdit.Hoodoo ? e.By + e.R * (1f - FeatureEdit.Flare) : Math.Max(e.Ay + (e.T < 1f ? 1f - e.P : 1f) * e.R, e.By + (e.T > 0f ? 1f - e.P : 1f) * e.R);

        public static void Outline(in FeatureEdit e, TerrainDetail detail, float cellMeters, List<ObjectColumn> list)
        {
            float top = TopOf(e), dx = e.Bx - e.Ax, dz = e.Bz - e.Az, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (e.Shape == FeatureEdit.Tor)
            {
                float half = e.W + e.R;
                int gaps = Math.Max(1, (int)Math.Ceiling(len / half));
                for (int k = 0; k <= gaps; k++) Disc(e.Ax + dx * k / gaps, e.Az + dz * k / gaps, 0.95f * half, top, detail, cellMeters, list);
                return;
            }
            for (int k = 0; k < 16; k++)
            {
                float ux = Grid.DX[k >> 1] / Grid.Dist[k >> 1], uz = Grid.DY[k >> 1] / Grid.Dist[k >> 1];
                if ((k & 1) != 0) (ux, uz) = (0.92388f * ux - 0.38268f * uz, 0.38268f * ux + 0.92388f * uz);
                float far = 0f;
                for (float d = OutlineStepM; d < Math.Max(e.MaxX - e.MinX, e.MaxZ - e.MinZ); d += OutlineStepM)
                {
                    float x = e.Ax + ux * d, z = e.Az + uz * d;
                    if (e.Reach(x, ObjectField.GroundAt(detail, cellMeters, x, z), z, out float dist) && dist < e.R) far = d;
                }
                float r = 0.35f * far;
                if (far > 0f) Disc(e.Ax + ux * (far - r), e.Az + uz * (far - r), r, top, detail, cellMeters, list);
            }
        }

        static void Disc(float x, float z, float r, float top, TerrainDetail detail, float cellMeters, List<ObjectColumn> list) =>
            list.Add(new ObjectColumn { X = x, Z = z, R = r, Bottom = ObjectField.GroundAt(detail, cellMeters, x, z), Top = top });

        public static bool Foot(in FeatureEdit e) => e.Kind == FeatureEdit.Add && (e.Shape == FeatureEdit.Butte || e.Shape == FeatureEdit.Hoodoo && e.P > 0f || e.Shape == FeatureEdit.Tor && e.D == 0f && e.T == 0f);

        public static bool Is(int shape) => shape == FeatureEdit.Hoodoo || shape == FeatureEdit.Butte || shape == FeatureEdit.Tor || shape == FeatureEdit.Arch;
    }
}
