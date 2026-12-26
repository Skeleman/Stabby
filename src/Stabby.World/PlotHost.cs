using System.Collections.Generic;

namespace Stabby.World
{
    public abstract class PlotHost
    {
        public float LaneWidthM;
        public readonly List<ObjectInstance> Members = new List<ObjectInstance>();
        internal readonly List<FeatureEdit> Terraces = new List<FeatureEdit>();
        internal readonly List<(float x, float z, float r)> Approaches = new List<(float x, float z, float r)>();

        internal Dictionary<(float x, float z), ObjectInstance[]> Mates;

        public abstract float InsideGap(float x, float z);
        public bool Inside(float x, float z, float r) => InsideGap(x, z) >= r;
        public abstract bool AtNode(float x, float z);
        public abstract float SquareGap(float x, float z);
        public abstract float GateGap(float x, float z);
        public abstract float LaneGap(float x, float z, out float qx, out float qz);
        internal abstract float GapM(ObjectLibrary lib);
        internal virtual bool Boxed => false;
    }
}
