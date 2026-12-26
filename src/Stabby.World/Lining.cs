using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const int LiningShell = 1, LiningRoom = 2;
        public const float LiningFront = 0.005f, IndoorTone = 128;
        const float LiningThick = 0.02f, LiningCell = 0.75f, SkirtHigh = 0.15f, SkirtDeep = 0.015f, RailHigh = 0.22f, RailDeep = 0.02f, CasingWide = 0.12f, CasingLap = 0.012f, CasingDeep = 0.02f;
        const float RoomCover = 0.25f, UnderFloor = 0.12f, WallProbe = 0.1f;
        const byte ToShell = 0, ToLining = 1, ToNone = 2;

        struct LiningWall
        {
            public Frame W;
            public float Half, High;
            public List<(float X0, float X1, float Y0, float Y1, bool Door)> Holes;
        }

        static List<LiningWall> LiningWalls(InteriorTemplate t)
        {
            var walls = new List<LiningWall>();
            var root = new Frame(0, 0, 0, t.C, t.S, t.Unit, 0, 0);
            foreach (var m in t.Rooms)
                for (int side = 0; side < 4; side++)
                {
                    float nx = side == 0 ? -1 : side == 1 ? 1 : 0, nz = side == 2 ? -1 : side == 3 ? 1 : 0, hx = 0.5f * (m.X1 - m.X0) / t.Unit, hz = 0.5f * (m.Z1 - m.Z0) / t.Unit;
                    var a = new LiningWall { Half = nx != 0 ? hz : hx, High = (m.Y1 - m.Y0) / t.Unit, Holes = new List<(float, float, float, float, bool)>() };
                    a.W = root.Child(0.5f * (m.X0 + m.X1) / t.Unit + nx * hx, m.Y0 / t.Unit, 0.5f * (m.Z0 + m.Z1) / t.Unit + nz * hz, nz, -nx, 0, 0);
                    foreach (var p in t.Portals)
                    {
                        ToRoom(a.W.C, a.W.S, p.X - a.W.X, p.Z - a.W.Z, out float x, out float z);
                        x /= t.Unit; z /= t.Unit;
                        float y = (p.Y - a.W.Y) / t.Unit, w = NoiseTextures.FromHalf(p.HalfW) / t.Unit, h = NoiseTextures.FromHalf(p.HalfH) / t.Unit;
                        if (Math.Abs(a.W.C * Sin16(p.Facing) - a.W.S * Cos16(p.Facing)) < 0.7f || Math.Abs(z) > 2 * WallInner || Math.Abs(x) > a.Half || y < 0 || y > a.High) continue;
                        a.Holes.Add((x - w, x + w, y - h, y + h, p.Kind == PortalDoor));
                    }
                    a.Holes.Sort();
                    walls.Add(a);
                }
            return walls;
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

        static void Line(StructureLayout l, ulong key, List<LiningWall> walls, out int trims, out int casings)
        {
            int first = l.Pieces.Count;
            foreach (var a in walls)
            {
                var xs = new List<float>();
                var ys = new List<float>();
                foreach (var h in a.Holes) { xs.Add(h.X0); xs.Add(h.X1); ys.Add(h.Y0); ys.Add(h.Y1); }
                xs = LiningCuts(-a.Half, a.Half, xs);
                ys = LiningCuts(0, a.High, ys);
                for (int i = 1; i < xs.Count; i++)
                    for (int j = 1; j < ys.Count; j++)
                    {
                        float x = 0.5f * (xs[i - 1] + xs[i]), y = 0.5f * (ys[j - 1] + ys[j]);
                        if (!a.Holes.Exists(h => x > h.X0 && x < h.X1 && y > h.Y0 && y < h.Y1))
                            Box(l, key, a.W, x, ys[j - 1], 0.5f * LiningThick - LiningFront, xs[i] - xs[i - 1], ys[j] - ys[j - 1], LiningThick, Plaster, GX, 0, 0);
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
                    if (to > x) Box(l, key, a.W, 0.5f * (x + to), 0, 0.5f * (LiningThick - SkirtDeep), to - x, high, LiningThick + SkirtDeep, Timber, GX, 0, 0);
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
                Box(l, key, a.W, 0, a.High - RailHigh, 0.5f * (LiningThick - RailDeep), 2 * end, RailHigh, LiningThick + RailDeep, Timber, GX, 0, 0);
            }
            casings = l.Pieces.Count;
            foreach (var a in walls)
                foreach (var h in a.Holes)
                {
                    float over = Math.Min(h.Y1 - CasingLap + CasingWide, a.High), low = h.Door ? 0 : h.Y0 + CasingLap, mid = 0.5f * (h.X0 + h.X1), wide = h.X1 - h.X0 + 2 * (CasingWide - CasingLap);
                    for (int s = -1; s <= 1; s += 2)
                        Box(l, key, a.W, (s < 0 ? h.X0 : h.X1) + s * (0.5f * CasingWide - CasingLap), low, 0, CasingWide, h.Y1 - CasingLap - low, 2 * CasingDeep, Timber, GV, 0, 0);
                    Box(l, key, a.W, mid, h.Y1 - CasingLap, 0, wide, over - h.Y1 + CasingLap, 2 * CasingDeep, Timber, GX, 0, 0);
                    if (!h.Door) Box(l, key, a.W, mid, low - CasingWide, 0, wide, CasingWide, 2 * CasingDeep, Timber, GX, 0, 0);
                }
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

        static ObjectMesh Split(ObjectMesh m, StructureLayout l, InteriorTemplate t, List<LiningWall> walls, List<int> starts, int bare, int trims, int casings, bool room)
        {
            var tris = new float[3 * m.Indices.Length];
            for (int i = 0; i < tris.Length; i++) tris[i] = m.Positions[3 * m.Indices[i / 3] + i % 3];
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
                    int f = Facing(tris, 3 * i, out float nx, out float ny, out float nz, out float area);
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
                    int f = Facing(tris, 3 * j, out _, out _, out _, out _);
                    if (!fates.TryGetValue(f, out byte fate))
                    {
                        var a = faces[f];
                        float n = Math.Max(1e-12f, (float)Math.Sqrt(a.Nx * a.Nx + a.Ny * a.Ny + a.Nz * a.Nz)), s = Math.Max(1e-12f, a.Area);
                        a.Nx /= n; a.Ny /= n; a.Nz /= n; a.X /= s; a.Y /= s; a.Z /= s;
                        if (at >= bare)
                        {
                            var p = l.Pieces[at];
                            float into = a.Nx * p.S - a.Nz * p.C;
                            fate = at >= casings || (at >= trims ? into > -0.5f : into > 0.5f) ? ToLining : ToNone;
                        }
                        else if (kind == InsideDoor) fate = ToShell;
                        else if (kind == InsideFurnish) fate = ToLining;
                        else fate = Fate(a, tris, t, walls);
                        fates[f] = fate;
                    }
                    if (fate != (room ? ToLining : ToShell)) continue;
                    for (int c = 0; c < 3; c++)
                    {
                        int v = m.Indices[j + c];
                        if (keep[v] < 0)
                        {
                            keep[v] = pos.Count / 3;
                            for (int q = 0; q < 3; q++) { pos.Add(m.Positions[3 * v + q]); nor.Add(m.Normals[3 * v + q]); }
                            for (int q = 0; q < 3; q++) tones.Add(m.Tones[4 * v + q]);
                            float w = m.Tones[4 * v + 3];
                            tones.Add(!room ? w : w > 0 ? w + IndoorTone : w - IndoorTone);
                        }
                        idx.Add(keep[v]);
                    }
                }
            }
            return new ObjectMesh { Positions = pos.ToArray(), Normals = nor.ToArray(), Indices = idx.ToArray(), Tones = tones.ToArray() };
        }

        static byte Fate(in LiningFace a, float[] tris, InteriorTemplate t, List<LiningWall> walls)
        {
            float u = t.Unit, y = a.Y + WallProbe * u * a.Ny;
            ToRoom(t.C, t.S, a.X, a.Z, out float cx, out float cz);
            ToRoom(t.C, t.S, a.Nx, a.Nz, out float nx, out float nz);
            float x = cx + WallProbe * u * nx, z = cz + WallProbe * u * nz;
            for (int r = 0; r < t.Rooms.Length; r++)
            {
                ref var m = ref t.Rooms[r];
                if (x < m.X0 || x > m.X1 || z < m.Z0 || z > m.Z1) continue;
                float outside = Math.Max(Math.Max(m.X0 - a.Lx, a.Hx - m.X1), Math.Max(m.Z0 - a.Lz, a.Hz - m.Z1));
                if (outside > 2.2f * WallInner * u) return ToShell;
                if (y >= m.Y1)
                {
                    float over = SurfaceOver(tris, a.X + WallProbe * u * a.Nx, a.Z + WallProbe * u * a.Nz, y);
                    return !float.IsPositiveInfinity(over) && over - y > RoomCover * u ? ToLining : ToShell;
                }
                if (a.Y < m.Y0 - UnderFloor * u || (a.Ny < -0.5f && a.Y < m.Y0 + LiningThick * u)) return ToNone;
                float back = Math.Max(Math.Max(m.X0 - cx, cx - m.X1), Math.Max(m.Z0 - cz, cz - m.Z1));
                if (back < -LiningThick * u) return ToLining;
                for (int s = 4 * r; s < 4 * r + 4; s++)
                {
                    var w = walls[s];
                    ToRoom(w.W.C, w.W.S, a.X - w.W.X, a.Z - w.W.Z, out float wx, out float wz);
                    if (wz < -LiningThick * u) continue;
                    foreach (var h in w.Holes) if (wx > h.X0 * u && wx < h.X1 * u && a.Y - w.W.Y > h.Y0 * u && a.Y - w.W.Y < h.Y1 * u) return ToShell;
                }
                return ToNone;
            }
            return ToShell;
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
