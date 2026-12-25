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
        readonly DetailArrays arrays;
        readonly float[] fractures;

        WallRock(in ReliefWorld world, DetailArrays arrays, float[] fractures)
        {
            this.world = world;
            this.arrays = arrays;
            this.fractures = fractures;
        }

        public static WallRock Of(GeneratedWorld w, DetailArrays d)
        {
            if (d.RockBody == null || d.RockBody.Length == 0) return null;
            var lib = w.Materials?.Geology;
            return new WallRock(ReliefWorld.Of(w, (int)Math.Round(Math.Sqrt(d.RockBody.Length))), d, RockDescriptor.Fractures(lib));
        }

        public bool Under<TCols>(TCols columns, float s, float x, float z, ref ReliefTile tile) where TCols : struct, IColumnField
            => RockRelief.Under(columns, s, x, z, world, arrays.Rock(fractures), ref tile);

        public bool Read<TCols>(TCols columns, float s, float x, float z, ref ReliefTile tile) where TCols : struct, IColumnField
            => RockRelief.Read(columns, s, x, z, world, arrays.Rock(fractures), ref tile);
    }

    public static class RockRelief
    {
        public const int MostSets = 3, HeadFloats = 2, FormationFloats = HeadFloats + 4 * MostSets, BedFloats = 4, MostContacts = 6;
        public const float GateLo = 1.3f, GateHi = 2f, FootSoft = 0.5f, FootStep = 1.5f, FootFollow = 0.6f, FootRag = 0.5f;
        public const int RangeSteps = 6;
        public const float BorderM = 5f, Fixed = 256f;
        public const float ContactStep = 8f, StrengthSteps = 31f, LipM = 12f, RecessM = 9f, ContactM = 0.6f, CeilingM = 1.5f;
        public const float BridgeStrength = 0.5f, BridgeStep = 0.2f, BridgeLo = 2.5f, BridgeHi = 4f, CarryShare = 0.35f, LipShare = 0.6f, StandShare = 0.85f;
        public const float PrismLo = 3f, PrismHi = 11f, PrismSpacing = 0.35f, SideM = 1f, SideStep = 1.25f, SideShare = 0.6f, ProudM = 1.6f, ProudShare = 0.13f, FaceTilt = 2f, FaceLo = 0.35f, RunCells = 4f, BlockCells = 2f, Step = 0.8f, Bend = 1.2f, BendCells = 2f, Bold = 1f, Skew = 0.45f, Joined = 3f, HeldLo = 0.5f, HeldHi = 0.85f, FallSpare = 0.85f, PanelLo = 6f, PanelHi = 24f, PanelPart = 0.28f, PanelShare = 0.6f, ProudSpan = 1f, StepSpan = 2f, EndSoft = 3f, EndShare = 0.35f, SeenLo = 0.5f, SeenHi = 1.2f;
        public const float LedgeM = 4.5f, Most = 5.2f, MostDrop = 60f;
        const int BordersAt = 16, OwnersAt = 24, MostPrisms = 6;
        const float RoomSteps = 32f, DropSteps = 4f;
        internal const ulong LedgeKey = 0x9E3779B97F4A7C15UL, BlockKey = 0xA0761D6478BD642FUL;

        internal const uint FaceKey = 0x5BD1E995u, BendKey = 0x1B873593u, SetKey = 0xCC9E2D51u;

        public static void Room(in FeatureEdit e, float slope, float s, out int down, out int up)
        {
            down = slope > Gate(e) ? (int)Math.Ceiling((Down(e) * slope + Drop(e)) / s) + 1 : 0;
            up = slope > Gate(e) ? (int)Math.Ceiling(Up(e) * slope / s) + 1 : 0;
        }

        public static float Gate(in FeatureEdit e) => e.N > 0f ? 0f : GateLo;

        public static float Reach(in FeatureEdit e, float slope) => (Math.Max(Down(e), Up(e)) + 1f) * slope + Drop(e);

        static float Drop(in FeatureEdit e) => ((int)e.N >> 16) / DropSteps;

        public static float Down(in FeatureEdit e) => (e.BackHi & 255UL) / RoomSteps;

        public static float Up(in FeatureEdit e) => (e.BackHi >> 8 & 255UL) / RoomSteps;

        static uint Slot(in FeatureEdit e, int c) => (uint)((c < 2 ? e.TiltHi : c < 4 ? e.JointFar : e.Worn) >> 32 * (c & 1));

        static ulong Bounds(in FeatureEdit e)
        {
            int under = (int)Hi(e.TiltLo) & 31;
            float cut = Proud(e.T), lip = 0f, bed = LedgeM * (float)Math.Sqrt(e.Bed);
            for (int c = 0; c < MostContacts && under != 0; c++)
            {
                uint slot = Slot(e, c);
                if (slot == 0u) break;
                int over = (int)(slot >> 27);
                float step = (over - under) / StrengthSteps;
                if (step < 0f) cut = Math.Max(cut, bed * Math.Min(1f, -1.6f * step));
                else lip = Math.Max(lip, bed * Bridge(over / StrengthSteps, step, LipM));
                under = over;
            }
            return (uint)Math.Min(255, (int)Math.Ceiling((cut + (1f - LipShare) * lip) * RoomSteps)) | (uint)Math.Min(255, (int)Math.Ceiling(LipShare * lip * RoomSteps)) << 8;
        }

        internal static float Bridge(float strength, float step, float thick) => strength < BridgeStrength || step < BridgeStep ? 0f
            : Math.Min(1f, CarryShare * thick * strength / LedgeM) * Math.Min(1f, 1.4f * step) * FeatureEdit.Smooth(BridgeLo, BridgeHi, thick);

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
            var j = new JointSet { SpacingM = spacingM };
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

        public static int Coarser<TCols>(TCols coarse, in NetsChunk c, in ReliefWorld rw, in RockData rock, Span<FeatureEdit> into)
            where TCols : struct, IColumnField
            => Chunk(coarse, 2 * c.StepM, c.X0 / 2 - 5, c.Z0 / 2 - 5, c.Cells / 2 + 10, rw, rock, into);

        public static int Chunk<TCols>(TCols columns, float s, int x0, int z0, int cells, in ReliefWorld rw, in RockData rock, Span<FeatureEdit> into)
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
                    if (!steep && RockFalls.At(rock.FallTiles, u * tiles + t) < 0) continue;
                    if (!Tile(columns, s, t, u, rw, rock, out var e) || (!steep && e.N == 0f)) continue;
                    e.Ay = lo - Most - Drop(e);
                    e.By = hi + Most;
                    into[count++] = e;
                }
            return count;
        }

        static float TileM(in ReliefWorld rw) => rw.TileM > 0f ? rw.TileM : rw.TexelM;

        static bool Tile<TCols>(TCols columns, float s, int t, int u, in ReliefWorld rw, in RockData rock, out FeatureEdit e)
            where TCols : struct, IColumnField
        {
            e = default;
            float tm = TileM(rw), x0 = t * tm, z0 = u * tm;
            int tiles = (int)Math.Round(rw.Side * rw.TexelM / tm);
            if (t < 0 || u < 0 || t >= tiles || u >= tiles) return false;
            int at = Texel(rw, t, u, tm), fi = rock.Formation[at];
            if (fi == 255 || (fi + 1) * FormationFloats > rock.Fractures.Length) return false;
            e = Edit(rw, rock.Body[at], rock.Fractures.Slice(fi * FormationFloats, FormationFloats), rock.Offsets, x0, z0, x0 + tm, z0 + tm);
            e.BackHi |= (ulong)(uint)Borders(rw, rock.Body, rock.Formation, t, u, tiles, tm) << BordersAt;
            Falls(ref e, columns, rw, rock, t, u, tiles);
            if (rw.BedsAt > 0 && e.Bed > 0f)
            {
                Range(columns, s, x0, z0, tm, out float lo, out float hi);
                Contacts(ref e, rw, rock.Fractures.Slice(rw.BedsAt), lo, hi);
            }
            return true;
        }

        public static bool Under<TCols>(TCols columns, float s, float x, float z, in ReliefWorld rw, in RockData rock, ref ReliefTile tile)
            where TCols : struct, IColumnField
        {
            tile.Lie = Lie.Of(columns.At(x + s, z), columns.At(x - s, z), columns.At(x, z + s), columns.At(x, z - s), s);
            if (tile.Lie.L > GateLo) return Read(columns, s, x, z, rw, rock, ref tile);
            float tm = TileM(rw);
            return RockFalls.At(rock.FallTiles, (int)Math.Floor(z / tm) * (int)Math.Round(rw.Side * rw.TexelM / tm) + (int)Math.Floor(x / tm)) >= 0 && Read(columns, s, x, z, rw, rock, ref tile) && tile.Edit.N > 0f;
        }

        public static bool Read<TCols>(TCols columns, float s, float x, float z, in ReliefWorld rw, in RockData rock, ref ReliefTile tile)
            where TCols : struct, IColumnField
        {
            float tm = TileM(rw);
            int t = (int)Math.Floor(x / tm), u = (int)Math.Floor(z / tm);
            if (tile.Read && tile.World == rw.Id && tile.T == t && tile.U == u) return tile.Rock;
            tile.World = rw.Id;
            tile.T = t;
            tile.U = u;
            tile.Read = true;
            tile.Rock = Tile(columns, s, t, u, rw, rock, out tile.Edit);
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

        static uint JointKey(in ReliefWorld rw, int body) => (uint)Rng.Mix((ulong)(uint)body * 0x100000001UL ^ rw.BodySeed) & 0xFFFFFFu;

        static float Cell(float spacing) => Math.Max(PrismLo, Math.Min(PrismHi, PrismSpacing * spacing));

        static float Proud(float spacing) => Math.Min(ProudM, ProudShare * spacing);

        public static float[] JointTable(in ReliefWorld rw, ushort[] body, byte[] formation, float[] fractures, out ushort[] at)
        {
            var slots = new System.Collections.Generic.Dictionary<int, int> { { -1, 0 } };
            var rows = new System.Collections.Generic.List<float> { 1f, 0f, 1f, 0f, 0f, 0f, 0f, 0f };
            at = new ushort[body.Length];
            for (int k = 0; k < body.Length; k++)
            {
                int key = formation[k] == 255 ? -1 : body[k] << 8 | formation[k];
                if (!slots.TryGetValue(key, out int slot))
                {
                    var e = Edit(rw, body[k], fractures.AsSpan(formation[k] * FormationFloats, FormationFloats), ReadOnlySpan<float>.Empty, 0f, 0f, 1f, 1f);
                    slots[key] = slot = slots.Count;
                    rows.Add(e.W);
                    rows.Add(Proud(e.T));
                    rows.Add(Cell(e.T));
                    rows.Add(e.JointNear);
                    rows.Add(Lo(e.BackLo));
                    rows.Add(Hi(e.BackLo));
                    rows.Add(Skew * (1f - e.Bed));
                    rows.Add(e.H);
                }
                at[k] = (ushort)Math.Min(ushort.MaxValue, slot);
            }
            while (rows.Count % 1024 != 0) rows.Add(0f);
            return rows.ToArray();
        }

        public static FeatureEdit Edit(in ReliefWorld rw, int body, ReadOnlySpan<float> f, ReadOnlySpan<float> offsets, float x0, float z0, float x1, float z1)
        {
            int sets = (int)f[0];
            JointSet a = default, bed = default;
            int steep = 0;
            for (int k = 0; k < sets; k++)
            {
                int p = HeadFloats + 4 * k;
                var j = Set(rw.BodySeed, rw.DirX, rw.DirZ, body, f[p], f[p + 1], f[p + 2], f[p + 3], k);
                if (f[p + 2] < FractureDef.GentleDeg) bed = j;
                else if (steep++ == 0) a = j;
            }
            if (steep == 0) a = new JointSet { X = 1f, SpacingM = 20f };
            var e = new FeatureEdit
            {
                Kind = FeatureEdit.Add, Shape = FeatureEdit.Panels,
                Ax = x0, Az = z0, Bx = x1, Bz = z1,
                W = a.X, H = a.Z, T = Math.Max(1f, a.SpacingM),
                Bed = f[1],
                TopLo = Pack(Offset(rw, offsets, x0, z0), Offset(rw, offsets, x1, z0)),
                TopHi = Pack(Offset(rw, offsets, x0, z1), Offset(rw, offsets, x1, z1)),
                JointNear = JointKey(rw, body),
                BackLo = Pack(bed.SlopeX, bed.SlopeZ),
                BackHi = (ulong)rw.FaciesSeed << 32,
            };
            e.BackHi |= Bounds(e);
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
            e.TiltLo = Pack(floor, first * 32 + Step5(beds[first * BedFloats + 2]));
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
            e.BackHi = e.BackHi & ~65535UL | Bounds(e);
            return found;
        }

        static float Thick(ReadOnlySpan<float> beds, int k) => beds[k * BedFloats] - (k > 0 ? beds[(k - 1) * BedFloats] : 0f);

        static int Step5(float strength) => Math.Max(1, Math.Min(31, (int)Math.Round(strength * StrengthSteps)));

        static int Off5(int steps) => Math.Max(-16, Math.Min(15, steps)) + 16;

        internal static int Contact(in ReliefWorld rw, ReadOnlySpan<float> beds, int k, float x, float z, float floor)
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

        struct Shelf
        {
            public float At, Up, Down, Tread, Lip, Recess, Carry;
            public int Bed;
        }

        struct Prism
        {
            public ulong Key;
            public float W, X, Z, Proud;
        }

        static int Shelves(in FeatureEdit e, float x, float z, float slope, Span<Shelf> into)
        {
            int head = (int)Hi(e.TiltLo), under = head & 31, count = 0;
            if (under == 0 || e.Bed <= 0f) return 0;
            float u = (x - e.Ax) / (e.Bx - e.Ax), v = (z - e.Az) / (e.Bz - e.Az), below = 0f;
            float gx = Blend(e.RiseNear, e.RiseFar, u, v) - Lo(e.BackLo), gz = Blend(e.ChipLo, e.ChipHi, u, v) - Hi(e.BackLo), most = LedgeM * (float)Math.Sqrt(e.Bed / (1f + gx * gx + gz * gz));
            uint slot = Slot(e, 0);
            for (int c = 0; c < MostContacts && slot != 0u; c++)
            {
                uint next = c + 1 < MostContacts ? Slot(e, c + 1) : 0u;
                float at = Height(slot, u, v), up = next == 0u ? LipM : Math.Min(LipM, Height(next, u, v) - at), down = c == 0 ? RecessM : Math.Min(RecessM, at - below);
                int over = (int)(slot >> 27);
                float step = (over - under) / StrengthSteps;
                under = over;
                below = at;
                slot = next;
                if (step == 0f || up <= 0.1f) continue;
                int bed = (head >> 5) + c;
                float run = Geology.Run((uint)(e.BackHi >> 32), bed + (int)(e.BackHi >> OwnersAt + c & 1UL), x, z);
                if (run == 0f) continue;
                var s = new Shelf { At = at, Up = up, Down = Math.Max(0.1f, down), Bed = bed };
                if (step < 0f) s.Tread = run * Math.Min(most * Math.Min(1f, -1.6f * step), StandShare * up / slope);
                else
                {
                    s.Carry = run * most * Bridge(over / StrengthSteps, step, up);
                    if (s.Carry <= 0f) continue;
                    s.Lip = Math.Min(Math.Max(0f, LipShare * s.Carry - 0.5f * Proud(e.T)), StandShare * up / slope);
                    s.Recess = (1f - LipShare) * s.Carry;
                }
                into[count++] = s;
            }
            return count;
        }

        static float Height(uint slot, float u, float v)
        {
            int px = (int)(slot >> 12 & 31) - 16, pz = (int)(slot >> 17 & 31) - 16, pw = (int)(slot >> 22 & 31) - 16;
            return ((slot & 4095) + px * u + (pz + (pw - px - pz) * u) * v) / ContactStep;
        }

        public static float Carry(in FeatureEdit e, float x, float y, float z, float slope)
        {
            Span<Shelf> shelves = stackalloc Shelf[MostContacts];
            float most = 0f, r = Rock(e, x, y, z) - Lo(e.TiltLo);
            for (int c = 0, n = Shelves(e, x, z, slope, shelves); c < n; c++)
                if (Math.Abs(r - shelves[c].At) <= CeilingM) most = Math.Max(most, shelves[c].Carry);
            if (e.N > 0f && e.Step < float.MaxValue && Math.Abs(y - Plane(e.Step, e.Coarse, x - e.Ax, z - e.Az)) <= CeilingM) most = Math.Max(most, FallDeep(e));
            return most;
        }

        static int Prisms(in FeatureEdit e, float x, float z, in Lie lie, float h, float s, Span<Prism> into)
        {
            float c = Cell(e.T), soft = Math.Max(SideM, Math.Min(SideShare * c, Math.Max(SideStep * s, ProudSpan * Proud(e.T))));
            float a = (e.W * x + e.H * z) / c, b = (e.W * z - e.H * x) / c, steep = lie.X * lie.X + lie.Z * lie.Z, face = e.W * lie.Z - e.H * lie.X;
            float over = steep > 0f ? FeatureEdit.Smooth(FaceLo, 1f - FaceLo, face * face / steep) : 0f;
            float set = (h - Lo(e.BackLo) * x - Hi(e.BackLo) * z) / (c * BlockCells), rise = Math.Max(soft, StepSpan * Proud(e.T)) * Math.Max(1f, lie.L) / (c * BlockCells);
            int count = 0;
            if (over > 0f) count = Columns(e, 0, a, b, h / c, set, c, soft, rise, over, into, count);
            if (over < 1f) count = Columns(e, 1, b, a, h / c, set, c, soft, rise, 1f - over, into, count);
            return count;
        }

        static float Face(uint key, int q, float up, float aside, float soft)
        {
            int i = (int)Math.Floor(up);
            uint h = Noise.Hash(key, q, i);
            if (up < Foot(h, i)) h = Noise.Hash(key, q, --i);
            uint over = Noise.Hash(key, q, i + 1), under = Noise.Hash(key, q, i - 1);
            float foot = Foot(h, i), tall = Foot(over, i + 1) - foot, own = Block(h, aside, (up - foot) / tall), rise = (up - foot) / Math.Min(soft, tall);
            if (rise >= 1f) return own;
            float last = Block(under, aside, 1f);
            return last + (own - last) * rise;
        }

        static float Foot(uint h, int i) => i + 0.1f + 0.8f * Unit(h, 0);

        static float Block(uint h, float aside, float part)
        {
            float face = (h & 0xFFu) * (1f / 255f), tilt = (h >> 8 & 0xFFu) * (2f / 255f) - 1f;
            return Math.Max(0f, Math.Min(1f, face + Bold * (face - 0.5f) + FaceTilt * tilt * aside - Step * (part - 0.5f)));
        }

        static int Columns(in FeatureEdit e, int set, float a, float b, float up, float bed, float c, float soft, float rise, float weight, Span<Prism> into, int count)
        {
            uint key = (uint)e.JointNear ^ (set == 0 ? 0u : SetKey);
            float run = up / RunCells, near = float.MaxValue, next = float.MaxValue, sum = 0f;
            float lean = a / BendCells, part = lean - (float)Math.Floor(lean), left = Value(key ^ BendKey, (int)Math.Floor(lean), run), right = Value(key ^ BendKey, (int)Math.Floor(lean) + 1, run);
            a += Bend * (left + (right - left) * part * part * (3f - 2f * part) - 0.5f);
            int ia = (int)Math.Floor(a), first = count, own = 0, side = 0;
            Span<float> far = stackalloc float[3];
            for (int k = 0; k < 3; k++)
            {
                int q = ia + k - 1;
                uint h = Noise.Hash(key, q, 0);
                far[k] = c * Math.Abs(q + 0.1f + 0.8f * Unit(h, 0) - a);
                for (int j = 0; j < Joined && (h & 1u) != 0u; j++) h = Noise.Hash(key, --q, 0);
                if (far[k] < near) { next = near; side = own; near = far[k]; own = q; }
                else if (far[k] < next) { next = far[k]; side = q; }
            }
            if (own != side) rise *= 1f + EndSoft * (1f - FeatureEdit.Smooth(0f, EndShare * c, 0.5f * (next - near)));
            for (int k = 0; k < 3; k++)
            {
                float w = near + soft - far[k];
                if (w <= 0f) continue;
                int q = ia + k - 1;
                uint h = Noise.Hash(key, q, 0);
                for (int j = 0; j < Joined && (h & 1u) != 0u; j++) h = Noise.Hash(key, --q, 0);
                float at = q + 0.1f + 0.8f * Unit(h, 0), proud = Face(key ^ FaceKey, q, bed + Unit(h, 1) + Skew * (1f - e.Bed) * ((h >> 1 & 0xFFu) * (2f / 255f) - 1f) * (a - at), a - at, rise);
                w *= w;
                sum += w;
                float along = c * at, down = c * b;
                into[count++] = new Prism
                {
                    Key = Rng.Mix(h ^ BlockKey), Proud = Proud(e.T) * Math.Max(0f, Math.Min(1f, proud)), W = w,
                    X = set == 0 ? e.W * along - e.H * down : e.W * down - e.H * along, Z = set == 0 ? e.H * along + e.W * down : e.H * down + e.W * along,
                };
            }
            for (int k = first; k < count; k++) into[k].W *= weight / sum;
            return count;
        }

        static float Value(uint key, int q, float t)
        {
            int i = (int)Math.Floor(t);
            float f = t - i, a = Noise.Hash(key, q, i) * (1f / uint.MaxValue), b = Noise.Hash(key, q, i + 1) * (1f / uint.MaxValue);
            return a + (b - a) * f * f * (3f - 2f * f);
        }

        static float Part(ulong h, int k) => (h >> 16 * k & 65535UL) * (1f / 65536f);

        static float FallDeep(in FeatureEdit e) => ((int)e.N & 255) / RoomSteps;

        static void Falls<TCols>(ref FeatureEdit e, TCols columns, in ReliefWorld rw, in RockData rock, int t, int u, int tiles)
            where TCols : struct, IColumnField
        {
            int id = RockFalls.At(rock.FallTiles, u * tiles + t);
            if (id < 0) return;
            var f = rock.Falls.Slice(id * RockFalls.Floats, RockFalls.Floats);
            float deep = Math.Min(f[9], Most), most = 0f, side = (e.Ax - f[0]) * f[5] + (e.Az - f[1]) * f[6];
            Span<float> drop = stackalloc float[4];
            for (int c = 0; c < 4; c++)
            {
                int a = t + (c & 1), b = u + (c >> 1);
                bool own = a > 0 && b > 0 && a < tiles && b < tiles;
                for (int k = 0; k < 4 && own; k++) own = RockFalls.At(rock.FallTiles, (b - (k >> 1)) * tiles + a - (k & 1)) == id;
                if (!own) continue;
                float x = (c & 1) == 0 ? e.Ax : e.Bx, z = c < 2 ? e.Az : e.Bz;
                drop[c] = Math.Max(0f, Math.Min(MostDrop, columns.At(x, z) - columns.At(x - f[6] * deep, z + f[5] * deep)));
                most = Math.Max(most, drop[c]);
            }
            if (most <= 0f) return;
            e.N = Math.Min(255, (int)Math.Ceiling(deep * RoomSteps)) + 256 * Math.Min(255, (int)Math.Round(f[10] * 128f)) + 65536 * (int)Math.Ceiling(most * DropSteps);
            e.R = Pair(drop[0] * 32f, drop[1] * 32f);
            e.Above = Pair(drop[2] * 32f, drop[3] * 32f);
            e.S = Pair((side + f[7]) * 16f, (f[8] - side) * 16f);
            e.P = Pair(f[5] * 2047f, f[6] * 2047f);
            e.JointNear |= (ulong)Noise.Hash((uint)rw.BodySeed, (int)f[0], (int)f[1]) << 32;
            Level(rw, rock, f, 2, (int)f[11], e, out e.D, out e.F);
            e.Step = float.MaxValue;
            if (f[12] >= 0f) Level(rw, rock, f, 2, (int)f[12], e, out e.Step, out e.Coarse);
        }

        static void Level(in ReliefWorld rw, in RockData rock, ReadOnlySpan<float> f, int at, int bed, in FeatureEdit e, out float y, out float slopes)
        {
            float gx = f[at + 1], gz = f[at + 2];
            y = f[at] + (e.Ax - f[0]) * gx + (e.Az - f[1]) * gz;
            if (bed >= 0)
            {
                var beds = rock.Fractures.Slice(rw.BedsAt);
                y = RockFalls.BedAt(rw, beds, rock.Offsets, bed, e.Ax, e.Az);
                gx = (RockFalls.BedAt(rw, beds, rock.Offsets, bed, e.Bx, e.Az) - y) / (e.Bx - e.Ax);
                gz = (RockFalls.BedAt(rw, beds, rock.Offsets, bed, e.Ax, e.Bz) - y) / (e.Bz - e.Az);
            }
            slopes = Pair(gx * 512f, gz * 512f);
        }

        static float Pair(float a, float b) => Half(a) + 4096 * Half(b);

        static int Half(float a) => Math.Max(0, Math.Min(4095, (int)Math.Round(a) + 2048));

        static void Split(float pair, float unit, out float a, out float b)
        {
            int v = (int)pair;
            a = ((v & 4095) - 2048) * unit;
            b = ((v >> 12) - 2048) * unit;
        }

        static float Plane(float at, float slopes, float dx, float dz)
        {
            Split(slopes, 1f / 512f, out float gx, out float gz);
            return at + gx * dx + gz * dz;
        }

        struct Fallen
        {
            public float Low, Rise, Foot, Top;
        }

        static float Seen(float step, float s) => step * FeatureEdit.Smooth(SeenLo * s, SeenHi * s, step);

        static float Panel(uint key, float at, float wide)
        {
            at /= Math.Max(PanelLo, Math.Min(PanelHi, PanelPart * wide));
            int q = (int)Math.Floor(at);
            uint h = Noise.Hash(key, q, 0);
            if (at < q + 0.1f + 0.8f * Unit(h, 0)) h = Noise.Hash(key, --q, 0);
            for (int k = 0; k < 2 && (h & 3u) == 0u; k++) h = Noise.Hash(key, --q, 0);
            return PanelShare + (1f - PanelShare) * Unit(h, 1);
        }

        static int Falling(in FeatureEdit e, float x, float z, float slope, float s, Span<Prism> prisms, int count, Span<Fallen> into)
        {
            int v = (int)e.N, n = 0;
            if (v == 0) return 0;
            float dx = x - e.Ax, dz = z - e.Az, u = dx / (e.Bx - e.Ax), w = dz / (e.Bz - e.Az), rise = (v >> 8 & 255) / (128f * FallDeep(e)), rag = FootRag * Cell(e.T);
            Split(e.R, 1f / 32f, out float a, out float b);
            Split(e.Above, 1f / 32f, out float c, out float d);
            Split(e.S, 1f / 16f, out float left, out float right);
            Split(e.P, 1f / 2047f, out float nx, out float nz);
            float low = ((a + (b - a) * u) * (1f - w) + (c + (d - c) * u) * w) / slope, foot = Plane(e.D, e.F, dx, dz), top = e.Step == float.MaxValue ? e.Step : Plane(e.Step, e.Coarse, dx, dz);
            low = Math.Min(low, FallDeep(e));
            if (low <= 0f) return 0;
            uint key = (uint)(e.JointNear >> 32);
            for (int k = 0; k < count; k++)
            {
                ref var p = ref prisms[k];
                float px = p.X - e.Ax, pz = p.Z - e.Az, side = px * nx + pz * nz;
                if (side <= -left || side >= right) continue;
                into[n++] = new Fallen
                {
                    Low = p.W * Seen(low * Panel(key, side + left, left + right) * (1f - (1f - FallSpare) * Part(p.Key, 1)), s),
                    Rise = rise * (0.7f + 0.6f * Part(p.Key, 0)),
                    Foot = foot + FootFollow * (Plane(e.D, e.F, px, pz) - foot) + rag * (Part(p.Key, 3) - 0.5f),
                    Top = top,
                };
            }
            return n;
        }

        static float Gone(Span<Fallen> falls, int count, float y, float s)
        {
            float gone = 0f, soft = FootSoft + FootStep * s;
            for (int k = 0; k < count; k++)
            {
                ref var f = ref falls[k];
                float up = y - f.Foot;
                if (up <= 0f || y >= f.Top) continue;
                gone += f.Low * Math.Min(1f, f.Rise * (up < soft ? up * up / (2f * soft) : up - 0.5f * soft)) * Math.Min(1f, (f.Top - y) / soft);
            }
            return gone;
        }

        static float Broken(ReadOnlySpan<Prism> prisms, int count, int bed)
        {
            float sum = 0f;
            for (int k = 0; k < count; k++) sum += prisms[k].W * Math.Min(HeldHi, HeldLo + Part(Rng.Mix(prisms[k].Key ^ (ulong)(uint)(bed + 1) * BlockKey), 0));
            return sum;
        }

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

        static float Inland(in FeatureEdit e, float x, float z) => Within(e, (int)(e.BackHi >> BordersAt & 255UL), BorderM, x, z);

        static float Within(in FeatureEdit e, int bits, float reach, float x, float z)
        {
            if (bits == 0) return 1f;
            float near = reach * reach;
            for (int k = 0, bit = 0; k < 9; k++)
            {
                if (k == 4) continue;
                if ((bits >> bit++ & 1) == 0) continue;
                float dx = k % 3 == 0 ? x - e.Ax : k % 3 == 2 ? e.Bx - x : 0f, dz = k / 3 == 0 ? z - e.Az : k / 3 == 2 ? e.Bz - z : 0f;
                near = Math.Min(near, dx * dx + dz * dz);
            }
            return FeatureEdit.Smooth(0f, reach, (float)Math.Sqrt(near));
        }

        internal static float Offset(in ReliefWorld rw, ReadOnlySpan<float> offsets, float x, float z)
        {
            int n = rw.Size;
            int i = Math.Max(0, Math.Min(n - 1, (int)Math.Round(x / rw.CellM))), k = Math.Max(0, Math.Min(n - 1, (int)Math.Round(z / rw.CellM)));
            return offsets.Length == n * n ? offsets[k * n + i] : 0f;
        }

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
            Span<float> d = stackalloc float[1];
            d[0] = 0f;
            Column(e, x, z, lie, y + drop, y, 1f, d);
            return d[0];
        }

        public static void Column(in FeatureEdit e, float x, float z, in Lie lie, float h, float y0, float s, Span<float> into)
        {
            float slope = lie.L;
            if (x < e.Ax || x >= e.Bx || z < e.Az || z >= e.Bz || slope <= Gate(e)) return;
            float lo = h - (Down(e) + 1f) * slope - Drop(e), hi = h + (Up(e) + 1f) * slope;
            float most = Most + Drop(e) / slope;
            bool near = false;
            for (int t = 0; t < into.Length; t++)
            {
                float y = y0 + t * s, drop = h - y, d = drop / slope;
                near |= y >= lo && y <= hi;
                if (drop > Features.SlopeFullM) into[t] += (d - Features.Level(drop, slope)) * (1f - FeatureEdit.Smooth(most, 2f * most, d));
            }
            if (!near) return;
            float inland = Inland(e, x, z), g = FeatureEdit.Smooth(GateLo, GateHi, slope) * inland;
            if (g <= 0f && e.N == 0f) return;
            Span<Prism> prisms = stackalloc Prism[MostPrisms];
            Span<Shelf> shelves = stackalloc Shelf[MostContacts];
            int blocks = Prisms(e, x, z, lie, h, s, prisms), beds = Shelves(e, x, z, slope, shelves);
            for (int c = 0; c < beds; c++)
            {
                float held = Broken(prisms, blocks, shelves[c].Bed);
                shelves[c].Tread *= held;
                shelves[c].Lip = Seen(shelves[c].Lip * held, s);
                shelves[c].Recess = Seen(shelves[c].Recess * held, s);
            }
            Span<Fallen> fallen = stackalloc Fallen[MostPrisms];
            int falls = Falling(e, x, z, slope, s, prisms, blocks, fallen);
            float proud = 0f, rock = beds > 0 ? Rock(e, x, 0f, z) - Lo(e.TiltLo) : 0f;
            for (int k = 0; k < blocks; k++) proud += prisms[k].W * prisms[k].Proud;
            for (int t = 0; t < into.Length; t++)
            {
                float y = y0 + t * s, gone = Gone(fallen, falls, y, s), cut = 0f, add = 0f;
                if (y < lo || y > hi) continue;
                for (int c = 0; c < beds; c++)
                {
                    ref var b = ref shelves[c];
                    float up = y + rock - b.At;
                    if (up >= LipM || up <= -RecessM) continue;
                    if (b.Tread > 0f)
                    {
                        float back = b.Tread - proud - gone, left = up >= 0f ? StandShare * up / slope : -b.Tread * up / Math.Min(1f, 0.3f * b.Down);
                        if (back > left) cut = Math.Max(cut, (back - left) * FeatureEdit.Smooth(SeenLo * s, SeenHi * s, back));
                    }
                    else
                    {
                        float over = FeatureEdit.Smooth(-ContactM, ContactM, up);
                        add += over * b.Lip * Math.Max(0f, Math.Min(1f, 1f - up / b.Up)) - (1f - over) * b.Recess * Math.Max(0f, Math.Min(1f, 1f + up / b.Down));
                    }
                }
                into[t] += g * (add - proud - cut) - gone;
            }
        }

        static float Unit(uint h, int slot) => (h >> 17 - 16 * slot & 0x7FFFu) * (1f / 32768f);
    }
}
