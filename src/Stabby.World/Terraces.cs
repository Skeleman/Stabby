using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float TerraceShare = 0.4f, TerraceFrom = 0.1f, TerraceTo = 0.2f, DoorSunkM = 0.3f;
        public const float DoorFallM = (DoorSteps - 2) * StairRiseM;

        float TerraceSlope(int landmark)
        {
            var r = new Rng(Rng.Mix(Rng.Stream(w.Config.Seed, "town-terraces").NextU64() ^ ((ulong)(landmark + 1) * 0x9E3779B97F4A7C15UL)));
            return r.Range(0f, 1f) < TerraceShare ? r.Range(TerraceFrom, TerraceTo) : 0f;
        }

        bool Terrace(TownPlan plan, in ObjectInstance o)
        {
            float r = footprint[o.Def] * o.Size;
            foreach (var e in plan.Terraces)
                if (e.PadGap(o.X, o.Z, out _) - r < PadWallM) return false;
            if (!IsHouse(o.Def)) return true;
            SeatRange(detail, cm, seats[o.Def], o, out float lo, out float hi);
            if (hi - lo <= Structures.SeatM) return true;
            if (!SeatPlot(o, out var plot)) return false;
            foreach (var m in plan.Members) plot.T = Math.Min(plot.T, plot.PadGap(m.X, m.Z, out _) - footprint[m.Def] * m.Size);
            plot.T = Math.Min(plot.T, LaneRoom(plan, plot));
            if (plot.T < PadWallM) return false;
            float door = DoorGround(plot, o);
            if (door - plot.Ay > DoorSunkM || plot.Ay - door > DoorFallM) return false;
            int work = PadWork(plot, (x, z) => GroundAt(detail, cm, x, z));
            if (work > 0) plot.F = work | 1 << 8;
            var made = new List<FeatureEdit>();
            if (!Features.Pad(w, detail, plot, PadCapM, Array.FindAll(edits, f => f.Shape != FeatureEdit.Boulder && f.Shape != FeatureEdit.Spring && f.Shape != FeatureEdit.Vault), made)) return false;
            plan.Terraces.Add(made[0]);
            return true;
        }

        static float LaneRoom(TownPlan plan, in FeatureEdit plot)
        {
            float clear = Math.Max(RoadHalfM, 0.5f * plan.LaneWidthM) + PadRoadM, room = float.MaxValue;
            foreach (var (x, z) in PadRim(plot)) room = Math.Min(room, Math.Min(plan.LaneGap(x, z, out _, out _), plan.GateGap(x, z)) - clear);
            return room;
        }

        static IEnumerable<(float x, float z)> PadRim(FeatureEdit plot)
        {
            float ex = plot.Bx - plot.Ax, ez = plot.Bz - plot.Az, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = ex / len, uz = ez / len;
            float cx = 0.5f * (plot.Ax + plot.Bx), cz = 0.5f * (plot.Az + plot.Bz), half = 0.5f * len;
            for (int k = 0; k < 16; k++)
            {
                float s = (k & 3) / 3f * 2f - 1f, a = k < 8 ? s * half : (k < 12 ? -half : half), b = k < 4 ? -plot.W : k < 8 ? plot.W : s * plot.W;
                yield return (cx + ux * a - uz * b, cz + uz * a + ux * b);
            }
        }

        float DoorGround(in FeatureEdit plot, in ObjectInstance o)
        {
            Rotate(o, 0, 0, 1, out float fx, out _, out float fz);
            float ahead = plot.W + PadProbeM;
            return GroundAt(detail, cm, 0.5f * (plot.Ax + plot.Bx) + fx * ahead, 0.5f * (plot.Az + plot.Bz) + fz * ahead);
        }
    }
}
