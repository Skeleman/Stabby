using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct RoomLight
    {
        public float X, Y, Z, Hx, Hy, Hz, Cos, Sin, Scale, Level;
        public int First, Count;

        public readonly void Into(float x, float y, float z, out float u, out float v, out float w)
        {
            float dx = (x - X) / Scale, dz = (z - Z) / Scale;
            u = Cos * dx + Sin * dz;
            v = (y - Y) / Scale;
            w = Cos * dz - Sin * dx;
        }

        public readonly float GapM(float x, float y, float z)
        {
            Into(x, y, z, out float u, out float v, out float w);
            u = Math.Max(Math.Abs(u) - Hx, 0f);
            v = Math.Max(Math.Abs(v) - Hy, 0f);
            w = Math.Max(Math.Abs(w) - Hz, 0f);
            return Scale * (float)Math.Sqrt(u * u + v * v + w * w);
        }

        public readonly bool AlongX(float x, float z) => Math.Abs(x) - Hx < Math.Abs(z) - Hz;
    }

    public struct RoomOpening
    {
        public float X, Y, Z, Nx, Ny, Nz, Area;
    }

    public struct RoomDoor
    {
        public float X, Z, Top, HalfW;

        public readonly float MidY(in RoomLight r) => 0.5f * (Top - r.Hy);
    }

    public static class Daylight
    {
        public const float UpM = 1f;
        const float Glazing = 6f, Spread = 0.4f, Beam = 1.1f, Slant = 0.3f, FireFall = 0.1f;

        public static float Base(in RoomLight r) => Spread * r.Level;

        public static float Held(float d2, float fill) => 1 / (1 + FireFall * d2) + fill;

        public static float From(in RoomOpening o, float x, float y, float z)
        {
            float dx = x - o.X, dy = y - o.Y, dz = z - o.Z, d2 = dx * dx + dy * dy + dz * dz;
            float into = dx * o.Nx + dy * o.Ny + dz * o.Nz, facing = d2 > 1e-9f ? Math.Max(0, into) / (float)Math.Sqrt(d2) : 1;
            return Beam * (Slant + (1 - Slant) * facing) * o.Area / (o.Area + d2);
        }

        public static void Of(InteriorTemplate t, out RoomLight[] rooms, out RoomOpening[] openings)
        {
            int n = t.Rooms.Length;
            rooms = new RoomLight[n];
            var level = new float[n];
            var from = new List<(int room, int source, RoomOpening o)>();
            for (int r = 0; r < n; r++)
            {
                ref var m = ref t.Rooms[r];
                float x = 0.5f * (m.X0 + m.X1), z = 0.5f * (m.Z0 + m.Z1);
                rooms[r] = new RoomLight { X = t.C * x - t.S * z, Y = 0.5f * (m.Y0 + m.Y1), Z = t.S * x + t.C * z, Hx = 0.5f * (m.X1 - m.X0), Hy = 0.5f * (m.Y1 - m.Y0), Hz = 0.5f * (m.Z1 - m.Z0), Cos = t.C, Sin = t.S, Scale = 1 };
            }
            foreach (var p in t.Portals)
            {
                if (p.RoomA >= n) continue;
                bool stair = p.Kind == Structures.PortalStair;
                float area = 4 * NoiseTextures.FromHalf(p.HalfW) * NoiseTextures.FromHalf(p.HalfH);
                Structures.ToRoom(t.C, t.S, Structures.Cos16(p.Facing), Structures.Sin16(p.Facing), out float fx, out float fz);
                for (int side = 0; side < 2; side++)
                {
                    int r = side == 0 ? p.RoomA : p.RoomB, other = side == 0 ? p.RoomB : p.RoomA;
                    if (r >= n) continue;
                    float into = side == 0 ? -1 : 1;
                    rooms[r].Into(p.X, p.Y, p.Z, out float x, out float y, out float z);
                    from.Add((r, other < n ? other : -1, new RoomOpening { X = x, Y = y, Z = z, Nx = stair ? 0 : into * fx, Ny = stair ? into : 0, Nz = stair ? 0 : into * fz, Area = area }));
                    if (other >= n) level[r] += Share(rooms[r], area);
                }
            }
            for (int r = 0; r < n; r++) level[r] = Math.Min(1, level[r]);
            var sum = (float[])level.Clone();
            foreach (var (room, source, o) in from) if (source >= 0) sum[room] += level[source] * Share(rooms[room], o.Area);
            var all = new List<RoomOpening>();
            for (int r = 0; r < n; r++)
            {
                rooms[r].Level = (float)Math.Sqrt(Math.Min(1, sum[r]));
                rooms[r].First = all.Count;
                foreach (var (room, source, open) in from)
                {
                    var o = open;
                    if (source >= 0) o.Area *= level[source];
                    if (room == r && o.Area > 0) all.Add(o);
                }
                rooms[r].Count = all.Count - rooms[r].First;
            }
            openings = all.ToArray();
        }

        static float Share(in RoomLight r, float area) => Glazing * area / Math.Max(4 * r.Hx * r.Hz, 1e-9f);

        public static RoomLight Place(in RoomLight r, in ObjectInstance o)
        {
            float c = 1 - 2 * (o.Qy * o.Qy + o.Qz * o.Qz), s = 2 * (o.Qx * o.Qz - o.Qw * o.Qy), len = (float)Math.Sqrt(c * c + s * s);
            if (len > 1e-5f) { c /= len; s /= len; } else { c = 1; s = 0; }
            var p = r;
            p.X = o.X + o.Size * (r.X * c - r.Z * s);
            p.Y = o.Y + o.Size * r.Y;
            p.Z = o.Z + o.Size * (r.X * s + r.Z * c);
            p.Cos = c * r.Cos - s * r.Sin;
            p.Sin = s * r.Cos + c * r.Sin;
            p.Scale = r.Scale * o.Size;
            return p;
        }

        public static List<RoomDoor> Doors(ObjectDef def, int variant, int room, in RoomLight r, float lampX, float lampY, float lampZ)
        {
            var doors = new List<RoomDoor>();
            for (int p = 0; p < def.Parts.Count; p++)
            {
                var part = def.Parts[p];
                ulong key = ObjectMeshes.Key(def.Id, p, variant);
                var t = Structures.Template(part.Shape, key);
                if (t == null) continue;
                if (room >= t.Rooms.Length) { room -= t.Rooms.Length; continue; }
                foreach (var d in t.Portals)
                {
                    if (d.Kind != Structures.PortalDoor || d.RoomA != room || d.RoomB != InteriorTemplate.Outside) continue;
                    r.Into(part.OffsetX + part.ScaleX * d.X, part.OffsetY + part.ScaleX * d.Y, part.OffsetZ + part.ScaleX * d.Z, out float x, out float y, out float z);
                    float half = NoiseTextures.FromHalf(d.HalfW), top = y + NoiseTextures.FromHalf(d.HalfH);
                    bool alongX = r.AlongX(x, z);
                    float side = alongX ? x : z, away = alongX ? z : x, face = Math.Sign(away), lampSide = alongX ? lampX : lampZ, lampAway = face * (alongX ? lampZ : lampX);
                    away *= face;
                    float wall = away - (alongX ? r.Hz : r.Hx), reach = away - lampAway;
                    if (reach <= wall) continue;
                    float near = reach / (reach - wall), far = reach / (reach + wall);
                    float lo = lampSide + Math.Max(near * (side - half - lampSide), far * (side - half - lampSide)), hi = lampSide + Math.Min(near * (side + half - lampSide), far * (side + half - lampSide));
                    foreach (var (hx, hz, ex, ez) in Structures.OpenLeaves(part.Shape, key))
                    {
                        r.Into(part.OffsetX + part.ScaleX * hx, 0, part.OffsetZ + part.ScaleX * hz, out float hu, out _, out float hw);
                        r.Into(part.OffsetX + part.ScaleX * ex, 0, part.OffsetZ + part.ScaleX * ez, out float eu, out _, out float ew);
                        float hinge = alongX ? hu : hw, end = alongX ? eu : ew, endAway = face * (alongX ? ew : eu) - lampAway;
                        if ((hu - x) * (hu - x) + (hw - z) * (hw - z) > 4 * half * half || endAway <= wall) continue;
                        end = lampSide + (end - lampSide) * reach / endAway;
                        if (hinge < side) lo = Math.Max(lo, end); else hi = Math.Min(hi, end);
                    }
                    if (hi <= lo) continue;
                    float mid = 0.5f * (lo + hi);
                    doors.Add(new RoomDoor { X = alongX ? mid : x, Z = alongX ? z : mid, Top = lampY + Math.Min(near * (top - lampY), far * (top - lampY)), HalfW = 0.5f * (hi - lo) });
                }
                break;
            }
            return doors;
        }

        public static RoomLight[] Templates(IReadOnlyList<ObjectDef> defs, PartShapes shapes, out int[] start, out RoomOpening[] openings)
        {
            var first = new int[defs.Count + 1];
            for (int d = 0; d < defs.Count; d++) first[d + 1] = first[d] + Math.Max(1, defs[d].Variants);
            start = new int[first[defs.Count] + 1];
            var rooms = new List<RoomLight>();
            var open = new List<RoomOpening>();
            for (int d = 0; d < defs.Count; d++)
                for (int v = 0; v < first[d + 1] - first[d]; v++)
                {
                    start[first[d] + v] = rooms.Count;
                    for (int p = 0; p < defs[d].Parts.Count; p++)
                    {
                        var part = defs[d].Parts[p];
                        var from = shapes.Rooms[d][p];
                        if (from == null || v >= from.Length || from[v] == null) continue;
                        foreach (var one in from[v])
                        {
                            var r = one;
                            r.X = part.OffsetX + part.ScaleX * r.X;
                            r.Y = part.OffsetY + part.ScaleX * r.Y;
                            r.Z = part.OffsetZ + part.ScaleX * r.Z;
                            r.Scale = part.ScaleX;
                            r.First += open.Count;
                            rooms.Add(r);
                        }
                        open.AddRange(shapes.Openings[d][p][v]);
                    }
                }
            start[first[defs.Count]] = rooms.Count;
            openings = open.ToArray();
            return rooms.ToArray();
        }
    }
}
