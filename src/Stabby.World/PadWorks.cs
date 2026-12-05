using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float PadWallWide = 1.5f, PadWallBuryM = 0.3f, PadWallProbeM = 0.25f, PadSpoilM = 0.9f, PadSpoilInM = 0.35f;
        public const int PadSpoilVariant = 5;

        int padWorkDef = -2;
        ObjectInstance[][] padWorkBins;
        readonly object padWorkLock = new object();

        public int PadWorkDef()
        {
            int d = padWorkDef;
            if (d != -2) return d;
            return padWorkDef = lib.Objects.FindIndex(o => o.Parts.Count > 0 && o.Parts[0].Shape == ObjectPart.PadWork);
        }

        void EmitPadWorks(int d, int chunk, List<ObjectInstance> list, ref int ordinal)
        {
            foreach (var bin in new[] { PadWorkBins()[chunk], StairWalls(chunk) })
                if (bin != null)
                    foreach (var m in bin)
                    {
                        var o = m;
                        o.Id = ObjectIds.Make(chunk, d, ordinal++);
                        list.Add(o);
                    }
        }

        ObjectInstance[][] PadWorkBins()
        {
            var found = padWorkBins;
            if (found != null) return found;
            lock (padWorkLock)
            {
                if (padWorkBins != null) return padWorkBins;
                var lists = new List<ObjectInstance>[across * across];
                int d = PadWorkDef();
                float span = WorldChunks.Size * cm;
                var rng = Rng.Stream(w.Config.Seed, "pad-works");
                foreach (var e in works) PadWorks(e, d, ref rng, (o) =>
                {
                    if (o.X < 0 || o.Z < 0 || o.X >= worldM || o.Z >= worldM) return;
                    int c = Math.Min(across - 1, (int)(o.Z / span)) * across + Math.Min(across - 1, (int)(o.X / span));
                    (lists[c] ?? (lists[c] = new List<ObjectInstance>())).Add(o);
                });
                var bins = new ObjectInstance[across * across][];
                for (int c = 0; c < lists.Length; c++) if (lists[c] != null) bins[c] = lists[c].ToArray();
                return padWorkBins = bins;
            }
        }

        void PadWorks(in FeatureEdit e, int d, ref Rng rng, Action<ObjectInstance> add)
        {
            float ex = e.Bx - e.Ax, ez = e.Bz - e.Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
            float ux = len > 0 ? ex / len : 1f, uz = len > 0 ? ez / len : 0f;
            float cx = 0.5f * (e.Ax + e.Bx), cz = 0.5f * (e.Az + e.Bz), half = 0.5f * len, steep = FeatureEdit.PadSteepM;
            int cuts = e.PadCuts, fills = e.PadFills, style = Math.Max(0, Math.Min(PadSpoilVariant - 1, e.PadStyle));
            for (int side = 0; side < 4; side++)
            {
                bool along = side < 2;
                float sign = (side & 1) == 0 ? -1f : 1f;
                float ox = along ? sign * -uz : sign * ux, oz = along ? sign * ux : sign * uz;
                float tx = along ? ux : -uz, tz = along ? uz : ux;
                float th = (float)Math.Atan2(ox, oz), qy = (float)Math.Sin(0.5f * th), qw = (float)Math.Cos(0.5f * th);
                float reach = along ? e.W : half;
                float lo = along ? -half : -e.W, hi = along ? half : e.W;
                if (along)
                {
                    if ((fills & 4) != 0) lo -= steep;
                    if ((fills & 8) != 0) hi += steep;
                }
                float mid = 0.5f * (lo + hi), length = hi - lo;
                if ((fills & (1 << side)) != 0)
                {
                    float foot = reach + steep, deep = 0;
                    for (int k = 0; k < 5; k++)
                    {
                        float t = lo + length * k / 4f;
                        float px = cx + ox * (foot + PadWallProbeM) + tx * t, pz = cz + oz * (foot + PadWallProbeM) + tz * t;
                        deep = Math.Max(deep, PadTop(e, ux, uz, cx, cz, len, px, pz) - GroundAt(detail, cm, px, pz));
                    }
                    float target = deep + PadWallBuryM;
                    int count = Math.Max(1, (int)(length / (PadWallWide * target)));
                    float size = Math.Max(target, length / (PadWallWide * count));
                    for (int k = 0; k < count; k++)
                    {
                        float t = mid + length * ((k + 0.5f) / count - 0.5f);
                        float px = cx + ox * foot + tx * t, pz = cz + oz * foot + tz * t;
                        add(new ObjectInstance { Def = d, Variant = style, Size = size, X = px, Y = PadTop(e, ux, uz, cx, cz, len, px, pz), Z = pz, Qy = qy, Qw = qw });
                    }
                }
                if ((cuts & (1 << side)) != 0)
                {
                    float inner = reach - PadSpoilInM;
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float t = mid + k * length * rng.Range(0.2f, 0.4f);
                        float px = cx + ox * inner + tx * t, pz = cz + oz * inner + tz * t;
                        float spin = rng.Range(0f, 2f * (float)Math.PI);
                        add(new ObjectInstance { Def = d, Variant = PadSpoilVariant, Size = PadSpoilM * rng.Range(0.8f, 1.15f), X = px, Y = PadTop(e, ux, uz, cx, cz, len, px, pz), Z = pz, Qy = (float)Math.Sin(0.5f * spin), Qw = (float)Math.Cos(0.5f * spin) });
                    }
                }
            }
        }

        static float PadTop(in FeatureEdit e, float ux, float uz, float cx, float cz, float len, float x, float z)
        {
            float along = (x - cx) * ux + (z - cz) * uz;
            return e.Ay + (e.By - e.Ay) * (len > 0 ? Math.Max(0f, Math.Min(1f, 0.5f + along / len)) : 0.5f);
        }
    }
}
