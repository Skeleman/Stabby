using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static class RockRemnants
    {
        public const float RimM = 34f, RimDrop = 12f, RimBack = 0.25f, RimFace = 0.35f, FrontM = 62f, WideFrontM = 100f, SnapM = 10f;
        public const float HardMin = 0.5f, SoftMax = 0.35f, BedMinM = 3f, BedStepM = 0.5f, TopRotM = 4f, TorLayering = 0.3f, TorHard = 0.6f;
        public const float SteepMax = 0.5f, WideSteepMax = 0.6f, DryM = 8f, SlotM = 3.5f, LevelM = 0.5f;
        public const float BlockLo = 0.28f, BlockHi = 0.62f, MinR = 6f, SlimMaxR = 16f, WideMinR = 20f, WideMaxR = 36f, SlimRise = 1.6f, WideRise = 0.8f, MaxRiseM = 110f;
        public const float BlocksPerSlim = 2.5f, BlocksPerTor = 14f, WearLo = 0.01f, WearHi = 0.1f, SlenderMost = 5f, SlenderHalfM = 2.5f, FootShare = 0.35f, FootMostM = 12f, TorFoot = 0.12f, BlockMinM = 3f, CutContrast = 0.4f, OutlineStepM = 0.5f;

        struct Spot { public int Cell; public float Edge, Off; public uint Draw; }

        struct Member { public float X, Z, Reach; }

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
                bool bedded = Beds(mass, p.Cell, top, ground, out _, out _);
                if (!bedded && (live >= share / BlocksPerTor || !Jointed(mass, p.Cell, top, ground, out _))) continue;
                float block = size * space, rad = block * ((float)Math.Ceiling(MinR / block) + (!bedded || blocks < 0.65f ? 0f : blocks < 0.88f ? 1f : 2f));
                int shape = !bedded ? FeatureEdit.Tor : rad >= WideMinR ? FeatureEdit.Butte : FeatureEdit.Hoodoo;
                if (output.Count >= Landforms.TileBudget || !Form(w, detail, mass, sets, p, shape, top, Math.Min(rad, shape == FeatureEdit.Butte ? WideMaxR : SlimMaxR), block, ref r, out var e, out var m)) continue;
                bool clear = Features.Inside(e, cm) && DryUnder(w, e) && !Features.Overlaps(e, list, from);
                foreach (var o in kept)
                {
                    float dx = o.X - m.X, dz = o.Z - m.Z, gap = o.Reach + m.Reach + SlotM;
                    clear &= dx * dx + dz * dz >= gap * gap;
                }
                if (!clear) continue;
                kept.Add(m);
                output.Add(e);
            }
        }

        static bool Form(GeneratedWorld w, TerrainDetail detail, RockMass mass, Joints sets, Spot p, int shape, float top, float half, float block, ref Rng r, out FeatureEdit e, out Member m)
        {
            int n = w.Config.Size;
            bool wide = shape == FeatureEdit.Butte, tor = shape == FeatureEdit.Tor;
            float cm = w.Config.CellMeters, x = Seat((p.Cell % n + r.Range(-0.5f, 0.5f)) * cm), z = Seat((p.Cell / n + r.Range(-0.5f, 0.5f)) * cm);
            float foot = tor ? TorFoot * half : Math.Min(FootShare * half, FootMostM), reach = 1.15f * half + foot;
            e = default;
            m = new Member { X = x, Z = z, Reach = reach };
            if (p.Off < reach || !wide && p.Off > FrontM || !Stands(w, detail, x, z, reach, wide ? WideSteepMax : SteepMax, out float lo, out float hi)) return false;
            int cell = (int)Math.Round(z / cm) * n + (int)Math.Round(x / cm);
            Dip(mass, cell, n, cm, Math.Max(1, (int)Math.Round(2f * half / cm)), out float dx, out float dz);
            float by = top - (float)Math.Sqrt(dx * dx + dz * dz) * half, rise = by - lo;
            if (rise > MaxRiseM || by - hi < 0.5f * (wide ? WideRise : tor ? 1.2f : SlimRise) * half || rise < (wide ? WideRise : tor ? 0.6f : SlimRise) * half || tor && rise > 2.6f * half) return false;
            if (!tor && !Beds(mass, cell, top, hi, out _, out _)) return false;
            if (!tor && Slender(half, rise)) return false;
            sets.Body(mass.Block(cell), out float ax, out float az, out float bx, out float bz, out _, out _);
            if (Math.Abs(ax * bx + az * bz) > 0.35f) { bx = -az; bz = ax; }
            int per = Math.Max(1, Math.Min((int)(half / BlockMinM), (int)Math.Round(half / block)));
            e = new FeatureEdit { Kind = FeatureEdit.Add, Shape = shape, R = FeatureEdit.RemnantReach(half, foot), D = half, H = half / per, N = foot, P = dx, T = dz, F = FeatureEdit.PackAxes(ax, az, bx, bz), S = r.NextFloat(), Ax = x, Ay = lo, Az = z, Bx = x, By = by, Bz = z };
            if (!tor) Cuts(mass, cell, ref e);
            return !Hangs(detail, e, cm, out _);
        }

        public static bool Slender(float half, float rise)
        {
            float least = 0.8f * half - FeatureEdit.RemnantBiteOf(half);
            return least < SlenderHalfM || rise > SlenderMost * 2f * least;
        }

        static void Dip(RockMass mass, int cell, int n, float cm, int span, out float dx, out float dz)
        {
            int x = cell % n, y = cell / n, x0 = Math.Max(0, x - span), x1 = Math.Min(n - 1, x + span), y0 = Math.Max(0, y - span), y1 = Math.Min(n - 1, y + span);
            dx = (mass.Offset(y * n + x0) - mass.Offset(y * n + x1)) / ((x1 - x0) * cm);
            dz = (mass.Offset(y0 * n + x) - mass.Offset(y1 * n + x)) / ((y1 - y0) * cm);
            float l = (float)Math.Sqrt(dx * dx + dz * dz), k = l > RockMass.SheetTiltMax ? RockMass.SheetTiltMax / l : 1f;
            dx *= k;
            dz *= k;
        }

        public static float[] BedStrength(RockMass mass, int cell, in FeatureEdit e)
        {
            var hard = new float[FeatureEdit.RemnantLevels];
            float step = (e.By - e.Ay) / hard.Length, near = Math.Max(0.5f * step, 0.75f);
            for (int k = 0; k < hard.Length; k++)
            {
                float at = e.Ay + (k + 0.5f) * step, sum = 0f;
                int count = 0;
                for (float v = -near; v <= near; v += BedStepM, count++) sum += mass.Hardness(cell, at + v);
                hard[k] = sum / count;
            }
            return hard;
        }

        static void Cuts(RockMass mass, int cell, ref FeatureEdit e)
        {
            var hard = BedStrength(mass, cell, e);
            float least = float.MaxValue, most = float.MinValue;
            foreach (float h in hard) { least = Math.Min(least, h); most = Math.Max(most, h); }
            var pack = new int[4];
            for (int k = 0; k < hard.Length; k++)
                pack[k / 6] |= (int)Math.Round(FeatureEdit.RemnantNotch * Math.Min(1f, (most - hard[k]) / Math.Max(CutContrast, most - least))) << 4 * (k % 6);
            e.W = pack[0];
            e.Coarse = pack[1];
            e.Bed = pack[2];
            e.Above = pack[3];
        }

        public static bool Hangs(TerrainDetail detail, in FeatureEdit e, float cm, out string why)
        {
            why = null;
            float lo = detail.HeightAt(e.Ax / cm, e.Az / cm), hi = lo;
            for (int ring = 1; ring <= 3; ring++)
                for (int k = 0; k < 8; k++)
                {
                    float d = ring / 3f * (1.1f * e.D + e.N) / Grid.Dist[k], h = detail.HeightAt((e.Ax + Grid.DX[k] * d) / cm, (e.Az + Grid.DY[k] * d) / cm);
                    lo = Math.Min(lo, h);
                    hi = Math.Max(hi, h);
                }
            if (lo < e.Ay - FeatureEdit.RemnantSink) why = $" overhangs falling ground by {e.Ay - lo:F1} m";
            else if (e.Shape == FeatureEdit.Tor && hi - lo > Landforms.TorDropM) why = $" stands on a {hi - lo:F1} m drop";
            return why != null;
        }

        static float Seat(float m)
        {
            float step = NearField.NodeStep(Landforms.SeatLevel);
            return (float)Math.Round(m / step) * step;
        }

        public static float TopOf(in FeatureEdit e) => e.By + (float)Math.Sqrt(e.P * e.P + e.T * e.T) * e.D;

        public static float FootAt(in FeatureEdit e, TerrainDetail detail, float cellMeters, float ux, float uz)
        {
            float far = 0f;
            for (float d = OutlineStepM; d < e.R; d += OutlineStepM)
            {
                float x = e.Ax + ux * d, z = e.Az + uz * d;
                if (e.Reach(x, ObjectField.GroundAt(detail, cellMeters, x, z), z, out float dist) && dist < e.R) far = d;
            }
            return far;
        }

        public static void Outline(in FeatureEdit e, TerrainDetail detail, float cellMeters, List<ObjectColumn> list)
        {
            float top = TopOf(e);
            for (int k = 0; k < 16; k++)
            {
                float ux = Grid.DX[k >> 1] / Grid.Dist[k >> 1], uz = Grid.DY[k >> 1] / Grid.Dist[k >> 1];
                if ((k & 1) != 0) (ux, uz) = (0.92388f * ux - 0.38268f * uz, 0.38268f * ux + 0.92388f * uz);
                float far = FootAt(e, detail, cellMeters, ux, uz);
                float r = 0.35f * far;
                if (far > 0f) Disc(e.Ax + ux * (far - r), e.Az + uz * (far - r), r, top, detail, cellMeters, list);
            }
        }

        static void Disc(float x, float z, float r, float top, TerrainDetail detail, float cellMeters, List<ObjectColumn> list) =>
            list.Add(new ObjectColumn { X = x, Z = z, R = r, Bottom = ObjectField.GroundAt(detail, cellMeters, x, z), Top = top });

        public static bool Is(int shape) => shape == FeatureEdit.Hoodoo || shape == FeatureEdit.Butte || shape == FeatureEdit.Tor;
    }
}
