using System;

namespace Stabby.World
{
    public struct StructureStair
    {
        public float X0, Z0, X1, Z1, Y0, Y1, HalfW, Rise, Run;
        public bool Ladder;

        public bool Over(float x, float z, float edge)
        {
            float dx = X1 - X0, dz = Z1 - Z0, len = (float)Math.Sqrt(dx * dx + dz * dz);
            float t = ((x - X0) * dx + (z - Z0) * dz) / len, side = Math.Abs((x - X0) * dz - (z - Z0) * dx) / len;
            return t > -edge && t < len + edge && side < HalfW + edge;
        }
    }

    public static partial class Structures
    {
        const float StoreyRise = Plate - Fy, StairRun = 0.25f, StairWide = 1.3f, StairFoot = 1.35f, StairFront = 0.1f, BannisterHigh = 0.9f, RailSolid = 0.03f, SlabDeep = 0.2f, SlabProud = 0.02f;
        const int FlightSteps = 12;

        static float StairLength(int steps, float run) => (steps - 1) * run;

        static Frame StairAt(in Frame f, float hx, float side, float foot) => f.Child(side * (hx - WallInner - 0.5f * StairWide), Fy, foot, -1, 0, 0, 0);

        static void Flight(StructureLayout l, ulong key, in Frame t, float open, float wide, int steps, float run, float rise, int lower, int upper)
        {
            float step = rise / steps, len = StairLength(steps, run), edge = 0.5f * wide;
            for (int i = 0; i < steps - 1; i++)
            {
                float y = (i + 1) * step, z = run * (i + 0.5f);
                Box(l, key, t, 0, y - 0.05f, z - 0.015f, wide, 0.05f, run + 0.03f, Plank, GX);
                Box(l, key, t, 0, i * step, run * i + 0.0125f, wide - 0.02f, step - 0.05f, 0.025f, Plank, GX);
                Box(l, key, t, open * (edge - 0.02f), 0, z, 0.03f, y - 0.05f, run, Plank, GV);
                Solid(l, t, l.Columns.Count, 0, z, edge, 0.5f * run, -0.05f, y);
            }
            Box(l, key, t, 0, 0, len + 0.0125f, wide, rise - 0.04f, 0.025f, Plank, GV);
            Box(l, key, t, open * (edge + 0.01f), step + BannisterHigh, 0.5f * (steps - 1) * run, 0.06f, (steps - 2) * step, 0.1f, Timber, GV, 0, 0, 1, 0, 0, run / step);
            for (int i = 0; i < steps - 1; i += 3)
            {
                int last = Math.Min(steps - 1, i + 3);
                Box(l, key, t, open * (edge + 0.01f), i * step, run * (i + 0.5f), 0.07f, BannisterHigh + step, 0.07f, Timber, GV);
                Solid(l, t, l.Columns.Count, open * (edge + RailSolid), 0.5f * run * (i + last), RailSolid, 0.5f * run * (last - i), -0.05f, last * step + BannisterHigh);
            }
            StairWay(l, t, wide, steps, run, rise, lower, upper, false);
        }

        static void StairWay(StructureLayout l, in Frame t, float wide, int steps, float run, float rise, int lower, int upper, bool ladder)
        {
            if (t.Lo > 0) return;
            float len = StairLength(steps, run);
            var a = t.Child(0, 0, 0);
            var b = t.Child(0, rise, len);
            l.Stairs.Add(new StructureStair { X0 = a.X, Z0 = a.Z, X1 = b.X, Z1 = b.Z, Y0 = a.Y, Y1 = b.Y, HalfW = 0.5f * t.U * wide, Rise = t.U * rise / steps, Run = t.U * run, Ladder = ladder });
            if (upper < 0) return;
            Portal(l, t.Child(0, 0, 0.5f * len), 0, rise, 0.5f * wide, 0.5f * len, PortalStair);
            var p = l.Portals[l.Portals.Count - 1];
            p.RoomA = (byte)lower;
            p.RoomB = (byte)upper;
            l.Portals[l.Portals.Count - 1] = p;
        }

        static void UpperFloor(StructureLayout l, ulong key, in Frame f, float hx, float hz, float side, float foot, float length)
        {
            var g = f.Child(0, 0, 0, 1, 0, 0, 0);
            float inner = hx - WallInner - StairWide, z0 = foot - length, z1 = foot + StairFront, mx = hx - 0.05f, mz = hz - 0.05f, y = Plate + SlabProud;
            void Slab(float ax, float bx, float az, float bz)
            {
                if (bx - ax < 0.02f || bz - az < 0.02f) return;
                float cx = side * 0.5f * (ax + bx), cz = 0.5f * (az + bz);
                Box(l, key, g, cx, y - 0.06f, cz, bx - ax, 0.06f, bz - az, Plank, GX);
                Solid(l, g, l.Columns.Count, cx, cz, 0.5f * (bx - ax), 0.5f * (bz - az), y - 0.06f - SlabDeep + 0.04f, y);
            }
            Slab(-mx, mx, -mz, z0);
            Slab(-mx, mx, z1, mz);
            Slab(-mx, inner, z0, z1);
            for (float x = -hx + 0.25f; x < hx; x += 0.5f)
            {
                bool cut = side * x > inner - 0.07f;
                if (!cut) { Box(l, key, g, x, Plate - SlabDeep, 0, 0.14f, 0.16f, 2 * mz, Timber, GZ); continue; }
                Box(l, key, g, x, Plate - SlabDeep, 0.5f * (z0 - mz), 0.14f, 0.16f, z0 + mz, Timber, GZ);
                Box(l, key, g, x, Plate - SlabDeep, 0.5f * (z1 + mz), 0.14f, 0.16f, mz - z1, Timber, GZ);
            }
            float rx = side * (inner - RailSolid), wall = hx - WallInner - 0.1f;
            Box(l, key, g, rx, y + BannisterHigh - 0.06f, 0.5f * (z0 + z1), 0.07f, 0.06f, z1 - z0 + 0.07f, Timber, GZ);
            Box(l, key, g, rx, y + 0.5f * BannisterHigh - 0.05f, 0.5f * (z0 + z1), 0.04f, 0.05f, z1 - z0, Timber, GZ);
            int posts = Math.Max(2, (int)Math.Ceiling((z1 - z0) / 0.95f));
            for (int i = 0; i <= posts; i++) Box(l, key, g, rx, y, z0 + (z1 - z0) * i / posts, 0.07f, BannisterHigh - 0.06f, 0.07f, Timber, GV);
            Box(l, key, g, side * 0.5f * (inner + wall), y + BannisterHigh - 0.06f, z1 + RailSolid, wall - inner, 0.06f, 0.07f, Timber, GX);
            Box(l, key, g, side * 0.5f * (inner + wall), y + 0.5f * BannisterHigh - 0.05f, z1 + RailSolid, wall - inner, 0.05f, 0.04f, Timber, GX);
            Box(l, key, g, side * (wall - 0.04f), y, z1 + RailSolid, 0.07f, BannisterHigh - 0.06f, 0.07f, Timber, GV);
            Solid(l, g, l.Columns.Count, rx, 0.5f * (z0 + z1), RailSolid, 0.5f * (z1 - z0), Plate - 0.1f, y + BannisterHigh);
            Solid(l, g, l.Columns.Count, side * 0.5f * (inner + wall), z1 + RailSolid, 0.5f * (wall - inner), RailSolid, Plate - 0.1f, y + BannisterHigh);
        }

        static void Storey(StructureLayout l, ulong key, in Frame f, float hx, float hz, float roomHz, float dy, float side, float foot, float dx)
        {
            int lower = l.Rooms.Count - 1;
            Room(l, f, hx - WallInner, roomHz - WallInner, Plate, Plate + dy, l.Rooms[lower].Floor + 1);
            Climb(l, key, f, hx, hz, side, foot, lower, lower + 1);
            Lane(l, f, dx, hz - DoorLaneM, side * (hx - WallInner - 0.5f * StairWide), foot + 0.5f * StairFoot, Fy);
        }

        static void Climb(StructureLayout l, ulong key, in Frame f, float hx, float hz, float side, float foot, int lower, int upper)
        {
            int start = l.Pieces.Count;
            Flight(l, key, StairAt(f, hx, side, foot), side, StairWide, FlightSteps, StairRun, StoreyRise, lower, upper);
            if (upper < 0) l.Inside.Add((start, l.Pieces.Count, InsideFurnish));
            UpperFloor(l, key, f, hx, hz, side, foot, StairLength(FlightSteps, StairRun));
            if (upper >= 0) l.Inside.Add((start, l.Pieces.Count, InsideFurnish));
        }

        static void Bed(StructureLayout l, ulong key, in Frame b, float bottom)
        {
            Slot(l, b.Child(0, 0, 0, 0, 1), SlotBed);
            Box(l, key, b, 0, 0, 0, 0.8f, 0.4f, 1.9f, Plank, GZ);
            Box(l, key, b, 0, 0.4f, 0.1f, 0.72f, 0.1f, 1.6f, Cloth, GZ);
            Box(l, key, b, 0, 0.4f, -0.75f, 0.5f, 0.14f, 0.3f, Cloth, GX);
            Col(l, b, 0, 0, 0.5f, bottom, 0.5f);
        }

        static void Bedroom(StructureLayout l, ulong key, ref Rng rng, in Frame f, float hx, float hz, float side)
        {
            var g = f.Child(0, Plate + SlabProud, 0, 1, 0, 0, 0);
            Bed(l, key, g.Child(side * (hx - 0.7f), 0, hz - 1.2f, -1, 0), -0.05f);
            var c = g.Child(side * (hx - 0.55f), 0, -hz + 0.6f);
            Crate(l, rng.NextU64(), c);
            Slot(l, c, SlotCrate);
        }

        static void PlaceCrate(StructureLayout l, ref Rng rng, in Frame r, params (float X, float Z)[] at)
        {
            float need = CrateR + BodyRoom(r);
            int best = 0;
            while (best < at.Length - 1 && LaneGap(l, r, at[best].X, at[best].Z) < need) best++;
            var c = r.Child(at[best].X, Fy, at[best].Z);
            Crate(l, rng.NextU64(), c);
            Slot(l, c, SlotCrate);
        }
    }
}
