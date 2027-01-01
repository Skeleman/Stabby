using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float PadWallBuryM = 0.3f, PadWallProbeM = 0.25f, PadSpoilM = 0.9f, PadSpoilReach = 0.6f, PadSpoilInM = 0.1f;
        public const int PadSpoilVariant = Structures.PadSpoil;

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
                        o.Id = ObjectIds.Make(chunk, lib.Objects[d].Key, ordinal++);
                        list.Add(o);
                    }
        }

        ObjectInstance[][] PadWorkBins()
        {
            EdgeWorks();
            return padWorkBins;
        }
    }
}
