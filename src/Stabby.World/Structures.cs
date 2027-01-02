using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct StructurePiece
    {
        public ulong Key;
        public float X, Y, Z, Sx, Sy, Sz, C, S, L, Q, B, T, F, A, Calm, Base, Unit, Arris, Run;
        public int Lo, Hi, M, G, R;
        public bool Coursed, Cut, Flat, Mossy, Drape, Infill;
    }

    public sealed class StructureLayout
    {
        public readonly List<StructurePiece> Pieces = new List<StructurePiece>();
        public readonly List<ObjectColumn> Columns = new List<ObjectColumn>();
        public readonly List<SolidBox> Boxes = new List<SolidBox>();
        public readonly List<ObjectColumn> Contacts = new List<ObjectColumn>();
        public readonly List<ObjectColumn> Lush = new List<ObjectColumn>();
        public readonly List<StructureLight> Lights = new List<StructureLight>();
        public readonly List<StructureRoom> Rooms = new List<StructureRoom>();
        public readonly List<(int Start, int End, int Kind)> Inside = new List<(int Start, int End, int Kind)>();
        public readonly List<InteriorPortal> Portals = new List<InteriorPortal>();
        public readonly List<bool> Arched = new List<bool>();
        public readonly List<InteriorSlot> Slots = new List<InteriorSlot>();
        public readonly List<StructureLane> Lanes = new List<StructureLane>();
        public readonly List<StructureStair> Stairs = new List<StructureStair>();
        public float DoorX, DoorZ, RoomUnit, RoomCos = 1, RoomSin;
        public float[] Seat, Deck;
        public float Shear, Twist, Fan;
        public bool Dressed;
        public RoofTemplate Roof;
    }

    public struct StructureLane
    {
        public float X0, Z0, X1, Z1, Y;
    }

    public struct StructureRoom
    {
        public float X0, Y0, Z0, X1, Y1, Z1;
        public byte Floor, Openness, Pad0, Pad1;
    }

    public struct InteriorPortal
    {
        public float X, Y, Z;
        public ushort HalfW, HalfH;
        public byte Facing, Kind, RoomA, RoomB;
    }

    public struct InteriorSlot
    {
        public ushort X, Y, Z;
        public sbyte Dx, Dz;
        public byte Role, Room, Flags, Pad;
    }

    public sealed class InteriorTemplate
    {
        public const byte Outside = 255;
        public ulong Key;
        public float Unit, C = 1, S;
        public StructureRoom[] Rooms;
        public InteriorPortal[] Portals;
        public InteriorSlot[] Slots;

        public int Bytes => 20 + 12 + Rooms.Length * System.Runtime.InteropServices.Marshal.SizeOf<StructureRoom>() + Portals.Length * System.Runtime.InteropServices.Marshal.SizeOf<InteriorPortal>() + Slots.Length * System.Runtime.InteropServices.Marshal.SizeOf<InteriorSlot>();
    }

    public struct StructureLight
    {
        public float X, Y, Z;
        public int Shape, Indoor, Drape;
    }

    public static partial class Structures
    {
        public const int Tiers = 3;
        public const float SeatM = 0.5f;
        public const float WallHeight = 0.2f, WallBase = 0.12f, WallBatter = 0.3f, WallColumnStep = 0.05f, Squareness = 0.45f;
        public const float WallSpan = 0.96f, WallOverlap = 0.012f, GateSpan = 0.55f, FootReach = 0.12f;
        public const float SkirtShare = 0.3f, SkirtBand = 0.15f, GroundY = 0.01f, GroundCoverDepth = 0.3f;
        static readonly int[] TierRock = { 1, 0, 0 };
        static readonly float[] Dir =
        {
            1f, 0.9238795f, 0.70710678f, 0.3826834f, 0f, -0.3826834f, -0.70710678f, -0.9238795f,
            -1f, -0.9238795f, -0.70710678f, -0.3826834f, 0f, 0.3826834f, 0.70710678f, 0.9238795f,
        };
        static readonly float[] WallSeat = { -0.45f, 0, -0.225f, 0, 0, 0, 0.225f, 0, 0.45f, 0 };
        static readonly float[] CairnSeat = { 0, 0, 0.4f, 0, -0.4f, 0, 0, 0.4f, 0, -0.4f };
        static readonly float[] HeadSeat = { 0, 0, 0.065f, 0, -0.065f, 0, 0, 0.085f, 0, -0.085f };

        internal static float Cos16(int k) => Dir[k & 15];
        static Rng ToneRng(ulong key) => new Rng(Rng.Mix(key ^ 0x6A09E667BB67AE85UL));
        internal static float Sin16(int k) => Dir[(k + 12) & 15];

        static readonly System.Collections.Concurrent.ConcurrentDictionary<int, float[]> Seats = new System.Collections.Concurrent.ConcurrentDictionary<int, float[]>();

        public static float[] Seat(int shape) => Seats.GetOrAdd(shape, sh => Layout(sh, 0).Seat);

        static readonly System.Collections.Concurrent.ConcurrentDictionary<(int, ulong), (float x, float z)> Doors = new System.Collections.Concurrent.ConcurrentDictionary<(int, ulong), (float x, float z)>();

        public static (float x, float z) Door(int shape, ulong key) => Doors.GetOrAdd((shape, key), k => { var l = Layout(k.Item1, k.Item2); return (l.DoorX, l.DoorZ); });

        static readonly System.Collections.Concurrent.ConcurrentDictionary<ulong, InteriorTemplate> TemplateCache = new System.Collections.Concurrent.ConcurrentDictionary<ulong, InteriorTemplate>();

        public static readonly int[] InteriorShapes = { ObjectPart.Inn, ObjectPart.House, ObjectPart.TownBuilding, ObjectPart.HermitHut, ObjectPart.Hermitage, ObjectPart.RowHouse, ObjectPart.TownLandmark };

        public static bool HasTemplate(int shape) => Array.IndexOf(InteriorShapes, shape) >= 0;

        public static InteriorTemplate Template(int shape, ulong key) => HasTemplate(shape) ? TemplateCache.GetOrAdd(key, k => { var l = Layout(shape, k); return l.Rooms.Count == 0 ? null : Template(l, k); }) : null;

        public static InteriorTemplate[] Templates(ObjectLibrary lib)
        {
            var list = new List<InteriorTemplate>();
            foreach (var d in lib.Objects)
                for (int p = 0; p < d.Parts.Count; p++)
                    if (HasTemplate(d.Parts[p].Shape))
                        for (int v = 0; v < d.Variants; v++)
                        {
                            var t = Template(d.Parts[p].Shape, ObjectMeshes.Key(d.Id, p, v));
                            if (t != null) list.Add(t);
                        }
            return list.ToArray();
        }

        public static InteriorPortal[] OuterDoors(int shape, ulong key) => Array.FindAll(Template(Layout(shape, key), key).Portals, p => p.Kind == PortalDoor && p.RoomB == InteriorTemplate.Outside);

        static readonly System.Collections.Concurrent.ConcurrentDictionary<(int, ulong), (float hx, float hz, float ex, float ez)[]> LeafCache = new System.Collections.Concurrent.ConcurrentDictionary<(int, ulong), (float hx, float hz, float ex, float ez)[]>();

        public static (float hx, float hz, float ex, float ez)[] OpenLeaves(int shape, ulong key) => LeafCache.GetOrAdd((shape, key), k =>
        {
            var l = Layout(k.Item1, k.Item2);
            var leaves = new List<(float hx, float hz, float ex, float ez)>();
            foreach (var (start, end, kind) in l.Inside)
            {
                if (kind != InsideDoor) continue;
                var a = l.Pieces[start];
                float far = 0;
                for (int i = start; i < end; i++) far = Math.Max(far, a.C * (l.Pieces[i].X - a.X) + a.S * (l.Pieces[i].Z - a.Z));
                far += 0.5f * a.Sx;
                leaves.Add((a.X - 0.5f * a.Sx * a.C, a.Z - 0.5f * a.Sx * a.S, a.X + far * a.C, a.Z + far * a.S));
            }
            return leaves.ToArray();
        });

        public static float[] Stand(StructureLayout l)
        {
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue, wall = 2f * WallInner * l.RoomUnit;
            void Add(float x, float z, float r)
            {
                x0 = Math.Min(x0, x - r); x1 = Math.Max(x1, x + r);
                z0 = Math.Min(z0, z - r); z1 = Math.Max(z1, z + r);
            }
            foreach (var m in l.Rooms)
                for (int k = 0; k < 4; k++)
                {
                    float rx = (k & 1) == 0 ? m.X0 - wall : m.X1 + wall, rz = k < 2 ? m.Z0 - wall : m.Z1 + wall;
                    Add(l.RoomCos * rx - l.RoomSin * rz, l.RoomSin * rx + l.RoomCos * rz, 0f);
                }
            foreach (var c in l.Columns)
                if (c.Bottom <= StandM / HouseSizeM) Add(c.X, c.Z, c.R);
            return x0 < x1 ? new[] { x0, x1, z0, z1 } : null;
        }

        const float StandM = 0.15f;

        public static InteriorTemplate Template(StructureLayout l, ulong key)
        {
            var t = new InteriorTemplate { Key = key, Unit = l.RoomUnit, C = l.RoomCos, S = l.RoomSin, Rooms = l.Rooms.ToArray(), Portals = l.Portals.ToArray(), Slots = l.Slots.ToArray() };
            var open = new float[t.Rooms.Length];
            for (int i = 0; i < t.Portals.Length; i++)
            {
                ref var p = ref t.Portals[i];
                if (p.Kind == PortalStair) continue;
                ToRoom(t.C, t.S, p.X, p.Z, out float px, out float pz);
                ToRoom(t.C, t.S, Cos16(p.Facing), Sin16(p.Facing), out float fx, out float fz);
                int best = -1, inner = -1;
                float near = float.MaxValue, reach = (WallInner + WorldChecks.RoomEdge) * t.Unit;
                for (int pass = 0; pass < 2 && best < 0; pass++)
                    for (int r = 0; r < t.Rooms.Length; r++)
                    {
                        ref var m = ref t.Rooms[r];
                        if (p.Y < m.Y0 || p.Y > m.Y1) continue;
                        float dx = Math.Max(0, Math.Max(m.X0 - px, px - m.X1)), dz = Math.Max(0, Math.Max(m.Z0 - pz, pz - m.Z1)), d = dx * dx + dz * dz;
                        bool front = (px - 0.5f * (m.X0 + m.X1)) * fx + (pz - 0.5f * (m.Z0 + m.Z1)) * fz > 0;
                        if (pass == 0 && !front) { if (d <= reach * reach) inner = r; continue; }
                        if (d < near) { near = d; best = r; }
                    }
                if (best < 0) continue;
                p.RoomA = (byte)best;
                float area = 4 * NoiseTextures.FromHalf(p.HalfW) * NoiseTextures.FromHalf(p.HalfH);
                open[best] += area;
                if (inner < 0 || inner == best) continue;
                p.RoomB = (byte)inner;
                open[inner] += area;
            }
            for (int r = 0; r < t.Rooms.Length; r++)
            {
                ref var m = ref t.Rooms[r];
                float wall = 2 * (m.X1 - m.X0 + m.Z1 - m.Z0) * (m.Y1 - m.Y0);
                m.Openness = (byte)Math.Min(255, (int)Math.Round(255 * open[r] / Math.Max(wall, 1e-9f)));
            }
            for (int i = 0; i < t.Slots.Length; i++)
            {
                ref var s = ref t.Slots[i];
                for (int r = 0; r < t.Rooms.Length; r++)
                    if (InRoom(t, r, s)) { s.Room = (byte)r; break; }
            }
            return t;
        }

        public static void ToRoom(float c, float s, float x, float z, out float lx, out float lz)
        {
            lx = c * x + s * z;
            lz = c * z - s * x;
        }

        public static bool InRoom(InteriorTemplate t, int r, in InteriorSlot s)
        {
            ToRoom(t.C, t.S, NoiseTextures.FromHalf(s.X), NoiseTextures.FromHalf(s.Z), out float x, out float z);
            return InRoom(t.Rooms[r], x, NoiseTextures.FromHalf(s.Y), z);
        }

        public static bool InPlan(InteriorTemplate t, int r, float x, float z)
        {
            ToRoom(t.C, t.S, x, z, out float a, out float b);
            var m = t.Rooms[r];
            return a > m.X0 && a < m.X1 && b > m.Z0 && b < m.Z1;
        }

        public static bool InRoom(in StructureRoom m, float x, float y, float z)
        {
            float e = 1e-3f * Math.Max(m.X1 - m.X0, m.Z1 - m.Z0);
            return x >= m.X0 - e && x <= m.X1 + e && y >= m.Y0 - e && y <= m.Y1 + e && z >= m.Z0 - e && z <= m.Z1 + e;
        }

        public static float Skirt(in StructurePiece p) => p.Y - p.Base <= GroundY ? SkirtShare * Math.Min(p.Sy, 0.5f * (Math.Max(p.Sx, p.Run) + p.Sz)) : 0;

        public static StructureLayout Layout(int shape, ulong key, int trim = 0)
        {
            var l = new StructureLayout { Seat = KitSeats, Dressed = ObjectPart.IsDungeon(shape) || shape is ObjectPart.TownGate or ObjectPart.TownLandmark or ObjectPart.Ruin or ObjectPart.SunkenTemple or ObjectPart.Bridge or ObjectPart.Quay or ObjectPart.Monument };
            if (shape == ObjectPart.Wall) { Wall(key, l); l.Seat = WallSeat; }
            else if (shape == ObjectPart.TownWall) { TownWall(key, l); l.Seat = WallSeat; }
            else if (shape == ObjectPart.Cairn) { Cairn(key, l); l.Seat = CairnSeat; }
            else if (shape == ObjectPart.WallHead) { WallHead(key, l); l.Seat = HeadSeat; }
            else if (shape == ObjectPart.PadWork) PadWork(key, l);
            else if (shape == ObjectPart.RoadStair) RoadStair(key, l);
            else if (shape == ObjectPart.GradeStep) GradeStep(key, l);
            else if (shape == ObjectPart.Walkway) Walkway(key, l);
            else if (ObjectPart.IsDungeon(shape)) Dungeon(shape, key, l, trim > 0 ? trim : Iron);
            else if (ObjectPart.IsMine(shape)) Mine(shape, key, l);
            else Built(shape, key, l);
            LitPanes(l);
            GroundContacts(shape, l);
            return l;
        }

        static void LitPanes(StructureLayout l)
        {
            foreach (var a in l.Lights)
                if (a.Indoor != 0)
                    foreach (var r in l.Rooms)
                        if (a.Y >= r.Y0 && a.Y <= r.Y1)
                            for (int k = 0; k < l.Pieces.Count; k++)
                            {
                                var p = l.Pieces[k];
                                float mid = p.Y + 0.5f * p.Sy;
                                if (p.M != Glass || p.Mossy || mid < r.Y0 || mid > r.Y1) continue;
                                p.Mossy = true;
                                l.Pieces[k] = p;
                            }
        }

        public const int GroundStampMax = 8;

        public static bool Grounded(in StructurePiece p) => p.Lo == 0 && p.Y - p.Base <= GroundY && p.Y + p.Sy > 0;

        public static void GroundPoints(int shape, StructureLayout l, List<ObjectColumn> list)
        {
            if (ObjectPart.IsDungeon(shape) || ObjectPart.IsMine(shape) || shape == ObjectPart.WallTorch || shape == ObjectPart.HangingLantern || shape == ObjectPart.HandTorch || shape == ObjectPart.BeaconFire) return;
            foreach (var p in l.Pieces)
            {
                if (!Grounded(p)) continue;
                bool alongX = p.Sx >= p.Sz;
                float lng = alongX ? p.Sx : p.Sz, ux = alongX ? p.C : -p.S, uz = alongX ? p.S : p.C;
                float r = Math.Max(0.5f * Math.Min(p.Sx, p.Sz), lng / (2 * GroundStampMax));
                int n = Math.Max(1, Math.Min(GroundStampMax, (int)Math.Ceiling(lng / (2 * r) - 1e-3f)));
                for (int k = 0; k < n; k++)
                {
                    float t = ((k + 0.5f) / n - 0.5f) * lng;
                    list.Add(new ObjectColumn { X = p.X + ux * t, Z = p.Z + uz * t, R = r, Bottom = p.Y - p.Base, Top = p.Y - p.Base });
                }
            }
        }

        static void GroundContacts(int shape, StructureLayout l)
        {
            var points = new List<ObjectColumn>();
            GroundPoints(shape, l, points);
            int keep = l.Contacts.Count;
            foreach (var g in points)
                if (!GroundCovered(l.Columns, l.Columns.Count, g) && !GroundCovered(l.Contacts, keep, g)) l.Contacts.Add(g);
        }

        static bool GroundCovered(List<ObjectColumn> cols, int count, ObjectColumn g)
        {
            for (int i = 0; i < count; i++)
            {
                var c = cols[i];
                float dx = c.X - g.X, dz = c.Z - g.Z, reach = c.R - 0.5f * g.R;
                if (c.Bottom <= GroundY && g.Bottom - c.Bottom <= GroundCoverDepth && reach > 0 && dx * dx + dz * dz <= reach * reach) return true;
            }
            return false;
        }

        [ThreadStatic] static List<float> buildP, buildTones, blockPos;
        [ThreadStatic] static List<int> buildI, blockInd;
        [ThreadStatic] static List<float[]> blockPolys;
        [ThreadStatic] static List<StructurePiece> buildUsed;
        [ThreadStatic] static List<int> buildStarts;

        public static ObjectMesh Build(int shape, ulong key, int lod, int trim = 0, int lining = 0, bool shade = true, ObjectMesh[] parts = null, float least = 0)
        {
            int tier = Math.Max(0, Math.Min(Tiers - 1, lod));
            if (lining == LiningRoom && (tier > 0 || Template(shape, key) == null)) return new ObjectMesh { Positions = Array.Empty<float>(), Normals = Array.Empty<float>(), Indices = Array.Empty<int>(), Tones = Array.Empty<float>() };
            var b = new ObjectMeshes.Builder { P = buildP ??= new List<float>(), I = buildI ??= new List<int>() };
            var tones = buildTones ??= new List<float>();
            var used = buildUsed ??= new List<StructurePiece>();
            var starts = buildStarts ??= new List<int>();
            b.P.Clear(); b.I.Clear(); tones.Clear(); used.Clear(); starts.Clear();
            var layout = Layout(shape, key, trim);
            var all = layout.Pieces;
            var frame = lining > 0 && tier == 0 ? Template(shape, key) : null;
            var walls = frame != null ? LiningWalls(layout, frame) : null;
            int bare = all.Count, trims = bare, casings = bare;
            var jointed = all.ToArray();
            Dictionary<int, int> hidden = null;
            if (lining == LiningRoom)
                Line(layout, key, walls, out trims, out casings, out hidden);
            bool walled = layout.Roof.Valid || layout.Rooms.Count > 0 || ObjectPart.IsWalled(shape);
            var fits = tier == 1 && least > 0 ? Fit(all, tier, least, shape) : null;
            var lit = fits != null ? new List<float>() : null;
            Span<int> faces = stackalloc int[6];
            for (int at = 0; at < all.Count; at++)
            {
                var p = all[at];
                if (tier < p.Lo || tier > p.Hi) continue;
                used.Add(p);
                starts.Add(b.P.Count / 3);
                var fit = fits != null ? fits[at] : new PieceFit { Faces = EveryFace };
                if (fit.Gone) continue;
                bool shell = walled;
                foreach (var (start, end, _) in layout.Inside) shell &= at < start || at >= end;
                var tr = ToneRng(p.Key);
                float tv = tr.Range(-1f, 1f) * (1 - p.Calm), th = tr.Range(-1f, 1f) * (1 - p.Calm), tl = tr.NextFloat();
                int before = b.P.Count / 3;
                bool cut = CutStone(p, shape);
                float[] u, lift = null, rim = null;
                int[] idx;
                if (fit.Rod)
                    u = RodMesh(p, out idx, out lift);
                else if (fit.Disc)
                    u = DiscMesh(p, fit.Faces, fit.Stride, out idx, out lift);
                else if (fit.Box)
                {
                    u = PlainBox(p, jointed, tier, out rim);
                    idx = UnitBoxIdx;
                }
                else if (p.R > 0)
                    u = RoundMesh(p.Key, p.R, fit.Coarse ? Tiers - 1 : tier, out idx, out lift, fit.Stride);
                else if (!cut && ((p.M > 0 && p.M != Soil) || p.Coursed))
                {
                    u = (at < bare ? Arrised(p, jointed, tier, out idx, least) : NoArris(out idx)) ?? UnitBox;
                    if (u == UnitBox) idx = UnitBoxIdx;
                }
                else if (cut && p.M == 0 && p.Q >= Sawn)
                {
                    u = UnitBox;
                    idx = UnitBoxIdx;
                }
                else if (cut)
                {
                    u = Block(p.Key, p.Q < StoneSquare, (shape == ObjectPart.Wall || shape == ObjectPart.TownWall) && tier > 0, out idx, tier > 0 ? 0 : Math.Max(0, Math.Min(1, (Unworn - p.Q) / WornSpan)), 0.5f * p.Sx, 0.5f * p.Sy, 0.5f * p.Sz, p.Arris > 0 ? p.Arris * p.Unit : float.MaxValue);
                }
                else
                {
                    var m = ObjectMeshes.Rock(p.Key, TierRock[tier]);
                    idx = m.Indices;
                    u = Bounds(m.Positions);
                    for (int v = 0; v < u.Length; v += 3)
                    {
                        float inf = Math.Max(Math.Abs(u[v]), Math.Max(Math.Abs(u[v + 1]), Math.Abs(u[v + 2])));
                        if (inf < 1e-4f) continue;
                        float k = 1 + p.Q * ((float)Math.Sqrt(u[v] * u[v] + u[v + 1] * u[v + 1] + u[v + 2] * u[v + 2]) / inf - 1);
                        u[v] *= k; u[v + 1] *= k; u[v + 2] *= k;
                    }
                }
                if ((p.M == 0 || cut) && !fit.Rod && !fit.Disc) u = Bounds(u);
                var w = Laid(p, u);
                int kept = 0;
                if (fit.Box)
                    for (int f = 0; f < 6; f++)
                    {
                        if ((fit.Faces >> f & 1) == 0) continue;
                        int first = b.P.Count / 3;
                        for (int v = 12 * f; v < 12 * f + 12; v += 3) b.Add(w[v], w[v + 1], w[v + 2]);
                        for (int i = 6 * f; i < 6 * f + 6; i++) b.I.Add(first + idx[i] - 4 * f);
                        faces[kept++] = f;
                    }
                else if (cut && !fit.Rod)
                    foreach (int i in idx) b.I.Add(b.Add(w[i * 3], w[i * 3 + 1], w[i * 3 + 2]));
                else
                {
                    int first = b.P.Count / 3;
                    for (int v = 0; v < w.Length; v += 3) b.Add(w[v], w[v + 1], w[v + 2]);
                    foreach (int i in idx) b.I.Add(first + i);
                }
                if (lit != null)
                {
                    if (rim != null) rim = Laid(p, rim);
                    for (int v = before; v < b.P.Count / 3; v++)
                        for (int k = 0; k < 3; k++) lit.Add(rim != null ? rim[3 * (4 * faces[(v - before) >> 2] + ((v - before) & 3)) + k] : b.P[3 * v + k]);
                }
                if (p.M > 0) Grain(p, out tv, out th);
                int side = shell ? -1 : 1, boards = !cut && lift == null && Boarded(p) ? 12 : 0;
                for (int v = before; v < b.P.Count / 3; v++) { int from = fit.Box ? 4 * faces[(v - before) >> 2] + ((v - before) & 3) : v - before; tones.Add(1); tones.Add(tv); tones.Add(th); tones.Add(side * ((p.Drape ? 64 : 0) + (p.Mossy ? 32 : 0) + (p.Flat ? 16 : 0) + boards + (lift != null ? tl + lift[from] : !cut && (p.M == Thatch || p.M == Turf || p.M == Plank) ? tl + 0.5f * (Math.Max(-1, Math.Min(1, u[from * 3 + 1])) + 1) : p.Coursed && (from >> 2 | 1) != 3 ? tl + (p.M == Stone && !layout.Dressed && !p.Cut ? 6 : 2) : p.Calm > 0 ? 1 + 0.5f * tl : tl))); }
            }
            starts.Add(b.P.Count / 3);
            var mesh = b.Finish();
            mesh.Tones = tones.ToArray();
            Straighten(mesh, used, starts);
            if (shade) Occlude(mesh, used, starts, lit?.ToArray() ?? mesh.Positions);
            if (layout.Shear != 0 || layout.Twist != 0) Shear(mesh, layout.Shear, layout.Twist, layout.Fan);
            if (parts != null)
            {
                int whole = 0;
                for (int at = 0; at < bare; at++) if (all[at].Lo == 0) whole++;
                int end = Array.FindIndex(mesh.Indices, i => i >= starts[whole]);
                var body = parts[0] = end < 0 ? mesh : new ObjectMesh { Positions = mesh.Positions, Normals = mesh.Normals, Tones = mesh.Tones, Indices = mesh.Indices.AsSpan(0, end).ToArray() };
                if (frame != null) parts[1] = Split(body, layout, frame, walls, starts, bare, trims, casings, hidden, false);
            }
            return frame == null ? mesh : Split(mesh, layout, frame, walls, starts, bare, trims, casings, hidden, lining == LiningRoom);
        }

        static float[] Laid(in StructurePiece p, float[] u)
        {
            var w = new float[u.Length];
            float skirt = Skirt(p), band = SkirtBand * p.Sy, y0 = float.MaxValue;
            for (int v = 1; v < u.Length; v += 3) y0 = Math.Min(y0, 0.5f * (u[v] + 1) * p.Sy);
            for (int v = 0; v < u.Length; v += 3)
            {
                float y = 0.5f * (u[v + 1] + 1) * p.Sy, dy = y - 0.5f * p.Sy, x = 0.5f * u[v] * p.Sx + p.L * dy, z = 0.5f * u[v + 2] * (p.Sz - 2 * p.T * dy + 0.5f * p.F * u[v] * p.Sx) + p.B * dy;
                w[v] = p.X + p.C * x - p.S * z; w[v + 1] = p.Y + y - (y - y0 < band ? skirt * (1 - (y - y0) / band) : 0); w[v + 2] = p.Z + p.S * x + p.C * z;
            }
            return w;
        }

        static bool Inside(in StructurePiece p, float px, float py, float pz)
        {
            float y = py - p.Y;
            if (y <= 0 || y >= p.Sy) return false;
            float dx = px - p.X, dz = pz - p.Z, dy = y - 0.5f * p.Sy;
            float x = p.C * dx + p.S * dz - p.L * dy, z = p.C * dz - p.S * dx - p.B * dy;
            return Math.Abs(x) < 0.5f * p.Sx && Math.Abs(z) < 0.5f * (p.Sz - 2 * p.T * dy + p.F * x);
        }

        static void Occlude(ObjectMesh mesh, List<StructurePiece> pieces, List<int> starts, float[] pos)
        {
            int n = pieces.Count;
            if (n == 0) return;
            var lo = new float[n * 3];
            var hi = new float[n * 3];
            var sp = new float[n];
            float cell = 0, grain = 0;
            for (int k = 0; k < n; k++)
            {
                var p = pieces[k];
                sp[k] = p.A > 0 ? p.A : Math.Min(p.Sx, Math.Min(p.Sy, p.Sz));
                float g = 0.9f * sp[k], r = 0.5f * (Math.Abs(p.C) + Math.Abs(p.S)) * Math.Max(p.Sx, p.Sz) + 0.5f * p.Sy * (Math.Abs(p.L) + Math.Abs(p.B)) + g;
                lo[3 * k] = p.X - r; hi[3 * k] = p.X + r;
                lo[3 * k + 1] = p.Y - g; hi[3 * k + 1] = p.Y + p.Sy + g;
                lo[3 * k + 2] = p.Z - r; hi[3 * k + 2] = p.Z + r;
                cell += Math.Max(p.Sx, Math.Max(p.Sy, p.Sz));
                grain += sp[k];
            }
            cell = Math.Max(2 * cell / n, 1e-3f);
            grain = 1.5f * n / Math.Max(grain, 1e-3f);
            var grid = new Dictionary<long, List<int>>();
            for (int k = 0; k < n; k++)
                for (int gx = (int)Math.Floor(lo[3 * k] / cell); gx <= (int)Math.Floor(hi[3 * k] / cell); gx++)
                    for (int gz = (int)Math.Floor(lo[3 * k + 2] / cell); gz <= (int)Math.Floor(hi[3 * k + 2] / cell); gz++)
                    {
                        long c = ((long)gx << 32) ^ (uint)gz;
                        if (!grid.TryGetValue(c, out var list)) grid[c] = list = new List<int>();
                        list.Add(k);
                    }
            var nor = mesh.Normals;
            var ps = pieces.ToArray();
            var cand = new List<int>();
            uint seed = (uint)Rng.Mix(ps[0].Key ^ 0x5851F42D4C957F2DUL);
            for (int k = 0; k < n; k++)
            {
                ref readonly var pk = ref ps[k];
                float span = sp[k];
                int v0 = starts[k], v1 = starts[k + 1];
                if (v0 == v1) continue;
                float bx0 = float.MaxValue, by0 = float.MaxValue, bz0 = float.MaxValue, bx1 = float.MinValue, by1 = float.MinValue, bz1 = float.MinValue;
                for (int v = v0; v < v1; v++)
                {
                    bx0 = Math.Min(bx0, pos[3 * v]); bx1 = Math.Max(bx1, pos[3 * v]);
                    by0 = Math.Min(by0, pos[3 * v + 1]); by1 = Math.Max(by1, pos[3 * v + 1]);
                    bz0 = Math.Min(bz0, pos[3 * v + 2]); bz1 = Math.Max(bz1, pos[3 * v + 2]);
                }
                cand.Clear();
                for (int gx = (int)Math.Floor(bx0 / cell); gx <= (int)Math.Floor(bx1 / cell); gx++)
                    for (int gz = (int)Math.Floor(bz0 / cell); gz <= (int)Math.Floor(bz1 / cell); gz++)
                        if (grid.TryGetValue(((long)gx << 32) ^ (uint)gz, out var list))
                            foreach (int j in list)
                                if (j != k && bx1 > lo[3 * j] && bx0 < hi[3 * j] && by1 > lo[3 * j + 1] && by0 < hi[3 * j + 1] && bz1 > lo[3 * j + 2] && bz0 < hi[3 * j + 2] && !cand.Contains(j))
                                    cand.Add(j);
                bool tube = pk.R == RoundTube;
                for (int v = v0; v < v1; v++)
                {
                    float px = pos[3 * v], py = pos[3 * v + 1], pz = pos[3 * v + 2];
                    float nx = nor[3 * v], ny = nor[3 * v + 1], nz = nor[3 * v + 2];
                    float open = 1, jig = 1 + OccWobble * Noise.Gradient(seed, grain * (px + 0.6f * pz), grain * (py + 0.4f * pz));
                    for (int ci = 0; ci < cand.Count; ci++)
                    {
                        int j = cand[ci];
                        if (px <= lo[3 * j] || px >= hi[3 * j] || py <= lo[3 * j + 1] || py >= hi[3 * j + 1] || pz <= lo[3 * j + 2] || pz >= hi[3 * j + 2] || Inside(in ps[j], px + 0.01f * nx, py + 0.01f * ny, pz + 0.01f * nz)) continue;
                        open *= 1 - Shade(in ps[j], px, py, pz, nx, ny, nz, sp[j] * jig, OccReach * sp[j]);
                    }
                    if (tube) open *= 1 - Hollow(in pk, span, px, py, pz, nx, ny, nz);
                    open *= 1 - 0.35f * Math.Max(0, -ny);
                    mesh.Tones[4 * v] = 2 * pk.M + 0.5f + 0.5f * Math.Max(0, Math.Min(1, open));
                }
            }
        }

        const float OccReach = 1f, OccWobble = 0.2f, OccLift = 0.3f;

        static float Shade(in StructurePiece p, float px, float py, float pz, float nx, float ny, float nz, float span, float r)
        {
            float y = py - p.Y - 0.5f * p.Sy, dx = px - p.X, dz = pz - p.Z;
            float lx = p.C * dx + p.S * dz - p.L * y, lz = p.C * dz - p.S * dx - p.B * y;
            float hx = 0.5f * p.Sx, hy = 0.5f * p.Sy, hz = Math.Max(0, 0.5f * (p.Sz - 2 * p.T * y + p.F * lx));
            float ex = Math.Abs(lx) - hx, ey = Math.Abs(y) - hy, ez = Math.Abs(lz) - hz;
            float ox = Math.Max(ex, 0), oy = Math.Max(ey, 0), oz = Math.Max(ez, 0);
            float d = ox + oy + oz > 0 ? (float)Math.Sqrt(ox * ox + oy * oy + oz * oz) : Math.Max(ex, Math.Max(ey, ez));
            float c, ca, cb;
            if (ey >= ex && ey >= ez) { c = y > 0 ? -ny : ny; ca = Cover(lx, hx, r); cb = Cover(lz, hz, r); }
            else if (ex >= ez) { float s = lx > 0 ? -1 : 1; c = s * (p.C * nx + p.S * nz); ca = Cover(y, hy, r); cb = Cover(lz, hz, r); }
            else { float s = lz > 0 ? -1 : 1; c = s * (p.C * nz - p.S * nx); ca = Cover(y, hy, r); cb = Cover(lx, hx, r); }
            float ax = p.C * nx + p.S * nz, az = p.C * nz - p.S * nx, ay = ny + p.L * ax + p.B * az;
            float lift = Math.Abs(ax) * hx - ax * lx - ay * y - az * lz + Math.Max(ay * hy + Math.Abs(az) * Math.Max(0, 0.5f * p.Sz - p.T * hy), -ay * hy + Math.Abs(az) * (0.5f * p.Sz + p.T * hy));
            return Occ(d / span, c) * ca * cb * Math.Max(0, Math.Min(1, lift / (OccLift * span)));
        }

        static float Cover(float q, float h, float r) => Math.Max(0, Math.Min(q + r, h) - Math.Max(q - r, -h)) / (2 * r);

        const int OccT = 28, OccC = 17;
        const float OccT0 = -0.3f, OccTStep = 0.05f;

        static float[] OccBake()
        {
            var t = new float[OccT * OccC];
            float total = 0;
            for (int ri = 0; ri < OccRadii.Length; ri++) total += (OccDirs.Length / 3) * (1 - 0.4f * ri);
            for (int ci = 0; ci < OccC; ci++)
            {
                float c = -1 + 2f * ci / (OccC - 1), sn = (float)Math.Sqrt(Math.Max(0, 1 - c * c));
                for (int ti = 0; ti < OccT; ti++)
                {
                    float d = OccT0 + OccTStep * ti, hit = 0;
                    for (int k = 0; k < 16; k++)
                    {
                        float mt = sn * Cos16(k), ms = sn * Sin16(k);
                        for (int e = 0; e < OccDirs.Length; e += 3)
                        {
                            float dot = OccDirs[e] * c + OccDirs[e + 1] * mt + OccDirs[e + 2] * ms;
                            for (int ri = 0; ri < OccRadii.Length; ri++)
                                if (dot * OccRadii[ri] > d) hit += 1 - 0.4f * ri;
                        }
                    }
                    t[ti * OccC + ci] = hit / (16 * total);
                }
            }
            return t;
        }

        static float Occ(float d, float c)
        {
            float ft = Math.Max(0, Math.Min(OccT - 1.001f, (d - OccT0) / OccTStep)), fc = Math.Max(0, Math.Min(OccC - 1.001f, (c + 1) * 0.5f * (OccC - 1)));
            int ti = (int)ft, ci = (int)fc;
            ft -= ti; fc -= ci;
            int o = ti * OccC + ci;
            float a = OccTable[o] + (OccTable[o + 1] - OccTable[o]) * fc, b = OccTable[o + OccC] + (OccTable[o + OccC + 1] - OccTable[o + OccC]) * fc;
            return a + (b - a) * ft;
        }

        static float Hollow(in StructurePiece pk, float span, float px, float py, float pz, float nx, float ny, float nz)
        {
            float tx, ty, tz;
            if (Math.Abs(ny) < 0.9f) { tx = nz; ty = 0; tz = -nx; }
            else { tx = 0; ty = -nz; tz = ny; }
            float tl = Math.Max((float)Math.Sqrt(tx * tx + ty * ty + tz * tz), 1e-6f);
            tx /= tl; ty /= tl; tz /= tl;
            float sx = ny * tz - nz * ty, sy = nz * tx - nx * tz, sz = nx * ty - ny * tx, hit = 0, total = 0;
            for (int d = 0; d < OccDirs.Length; d += 3)
            {
                float a = OccDirs[d], bt = OccDirs[d + 1], bs = OccDirs[d + 2];
                float dx = a * nx + bt * tx + bs * sx, dy = a * ny + bt * ty + bs * sy, dz = a * nz + bt * tz + bs * sz;
                for (int ri = 0; ri < OccRadii.Length; ri++)
                {
                    float r = OccRadii[ri] * span, w = 1 - 0.4f * ri;
                    total += w;
                    if (InHollow(in pk, px + dx * r, py + dy * r, pz + dz * r)) hit += w;
                }
            }
            return hit / total;
        }

        static readonly float[] OccDirs =
        {
            1, 0, 0, 0.7f, 0.7f, 0, 0.7f, -0.7f, 0, 0.7f, 0, 0.7f, 0.7f, 0, -0.7f,
            0.2f, 1, 0, 0.2f, -1, 0, 0.2f, 0, 1, 0.2f, 0, -1,
        };
        static readonly float[] OccRadii = { 0.3f, 0.75f };
        static readonly float[] OccTable = OccBake();

        static float[] Block(ulong key, bool slab, bool plain, out int[] idx, float wear = 0, float hx = 1, float hy = 1, float hz = 1, float most = float.MaxValue)
        {
            var rng = new Rng(Rng.Mix(key ^ 0x2C1B3C6D4E5F6071UL));
            var polys = blockPolys ??= new List<float[]>();
            polys.Clear();
            for (int f = 0; f < 6; f++)
            {
                int ax = f >> 1, ua = (ax + 1) % 3, va = (ax + 2) % 3;
                float sg = (f & 1) == 0 ? 1 : -1;
                var q = new float[12];
                float[] cu = { -1, 1, 1, -1 }, cv = { -1, -1, 1, 1 };
                for (int k = 0; k < 4; k++)
                {
                    int c = sg > 0 ? k : 3 - k;
                    q[k * 3 + ax] = sg; q[k * 3 + ua] = cu[c]; q[k * 3 + va] = cv[c];
                }
                polys.Add(q);
            }
            for (int f = 0; f < 6; f++)
            {
                if (slab && f == 2) continue;
                var n = new float[3];
                int ax = f >> 1;
                float tilt = slab ? 0.05f : ax == 2 ? FaceTilt : 0.12f, lean = 0.25f * most / (ax == 0 ? hx : ax == 1 ? hy : hz);
                for (int k = 0; k < 3; k++) n[k] = k == ax ? ((f & 1) == 0 ? 1 : -1) : k == 2 && !slab ? rng.Range(-FaceTilt, FaceTilt) * Math.Min(1, lean / FaceTilt) : rng.Range(-tilt, tilt) * Math.Min(1, lean / tilt);
                float len = (float)Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
                n[0] /= len; n[1] /= len; n[2] /= len;
                Clip(polys, n[0], n[1], n[2], Math.Abs(n[ax]) - Math.Abs(n[(ax + 1) % 3]) - Math.Abs(n[(ax + 2) % 3]));
            }
            int cuts = plain ? 0 : slab ? rng.Range(0, 2) : rng.Range(1, 4);
            for (int k = 0; k < cuts; k++)
            {
                float nx = rng.Range(-1f, 1f), ny = rng.Range(-0.6f, slab ? 1f : 0.6f), nz = slab ? rng.Range(-1f, 1f) : rng.Range(-0.15f, 0.15f);
                float len = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (len < 1e-3f) continue;
                nx /= len; ny /= len; nz /= len;
                float far = Math.Abs(nx) + Math.Abs(ny) + Math.Abs(nz), keep = far * rng.Range(slab ? 0.92f : 0.84f, 0.97f);
                Clip(polys, nx, ny, nz, Math.Max(keep, far - most * Math.Min(Math.Abs(nx) / hx, Math.Abs(ny) / hy)));
            }
            if (wear > 0 && !plain) Wear(polys, key, wear, hx, hy, hz, most);
            var pos = blockPos ??= new List<float>();
            var ind = blockInd ??= new List<int>();
            pos.Clear(); ind.Clear();
            foreach (var poly in polys)
            {
                int first = pos.Count / 3, count = poly.Length / 3;
                pos.AddRange(poly);
                for (int k = 1; k + 1 < count; k++) { ind.Add(first); ind.Add(first + k); ind.Add(first + k + 1); }
            }
            idx = ind.ToArray();
            return pos.ToArray();
        }

        static void Wear(List<float[]> polys, ulong key, float wear, float hx, float hy, float hz, float most)
        {
            var rng = new Rng(Rng.Mix(key ^ 0x5BE0CD19137E2179UL));
            float[] h = { hx, hy, hz };
            float[] n = new float[3];
            float least = Math.Min(hx, Math.Min(hy, hz));
            for (int e = 0; e < 12; e++)
            {
                int c = e >> 2, a = (c + 1) % 3, b = (c + 2) % 3;
                float sa = (e & 1) == 0 ? 1 : -1, sb = (e & 2) == 0 ? 1 : -1;
                float r = Math.Min(MaxRound, wear * Math.Min(h[a], h[b]) * rng.Range(0.14f, 0.42f));
                if (sb > 0 && c != 1) r *= rng.Range(1f, 1.6f);
                for (int t = 0; t < 2; t++)
                {
                    float ca = t == 0 ? RoundCos : RoundSin, cb = t == 0 ? RoundSin : RoundCos;
                    ca *= rng.Range(0.85f, 1.15f); cb *= rng.Range(0.85f, 1.15f);
                    float rr = r * rng.Range(0.7f, 1.25f);
                    n[a] = sa * ca; n[b] = sb * cb; n[c] = rng.Range(-RoundSkew, RoundSkew) * Math.Min(1, 0.25f * most / (RoundSkew * h[c]));
                    Cut(polys, n, h, ca * (h[a] - rr) + cb * (h[b] - rr) + rr * (float)Math.Sqrt(ca * ca + cb * cb));
                }
            }
            int chips = (int)(wear * 4 + rng.NextFloat());
            for (int k = 0; k < chips; k++)
            {
                float lift = 0;
                for (int i = 0; i < 3; i++)
                {
                    float w = rng.Range(0.4f, 1.6f);
                    n[i] = (rng.NextFloat() < 0.5f ? 1 : -1) * w;
                    lift += w * h[i];
                }
                float len = (float)Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
                Cut(polys, n, h, lift - len * wear * least * rng.Range(0.35f, 0.8f));
            }
        }

        static void Cut(List<float[]> polys, float[] n, float[] h, float d)
        {
            float ux = n[0] * h[0], uy = n[1] * h[1], uz = n[2] * h[2];
            float len = (float)Math.Sqrt(ux * ux + uy * uy + uz * uz);
            if (len < 1e-6f) return;
            Clip(polys, ux / len, uy / len, uz / len, d / len);
        }

        [ThreadStatic] static List<float> clipCap, clipOut, clipPts;
        [ThreadStatic] static int[] clipOrder;
        [ThreadStatic] static float[] clipAng;

        static void Clip(List<float[]> polys, float nx, float ny, float nz, float d)
        {
            var cap = clipCap ??= new List<float>();
            var outp = clipOut ??= new List<float>();
            var pts = clipPts ??= new List<float>();
            cap.Clear();
            pts.Clear();
            for (int pi = polys.Count - 1; pi >= 0; pi--)
            {
                var poly = polys[pi];
                int count = poly.Length / 3;
                outp.Clear();
                bool cut = false;
                for (int k = 0; k < count; k++)
                {
                    int a = k * 3, b = (k + 1) % count * 3;
                    float da = poly[a] * nx + poly[a + 1] * ny + poly[a + 2] * nz - d;
                    float db = poly[b] * nx + poly[b + 1] * ny + poly[b + 2] * nz - d;
                    if (da <= 0) { outp.Add(poly[a]); outp.Add(poly[a + 1]); outp.Add(poly[a + 2]); }
                    else cut = true;
                    if ((da <= 0) != (db <= 0))
                    {
                        cut = true;
                        float t = da / (da - db);
                        float x = poly[a] + t * (poly[b] - poly[a]), y = poly[a + 1] + t * (poly[b + 1] - poly[a + 1]), z = poly[a + 2] + t * (poly[b + 2] - poly[a + 2]);
                        outp.Add(x); outp.Add(y); outp.Add(z);
                        cap.Add(x); cap.Add(y); cap.Add(z);
                    }
                }
                if (!cut) continue;
                if (outp.Count >= 9) polys[pi] = outp.ToArray();
                else polys.RemoveAt(pi);
            }
            for (int k = 0; k < cap.Count; k += 3)
            {
                bool dup = false;
                for (int j = 0; j < pts.Count && !dup; j += 3)
                    dup = Math.Abs(pts[j] - cap[k]) + Math.Abs(pts[j + 1] - cap[k + 1]) + Math.Abs(pts[j + 2] - cap[k + 2]) < 1e-5f;
                if (!dup) { pts.Add(cap[k]); pts.Add(cap[k + 1]); pts.Add(cap[k + 2]); }
            }
            int m = pts.Count / 3;
            if (m < 3) return;
            float cx = 0, cy = 0, cz = 0;
            for (int k = 0; k < m; k++) { cx += pts[k * 3]; cy += pts[k * 3 + 1]; cz += pts[k * 3 + 2]; }
            cx /= m; cy /= m; cz /= m;
            float ex, ey, ez;
            if (Math.Abs(nx) < 0.9f) { ex = 0; ey = nz; ez = -ny; } else { ex = -nz; ey = 0; ez = nx; }
            float el = (float)Math.Sqrt(ex * ex + ey * ey + ez * ez);
            ex /= el; ey /= el; ez /= el;
            float fx = ny * ez - nz * ey, fy = nz * ex - nx * ez, fz = nx * ey - ny * ex;
            if (clipOrder == null || clipOrder.Length < m) { clipOrder = new int[Math.Max(m, 32)]; clipAng = new float[clipOrder.Length]; }
            var order = clipOrder;
            var ang = clipAng;
            for (int k = 0; k < m; k++)
            {
                float px = pts[k * 3] - cx, py = pts[k * 3 + 1] - cy, pz = pts[k * 3 + 2] - cz;
                float u = px * ex + py * ey + pz * ez, v = px * fx + py * fy + pz * fz;
                float r = Math.Abs(u) + Math.Abs(v);
                float g = r < 1e-9f ? 0 : v / r;
                ang[k] = u >= 0 ? (v >= 0 ? g : 4 + g) : 2 - g;
                order[k] = k;
            }
            Array.Sort(ang, order, 0, m);
            var c2 = new float[m * 3];
            for (int k = 0; k < m; k++)
            {
                c2[k * 3] = pts[order[k] * 3]; c2[k * 3 + 1] = pts[order[k] * 3 + 1]; c2[k * 3 + 2] = pts[order[k] * 3 + 2];
            }
            polys.Add(c2);
        }

        static float[] Bounds(float[] pos)
        {
            var min = new[] { float.MaxValue, float.MaxValue, float.MaxValue };
            var max = new[] { float.MinValue, float.MinValue, float.MinValue };
            for (int v = 0; v < pos.Length; v++) { min[v % 3] = Math.Min(min[v % 3], pos[v]); max[v % 3] = Math.Max(max[v % 3], pos[v]); }
            var u = new float[pos.Length];
            for (int v = 0; v < pos.Length; v++) u[v] = (2 * pos[v] - min[v % 3] - max[v % 3]) / Math.Max(1e-4f, max[v % 3] - min[v % 3]);
            return u;
        }

        static void Add(StructureLayout l, ulong key, float x, float y, float z, float sx, float sy, float sz, float c, float s, int lo, int hi, float q = Squareness, float lean = 0, float batter = 0, float taper = 0)
        {
            ulong k = Rng.Mix(key ^ ((ulong)(l.Pieces.Count + 1) * 0x9E3779B97F4A7C15UL));
            l.Pieces.Add(new StructurePiece { Key = k, X = x, Y = y, Z = z, Sx = sx, Sy = sy, Sz = sz, C = c, S = s, L = lean, Q = q, B = batter, T = taper, Lo = lo, Hi = hi });
        }

        static void Yaw(ref Rng rng, float range, out float c, out float s)
        {
            s = rng.Range(-range, range);
            c = (float)Math.Sqrt(1 - s * s);
        }

        static float WallTop(StructureLayout l, float x)
        {
            float top = 0;
            foreach (var p in l.Pieces)
                if (p.Lo == 0 && (p.Hi >= 1 || p.Y >= 0) && Math.Abs(x - p.X) <= 0.5f * p.Sx) top = Math.Max(top, p.Y + p.Sy);
            return top;
        }

        static void Wall(ulong key, StructureLayout l)
        {
            var rng = new Rng(Rng.Mix(key ^ 0x3C6EF372FE94F82BUL));
            float h = WallHeight * rng.Range(0.8f, 1.15f);
            var courses = new List<float>();
            float y = 0, rh = CourseRow;
            while (h - y > 0.012f)
            {
                rh *= CourseDecay;
                float next = (CourseRow - rh) / CourseShrink;
                if (h - next < 0.6f * (next - y)) next = h;
                courses.Add(y);
                y = next;
            }
            courses.Add(h);
            int count = courses.Count - 1;
            float stepL = rng.Range(0f, 0.008f), stepR = rng.Range(0f, 0.008f);
            bool breach = count > 2 && rng.NextFloat() < 0.25f;
            float bx = rng.Range(-0.25f, 0.25f), bw = rng.Range(0.03f, 0.07f);
            int bBase = rng.Range(1, Math.Max(2, count - 1));
            float slope = 0.5f * WallBase * WallBatter / h;
            for (int j = 0; j < count; j++)
            {
                float yb = courses[j], ch = courses[j + 1] - yb;
                float a = -0.48f + stepL * j, e = 0.48f - stepR * j;
                if (e - a < 0.05f) continue;
                float w = WallBase * (1 - WallBatter * (yb + 0.5f * ch) / h);
                float ga = 1, gb = -1;
                if (breach && j >= bBase)
                {
                    float half = bw * (1 + 0.8f * (j - bBase));
                    ga = bx - half;
                    gb = bx + half;
                    Run(l, key, ref rng, j, a, Math.Min(e, ga), yb, ch, w, slope, true, e <= ga);
                    Run(l, key, ref rng, j, Math.Max(a, gb), e, yb, ch, w, slope, a >= gb, true);
                }
                else Run(l, key, ref rng, j, a, e, yb, ch, w, slope, true, true);
                if (j == count - 1) Cope(l, key, ref rng, ga, gb, a, e, h, WallBase * (1 - WallBatter));
            }
            int tumble = rng.Range(2, 7) + (breach ? 4 : 0);
            for (int k = 0; k < tumble; k++)
            {
                float tx = breach && k < 4 ? bx + rng.Range(-0.08f, 0.08f) : rng.Range(-0.45f, 0.45f);
                float side = rng.NextFloat() < 0.5f ? -1f : 1f, s = rng.Range(0.025f, 0.045f);
                float tz = side * (0.5f * WallBase + rng.Range(0.01f, 0.06f));
                float sy = s * rng.Range(0.6f, 0.9f);
                int dir = rng.Range(0, 16);
                Add(l, key, tx, -0.2f * sy, tz, s * rng.Range(1.2f, 1.8f), sy, s, Cos16(dir), Sin16(dir), 0, 1);
            }
            for (float x = -0.5f; x <= 0.5f + 1e-4f; x += WallColumnStep)
            {
                float top = WallTop(l, x);
                if (top > 0.01f) l.Columns.Add(new ObjectColumn { X = x, Z = 0, R = 0.5f * WallBase, Bottom = 0, Top = top });
            }
        }

        public const float RingScaleY = 1.65f, RingBody = 0.86f, RingCope = 0.04f, RingFoot = 0.29f, RingDeep = 0.2f, RingTop = RingBody + RingCope - CopeSink;
        const int RingCourses = 13, RingColumns = 21;
        const float CopeSink = 0.004f;

        static void RingWall(ulong key, StructureLayout l, float shear)
        {
            var rng = new Rng(Rng.Mix(key ^ 0x6A09E667F3BCC909UL));
            float slope = 0.5f * WallBase * WallBatter / RingBody, course = (RingBody - RingFoot) / RingCourses;
            for (int j = 0; j <= RingCourses; j++)
            {
                float yb = j == 0 ? -RingDeep : RingFoot + (j - 1) * course, ch = j == 0 ? RingFoot + RingDeep : course;
                Course(l, key, 0f, yb, WallSpan, ch, WallBase * (1 - WallBatter * (yb + 0.5f * ch) / RingBody), slope);
            }
            Cope(l, key, ref rng, 1, -1, -0.5f * WallSpan, 0.5f * WallSpan, RingBody, WallBase * (1 - WallBatter), RingCope);
            l.Shear = shear;
            for (int k = 0; k < RingColumns; k++)
            {
                float x = WallSpan * (k / (RingColumns - 1f) - 0.5f);
                l.Columns.Add(new ObjectColumn { X = x, Z = 0, R = 0.5f * WallBase, Bottom = Math.Min(0f, shear * x) - RingDeep, Top = RingTop + shear * x });
            }
        }

        static void Straighten(ObjectMesh mesh, List<StructurePiece> pieces, List<int> starts)
        {
            var n = mesh.Normals;
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                if (!p.Coursed || p.F == 0) continue;
                for (int v = 3 * starts[i]; v < 3 * starts[i + 1]; v += 3)
                {
                    float across = p.C * n[v + 2] - p.S * n[v];
                    if (Math.Abs(across) < 0.9f) continue;
                    float side = Math.Sign(across);
                    n[v] = -p.S * side; n[v + 1] = 0; n[v + 2] = p.C * side;
                }
            }
        }

        static void Shear(ObjectMesh mesh, float shear, float twist, float fan)
        {
            var p = mesh.Positions;
            var n = mesh.Normals;
            for (int v = 0; v < p.Length; v += 3)
            {
                float wide = 1f + fan * p[v], turn = twist * p[v + 2] / wide, lean = shear + turn / wide;
                p[v + 1] += (shear + turn) * p[v];
                float nx = n[v] - lean * n[v + 1], nz = n[v + 2] - twist * p[v] / wide * n[v + 1], l = (float)Math.Sqrt(nx * nx + n[v + 1] * n[v + 1] + nz * nz);
                if (l < 1e-6f) continue;
                n[v] = nx / l; n[v + 1] /= l; n[v + 2] = nz / l;
            }
        }

        public const float HeadLong = 0.13f, HeadWide = 0.17f;

        static void WallHead(ulong key, StructureLayout l)
        {
            var rng = new Rng(Rng.Mix(key ^ 0x5851F42D4C957F2DUL));
            float h = rng.Range(0.29f, 0.32f), cap = rng.Range(0.026f, 0.034f), body = h - cap;
            int count = rng.Range(4, 6);
            float y = 0, step = body / count;
            for (int j = 0; j < count; j++)
            {
                float ch = j == count - 1 ? body - y : step * rng.Range(0.9f, 1.1f);
                float shrink = 1 - 0.06f * (y + 0.5f * ch) / body + (j == 0 ? 0.04f : 0);
                float sx = HeadLong * shrink, sz = HeadWide * shrink, cut = rng.Range(0.42f, 0.58f);
                bool across = ((j + (int)(key & 1)) & 1) == 0;
                for (int b = 0; b < 2; b++)
                {
                    float share = b == 0 ? cut : 1 - cut, off = b == 0 ? -0.5f * (1 - cut) : 0.5f * cut;
                    Yaw(ref rng, FaceYaw, out float c, out float s);
                    float bx = across ? 0 : off * sx, bz = across ? off * sz : 0;
                    float lx = across ? sx : share * sx - 0.002f, lz = across ? share * sz - 0.002f : sz;
                    Add(l, key, bx + rng.Range(-0.002f, 0.002f), y, bz + rng.Range(-0.002f, 0.002f), lx, ch * rng.Range(0.97f, 1f), lz, c, s, 0, 1, StoneSquare);
                }
                y += ch;
            }
            Add(l, key, 0, 0, 0, HeadLong, body, HeadWide, 1, 0, 2, 2, StoneSquare, 0, 0, 0.03f * HeadWide / body);
            Yaw(ref rng, 0.03f, out float cc, out float cs);
            Add(l, key, 0, body - 0.002f, 0, HeadLong + 0.02f, cap, HeadWide + 0.02f, cc, cs, 0, 2, SlabSquare, rng.Range(-0.04f, 0.04f));
            Calm(l);
            l.Columns.Add(new ObjectColumn { X = 0, Z = 0, R = 0.5f * HeadWide, Bottom = 0, Top = h });
        }

        const float CopeCalm = 0.67f;
        const float Unworn = 0.985f, WornSpan = 0.075f, MaxRound = 0.09f, RoundCos = 0.92388f, RoundSin = 0.38268f, RoundSkew = 0.12f;
        const float Sawn = 1f, StoneSquare = 0.98f, SlabSquare = 0.94f, Faceted = 0.9f, FaceTilt = 0.025f, FaceYaw = 0.012f, Proud = 0.003f;
        const float QuoinLong = 0.05f, QuoinShort = 0.62f, QuoinProud = 0.004f, QuoinSquare = 0.99f;
        const float CourseRow = 0.038f, CourseShrink = 0.055f, CourseDecay = 0.9464851f;

        static void Course(StructureLayout l, ulong key, float x, float yb, float span, float ch, float w, float slope)
        {
            Add(l, key, x, yb, 0, span, ch, w, 1, 0, 0, Tiers - 1, 1, 0, 0, slope);
            Coursed(l);
        }

        static void Coursed(StructureLayout l, float fan = 0, float run = 0, bool cut = false)
        {
            var p = l.Pieces[l.Pieces.Count - 1];
            p.Coursed = true;
            p.Cut = cut;
            p.F = fan;
            p.Run = run;
            l.Pieces[l.Pieces.Count - 1] = p;
        }

        static void Run(StructureLayout l, ulong key, ref Rng rng, int j, float a, float e, float yb, float ch, float w, float slope, bool endA, bool endB)
        {
            float span = e - a;
            if (span < 0.004f) return;
            Course(l, key, 0.5f * (a + e), yb, span, ch, w, slope);
            for (int side = -1; side <= 1; side += 2)
            {
                float len = ch * rng.Range(1.1f, 2.4f) * ((j & 1) == 1 ? 0.7f : 1f);
                if (side < 0 ? endA : endB)
                {
                    float edge = side < 0 ? -0.48f - Proud : 0.48f + Proud;
                    float ql = Math.Min(QuoinLong * (((j + (side + 1) / 2) & 1) == 0 ? 1f : QuoinShort), 0.45f * (e - a)) + (side < 0 ? a + 0.48f : 0.48f - e);
                    Add(l, key, edge - side * 0.5f * ql, yb, 0, ql, ch, w + 2 * QuoinProud, 1, 0, 0, 1, QuoinSquare, 0, 0, slope);
                    continue;
                }
                if (span < 2.4f * ch) { if (side > 0) break; len = span; }
                else len = Math.Min(len, 0.45f * span);
                float xc = side < 0 ? a - Proud + 0.5f * len : e + Proud - 0.5f * len;
                float sy = ch * rng.Range(0.92f, 1.06f), y0 = yb - 0.04f * ch;
                float sz = w - 2 * slope * (y0 + 0.5f * sy - yb - 0.5f * ch) + 2 * Proud;
                Yaw(ref rng, FaceYaw, out float c, out float s);
                Add(l, key, xc, y0, 0, len + (span < 2.4f * ch ? 2 * Proud : 0), sy, sz, c, s, 0, 1, StoneSquare, 0, 0, slope);
            }
        }

        static void Cope(StructureLayout l, ulong key, ref Rng rng, float gapA, float gapB, float a, float e, float h, float w, float even = 0)
        {
            float t = a, lean = rng.Range(-0.12f, 0.12f), tall = rng.Range(0.036f, 0.046f);
            if (even > 0) tall = even;
            while (e - t > 0.012f)
            {
                lean = Math.Max(-0.15f, Math.Min(0.15f, lean + rng.Range(-0.03f, 0.03f)));
                float th = rng.Range(0.012f, 0.02f), sy = tall * rng.Range(0.94f, 1.04f);
                float sz = w * rng.Range(0.9f, 1.05f), xc = t + 0.5f * th;
                Yaw(ref rng, 0.04f, out float c, out float s);
                if (xc < gapA - 0.5f * th || xc > gapB + 0.5f * th)
                {
                    Add(l, key, xc, h - CopeSink, rng.Range(-0.002f, 0.002f), th, sy, sz, c, s, 0, 1, SlabSquare, lean);
                    Calm(l);
                }
                t += th * rng.Range(0.97f, 1.03f);
            }
            float ea = gapA < gapB ? Math.Min(e, gapA) : e;
            if (ea - a > 0.012f) { Add(l, key, 0.5f * (a + ea), h - CopeSink, 0, ea - a, 0.97f * tall, w, 1, 0, 2, 2, StoneSquare); Calm(l); }
            float eb = Math.Max(a, gapB);
            if (gapA < gapB && e - eb > 0.012f) { Add(l, key, 0.5f * (eb + e), h - CopeSink, 0, e - eb, 0.97f * tall, w, 1, 0, 2, 2, StoneSquare); Calm(l); }
        }

        static void Calm(StructureLayout l)
        {
            var p = l.Pieces[l.Pieces.Count - 1];
            p.Calm = CopeCalm;
            l.Pieces[l.Pieces.Count - 1] = p;
        }

        static void Uncut(StructureLayout l)
        {
            var p = l.Pieces[l.Pieces.Count - 1];
            p.Q = Sawn;
            l.Pieces[l.Pieces.Count - 1] = p;
        }

        static void Flat(StructureLayout l, int before)
        {
            for (int k = before; k < l.Pieces.Count; k++)
            {
                var p = l.Pieces[k];
                p.Flat = true;
                l.Pieces[k] = p;
            }
        }

        static void Mossy(StructureLayout l, int before)
        {
            for (int k = before; k < l.Pieces.Count; k++)
            {
                var p = l.Pieces[k];
                p.Mossy = true;
                l.Pieces[k] = p;
            }
        }

        static void Drape(StructureLayout l, int before)
        {
            for (int k = before; k < l.Pieces.Count; k++)
            {
                var p = l.Pieces[k];
                p.Drape = true;
                l.Pieces[k] = p;
            }
        }

        static void Cairn(ulong key, StructureLayout l) => Cairn(l, key, Frame.Root(1));

        static void Cairn(StructureLayout l, ulong key, in Frame f)
        {
            var rng = new Rng(Rng.Mix(key ^ 0x7F4A7C159E3779B9UL));
            int layers = rng.Range(4, 7);
            float r = rng.Range(0.3f, 0.34f), s = rng.Range(0.18f, 0.22f), y = 0;
            for (int j = 0; j < layers; j++)
            {
                float sy = s * rng.Range(0.55f, 0.75f);
                int count = Math.Max(3, Math.Min(16, (int)(6.2831853f * r / (s * 0.95f) + 0.5f)));
                int off = rng.Range(0, 16);
                for (int i = 0; i < count; i++)
                {
                    int k = off + i * 16 / count;
                    float dx = Cos16(k), dz = Sin16(k), rr = r * rng.Range(0.92f, 1.06f);
                    Hewn(l, key, f, dx * rr, y, dz * rr, s * rng.Range(1f, 1.35f), sy * rng.Range(0.9f, 1.1f), s * rng.Range(0.75f, 0.95f), -dz, dx, 0, 1, Squareness);
                }
                Hewn(l, key, f, 0, y, 0, 1.8f * r, 0.9f * sy, 1.8f * r, 1, 0, 0, 1, Squareness);
                int pd = rng.Range(0, 16);
                Hewn(l, key, f, 0, y, 0, 2 * r + 0.9f * s, sy, 2 * r + 0.9f * s, Cos16(pd), Sin16(pd), 2, 2, Squareness);
                Col(l, f, 0, 0, r + 0.4f * s, 0, y + sy);
                y += 0.82f * sy;
                r *= 0.72f;
                s *= 0.86f;
            }
            bool standing = rng.NextFloat() < 0.5f;
            float tx = s * (standing ? 0.7f : 1.5f), tz = s * (standing ? 0.5f : 1.3f), ty = s * (standing ? 1.8f : 0.5f);
            int td = rng.Range(0, 16);
            Hewn(l, key, f, 0, y, 0, tx, ty, tz, Cos16(td), Sin16(td), 0, 2, Squareness);
            Col(l, f, 0, 0, 0.5f * Math.Min(tx, tz), 0, y + ty);
            int loose = rng.Range(3, 7);
            for (int k = 0; k < loose; k++)
            {
                int dir = rng.Range(0, 16), yd = rng.Range(0, 16);
                float rr = rng.Range(0.38f, 0.43f), ss = rng.Range(0.05f, 0.09f), sy = 0.7f * ss;
                Hewn(l, key, f, Cos16(dir) * rr, -0.2f * sy, Sin16(dir) * rr, 1.4f * ss, sy, ss, Cos16(yd), Sin16(yd), 0, 0, Squareness);
            }
        }
    }
}
