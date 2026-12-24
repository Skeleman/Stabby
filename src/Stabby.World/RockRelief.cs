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
            Workers.For(0, side, z =>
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
        public const float PanelShare = 0.25f, PanelLo = 0.5f, PanelHi = 4f, LedgeM = 4.5f, CrackM = 0.8f, CrackHalfM = 1.2f, CrackSteps = 2f, CrackGrade = 0.35f, WidthLo = 0.4f;
        public const int RangeSteps = 6, Octaves = 3, Visit = 2, BlockFloats = 27, KnotFloats = 27, WorkFloats = 9 + 27 + KnotFloats;
        public const float SpreadBase = 0.25f, SpreadShare = 0.5f;
        public const float CellShare = 2f, HalfLo = 0.2f, HalfHi = 0.3f, CellReach = 0.5f, Tangent = 0.33f, TangentMost = 0.05f, TurnFlat = 0.5f, TurnTilt = 0.35f, MaskCells = 4f, MaskLo = -0.5f, MaskHi = 0.5f, CutShare = 0.7f, TwoShare = 0.35f, CrackShare = 0.35f;
        public const float FloorLo = 0.35f, FloorHi = 0.85f, FloorSide = 0.5f, FloorUpLo = -0.2f, FloorUpHi = 0.8f;
        public const float BedRunLo = 0.3f, BedRunHi = 0.7f, BedShift = 64f;
        public const float EdgeM = 0.6f, BorderM = 5f, FlatLo = 0.05f, FlatHi = 0.25f;
        public const float FadeLo = 1.5f, FadeHi = 3f, Fixed = 256f;
        public const float ContactStep = 8f, StrengthSteps = 31f, LipM = 12f, RecessM = 9f, RecessShare = 0.5f, ContactM = 1f, ShelfM = 4f, UnevenLo = 0.35f, UnevenSpread = 1.2f;
        public const float Depths = 2f - 1f / (1 << (Octaves - 1)), Most = Depths * PanelHi + LedgeM;
        const int BordersAt = 16, OwnersAt = 24;
        internal const ulong LedgeKey = 0x9E3779B97F4A7C15UL, CutKey = 0x8CB92BA72F3D8DD7UL, MaskKey = 0xD6E8FEB86659FD93UL, BlockKey = 0xA0761D6478BD642FUL;

        public static int Room(in FeatureEdit e, float slope, float s) => slope > GateLo ? (int)Math.Ceiling(Reach(e) * slope / s) + 1 : 0;

        public static float Reach(in FeatureEdit e) => Depths * e.Above + (e.Bed > 0f ? LedgeM * (float)Math.Sqrt(e.Bed) * Steps(e) : 0f);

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
                BackHi = Byte(1f / (1f + f[2])) | Byte(SpreadBase + SpreadShare * bed.Spread) << 8 | (ulong)rw.FaciesSeed << 32,
                TiltLo = Pack(SpreadBase + SpreadShare * a.Spread, SpreadBase + SpreadShare * b.Spread),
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

        static float Ledges(in FeatureEdit e, float x, float z, float r, float u, float v, float along)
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
                ulong own = Rng.Mix(key ^ (ulong)(uint)bed * BlockKey);
                float place = along * (BedRunLo + (BedRunHi - BedRunLo) * Unit(own, 0)) + BedShift * Unit(own, 1);
                int ia = (int)Math.Floor(place);
                float fa = FeatureEdit.Smooth(0f, 1f, place - ia);
                float a = Uneven(key, ia, bed), b = Uneven(key, ia + 1, bed), side = step > 0f ? t : -t, soft = step > 0f ? ContactM : ShelfM;
                float lip = 1f - FeatureEdit.Smooth(0f, LipM, side), recess = -RecessShare * (1f - FeatureEdit.Smooth(0f, RecessM, -side));
                sum += Math.Abs(step) * run * (a + (b - a) * fa) * (recess + (lip - recess) * FeatureEdit.Smooth(-soft, soft, side));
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
            float g = FeatureEdit.Smooth(GateLo, GateHi, slope) * inland;
            if (g <= 0f) return thin;
            var f = Lay(e, x, y, z, lie);
            float ledge = e.Bed > 0f ? LedgeM * (float)Math.Sqrt(e.Bed) * f.Level * Ledges(e, x, z, f.R, (x - e.Ax) / (e.Bx - e.Ax), (z - e.Az) / (e.Bz - e.Az), f.A) : 0f;
            int found = 0;
            return thin + g * (ledge - Cuts(e, ref f, lie, Span<float>.Empty, ref found));
        }

        public static float Depth(in FeatureEdit e, float x, float y, float z, in Lie lie, int octave, int visit)
        {
            var f = Lay(e, x, y, z, lie);
            int found = 0;
            Span<float> work = stackalloc float[WorkFloats];
            return Octave(e, f, lie, octave, visit, work, Span<float>.Empty, ref found);
        }

        public static int Found(in FeatureEdit e, float x, float y, float z, in Lie lie, int octave, Span<float> into)
        {
            var f = Lay(e, x, y, z, lie);
            int found = 0;
            Span<float> work = stackalloc float[WorkFloats];
            Octave(e, f, lie, octave, Visit, work, into, ref found);
            return found;
        }

        struct Frame
        {
            public float A, B, C, DA, DB, DC, MA, MB, MC, SA, SB, SC, GX, GZ, R, Level, EdgeM, Half, Open, Cap, Step;
            public ulong Key;
        }

        static Frame Lay(in FeatureEdit e, float x, float y, float z, in Lie lie)
        {
            float r = y, gx = -Lo(e.BackLo), gz = -Hi(e.BackLo);
            if (e.Bed > 0f)
            {
                float u = (x - e.Ax) / (e.Bx - e.Ax), v = (z - e.Az) / (e.Bz - e.Az);
                r = Rock(e, x, y, z);
                gx += Blend(e.RiseNear, e.RiseFar, u, v);
                gz += Blend(e.ChipLo, e.ChipHi, u, v);
            }
            float level = 1f / (float)Math.Sqrt(1f + gx * gx + gz * gz), inv = 1f / lie.L, half = Math.Max(CrackHalfM, CrackSteps * e.Step);
            return new Frame
            {
                A = (-e.H * x + e.W * z + e.P * y) / e.T,
                B = (-e.F * x + e.D * z + e.N * y) / e.S,
                C = (r - Lo(e.BackLo) * x - Hi(e.BackLo) * z) / e.Coarse,
                DA = (-e.H * lie.X + e.W * lie.Z - e.P) * inv / e.T,
                DB = (-e.F * lie.X + e.D * lie.Z - e.N) * inv / e.S,
                DC = (gx * lie.X + gz * lie.Z - 1f) * inv / e.Coarse,
                MA = e.T, MB = e.S, MC = e.Coarse * level,
                SA = Spread(Lo(e.TiltLo)), SB = Spread(Hi(e.TiltLo)), SC = Math.Max(0f, Math.Min(1f, ((float)(e.BackHi >> 8 & 255UL) - Byte(SpreadBase)) / (255f * SpreadShare))),
                GX = gx, GZ = gz, R = r, Level = level,
                EdgeM = EdgeM * 255f / (level * Math.Max(1f, e.BackHi & 255UL)),
                Half = half, Open = Math.Min(CrackM, CrackGrade * half), Cap = e.Above, Step = e.Step, Key = e.JointNear ^ CutKey,
            };
        }

        static float Spread(float packed) => Math.Max(0f, Math.Min(1f, (packed - (float)Math.Floor(packed) - SpreadBase) / SpreadShare));

        static float Cuts(in FeatureEdit e, ref Frame f, in Lie lie, Span<float> into, ref int found)
        {
            float total = 0f, least = Math.Min(Math.Min(f.MA, f.MB), f.MC);
            Span<float> work = stackalloc float[WorkFloats];
            for (int o = 0; o < Octaves; o++)
            {
                float fade = FeatureEdit.Smooth(FadeLo * f.Step, FadeHi * f.Step, least / (1 << o));
                if (fade <= 0f) break;
                float t = fade * Octave(e, f, lie, o, Visit, work, into, ref found);
                total += t;
                f.A += f.DA * t;
                f.B += f.DB * t;
                f.C += f.DC * t;
            }
            return total;
        }

        static int First(float u, int visit) => (int)Math.Floor(u - 0.5f * (visit - 1));

        static float Octave(in FeatureEdit e, in Frame f, in Lie lie, int o, int visit, Span<float> work, Span<float> into, ref int found)
        {
            float per = (1 << o) / CellShare, cap = f.Cap / (1 << o), depth = 0f;
            float ua = f.A * per, ub = f.B * per, uc = f.C * per;
            int ia = First(ua, visit), ib = First(ub, visit), ic = First(uc, visit);
            Span<float> part = work.Slice(0, 9), q = work.Slice(9, 27), knots = work.Slice(36, KnotFloats);
            q[3] = f.DA * per; q[4] = f.DB * per; q[5] = f.DC * per;
            q[6] = f.MA / per; q[7] = f.MB / per; q[8] = f.MC / per;
            q[9] = Lean(f.SA); q[10] = Lean(f.SB); q[11] = Lean(f.SC);
            int ka = Knots(ia, visit, part), kb = Knots(ib, visit, part.Slice(3)), kc = Knots(ic, visit, part.Slice(6)), drawn = 0;
            ulong dense = f.Key ^ MaskKey ^ (ulong)o << 61;
            bool record = into.Length > 0;
            for (int i = 0; i < 3; i++)
            {
                int j = (i + 1) % 3;
                float r = q[6 + i] / q[6 + j], w = (i == 0 ? TurnFlat : TurnTilt) * Math.Min(r * r, 1f / (r * r));
                q[18 + i] = w / r;
                q[21 + j] = w * r;
            }
            float ra = Span(q, 0), rb = Span(q, 1), rc = Span(q, 2);
            for (int c = 0; c < visit; c++)
            {
                if (!record && Far(uc, ic + c, rc)) continue;
                for (int b = 0; b < visit; b++)
                {
                    if (!record && Far(ub, ib + b, rb)) continue;
                    for (int a = 0; a < visit; a++)
                    {
                        if (!record && Far(ua, ia + a, ra)) continue;
                        ulong cell = Rng.Mix(f.Key ^ (ulong)(uint)(ia + a) * 0x9E3779B1UL ^ (ulong)(uint)(ib + b) * 0x85EBCA77UL << 16 ^ (ulong)(uint)(ic + c) * 0xC2B2AE3DUL << 32 ^ (ulong)o << 61);
                        float roll = Unit(cell, 0);
                        for (int k = 0; k < 2; k++)
                        {
                            float odds = k == 0 ? 1f : TwoShare;
                            if (roll >= CutShare * odds) break;
                            ulong at0 = k == 0 ? cell : Rng.Mix(cell ^ BlockKey);
                            float ca = ia + a + (at0 >> 28 & 16383UL) * (1f / 16384f), cb = ib + b + (at0 >> 14 & 16383UL) * (1f / 16384f), cc = ic + c + (at0 & 16383UL) * (1f / 16384f);
                            if (!record && (Math.Abs(ua - ca) > ra || Math.Abs(ub - cb) > rb || Math.Abs(uc - cc) > rc)) continue;
                            if (record && roll >= odds * Share(dense, ka, kb, kc, part[a], part[3 + b], part[6 + c], knots, ref drawn)) break;
                            float cut = Block(e, f, lie, cell, k, ca, cb, cc, ua, ub, uc, per, cap, q, into, ref found);
                            if (cut <= depth || !record && roll >= odds * Share(dense, ka, kb, kc, part[a], part[3 + b], part[6 + c], knots, ref drawn)) continue;
                            depth = cut;
                        }
                    }
                }
            }
            return depth;
        }

        static bool Far(float u, int i, float reach) => u - (i + 1) > reach || i - u > reach;

        static float Span(Span<float> q, int a) => Math.Min(CellReach, HalfHi + (2f * q[9 + a] + q[18 + a] + q[21 + a]) * CellReach);

        static float Lean(float spread) => Math.Min(TangentMost, Tangent * spread);

        static int Knots(int i, int visit, Span<float> into)
        {
            int first = (int)Math.Floor((i + 0.5f) / MaskCells);
            for (int n = 0; n < visit; n++)
            {
                float u = (i + n + 0.5f) / MaskCells;
                int l = (int)Math.Floor(u);
                into[n] = l - first + Ease(u - l);
            }
            return first;
        }

        static float Share(ulong key, int ka, int kb, int kc, float a, float b, float c, Span<float> knots, ref int drawn) =>
            CutShare * Ease((Mask(key, ka, kb, kc, a, b, c, knots, ref drawn) - MaskLo) * (1f / (MaskHi - MaskLo)));

        static float Mask(ulong key, int ka, int kb, int kc, float a, float b, float c, Span<float> knots, ref int drawn)
        {
            int la = (int)a, lb = (int)b, lc = (int)c;
            a -= la;
            b -= lb;
            c -= lc;
            float sum = 0f;
            for (int n = 0; n < 8; n++)
            {
                int i = la + (n & 1), j = lb + (n >> 1 & 1), k = lc + (n >> 2), at = 9 * k + 3 * j + i;
                if ((drawn >> at & 1) == 0)
                {
                    knots[at] = Signed(key, ka + i, kb + j, kc + k);
                    drawn |= 1 << at;
                }
                sum += knots[at] * ((n & 1) == 0 ? 1f - a : a) * ((n & 2) == 0 ? 1f - b : b) * ((n & 4) == 0 ? 1f - c : c);
            }
            return sum;
        }

        static float Ease(float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return t * t * (3f - 2f * t);
        }

        static float Unit(ulong h, int slot) => (h >> 43 - 21 * slot & 0x1FFFFFUL) * (1f / (1 << 21));

        static float Half(float u) => HalfLo + (HalfHi - HalfLo) * u;

        static float Block(in FeatureEdit e, in Frame f, in Lie lie, ulong cell, int index, float ca, float cb, float cc, float ua, float ub, float uc, float per, float cap, Span<float> q, Span<float> into, ref int found)
        {
            bool record = into.Length >= (found + 1) * BlockFloats;
            ulong key = Rng.Mix(cell ^ (ulong)(index + 1) * BlockKey), h1 = Rng.Mix(key + 1UL);
            q[0] = ua - ca; q[1] = ub - cb; q[2] = uc - cc;
            for (int p = 0; p < 6; p++) q[12 + p] = Half((h1 >> 10 * p & 1023UL) * (1f / 1024f));
            if (!record)
            {
                float da = Math.Abs(q[0]), db = Math.Abs(q[1]), dc = Math.Abs(q[2]);
                if (da - (q[9] + q[18]) * db - (q[9] + q[21]) * dc > (q[0] > 0f ? q[12] : q[13]) || db - (q[10] + q[19]) * dc - (q[10] + q[22]) * da > (q[1] > 0f ? q[14] : q[15]) || dc - (q[11] + q[20]) * da - (q[11] + q[23]) * db > (q[2] > 0f ? q[16] : q[17])) return 0f;
            }
            ulong h2 = Rng.Mix(key + 2UL);
            bool crack = Unit(h2, 0) < CrackShare;
            int thin = Math.Min(2, (int)(3f * Unit(h2, 1)));
            float thinM = f.Half * (WidthLo + (1f - WidthLo) * Unit(h2, 2));
            if (crack) q[12 + 2 * thin] = q[13 + 2 * thin] = Math.Min(HalfHi, thinM / q[6 + thin]);
            ulong turn = Rng.Mix(key + 7UL);
            for (int i = 0; i < 3; i++) q[24 + i] = 2f * Unit(turn, i) - 1f;
            int at = found * BlockFloats;
            if (record)
            {
                into[at] = ca;
                into[at + 1] = cb;
                into[at + 2] = cc;
                found++;
            }
            bool inside = true;
            float exit = float.MaxValue, inner = float.MaxValue;
            ulong h = 0UL;
            for (int p = 0; p < 6; p++)
            {
                int a = p >> 1, b = (a + 1) % 3, c = (a + 2) % 3, shift = 32 * (p & 1);
                float sign = (p & 1) == 0 ? 1f : -1f;
                if (shift == 0) h = Rng.Mix(key + 3UL + (ulong)a);
                float tb = q[9 + a] * ((h >> shift + 16 & 65535UL) * (2f / 65536f) - 1f) + sign * q[18 + a] * q[24 + a], tc = q[9 + a] * ((h >> shift & 65535UL) * (2f / 65536f) - 1f) - sign * q[21 + a] * q[24 + c];
                float g = sign * q[a] + tb * q[b] + tc * q[c] - q[12 + p], nd = sign * q[3 + a] + tb * q[3 + b] + tc * q[3 + c];
                if (g > 0f)
                {
                    if (!record) return 0f;
                    inside = false;
                }
                if (nd > 0f) exit = Math.Min(exit, -g / nd);
                inner = Math.Min(inner, -g * q[6 + a] / (float)Math.Sqrt(1f + tb * tb + tc * tc));
                if (!record) continue;
                int w = at + 3 + 4 * p;
                into[w + a] = sign;
                into[w + b] = tb;
                into[w + c] = tc;
                into[w + 3] = q[12 + p];
            }
            if (!inside) return 0f;
            float limit = cap, edge = f.EdgeM;
            if (crack)
            {
                limit = Math.Min(cap, f.Open);
                edge = Math.Min(edge, 0.5f * thinM);
            }
            else
            {
                ulong floor = Rng.Mix(key + 6UL);
                float ta = FloorSide * (2f * Unit(floor, 0) - 1f), tb = FloorSide * (2f * Unit(floor, 1) - 1f), tc = FloorUpLo + (FloorUpHi - FloorUpLo) * Unit(floor, 2);
                float deep = FloorLo + (FloorHi - FloorLo) * (Unit(h2, 0) - CrackShare) * (1f / (1f - CrackShare));
                limit = cap * Math.Max(0f, Math.Min(1f, deep + (ta * q[0] + tb * q[1] + tc * q[2]) * (1f / HalfHi)));
            }
            float weight = FeatureEdit.Smooth(0f, edge, inner);
            if (crack) weight *= thin == 0 ? Cut(-e.H, e.P, e.W, lie, f.Half / f.Step) : thin == 1 ? Cut(-e.F, e.N, e.D, lie, f.Half / f.Step) : Cut(f.GX, 1f, f.GZ, lie, f.Half / f.Step);
            return weight * Math.Min(exit, limit);
        }

        static float Signed(ulong key, int a, int b, int c)
        {
            ulong h = Rng.Mix(key ^ (ulong)(uint)a * 0x9E3779B1UL ^ (ulong)(uint)b * 0x85EBCA77UL << 16 ^ (ulong)(uint)c * 0xC2B2AE3DUL << 32);
            return (h >> 40) * (2f / (1UL << 24)) - 1f;
        }
    }
}
