using System;
using System.Threading.Tasks;

namespace Stabby.World
{
    public sealed class RockDescriptor
    {
        public int Side;
        public float TexelM;
        public ushort[] Body;
        public byte[] Formation;

        public static RockDescriptor Build(GeneratedWorld w)
        {
            GenerationOnly.Ran("RockDescriptor.Build");
            var c = w.Config;
            int n = c.Size, f = Math.Max(1, n / WallDetail.Texels), side = n / f;
            float tm = f * c.CellMeters;
            var mass = RockMass.Of(w);
            var blocks = mass.Blocks;
            var lib = w.Materials?.Geology;
            var d = new RockDescriptor { Side = side, TexelM = tm, Body = new ushort[side * side], Formation = new byte[side * side] };
            Parallel.For(0, side, z =>
            {
                for (int x = 0; x < side; x++)
                {
                    int k = z * side + x, ci = Math.Min(n - 1, z * f + f / 2) * n + Math.Min(n - 1, x * f + f / 2);
                    d.Body[k] = (ushort)Math.Min(ushort.MaxValue, blocks.At((x + 0.5f) * tm, (z + 0.5f) * tm));
                    var fm = mass.FormationAt(ci, w.Height[ci]);
                    int fi = lib == null || fm == null ? -1 : lib.Formations.IndexOf(fm);
                    d.Formation[k] = (byte)(fi < 0 ? 255 : fi);
                }
            });
            return d;
        }

        public static int BedsAt(GeologyLibrary lib) => Math.Max(1, lib?.Formations.Count ?? 0) * RockRelief.FormationFloats;

        public static float[] Fractures(GeologyLibrary lib)
        {
            int count = lib?.Formations.Count ?? 0, beds = lib?.Beds.Count ?? 0, at = BedsAt(lib);
            var t = new float[at + beds * RockRelief.BedFloats];
            var pinched = lib?.Pinched();
            for (int k = 0; k < beds; k++)
            {
                var b = lib.Beds[k];
                int p = at + k * RockRelief.BedFloats;
                t[p] = b.TopM; t[p + 1] = pinched[k]; t[p + 2] = b.Strength; t[p + 3] = b.Cycle;
            }
            for (int f = 0; f < count; f++)
            {
                var fm = lib.Formations[f];
                int o = f * RockRelief.FormationFloats, sets = Math.Min(RockRelief.MostSets, fm.Fractures.Count);
                t[o] = sets;
                t[o + 1] = fm.Layering;
                t[o + 2] = fm.Weathering;
                for (int k = 0; k < sets; k++)
                {
                    var s = fm.Fractures[k];
                    int p = o + RockRelief.HeadFloats + 4 * k;
                    t[p] = s.SpacingM; t[p + 1] = s.StrikeDeg; t[p + 2] = s.DipDeg; t[p + 3] = s.Spread;
                }
            }
            return t;
        }
    }

    public struct ReliefWorld
    {
        public int Size, Side, BedsAt;
        public float CellM, TexelM, TileM, DirX, DirZ;
        public uint BodySeed, FaciesSeed;
        public ulong Id;

        public static ReliefWorld Of(GeneratedWorld w, int side)
        {
            var c = w.Config;
            var lib = w.Materials?.Geology;
            var j = new Joints(c.Seed);
            return new ReliefWorld
            {
                Size = c.Size, Side = side, CellM = c.CellMeters, TexelM = side == 0 ? 0f : c.Size * c.CellMeters / side, TileM = c.CellMeters,
                DirX = j.DirX, DirZ = j.DirZ, BodySeed = j.BodySeed, BedsAt = RockDescriptor.BedsAt(lib), FaciesSeed = Geology.FaciesSeed(c.Seed), Id = w.GroundKey(RockDescriptor.Fractures(lib)),
            };
        }
    }

    public struct ReliefTile
    {
        public bool Read, Rock;
        public int T, U;
        public ulong World;
        public Lie Lie;
        public FeatureEdit Edit;
    }

    public struct ReliefTiles
    {
        const float SlotM = WorldConfig.GameCellMeters;
        ReliefTile a, b, c, d;

        public static ref ReliefTile At(ref ReliefTiles tiles, float x, float z)
        {
            if (((int)Math.Floor(z / SlotM) & 1) == 0)
            {
                if (((int)Math.Floor(x / SlotM) & 1) == 0) return ref tiles.a;
                return ref tiles.b;
            }
            if (((int)Math.Floor(x / SlotM) & 1) == 0) return ref tiles.c;
            return ref tiles.d;
        }
    }

    public struct NearColumns<T> : IColumnField where T : struct, INearCells
    {
        public T Cells;
        public float StepM;

        public float At(float x, float z)
        {
            float top = (Cells.N - 1) * Cells.CellMeters;
            return NearField.Sample(Cells, Math.Max(0f, Math.Min(top, x)), Math.Max(0f, Math.Min(top, z)));
        }

        public float Height(int i, int k) => At(i * StepM, k * StepM);
    }

    public sealed class WallRock
    {
        readonly ReliefWorld world;
        readonly ushort[] body;
        readonly byte[] formation;
        readonly float[] offsets, fractures;

        public WallRock(in ReliefWorld world, ushort[] body, byte[] formation, float[] offsets, float[] fractures)
        {
            this.world = world;
            this.body = body;
            this.formation = formation;
            this.offsets = offsets;
            this.fractures = fractures;
        }

        public static WallRock Of(GeneratedWorld w, DetailArrays d)
        {
            if (d.RockBody == null || d.RockBody.Length == 0) return null;
            var lib = w.Materials?.Geology;
            return new WallRock(ReliefWorld.Of(w, (int)Math.Round(Math.Sqrt(d.RockBody.Length))), d.RockBody, d.RockFormation, d.Offsets, RockDescriptor.Fractures(lib));
        }

        public bool Under<TCols>(TCols columns, float s, float x, float z, ref ReliefTile tile) where TCols : struct, IColumnField
            => RockRelief.Under(columns, s, x, z, world, body, formation, offsets, fractures, ref tile);

        public bool Read<TCols>(TCols columns, float s, float x, float z, ref ReliefTile tile) where TCols : struct, IColumnField
            => RockRelief.Read(columns, s, x, z, world, body, formation, offsets, fractures, ref tile);
    }

    public static class RockRelief
    {
        public const int MostSets = 3, HeadFloats = 3, FormationFloats = HeadFloats + 4 * MostSets, BedFloats = 4, MostContacts = 6;
        public const float GateLo = 1.3f, GateHi = 2f;
        public const float PanelShare = 0.25f, PanelLo = 0.5f, PanelHi = 4f, LedgeM = 4.5f, CrackM = 0.8f, CrackHalfM = 1.2f, CrackSteps = 2f, CrackGrade = 0.35f;
        public const int GroupMost = 4, RangeSteps = 6;
        public const float ShutBase = 0.25f, ShutSpread = 0.5f;
        public const float Jitter = 0.35f, Tilt = 0.5f, EdgeM = 0.6f, WearShare = 0.5f, BorderM = 5f, FlatLo = 0.05f, FlatHi = 0.25f;
        public const float FadeLo = 1.5f, FadeHi = 3f, Fixed = 256f;
        public const float ContactStep = 8f, StrengthSteps = 31f, LipM = 12f, RecessM = 9f, RecessShare = 0.5f, ContactM = 1f, ShelfM = 4f, UnevenLo = 0.35f, UnevenSpread = 1.2f;
        public const float Most = (1f + 2f * Tilt) * PanelHi + LedgeM;
        public const float BendShare = 0.3f, BendAcross = 1f, BendAlong = 1.5f, HealAlong = 1f, HealLo = 0.5f, HealHi = 0.75f, HealShare = 0.4f, SegRun = 3f, SegBlend = 0.25f, BodyShare = 0.75f, BreakM = 6f, BreakJitter = 0.3f, BreakRamp = 0.15f, OpenLo = 0.4f, WidthLo = 0.4f;
        const int BordersAt = 16, OwnersAt = 24;
        internal const ulong LedgeKey = 0x9E3779B97F4A7C15UL, AKey = 0xD1B54A32D192ED03UL, BKey = 0xABC98388FB8FAC03UL, CKey = 0x8CB92BA72F3D8DD7UL, BendKey = 0xD6E8FEB86659FD93UL, HealKey = 0xA0761D6478BD642FUL, TiltKey = 0xF1357AEA2E62A9C5UL;


        public static int Room(in FeatureEdit e, float slope, float s) => slope > GateLo ? (int)Math.Ceiling(Reach(e) * slope / s) + 1 : 0;

        public static float Reach(in FeatureEdit e)
        {
            float least = Math.Min(Math.Min(e.T, e.S), e.Coarse);
            float block = Math.Max(e.Above, Math.Min(PanelHi, PanelShare * Math.Min(BreakM, (GroupMost + 2f * Jitter) * least)));
            return BodyShare * (1f + 2f * Tilt) * block + (e.Bed > 0f ? LedgeM * (float)Math.Sqrt(e.Bed) * Steps(e) : 0f) + CrackM;
        }

        static uint Slot(in FeatureEdit e, int c) => (uint)((c < 2 ? e.TiltHi : c < 4 ? e.JointFar : e.Worn) >> 32 * (c & 1));

        static float Steps(in FeatureEdit e)
        {
            int under = (int)Math.Floor(Hi(e.TiltLo)) & 31, sum = 0;
            for (int c = 0; c < MostContacts && under != 0; c++)
            {
                uint slot = Slot(e, c);
                if (slot == 0u) break;
                sum += Math.Abs((int)(slot >> 27) - under);
                under = (int)(slot >> 27);
            }
            return Math.Min(1f, sum / StrengthSteps);
        }

        public static float Draw(uint bodySeed, int body, int use) => Noise.Hash(bodySeed, body, use) * (1f / uint.MaxValue);

        public static void Strike(float dirX, float dirZ, float deg, out float x, out float z)
        {
            float t = FMath.Radians(deg), c = FMath.Cos(t), s = FMath.Sin(t);
            x = dirX * c - dirZ * s;
            z = dirZ * c + dirX * s;
        }

        public static JointSet Set(uint bodySeed, float dirX, float dirZ, int body, float spacingM, float strikeDeg, float dipDeg, float spread, int index)
        {
            int use = 8 * index;
            var j = new JointSet { SpacingM = spacingM, Spread = spread };
            Strike(dirX, dirZ, strikeDeg + spread * Joints.StrikeSpreadDeg * (2f * Draw(bodySeed, body, use) - 1f), out j.X, out j.Z);
            float side = Draw(bodySeed, body, use + 1) < 0.5f ? -1f : 1f, jitter = spread * Joints.DipSpreadDeg * (2f * Draw(bodySeed, body, use + 2) - 1f);
            if (dipDeg < FractureDef.GentleDeg)
            {
                float d = FMath.Radians(Math.Max(0f, Math.Min(FractureDef.GentleDeg - 1f, dipDeg + jitter))), slope = side * FMath.Sin(d) / FMath.Cos(d);
                j.SlopeX = -j.Z * slope;
                j.SlopeZ = j.X * slope;
            }
            else
            {
                float d = FMath.Radians(Math.Max(FractureDef.GentleDeg, Math.Min(90f, dipDeg + jitter)));
                j.Lean = side * FMath.Cos(d) / FMath.Sin(d);
            }
            return j;
        }

        public static int Coarser<TCols>(TCols coarse, in NetsChunk c, in ReliefWorld rw, ReadOnlySpan<ushort> body, ReadOnlySpan<byte> formation, ReadOnlySpan<float> offsets, ReadOnlySpan<float> fractures, Span<FeatureEdit> into)
            where TCols : struct, IColumnField
            => Chunk(coarse, 2 * c.StepM, c.X0 / 2 - 5, c.Z0 / 2 - 5, c.Cells / 2 + 10, rw, body, formation, offsets, fractures, into);

        public static int Chunk<TCols>(TCols columns, float s, int x0, int z0, int cells, in ReliefWorld rw, ReadOnlySpan<ushort> body, ReadOnlySpan<byte> formation, ReadOnlySpan<float> offsets, ReadOnlySpan<float> fractures, Span<FeatureEdit> into)
            where TCols : struct, IColumnField
        {
            float xa = x0 * s, za = z0 * s, xb = (x0 + cells) * s, zb = (z0 + cells) * s, tm = TileM(rw);
            int tiles = (int)Math.Round(rw.Side * rw.TexelM / tm);
            int t0 = Math.Max(0, (int)Math.Floor(xa / tm)), t1 = Math.Min(tiles - 1, (int)Math.Floor(xb / tm));
            int u0 = Math.Max(0, (int)Math.Floor(za / tm)), u1 = Math.Min(tiles - 1, (int)Math.Floor(zb / tm));
            int count = 0;
            for (int u = u0; u <= u1; u++)
                for (int t = t0; t <= t1 && count < into.Length; t++)
                {
                    float ex0 = t * tm, ez0 = u * tm, ex1 = ex0 + tm, ez1 = ez0 + tm;
                    int i0 = Math.Max(x0, (int)Math.Floor(ex0 / s)), i1 = Math.Min(x0 + cells, (int)Math.Ceiling(ex1 / s));
                    int k0 = Math.Max(z0, (int)Math.Floor(ez0 / s)), k1 = Math.Min(z0 + cells, (int)Math.Ceiling(ez1 / s));
                    float lo = float.MaxValue, hi = float.MinValue;
                    bool steep = false;
                    for (int k = k0; k <= k1; k++)
                        for (int i = i0; i <= i1; i++)
                        {
                            float h = columns.Height(i, k);
                            lo = Math.Min(lo, h);
                            hi = Math.Max(hi, h);
                            if (!steep) steep = Features.Slope(columns.Height(i + 1, k), columns.Height(i - 1, k), columns.Height(i, k + 1), columns.Height(i, k - 1), s) >= GateLo;
                        }
                    if (!steep) continue;
                    if (!Tile(columns, s, t, u, rw, body, formation, offsets, fractures, out var e)) continue;
                    e.Ay = lo - Most;
                    e.By = hi + Most;
                    into[count++] = e;
                }
            return count;
        }

        static float TileM(in ReliefWorld rw) => rw.TileM > 0f ? rw.TileM : rw.TexelM;

        static bool Tile<TCols>(TCols columns, float s, int t, int u, in ReliefWorld rw, ReadOnlySpan<ushort> body, ReadOnlySpan<byte> formation, ReadOnlySpan<float> offsets, ReadOnlySpan<float> fractures, out FeatureEdit e)
            where TCols : struct, IColumnField
        {
            e = default;
            float tm = TileM(rw), x0 = t * tm, z0 = u * tm;
            int tiles = (int)Math.Round(rw.Side * rw.TexelM / tm);
            if (t < 0 || u < 0 || t >= tiles || u >= tiles) return false;
            int at = Texel(rw, t, u, tm), fi = formation[at];
            if (fi == 255 || (fi + 1) * FormationFloats > fractures.Length) return false;
            e = Edit(rw, body[at], fractures.Slice(fi * FormationFloats, FormationFloats), offsets, x0, z0, x0 + tm, z0 + tm, s);
            e.BackHi |= (ulong)(uint)Borders(rw, body, formation, t, u, tiles, tm) << BordersAt;
            if (rw.BedsAt > 0 && e.Bed > 0f)
            {
                Range(columns, s, x0, z0, tm, out float lo, out float hi);
                Contacts(ref e, rw, fractures.Slice(rw.BedsAt), lo, hi);
            }
            return true;
        }

        public static bool Under<TCols>(TCols columns, float s, float x, float z, in ReliefWorld rw, ReadOnlySpan<ushort> body, ReadOnlySpan<byte> formation, ReadOnlySpan<float> offsets, ReadOnlySpan<float> fractures, ref ReliefTile tile)
            where TCols : struct, IColumnField
        {
            tile.Lie = Lie.Of(columns.At(x + s, z), columns.At(x - s, z), columns.At(x, z + s), columns.At(x, z - s), s);
            return tile.Lie.L > GateLo && Read(columns, s, x, z, rw, body, formation, offsets, fractures, ref tile);
        }

        public static bool Read<TCols>(TCols columns, float s, float x, float z, in ReliefWorld rw, ReadOnlySpan<ushort> body, ReadOnlySpan<byte> formation, ReadOnlySpan<float> offsets, ReadOnlySpan<float> fractures, ref ReliefTile tile)
            where TCols : struct, IColumnField
        {
            float tm = TileM(rw);
            int t = (int)Math.Floor(x / tm), u = (int)Math.Floor(z / tm);
            if (tile.Read && tile.World == rw.Id && tile.T == t && tile.U == u) return tile.Rock;
            tile.World = rw.Id;
            tile.T = t;
            tile.U = u;
            tile.Read = true;
            tile.Rock = Tile(columns, s, t, u, rw, body, formation, offsets, fractures, out tile.Edit);
            return tile.Rock;
        }

        static void Range<TCols>(TCols columns, float s, float x0, float z0, float tm, out float lo, out float hi)
            where TCols : struct, IColumnField
        {
            lo = float.MaxValue;
            hi = float.MinValue;
            for (int b = 0; b <= RangeSteps; b++)
                for (int a = 0; a <= RangeSteps; a++)
                {
                    float h = columns.Height((int)Math.Round((x0 + a * tm / RangeSteps) / s), (int)Math.Round((z0 + b * tm / RangeSteps) / s));
                    lo = Math.Min(lo, h);
                    hi = Math.Max(hi, h);
                }
        }

        public static FeatureEdit Edit(in ReliefWorld rw, int body, ReadOnlySpan<float> f, ReadOnlySpan<float> offsets, float x0, float z0, float x1, float z1, float s)
        {
            int sets = (int)f[0];
            JointSet a = default, b = default, bed = default;
            int steep = 0;
            for (int k = 0; k < sets; k++)
            {
                int p = HeadFloats + 4 * k;
                var j = Set(rw.BodySeed, rw.DirX, rw.DirZ, body, f[p], f[p + 1], f[p + 2], f[p + 3], k);
                if (f[p + 2] < FractureDef.GentleDeg) bed = j;
                else if (steep++ == 0) a = j;
                else b = j;
            }
            if (steep == 0) a = new JointSet { X = 1f, SpacingM = 20f };
            if (steep < 2) b = new JointSet { X = -a.Z, Z = a.X, SpacingM = a.SpacingM };
            if (bed.SpacingM <= 0f) bed.SpacingM = Math.Max(a.SpacingM, b.SpacingM);
            float least = Math.Min(Math.Min(a.SpacingM, b.SpacingM), bed.SpacingM);
            var e = new FeatureEdit
            {
                Kind = FeatureEdit.Add, Shape = FeatureEdit.Panels,
                Ax = x0, Az = z0, Bx = x1, Bz = z1,
                W = a.X, H = a.Z, P = a.Lean, T = Math.Max(1f, a.SpacingM),
                D = b.X, F = b.Z, N = b.Lean, S = Math.Max(1f, b.SpacingM),
                Coarse = Math.Max(1f, bed.SpacingM), Bed = f[1], Step = s,
                Above = Math.Max(PanelLo, Math.Min(PanelHi, PanelShare * least)),
                TopLo = Pack(Offset(rw, offsets, x0, z0), Offset(rw, offsets, x1, z0)),
                TopHi = Pack(Offset(rw, offsets, x0, z1), Offset(rw, offsets, x1, z1)),
                JointNear = Rng.Mix((ulong)(uint)body * 0x100000001UL ^ rw.BodySeed),
                BackLo = Pack(bed.SlopeX, bed.SlopeZ),
                BackHi = Byte(1f - WearShare * f[2]) | Byte(ShutBase + ShutSpread * bed.Spread) << 8 | (ulong)rw.FaciesSeed << 32,
                TiltLo = Pack(ShutBase + ShutSpread * a.Spread, ShutBase + ShutSpread * b.Spread),
            };
            if (e.Bed > 0f)
            {
                Grade(rw, offsets, x0, z0, out float ax, out float az);
                Grade(rw, offsets, x1, z0, out float bx, out float bz);
                Grade(rw, offsets, x0, z1, out float cx, out float cz);
                Grade(rw, offsets, x1, z1, out float dx, out float dz);
                e.RiseNear = Pack(ax, bx);
                e.RiseFar = Pack(cx, dx);
                e.ChipLo = Pack(az, bz);
                e.ChipHi = Pack(cz, dz);
            }
            return e;
        }

        public static int Contacts(ref FeatureEdit e, in ReliefWorld rw, ReadOnlySpan<float> beds, float lo, float hi)
        {
            float a = Lo(e.TopLo), b = Hi(e.TopLo), c = Lo(e.TopHi), d = Hi(e.TopHi);
            lo += Math.Min(Math.Min(a, b), Math.Min(c, d)) - LipM - ContactM;
            hi += Math.Max(Math.Max(a, b), Math.Max(c, d)) + LipM + ContactM;
            int count = beds.Length / BedFloats, found = 0, k = 0;
            float floor = Math.Max(0f, (float)Math.Floor(lo));
            while (k < count && Math.Max(beds[k * BedFloats], beds[k * BedFloats + 1]) < floor) k++;
            int first = k;
            if (first >= count) return 0;
            e.TiltLo = Pack(floor + Lo(e.TiltLo), first * 32 + Step5(beds[first * BedFloats + 2]) + Hi(e.TiltLo));
            for (; k < count - 1; k++)
            {
                if (Math.Min(beds[k * BedFloats], beds[k * BedFloats + 1]) > hi) break;
                if (found < MostContacts)
                {
                    int p = Contact(rw, beds, k, e.Ax, e.Az, floor), px = Contact(rw, beds, k, e.Bx, e.Az, floor) - p, pz = Contact(rw, beds, k, e.Ax, e.Bz, floor) - p, pw = Contact(rw, beds, k, e.Bx, e.Bz, floor) - p;
                    uint slot = (uint)p | (uint)Off5(px) << 12 | (uint)Off5(pz) << 17 | (uint)Off5(pw) << 22 | (uint)Step5(beds[(k + 1) * BedFloats + 2]) << 27;
                    ulong w = (ulong)slot << 32 * (found & 1);
                    if (found < 2) e.TiltHi |= w;
                    else if (found < 4) e.JointFar |= w;
                    else e.Worn |= w;
                    e.BackHi |= (ulong)Geology.Owner(Thick(beds, k), Thick(beds, k + 1)) << OwnersAt + found;
                }
                else Fallbacks.Add(Fallbacks.BedContactsFull);
                found++;
            }
            return found;
        }

        static float Thick(ReadOnlySpan<float> beds, int k) => beds[k * BedFloats] - (k > 0 ? beds[(k - 1) * BedFloats] : 0f);

        static int Step5(float strength) => Math.Max(1, Math.Min(31, (int)Math.Round(strength * StrengthSteps)));

        static int Off5(int steps) => Math.Max(-16, Math.Min(15, steps)) + 16;

        static int Contact(in ReliefWorld rw, ReadOnlySpan<float> beds, int k, float x, float z, float floor)
        {
            int p = k * BedFloats;
            float top = beds[p], pinched = beds[p + 1], at = top;
            if (top != pinched)
            {
                int cycle = (int)beds[p + 3], q = p;
                float f = Geology.Facies(rw.FaciesSeed, cycle, x, z), v = pinched + f * (top - pinched);
                while (v > top && q >= BedFloats)
                {
                    float under = beds[q - BedFloats + 1] + f * (beds[q - BedFloats] - beds[q - BedFloats + 1]);
                    if (under <= top) { at = beds[q - BedFloats + 1] + (top - under) * (beds[q + 1] - beds[q - BedFloats + 1]) / Math.Max(1e-4f, v - under); break; }
                    v = under;
                    q -= BedFloats;
                }
                if (v < top)
                    for (q = p + BedFloats; q < beds.Length; q += BedFloats)
                    {
                        float over = beds[q + 1] + f * (beds[q] - beds[q + 1]);
                        if (over >= top) { at = beds[q - BedFloats + 1] + (top - v) * (beds[q + 1] - beds[q - BedFloats + 1]) / Math.Max(1e-4f, over - v); break; }
                        v = over;
                    }
            }
            return Math.Max(0, Math.Min(4095, (int)Math.Round((at - floor) * ContactStep)));
        }

        static float Ledges(in FeatureEdit e, float x, float z, float r, float u, float v, float along, float shut)
        {
            int head = (int)Math.Floor(Hi(e.TiltLo)), under = head & 31;
            if (under == 0) return 0f;
            float sum = 0f, t0 = r - (float)Math.Floor(Lo(e.TiltLo));
            for (int c = 0; c < MostContacts; c++)
            {
                uint slot = Slot(e, c);
                if (slot == 0u) break;
                int over = (int)(slot >> 27), px = (int)(slot >> 12 & 31) - 16, pz = (int)(slot >> 17 & 31) - 16, pw = (int)(slot >> 22 & 31) - 16;
                float t = t0 - ((slot & 4095) + px * u + (pz + (pw - px - pz) * u) * v) / ContactStep, step = (over - under) / StrengthSteps;
                under = over;
                if (step == 0f || (step > 0f ? t >= LipM || t <= -RecessM : t <= -LipM || t >= RecessM)) continue;
                ulong key = e.JointNear ^ LedgeKey;
                int bed = (head >> 5) + c;
                float run = Geology.Run((uint)(e.BackHi >> 32), bed + (int)(e.BackHi >> OwnersAt + c & 1UL), x, z);
                if (run == 0f) continue;
                int ia = Cell(along, e.JointNear ^ AKey, bed, shut, out int ja, out float fa, out _, out _);
                float a = Uneven(key, ia, bed), b = Uneven(key, ja, bed), side = step > 0f ? t : -t, soft = step > 0f ? ContactM : ShelfM;
                float lip = 1f - FeatureEdit.Smooth(0f, LipM, side), recess = -RecessShare * (1f - FeatureEdit.Smooth(0f, RecessM, -side));
                sum += Math.Abs(step) * run * (a + (b - a) * FeatureEdit.Smooth(0f, 1f, fa)) * (recess + (lip - recess) * FeatureEdit.Smooth(-soft, soft, side));
            }
            return Math.Max(-1f, Math.Min(1f, sum));
        }

        static float Uneven(ulong key, int edge, int bed) => Math.Max(0f, Math.Min(1f, UnevenLo + UnevenSpread * Signed(key, edge, bed, 3)));

        static void Grade(in ReliefWorld rw, ReadOnlySpan<float> offsets, float x, float z, out float gx, out float gz)
        {
            float c = rw.CellM;
            gx = (Offset(rw, offsets, x + c, z) - Offset(rw, offsets, x - c, z)) / (2f * c);
            gz = (Offset(rw, offsets, x, z + c) - Offset(rw, offsets, x, z - c)) / (2f * c);
        }

        static float Blend(ulong lo, ulong hi, float u, float v)
        {
            float a = Lo(lo) + (Hi(lo) - Lo(lo)) * u, b = Lo(hi) + (Hi(hi) - Lo(hi)) * u;
            return a + (b - a) * v;
        }

        static int Borders(in ReliefWorld rw, ReadOnlySpan<ushort> body, ReadOnlySpan<byte> formation, int t, int u, int tiles, float tm)
        {
            int own = Texel(rw, t, u, tm), bits = 0;
            for (int k = 0, bit = 0; k < 9; k++)
            {
                if (k == 4) continue;
                int a = t + k % 3 - 1, b = u + k / 3 - 1, q = a < 0 || b < 0 || a >= tiles || b >= tiles ? own : Texel(rw, a, b, tm);
                if (q != own && (body[q] != body[own] || formation[q] != formation[own])) bits |= 1 << bit;
                bit++;
            }
            return bits;
        }

        static int Texel(in ReliefWorld rw, int t, int u, float tm)
            => Math.Min(rw.Side - 1, (int)((u + 0.5f) * tm / rw.TexelM)) * rw.Side + Math.Min(rw.Side - 1, (int)((t + 0.5f) * tm / rw.TexelM));

        static float Inland(in FeatureEdit e, float x, float z)
        {
            int bits = (int)(e.BackHi >> BordersAt & 255UL);
            if (bits == 0) return 1f;
            float near = BorderM * BorderM;
            for (int k = 0, bit = 0; k < 9; k++)
            {
                if (k == 4) continue;
                if ((bits >> bit++ & 1) == 0) continue;
                float dx = k % 3 == 0 ? x - e.Ax : k % 3 == 2 ? e.Bx - x : 0f, dz = k / 3 == 0 ? z - e.Az : k / 3 == 2 ? e.Bz - z : 0f;
                near = Math.Min(near, dx * dx + dz * dz);
            }
            return FeatureEdit.Smooth(0f, BorderM, (float)Math.Sqrt(near));
        }

        static float Cut(float nx, float ny, float nz, in Lie lie, float nodes)
        {
            float dot = ny - nx * lie.X - nz * lie.Z;
            float ax = nx + ny * lie.X, az = nz + ny * lie.Z, all = nx * nx + ny * ny + nz * nz, wide = 2f * nodes / (float)Math.Sqrt(Math.Max(1e-4f, (ax * ax + az * az) / all));
            return FeatureEdit.Smooth(FlatLo, FlatHi, 1f - dot * dot / (all * lie.L * lie.L)) * FeatureEdit.Smooth(1f, 2f, wide);
        }

        static float Offset(in ReliefWorld rw, ReadOnlySpan<float> offsets, float x, float z)
        {
            int n = rw.Size;
            int i = Math.Max(0, Math.Min(n - 1, (int)Math.Round(x / rw.CellM))), k = Math.Max(0, Math.Min(n - 1, (int)Math.Round(z / rw.CellM)));
            return offsets.Length == n * n ? offsets[k * n + i] : 0f;
        }

        static ulong Byte(float v) => (ulong)Math.Round(255f * Math.Max(0f, Math.Min(1f, v)));

        static ulong Pack(float a, float b) => (ulong)(uint)(int)Math.Round(a * Fixed) | (ulong)(uint)(int)Math.Round(b * Fixed) << 32;

        static float Lo(ulong v) => (int)(uint)(v & 0xFFFFFFFFUL) / Fixed;

        static float Hi(ulong v) => (int)(uint)(v >> 32) / Fixed;

        public static float Rock(in FeatureEdit e, float x, float y, float z)
        {
            float u = (x - e.Ax) / (e.Bx - e.Ax), v = (z - e.Az) / (e.Bz - e.Az);
            return y + Blend(e.TopLo, e.TopHi, u, v);
        }

        public static float At(in FeatureEdit e, float x, float y, float z, in Lie lie, float drop)
        {
            float slope = lie.L;
            if (x < e.Ax || x >= e.Bx || z < e.Az || z >= e.Bz || slope <= GateLo) return 0f;
            float d = drop / slope, thin = (d - Features.Level(drop, slope)) * (1f - FeatureEdit.Smooth(Most, 2f * Most, d));
            float back = Math.Max(-Most, Math.Min(Most, d)) / slope;
            float inland = Inland(e, x, z);
            x -= lie.X * back;
            y += back;
            z -= lie.Z * back;
            float g = FeatureEdit.Smooth(GateLo, GateHi, slope), s = e.Step, r = y, gx = -Lo(e.BackLo), gz = -Hi(e.BackLo);
            if (e.Bed > 0f)
            {
                float u = (x - e.Ax) / (e.Bx - e.Ax), v = (z - e.Az) / (e.Bz - e.Az);
                r = Rock(e, x, y, z);
                gx += Blend(e.RiseNear, e.RiseFar, u, v);
                gz += Blend(e.ChipLo, e.ChipHi, u, v);
            }
            float level = 1f / (float)Math.Sqrt(1f + gx * gx + gz * gz), bedM = e.Coarse * level, ledge = 0f;
            float shutA = Lo(e.TiltLo), shutB = Hi(e.TiltLo), alongA = (-e.H * x + e.W * z + e.P * y) / e.T, alongB = (-e.F * x + e.D * z + e.N * y) / e.S, up = (r - Lo(e.BackLo) * x - Hi(e.BackLo) * z) / e.Coarse;
            shutA -= (float)Math.Floor(shutA);
            shutB -= (float)Math.Floor(shutB);
            Bend(e.JointNear, (shutA - ShutBase) / ShutSpread, (shutB - ShutBase) / ShutSpread, up, ref alongA, ref alongB);
            if (e.Bed > 0f) ledge = LedgeM * (float)Math.Sqrt(e.Bed) * level * Ledges(e, x, z, r, (x - e.Ax) / (e.Bx - e.Ax), (z - e.Az) / (e.Bz - e.Az), alongA, shutA);
            ulong k = e.JointNear;
            float shutC = (e.BackHi >> 8 & 255UL) / 255f;
            int ma = Group(alongA, k ^ AKey, out float nma);
            ulong keyB = Within(k, ma);
            int mb = Group(alongB, keyB, out float nmb);
            ulong flat = k ^ CKey ^ Rng.Mix((ulong)(uint)ma << 32 | (uint)mb);
            int ic = Cell(up, flat, 0, shutC, out int jc, out float fc, out float nc, out float wc);
            int ia = Cell(alongA, k ^ AKey, ic, shutA, out int ja, out float fa, out float na, out float wa);
            int ib = Cell(alongB, keyB, ic, shutB, out int jb, out float fb, out float nb, out float wb);
            float da = na * e.T, db = nb * e.S, dc = nc * bedM;
            float least = Math.Min(Math.Min(e.T, e.S), bedM);
            var p = new Blocks { Key = k, A = alongA, B = alongB, Up = up, SizeA = e.T, SizeB = e.S, SizeC = bedM, ShutA = shutA, ShutB = shutB, ShutC = shutC, EdgeM = EdgeM * 255f / (level * Math.Max(1f, e.BackHi & 255UL)), Above = e.Above, Step = s,
                Ma = ma, NearMa = nma, KeyB = keyB, Mb = mb, NearMb = nmb, Flat = flat, Ic = ic, Jc = jc, Fc = fc, Nc = nc, Wc = wc, Ia = ia, Ja = ja, Fa = fa, Na = na, Wa = wa, Ib = ib, Jb = jb, Fb = fb, Nb = nb, Wb = wb };
            float body = BodyShare * p.Body();
            float half = Math.Max(CrackHalfM, CrackSteps * s), open = Math.Min(CrackM, CrackGrade * half);
            int ea = fa < 0.5f ? ia : ja, eb = fb < 0.5f ? ib : jb, ec = fc < 0.5f ? ic : jc;
            float endA = Master(ea) ? half : Math.Min(dc, nmb * e.S), endB = Master(eb) ? nma * e.T : Math.Min(dc, nma * e.T);
            float crack = 0f;
            if (da < half) crack = Joined(k ^ AKey, ea, alongB + up) * Cut(-e.H, e.P, e.W, lie, half / s) * Opened(k ^ AKey, ea, alongB + up, ic, da, half) * Math.Min(1f, endA / half);
            if (db < half) crack = Math.Max(crack, Joined(keyB, eb, alongA + up) * Cut(-e.F, e.N, e.D, lie, half / s) * Opened(keyB, eb, alongA + up, ic, db, half) * Math.Min(1f, endB / half));
            if (dc < half)
            {
                int run = Cell(alongA, k ^ AKey, ec, shutA, out _, out _, out float stop, out _);
                float end = Math.Min(stop * e.T, nmb * e.S);
                crack = Math.Max(crack, Joined(flat, ec, alongA + alongB) * Cut(gx, 1f, gz, lie, half / s) * Open(flat, ec, run, dc, half) * Math.Min(1f, end / half));
            }
            crack *= open * FeatureEdit.Smooth(FadeLo * s, FadeHi * s, least);
            return thin + g * inland * (body + ledge - crack);
        }

        struct Blocks
        {
            const float Past = 2e-3f;
            public ulong Key;
            public float A, B, Up, SizeA, SizeB, SizeC, ShutA, ShutB, ShutC, EdgeM, Above, Step;
            public ulong KeyB, Flat;
            public int Ma, Mb, Ic, Jc, Ia, Ja, Ib, Jb;
            public float NearMa, NearMb, Fc, Nc, Wc, Fa, Na, Wa, Fb, Nb, Wb;

            float Across(float near, float wide, float sizeM, ulong key, int edge, float along)
            {
                float healed = Math.Min(HealShare, 0.5f * wide), sharp = Math.Min(EdgeM / sizeM, healed);
                if (near >= healed) return 0f;
                float reach = healed + (sharp - healed) * Joined(key, edge, along);
                return near >= reach ? 0f : 0.5f * (1f - near / reach);
            }

            static float Inside(float u, ulong key, int group) => Math.Max(Edge(key, group * GroupMost, 0) + Past, Math.Min(Edge(key, (group + 1) * GroupMost, 0) - Past, u));

            public float Body()
            {
                ulong key = Key ^ AKey;
                int m = Ma;
                float near = NearMa;
                bool low = A - Edge(key, m * GroupMost, 0) <= near;
                float v = InA(m), share = Across(near, GroupMost, SizeA, key, (low ? m : m + 1) * GroupMost, B + Up);
                return share > 0f ? v + (InA(low ? m - 1 : m + 1) - v) * share : v;
            }

            float InA(int ma)
            {
                bool own = ma == Ma;
                ulong key = own ? KeyB : Within(Key, ma);
                int m = Mb;
                float near = NearMb;
                if (!own) m = Group(B, key, out near);
                bool low = B - Edge(key, m * GroupMost, 0) <= near;
                float a = Inside(A, Key ^ AKey, ma), v = InB(ma, m, a, key), share = Across(near, GroupMost, SizeB, key, (low ? m : m + 1) * GroupMost, A + Up);
                return share > 0f ? v + (InB(ma, low ? m - 1 : m + 1, a, key) - v) * share : v;
            }

            float InB(int ma, int mb, float a, ulong keyB)
            {
                ulong flat = Flat;
                int ic = Ic, jc = Jc;
                float b = Inside(B, keyB, mb), fc = Fc, near = Nc, wide = Wc;
                if (ma != Ma || mb != Mb)
                {
                    flat = Key ^ CKey ^ Rng.Mix((ulong)(uint)ma << 32 | (uint)mb);
                    ic = Cell(Up, flat, 0, ShutC, out jc, out fc, out near, out wide);
                }
                int edge = fc < 0.5f ? ic : jc;
                float v = InC(a, b, keyB, ic, fc, wide), share = Across(near, wide, SizeC, flat, edge, A + B);
                if (share <= 0f) return v;
                ic = Cell(Edge(flat, edge, 0) + (fc < 0.5f ? -Past : Past), flat, 0, ShutC, out _, out fc, out _, out wide);
                return v + (InC(a, b, keyB, ic, fc, wide) - v) * share;
            }

            float InC(float a, float b, ulong keyB, int ic, float fc, float wc)
            {
                ulong keyA = Key ^ AKey;
                int ia = Ia, ja = Ja, ib = Ib, jb = Jb;
                float fa = Fa, na = Na, wa = Wa, fb = Fb, nb = Nb, wb = Wb;
                if (a != A || ic != Ic) ia = Cell(a, keyA, ic, ShutA, out ja, out fa, out na, out wa);
                if (b != B || ic != Ic || keyB != KeyB) ib = Cell(b, keyB, ic, ShutB, out jb, out fb, out nb, out wb);
                int ea = fa < 0.5f ? ia : ja, eb = fb < 0.5f ? ib : jb;
                float sa = Master(ea) ? 0f : Across(na, wa, SizeA, keyA, ea, B + Up), sb = Master(eb) ? 0f : Across(nb, wb, SizeB, keyB, eb, A + Up);
                float v = Lift(ia, fa, wa, ib, fb, wb, ic, fc, wc);
                if (sa <= 0f && sb <= 0f) return v;
                int oa = ia, ob = ib;
                float ga = fa, ha = wa, gb = fb, hb = wb;
                if (sa > 0f) oa = Cell(Edge(keyA, ea, ic) + (fa < 0.5f ? -Past : Past), keyA, ic, ShutA, out _, out ga, out _, out ha);
                if (sb > 0f) ob = Cell(Edge(keyB, eb, ic) + (fb < 0.5f ? -Past : Past), keyB, ic, ShutB, out _, out gb, out _, out hb);
                if (sa > 0f) v += (Lift(oa, ga, ha, ib, fb, wb, ic, fc, wc) - v) * sa;
                if (sb <= 0f) return v;
                float o = Lift(ia, fa, wa, ob, gb, hb, ic, fc, wc);
                if (sa > 0f) o += (Lift(oa, ga, ha, ob, gb, hb, ic, fc, wc) - o) * sa;
                return v + (o - v) * sb;
            }

            float Lift(int ia, float fa, float wa, int ib, float fb, float wb, int ic, float fc, float wc)
            {
                float block = Math.Max(Math.Min(Math.Min(PieceM(SizeA), PieceM(SizeB)), PieceM(SizeC)), Math.Min(Math.Min(PieceM(wa * SizeA), PieceM(wb * SizeB)), PieceM(wc * SizeC)));
                float turn = Signed(Key ^ TiltKey, ia, ib, ic) * (2f * fa - 1f) + Signed(Key ^ TiltKey, ib, ic, ia) * (2f * fc - 1f);
                float v = 0f;
                Piece(Key ^ CKey, ic, fc, wc * SizeC, out int pc, out int qc, out float tc);
                for (int c = 0; c < 2; c++)
                {
                    float w = c == 0 ? 1f - tc : tc;
                    if (w <= 0f) continue;
                    int kc = c == 0 ? pc : qc;
                    Piece(Key ^ BKey ^ Rng.Mix((ulong)(uint)ic << 32 | (uint)kc), ib, fb, wb * SizeB, out int pb, out int qb, out float tb);
                    for (int b = 0; b < 2; b++)
                    {
                        float u = w * (b == 0 ? 1f - tb : tb);
                        if (u <= 0f) continue;
                        int kb = b == 0 ? pb : qb;
                        ulong pair = Rng.Mix((ulong)(uint)kb << 32 | (uint)kc);
                        Piece(Key ^ AKey ^ pair ^ Rng.Mix((ulong)(uint)ib << 32 | (uint)ic), ia, fa, wa * SizeA, out int pa, out int qa, out float ta);
                        if (ta < 1f) v += u * (1f - ta) * Signed(Key ^ pair ^ Rng.Mix((ulong)(uint)pa), ia, ib, ic);
                        if (ta > 0f) v += u * ta * Signed(Key ^ pair ^ Rng.Mix((ulong)(uint)qa), ia, ib, ic);
                    }
                }
                return Math.Min(1f, HealShare * wc * SizeC / EdgeM) * FeatureEdit.Smooth(FadeLo * Step, FadeHi * Step, block) * Math.Max(Above, Math.Min(PanelHi, PanelShare * block)) * (v + Tilt * turn);
            }
        }

        internal static ulong Within(ulong key, int group) => key ^ BKey ^ Rng.Mix((ulong)(uint)group);

        internal static void Bend(ulong key, float spreadA, float spreadB, float up, ref float a, ref float b)
        {
            float bendA = BendShare * spreadA * Wave(key ^ AKey ^ BendKey, a / BendAcross, (b + up) / BendAlong), bendB = BendShare * spreadB * Wave(key ^ BKey ^ BendKey, b / BendAcross, (a + up) / BendAlong);
            a += bendA;
            b += bendB;
        }

        static float Wave(ulong key, float u, float v)
        {
            int i = (int)Math.Floor(u), j = (int)Math.Floor(v);
            float s = FeatureEdit.Smooth(0f, 1f, u - i), t = FeatureEdit.Smooth(0f, 1f, v - j);
            float lo = Signed(key, i, j, 0), hi = Signed(key, i, j + 1, 0);
            lo += (Signed(key, i + 1, j, 0) - lo) * s;
            hi += (Signed(key, i + 1, j + 1, 0) - hi) * s;
            return lo + (hi - lo) * t;
        }

        static float Joined(ulong key, int edge, float along)
        {
            int i = (int)Math.Floor(along / HealAlong);
            float a = Signed(key ^ HealKey, edge, i, 4), b = Signed(key ^ HealKey, edge, i + 1, 4);
            return FeatureEdit.Smooth(HealLo, HealHi, 0.5f + 0.5f * (a + (b - a) * FeatureEdit.Smooth(0f, 1f, along / HealAlong - i)));
        }

        static float Open(ulong key, int edge, int other, float distM, float half)
        {
            float depth = (Signed(key ^ LedgeKey, edge, other, 1) - OpenLo) / (1f - OpenLo), wide = half * (WidthLo + (1f - WidthLo) * (0.5f + 0.5f * Signed(key ^ LedgeKey, edge, other, 7)));
            return depth <= 0f ? 0f : depth * FeatureEdit.Smooth(0f, wide, wide - distM);
        }

        static bool Master(int edge) => (edge & (GroupMost - 1)) == 0;

        internal static int Group(float u, ulong key, out float near)
        {
            int m = (int)Math.Floor(u / GroupMost);
            float lo = Edge(key, m * GroupMost, 0), hi = Edge(key, (m + 1) * GroupMost, 0);
            if (u < lo) { hi = lo; m--; lo = Edge(key, m * GroupMost, 0); }
            else if (u >= hi) { lo = hi; m++; hi = Edge(key, (m + 1) * GroupMost, 0); }
            near = Math.Min(u - lo, hi - u);
            return m;
        }

        internal static int Layer(float u, ulong flat, float shut) => Cell(u, flat, 0, shut, out _, out _, out _, out _);

        static int Cell(float u, ulong key, int other, float shut, out int next, out float frac, out float near, out float wide)
        {
            int i = (int)Math.Floor(u);
            float lo = Edge(key, i, other), hi = Edge(key, i + 1, other);
            if (u < lo) { hi = lo; i--; lo = Edge(key, i, other); }
            else if (u >= hi) { lo = hi; i++; hi = Edge(key, i + 1, other); }
            next = i + 1;
            int a = i, b = next;
            while (Shut(key, a, other, shut)) a--;
            while (Shut(key, b, other, shut)) b++;
            if (a != i) lo = Edge(key, a, other);
            if (b != next) hi = Edge(key, b, other);
            next = b;
            wide = hi - lo;
            frac = (u - lo) / wide;
            near = Math.Min(u - lo, hi - u);
            return a;
        }

        internal static float Edge(ulong key, int i, int other) => i + Jitter * Signed(key, i, Master(i) ? 0 : other, 0);

        static float PieceM(float sizeM) => sizeM / Math.Max(1f, (float)Math.Ceiling(sizeM / BreakM));

        static void Piece(ulong key, int cell, float f, float sizeM, out int p, out int q, out float t)
        {
            int n = (int)Math.Ceiling(sizeM / BreakM);
            p = q = 0;
            t = 0f;
            if (n <= 1) return;
            float u = f * n, partM = sizeM / n, half = BreakRamp * partM;
            p = Math.Max(0, Math.Min(n - 1, (int)Math.Floor(u)));
            float lo = p + BreakJitter * Signed(key ^ TiltKey, cell, p, 8), hi = p + 1 + BreakJitter * Signed(key ^ TiltKey, cell, p + 1, 8);
            if (p > 0 && u < lo) { hi = lo; p--; lo = p + BreakJitter * Signed(key ^ TiltKey, cell, p, 8); }
            else if (p < n - 1 && u >= hi) { lo = hi; p++; hi = p + 1 + BreakJitter * Signed(key ^ TiltKey, cell, p + 1, 8); }
            float dLo = (u - lo) * partM, dHi = (hi - u) * partM;
            q = p;
            if (p > 0 && dLo < half) { q = p - 1; t = 0.5f * (1f - dLo / half); }
            else if (p < n - 1 && dHi < half) { q = p + 1; t = 0.5f * (1f - dHi / half); }
        }

        static float Opened(ulong key, int edge, float run, int ic, float distM, float half)
        {
            if (!Master(edge)) return Open(key, edge, ic, distM, half);
            float u = run / SegRun + 0.5f + 0.5f * Signed(key, edge, 0, 6);
            int seg = (int)Math.Floor(u);
            float t = u - seg, o = Open(key, edge, seg, distM, half);
            if (t < SegBlend) return o + (Open(key, edge, seg - 1, distM, half) - o) * 0.5f * (1f - t / SegBlend);
            if (t > 1f - SegBlend) return o + (Open(key, edge, seg + 1, distM, half) - o) * 0.5f * (1f - (1f - t) / SegBlend);
            return o;
        }

        static bool Shut(ulong key, int i, int other, float share) => !Master(i) && 0.5f + 0.5f * Signed(key ^ TiltKey, i, other, 2) < share;

        static float Signed(ulong key, int a, int b, int c)
        {
            ulong h = Rng.Mix(key ^ (ulong)(uint)a * 0x9E3779B1UL ^ (ulong)(uint)b * 0x85EBCA77UL << 16 ^ (ulong)(uint)c * 0xC2B2AE3DUL << 32);
            return (h >> 40) * (2f / (1UL << 24)) - 1f;
        }
    }
}
