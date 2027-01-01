using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const int LiningShell = 1, LiningRoom = 2;
        public const float LiningFront = 0.005f, IndoorTone = 128;
        const float LiningThick = 0.02f, LiningCell = 0.75f, SkirtHigh = 0.15f, SkirtDeep = 0.015f, RailHigh = 0.22f, RailDeep = 0.02f, CasingWide = 0.12f, CasingLap = 0.012f, CasingDeep = 0.02f;
        const float FrameDeep = 0.01f, FrameMost = 0.018f, FrameStep = 0.4f, FrameThin = 0.24f, FrameLap = 0.05f, FrameLeast = 0.05f, FrameHidden = 0.8f, PostWide = 0.2f;
        const float RoomCover = 0.25f, UnderFloor = 0.12f, WallProbe = 0.1f, PlanReach = 2.2f * WallInner;
        const byte ToShell = 0, ToLining = 1, ToNone = 2;
        const int HidEnds = 1, HidUnder = 2, HidTop = 4;

        struct LiningWall
        {
            public Frame W;
            public float Half, High;
            public List<(float X0, float X1, float Y0, float Y1, bool Door, bool Blind, bool Arched)> Holes;
        }

        static List<LiningWall> LiningWalls(StructureLayout l, InteriorTemplate t)
        {
            var walls = new List<LiningWall>();
            var root = new Frame(0, 0, 0, t.C, t.S, t.Unit, 0, 0);
            foreach (var m in t.Rooms)
                for (int side = 0; side < 4; side++)
                {
                    float nx = side == 0 ? -1 : side == 1 ? 1 : 0, nz = side == 2 ? -1 : side == 3 ? 1 : 0, hx = 0.5f * (m.X1 - m.X0) / t.Unit, hz = 0.5f * (m.Z1 - m.Z0) / t.Unit;
                    var a = new LiningWall { Half = nx != 0 ? hz : hx, High = (m.Y1 - m.Y0) / t.Unit, Holes = new List<(float, float, float, float, bool, bool, bool)>() };
                    a.W = root.Child(0.5f * (m.X0 + m.X1) / t.Unit + nx * hx, m.Y0 / t.Unit, 0.5f * (m.Z0 + m.Z1) / t.Unit + nz * hz, nz, -nx, 0, 0);
                    for (int i = 0; i < t.Portals.Length; i++)
                    {
                        var p = t.Portals[i];
                        if (p.Kind == PortalStair) continue;
                        ToRoom(a.W.C, a.W.S, p.X - a.W.X, p.Z - a.W.Z, out float x, out float z);
                        x /= t.Unit; z /= t.Unit;
                        float y = (p.Y - a.W.Y) / t.Unit, w = NoiseTextures.FromHalf(p.HalfW) / t.Unit, h = NoiseTextures.FromHalf(p.HalfH) / t.Unit;
                        if (Math.Abs(a.W.C * Sin16(p.Facing) - a.W.S * Cos16(p.Facing)) < 0.7f || Math.Abs(z) > 2 * WallInner || Math.Abs(x) > a.Half || y < 0 || y > a.High) continue;
                        a.Holes.Add((x - w, x + w, y - h, y + h, p.Kind == PortalDoor, BlindWindow(l, p), l.Arched[i]));
                    }
                    a.Holes.Sort();
                    walls.Add(a);
                }
            return walls;
        }

        public static bool BlindWindow(StructureLayout l, in InteriorPortal q)
        {
            if (q.Kind != PortalWindow) return false;
            foreach (var p in l.Pieces)
            {
                if (p.Lo > 0 || p.R > 0 || p.M == Glass || p.M == Timber || q.Y < p.Y || q.Y > p.Y + p.Sy) continue;
                ToRoom(p.C, p.S, q.X - p.X, q.Z - p.Z, out float x, out float z);
                if (Math.Abs(x) < 0.5f * p.Sx && Math.Abs(z) < 0.5f * p.Sz) return true;
            }
            return false;
        }

        static List<float> LiningCuts(float from, float to, IEnumerable<float> at)
        {
            var all = new List<float> { from, to };
            foreach (float x in at) if (x > from + 1e-3f && x < to - 1e-3f) all.Add(x);
            all.Sort();
            var cuts = new List<float> { from };
            for (int i = 1; i < all.Count; i++)
            {
                float a = all[i - 1], b = all[i];
                int n = (int)Math.Ceiling((b - a) / LiningCell - 1e-3f);
                for (int k = 1; k <= n; k++) cuts.Add(k == n ? b : a + (b - a) * k / n);
            }
            return cuts;
        }

        public struct FrameTimber
        {
            public float X0, X1, Y0, Y1, Lean, Deep;
            public int Grain;
            public float Mid => 0.5f * (X0 + X1);
        }

        struct LiningRect
        {
            public float X0, X1, Y0, Y1;
            public bool Meets(in LiningRect o, float gap) => X0 < o.X1 + gap && X1 > o.X0 - gap && Y0 < o.Y1 + gap && Y1 > o.Y0 - gap;
        }

        static bool OnWall(in StructurePiece p, in LiningWall a, out LiningRect r, float reach = 2 * FrameMost)
        {
            float u = a.W.U, cos = Math.Abs(p.C * a.W.C + p.S * a.W.S), sin = Math.Abs(p.S * a.W.C - p.C * a.W.S);
            ToRoom(a.W.C, a.W.S, p.X - a.W.X, p.Z - a.W.Z, out float x, out float z);
            x /= u; z /= u;
            float hx = 0.5f * (cos * p.Sx + sin * p.Sz) / u, hz = 0.5f * (cos * p.Sz + sin * p.Sx) / u, y = (p.Y - a.W.Y) / u;
            r = new LiningRect { X0 = x - hx, X1 = x + hx, Y0 = y, Y1 = y + p.Sy / u };
            return z - hz < reach && z + hz > 0 && r.X1 > -a.Half && r.X0 < a.Half && r.Y1 > 0 && r.Y0 < a.High;
        }

        static List<FrameTimber> OuterFrame(StructureLayout l, int bare, in LiningWall a)
        {
            var all = new List<FrameTimber>();
            for (int at = 0; at < bare; at++)
            {
                var p = l.Pieces[at];
                if (p.M != Timber || p.Infill || p.Lo > 0 || p.R > 0 || p.G == GZ || l.Inside.Exists(i => at >= i.Start && at < i.End) || Math.Abs(p.S * a.W.C - p.C * a.W.S) > 0.02f || !OnWall(p, a, out var r)) continue;
                all.Add(new FrameTimber { X0 = r.X0, X1 = r.X1, Y0 = r.Y0, Y1 = r.Y1, Lean = p.L * Math.Sign(p.C * a.W.C + p.S * a.W.S), Deep = Math.Min(FrameMost, FrameDeep + FrameStep * Math.Max(0, p.Sz / a.W.U - FrameThin)), Grain = p.G });
            }
            return all;
        }

        public static List<(float X, float Z, float Y)> WallPosts(StructureLayout l)
        {
            var all = new List<(float, float, float)>();
            for (int at = 0; at < l.Pieces.Count; at++)
            {
                var p = l.Pieces[at];
                if (p.M != Timber || p.G != GV || p.Lo > 0 || l.Inside.Exists(i => at >= i.Start && at < i.End) || p.R > 0 || p.L != 0 || p.Sx < PostWide * p.Unit || p.Sz < FrameThin * p.Unit) continue;
                ToRoom(l.RoomCos, l.RoomSin, p.X, p.Z, out float x, out float z);
                all.Add((x, z, p.Y + 0.4f * p.Sy));
            }
            return all;
        }

        static List<LiningRect> Against(StructureLayout l, in LiningWall a)
        {
            var all = new List<LiningRect>();
            foreach (var (start, end, kind) in l.Inside)
                for (int at = start; at < end && kind == InsideFurnish; at++)
                    if (OnWall(l.Pieces[at], a, out var r)) all.Add(r);
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                    if (all[i].Meets(all[j], FrameLeast))
                    {
                        all[i] = new LiningRect { X0 = Math.Min(all[i].X0, all[j].X0), X1 = Math.Max(all[i].X1, all[j].X1), Y0 = Math.Min(all[i].Y0, all[j].Y0), Y1 = Math.Max(all[i].Y1, all[j].Y1) };
                        all.RemoveAt(j);
                        j = i;
                    }
            return all;
        }

        static void Cut(List<FrameTimber> parts, in LiningRect hole)
        {
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                var t = parts[i];
                float x0 = t.X0, x1 = t.X1, y0 = Math.Max(t.Y0, hole.Y0), y1 = Math.Min(t.Y1, hole.Y1);
                if (y0 >= y1) continue;
                if (t.Lean != 0)
                {
                    float at = t.Mid, half = 0.5f * (x1 - x0), mid = 0.5f * (t.Y0 + t.Y1), a = mid + (hole.X0 - half - at) / t.Lean, b = mid + (hole.X1 + half - at) / t.Lean;
                    y0 = Math.Max(y0, Math.Min(a, b));
                    y1 = Math.Min(y1, Math.Max(a, b));
                    if (y0 >= y1) continue;
                }
                else if (x0 >= hole.X1 || x1 <= hole.X0) continue;
                parts.RemoveAt(i);
                void Keep(float a0, float a1, float b0, float b1)
                {
                    if (a1 - a0 < FrameLeast || b1 - b0 < FrameLeast) return;
                    float shift = t.Lean * 0.5f * (b0 + b1 - t.Y0 - t.Y1);
                    parts.Add(new FrameTimber { X0 = a0 + shift, X1 = a1 + shift, Y0 = b0, Y1 = b1, Lean = t.Lean, Deep = t.Deep, Grain = t.Grain });
                }
                Keep(x0, x1, t.Y0, y0);
                Keep(x0, x1, y1, t.Y1);
                if (t.Lean != 0) continue;
                Keep(x0, hole.X0, y0, y1);
                Keep(hole.X1, x1, y0, y1);
            }
        }

        static LiningRect Cased((float X0, float X1, float Y0, float Y1, bool Door, bool Blind, bool Arched) h, float wide) => new LiningRect { X0 = h.X0 - wide, X1 = h.X1 + wide, Y0 = h.Door ? 0 : h.Y0 - wide, Y1 = h.Y1 + wide };

        static List<FrameTimber> InnerFrame(StructureLayout l, int bare, in LiningWall a)
        {
            const float Far = 1e3f;
            var all = new List<FrameTimber>();
            var against = Against(l, a);
            foreach (var t in OuterFrame(l, bare, a))
            {
                float hidden = 0;
                foreach (var h in a.Holes)
                {
                    var c = Cased(h, CasingWide - CasingLap);
                    hidden += Math.Max(0, Math.Min(c.X1, t.X1) - Math.Max(c.X0, t.X0)) * Math.Max(0, Math.Min(c.Y1, t.Y1) - Math.Max(c.Y0, t.Y0));
                }
                if (hidden > FrameHidden * (t.X1 - t.X0) * (t.Y1 - t.Y0)) continue;
                var parts = new List<FrameTimber> { t };
                Cut(parts, new LiningRect { X0 = -Far, X1 = Far, Y0 = -Far, Y1 = t.Deep > SkirtDeep ? 0 : SkirtHigh });
                Cut(parts, new LiningRect { X0 = -Far, X1 = Far, Y0 = a.High - RailHigh, Y1 = Far });
                Cut(parts, new LiningRect { X0 = -Far, X1 = -a.Half, Y0 = -Far, Y1 = Far });
                Cut(parts, new LiningRect { X0 = a.Half, X1 = Far, Y0 = -Far, Y1 = Far });
                foreach (var h in a.Holes) Cut(parts, Cased(h, FrameLap));
                foreach (var b in against) Cut(parts, b);
                all.AddRange(parts);
            }
            return all;
        }

        static bool Bare(in LiningWall a, List<FrameTimber> frame, float x, float y)
        {
            if (Math.Abs(x) > a.Half || y < 0 || y > a.High - RailHigh) return false;
            foreach (var h in a.Holes)
            {
                var c = Cased(h, FrameLap + 2e-3f);
                if (x > c.X0 && x < c.X1 && y > c.Y0 && y < c.Y1) return false;
            }
            foreach (var t in frame) if (x > t.X0 && x < t.X1 && y > t.Y0 && y < t.Y1 && t.Lean == 0) return false;
            return true;
        }

        static void WallSkin(StructureLayout l, int bare, in LiningWall a, out int m, out int grain)
        {
            var area = new Dictionary<int, float>();
            float most = 0;
            m = Plaster;
            grain = GX;
            for (int at = 0; at < bare; at++)
            {
                var p = l.Pieces[at];
                if (p.Lo > 0 || p.R > 0 || p.M == Glass || p.M == Stone || (p.M == Timber && !p.Infill) || l.Inside.Exists(i => at >= i.Start && at < i.End) || !OnWall(p, a, out var r, WallInner)) continue;
                area.TryGetValue(p.M, out float sum);
                area[p.M] = sum += (Math.Min(r.X1, a.Half) - Math.Max(r.X0, -a.Half)) * (Math.Min(r.Y1, a.High) - Math.Max(r.Y0, 0));
                if (sum > most) (most, m, grain) = (sum, p.M, p.G);
            }
        }

        static void Line(StructureLayout l, ulong key, List<LiningWall> walls, out int trims, out int casings, out Dictionary<int, int> hidden)
        {
            int first = l.Pieces.Count;
            var sides = hidden = new Dictionary<int, int>();
            foreach (var a in walls)
            {
                var xs = new List<float>();
                var ys = new List<float>();
                foreach (var h in a.Holes) { xs.Add(h.X0); xs.Add(h.X1); ys.Add(h.Y0); ys.Add(h.Y1); }
                WallSkin(l, first, a, out int skin, out int grain);
                xs = LiningCuts(-a.Half, a.Half, xs);
                ys = LiningCuts(0, a.High, ys);
                for (int i = 1; i < xs.Count; i++)
                    for (int j = 1; j < ys.Count; j++)
                    {
                        float x = 0.5f * (xs[i - 1] + xs[i]), y = 0.5f * (ys[j - 1] + ys[j]);
                        if (!a.Holes.Exists(h => x > h.X0 && x < h.X1 && y > h.Y0 && y < h.Y1))
                            Box(l, key, a.W, x, ys[j - 1], 0.5f * LiningThick - LiningFront, xs[i] - xs[i - 1], ys[j] - ys[j - 1], LiningThick, skin, grain, 0, 0);
                    }
                foreach (var h in a.Holes)
                {
                    if (h.Arched) RoundTop(l, key, a.W, h, RoundSheet, 0.5f * (h.X1 - h.X0), 0.5f * LiningThick - LiningFront, LiningThick, skin, grain);
                    if (h.Blind) Box(l, key, a.W, 0.5f * (h.X0 + h.X1), h.Y0, 0.5f * (PaneM + CasingDeep), h.X1 - h.X0, h.Y1 - h.Y0, PaneM, Glass, GX, 0, 0);
                }
            }
            trims = l.Pieces.Count;
            for (int i = first; i < trims; i++) { var p = l.Pieces[i]; p.Key = l.Pieces[first].Key; l.Pieces[i] = p; }
            for (int k = 0; k < walls.Count; k++)
            {
                var a = walls[k];
                float end = a.Half - (k % 4 < 2 ? 0 : SkirtDeep), x = -end;
                void Skirt(float to, float high)
                {
                    if (to > x)
                    {
                        sides[l.Pieces.Count] = HidEnds | HidUnder;
                        Box(l, key, a.W, 0.5f * (x + to), 0, 0.5f * (LiningThick - SkirtDeep), to - x, high, LiningThick + SkirtDeep, Timber, GX, 0, 0);
                    }
                    x = Math.Max(x, to);
                }
                foreach (var h in a.Holes)
                {
                    if (h.Y0 >= SkirtHigh) continue;
                    Skirt(Math.Min(h.X0, end), SkirtHigh);
                    Skirt(Math.Min(h.X1, end), h.Y0);
                }
                Skirt(end, SkirtHigh);
                end = a.Half - (k % 4 < 2 ? 0 : RailDeep);
                x = -end;
                void Rail(float to, float low)
                {
                    if (to > x && a.High > low)
                    {
                        sides[l.Pieces.Count] = HidEnds | HidTop;
                        Box(l, key, a.W, 0.5f * (x + to), low, 0.5f * (LiningThick - RailDeep), to - x, a.High - low, LiningThick + RailDeep, Timber, GX, 0, 0);
                    }
                    x = Math.Max(x, to);
                }
                foreach (var h in a.Holes)
                {
                    if (h.Y1 <= a.High - RailHigh) continue;
                    Rail(Math.Min(h.X0, end), a.High - RailHigh);
                    Rail(Math.Min(h.X1, end), h.Y1);
                }
                Rail(end, a.High - RailHigh);
            }
            foreach (var a in walls)
            {
                var frame = InnerFrame(l, first, a);
                foreach (var t in frame)
                {
                    bool upright = t.Grain == GV;
                    float mid = 0.5f * (t.Y0 + t.Y1);
                    if (upright || !(Bare(a, frame, t.X0 - 1e-3f, mid) || Bare(a, frame, t.X1 + 1e-3f, mid))) hidden[l.Pieces.Count] = upright ? HidUnder | HidTop : HidEnds;
                    Box(l, key, a.W, t.Mid, t.Y0, 0.5f * (LiningThick - t.Deep), t.X1 - t.X0, t.Y1 - t.Y0, LiningThick + t.Deep, Timber, t.Grain, 0, 0, 1, 0, t.Lean);
                }
            }
            casings = l.Pieces.Count;
            foreach (var a in walls)
                foreach (var h in a.Holes)
                {
                    float hw = 0.5f * (h.X1 - h.X0), top = h.Arched ? h.Y1 - hw : h.Y1 - CasingLap;
                    if (h.Arched) RoundTop(l, key, a.W, h, RoundRing, (hw - CasingLap) / RingInner, 0, 2 * CasingDeep, Timber, GX);
                    if (h.Arched && WholeRound(hw, 0.5f * (h.Y1 - h.Y0))) continue;
                    float over = Math.Min(h.Y1 - CasingLap + CasingWide, a.High), low = h.Door ? 0 : h.Y0 + CasingLap, mid = 0.5f * (h.X0 + h.X1), wide = h.X1 - h.X0 + 2 * (CasingWide - CasingLap);
                    for (int s = -1; s <= 1; s += 2)
                        Box(l, key, a.W, (s < 0 ? h.X0 : h.X1) + s * (0.5f * CasingWide - CasingLap), low, 0, CasingWide, top - low, 2 * CasingDeep, Timber, GV, 0, 0);
                    if (!h.Arched) Box(l, key, a.W, mid, h.Y1 - CasingLap, 0, wide, over - h.Y1 + CasingLap, 2 * CasingDeep, Timber, GX, 0, 0);
                    if (!h.Door) Box(l, key, a.W, mid, low - CasingWide, 0, wide, CasingWide, 2 * CasingDeep, Timber, GX, 0, 0);
                }
        }

        static void RoundTop(StructureLayout l, ulong key, in Frame w, (float X0, float X1, float Y0, float Y1, bool Door, bool Blind, bool Arched) h, int shape, float r, float z, float deep, int m, int g)
        {
            float hw = 0.5f * (h.X1 - h.X0), mid = h.Y1 - hw;
            bool whole = WholeRound(hw, 0.5f * (h.Y1 - h.Y0));
            Round(l, key, w, 0.5f * (h.X0 + h.X1), whole ? mid - r : mid, z, deep, whole ? 2 * r : r, 2 * r, m, g, whole ? shape : shape + HalfRound, 0, 0, 0, 1);
        }

        static float[] NoArris(out int[] idx)
        {
            idx = UnitBoxIdx;
            return null;
        }

        struct LiningFace
        {
            public float X, Y, Z, Nx, Ny, Nz, Area, Lx, Hx, Lz, Hz;
        }

        static ObjectMesh Split(ObjectMesh m, StructureLayout l, InteriorTemplate t, List<LiningWall> walls, List<int> starts, int bare, int trims, int casings, Dictionary<int, int> hidden, bool room)
        {
            var tris = new float[3 * m.Indices.Length];
            for (int i = 0; i < tris.Length; i++) tris[i] = m.Positions[3 * m.Indices[i / 3] + i % 3];
            var grid = new SurfaceGrid(tris);
            var keep = new int[m.VertexCount];
            Array.Fill(keep, -1);
            var pos = new List<float>();
            var nor = new List<float>();
            var tones = new List<float>();
            var idx = new List<int>();
            var faces = new Dictionary<int, LiningFace>();
            var fates = new Dictionary<int, byte>();
            for (int at = 0, k = -1, i = 0; at < l.Pieces.Count; at++)
            {
                if (l.Pieces[at].Lo > 0) continue;
                k++;
                int i0 = i;
                faces.Clear();
                fates.Clear();
                for (; i < m.Indices.Length && m.Indices[i] < starts[k + 1]; i += 3)
                {
                    int f = Facing(tris, 3 * i, out float nx, out float ny, out float nz, out float area) + 125 * InPlan(tris, 9 * (i / 3), t);
                    if (!faces.TryGetValue(f, out var a)) a = new LiningFace { Lx = float.MaxValue, Lz = float.MaxValue, Hx = float.MinValue, Hz = float.MinValue };
                    a.Nx += nx * area; a.Ny += ny * area; a.Nz += nz * area; a.Area += area;
                    for (int c = 0; c < 9; c += 3)
                    {
                        float x = tris[3 * i + c], y = tris[3 * i + c + 1], z = tris[3 * i + c + 2];
                        a.X += area * x / 3; a.Y += area * y / 3; a.Z += area * z / 3;
                        ToRoom(t.C, t.S, x, z, out x, out z);
                        a.Lx = Math.Min(a.Lx, x); a.Hx = Math.Max(a.Hx, x); a.Lz = Math.Min(a.Lz, z); a.Hz = Math.Max(a.Hz, z);
                    }
                    faces[f] = a;
                }
                int kind = -1;
                foreach (var (start, end, what) in l.Inside) if (at >= start && at < end) kind = what;
                for (int j = i0; j < i; j += 3)
                {
                    int f = Facing(tris, 3 * j, out _, out _, out _, out _) + 125 * InPlan(tris, 9 * (j / 3), t);
                    if (!fates.TryGetValue(f, out byte fate))
                    {
                        var a = faces[f];
                        float n = Math.Max(1e-12f, (float)Math.Sqrt(a.Nx * a.Nx + a.Ny * a.Ny + a.Nz * a.Nz)), s = Math.Max(1e-12f, a.Area);
                        a.Nx /= n; a.Ny /= n; a.Nz /= n; a.X /= s; a.Y /= s; a.Z /= s;
                        faces[f] = a;
                        if (at >= bare)
                        {
                            var p = l.Pieces[at];
                            float into = p.R > 0 ? -a.Nx * p.C - a.Nz * p.S : a.Nx * p.S - a.Nz * p.C;
                            fate = at >= casings || (at >= trims ? into > -0.5f : into > 0.5f) ? ToLining : ToNone;
                            if (hidden.TryGetValue(at, out int sides) && (((sides & HidEnds) != 0 && Math.Abs(a.Nx * p.C + a.Nz * p.S) > 0.6f) || ((sides & HidUnder) != 0 && a.Ny < -0.6f) || ((sides & HidTop) != 0 && a.Ny > 0.6f))) fate = ToNone;
                        }
                        else if (kind == InsideDoor) fate = ToShell;
                        else if (kind == InsideFurnish) fate = ToLining;
                        else fate = Fate(a, grid, t, walls);
                        fates[f] = fate;
                    }
                    if (fate != (room ? ToLining : ToShell)) continue;
                    bool pane = !room && l.Pieces[at].M == Glass && Inward(faces[f], t);
                    for (int c = 0; c < 3; c++)
                    {
                        int v = m.Indices[j + c];
                        if (keep[v] < 0)
                        {
                            keep[v] = pos.Count / 3;
                            for (int q = 0; q < 3; q++) { pos.Add(m.Positions[3 * v + q]); nor.Add(m.Normals[3 * v + q]); }
                            for (int q = 0; q < 3; q++) tones.Add(m.Tones[4 * v + q]);
                            float w = m.Tones[4 * v + 3];
                            tones.Add(!room && !pane ? w : w > 0 ? w + IndoorTone : w - IndoorTone);
                        }
                        idx.Add(keep[v]);
                    }
                }
            }
            return new ObjectMesh { Positions = pos.ToArray(), Normals = nor.ToArray(), Indices = idx.ToArray(), Tones = tones.ToArray() };
        }

        static bool Inward(in LiningFace a, InteriorTemplate t)
        {
            ToRoom(t.C, t.S, a.X, a.Z, out float x, out float z);
            ToRoom(t.C, t.S, a.Nx, a.Nz, out float nx, out float nz);
            foreach (var m in t.Rooms)
            {
                if (a.Y < m.Y0 || a.Y > m.Y1) continue;
                float out0 = Math.Max(Math.Max(m.X0 - x, x - m.X1), Math.Max(m.Z0 - z, z - m.Z1));
                float px = Math.Min(Math.Max(x, m.X0), m.X1) - x, pz = Math.Min(Math.Max(z, m.Z0), m.Z1) - z;
                if (out0 < PlanReach * t.Unit && px * nx + pz * nz > 0.7f * (float)Math.Sqrt(px * px + pz * pz) && px * px + pz * pz > 0) return true;
            }
            return false;
        }

        static int InPlan(float[] tris, int k, InteriorTemplate t)
        {
            int within = 0;
            for (int r = 0; r < t.Rooms.Length; r++)
            {
                ref var m = ref t.Rooms[r];
                bool all = true;
                for (int c = k; c < k + 9 && all; c += 3)
                {
                    ToRoom(t.C, t.S, tris[c], tris[c + 2], out float x, out float z);
                    all = Math.Max(Math.Max(m.X0 - x, x - m.X1), Math.Max(m.Z0 - z, z - m.Z1)) <= PlanReach * t.Unit;
                }
                if (all) within |= 1 << r;
            }
            return within;
        }

        static bool Meet(float lo, float hi, float mid, float shift, float r0, float r1, float least, out float at)
        {
            float a = Math.Max(lo + shift, r0), b = Math.Min(hi + shift, r1);
            at = mid + shift;
            if (at >= r0 && at <= r1) return true;
            at = 0.5f * (a + b);
            return b - a > least;
        }

        static byte Fate(in LiningFace a, SurfaceGrid tris, InteriorTemplate t, List<LiningWall> walls)
        {
            float u = t.Unit, y = a.Y + WallProbe * u * a.Ny;
            ToRoom(t.C, t.S, a.X, a.Z, out float cx, out float cz);
            ToRoom(t.C, t.S, a.Nx, a.Nz, out float nx, out float nz);
            bool above = false;
            for (int r = 0; r < t.Rooms.Length; r++)
            {
                ref var m = ref t.Rooms[r];
                if (!Meet(a.Lx, a.Hx, cx, WallProbe * u * nx, m.X0, m.X1, FrameLeast * u, out float x) || !Meet(a.Lz, a.Hz, cz, WallProbe * u * nz, m.Z0, m.Z1, FrameLeast * u, out float z)) continue;
                float outside = Math.Max(Math.Max(m.X0 - a.Lx, a.Hx - m.X1), Math.Max(m.Z0 - a.Lz, a.Hz - m.Z1));
                if (outside > PlanReach * u) continue;
                if (y >= m.Y1)
                {
                    above = true;
                    if (Array.Exists(t.Rooms, q => x > q.X0 && x < q.X1 && z > q.Z0 && z < q.Z1 && y > q.Y0 && y < q.Y1)) continue;
                    float px = t.C * x - t.S * z, pz = t.S * x + t.C * z, over = tris.Over(px, pz, y);
                    if (float.IsPositiveInfinity(over)) continue;
                    if (a.Ny < -0.2f || (over - y > RoomCover * u && tris.Under(px, pz, y) < m.Y1 + RoomCover * u && (a.Ny < 0.5f || Covered(a, tris, t, y)))) return ToLining;
                    continue;
                }
                if (a.Y > m.Y1) return ToLining;
                if (a.Y < m.Y0 - UnderFloor * u || (a.Ny < -0.5f && a.Y < m.Y0 + LiningThick * u))
                {
                    float floor = m.Y0;
                    if (above || !Array.Exists(t.Rooms, q => q.Y1 <= floor)) return ToNone;
                    continue;
                }
                x -= WallProbe * u * nx; z -= WallProbe * u * nz;
                float back = Math.Max(Math.Max(m.X0 - x, x - m.X1), Math.Max(m.Z0 - z, z - m.Z1));
                if (back < -LiningThick * u) return ToLining;
                for (int s = 4 * r; s < 4 * r + 4; s++)
                {
                    var w = walls[s];
                    ToRoom(w.W.C, w.W.S, a.X - w.W.X, a.Z - w.W.Z, out float wx, out float wz);
                    if (wz < -LiningThick * u) continue;
                    foreach (var h in w.Holes) if (wx > h.X0 * u && wx < h.X1 * u && a.Y - w.W.Y > h.Y0 * u && a.Y - w.W.Y < h.Y1 * u) return h.Blind ? ToNone : ToShell;
                }
                return ToNone;
            }
            return ToShell;
        }

        static bool Covered(in LiningFace a, SurfaceGrid tris, InteriorTemplate t, float y)
        {
            for (int i = 0; i < 4; i++)
            {
                float x = (i & 1) == 0 ? a.Lx + 0.1f * (a.Hx - a.Lx) : a.Hx - 0.1f * (a.Hx - a.Lx), z = (i & 2) == 0 ? a.Lz + 0.1f * (a.Hz - a.Lz) : a.Hz - 0.1f * (a.Hz - a.Lz);
                if (float.IsPositiveInfinity(tris.Over(t.C * x - t.S * z, t.S * x + t.C * z, y))) return false;
            }
            return true;
        }

        static int Facing(float[] t, int k, out float nx, out float ny, out float nz, out float area)
        {
            float ux = t[k + 3] - t[k], uy = t[k + 4] - t[k + 1], uz = t[k + 5] - t[k + 2], vx = t[k + 6] - t[k], vy = t[k + 7] - t[k + 1], vz = t[k + 8] - t[k + 2];
            nx = uy * vz - uz * vy; ny = uz * vx - ux * vz; nz = ux * vy - uy * vx;
            area = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
            float n = Math.Max(area, 1e-20f);
            nx /= n; ny /= n; nz /= n;
            return ((int)Math.Round(2 * nx) + 2) * 25 + ((int)Math.Round(2 * ny) + 2) * 5 + (int)Math.Round(2 * nz) + 2;
        }
    }
}
