using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        Builder builder;

        class Builder
        {
            protected readonly ObjectField f;

            public Builder(ObjectField f) => this.f = f;

            public virtual TownPlan[] Plans() => f.townPlans;

            public virtual RoadSegment[] Roads() => f.roads;

            public virtual ObjectInstance[] Finds() => f.Vents();

            public virtual ObjectInstance[] Tolls() => f.tolls;

            public virtual void Town(int d, int chunk, List<ObjectInstance> list, ref int ordinal) { }

            public virtual void Crops(int d, int chunk, float x0, float z0, float sx, float sz, List<ObjectInstance> list, ref int ordinal) { }

            public virtual void Works(int d, int chunk, List<ObjectInstance> list, ref int ordinal) { }

            public virtual void RoadSites(int d, int chunk, List<ObjectInstance> list, ref int ordinal) { }
        }

        sealed class Settler : Builder
        {
            public Settler(ObjectField f) : base(f) { }

            public override TownPlan[] Plans() => f.TownPlans();

            public override RoadSegment[] Roads() => f.Roads();

            public override ObjectInstance[] Finds() => f.Discoveries();

            public override ObjectInstance[] Tolls() => f.TollHouses();

            public override void Town(int d, int chunk, List<ObjectInstance> list, ref int ordinal) => f.EmitTown(d, chunk, list, ref ordinal);

            public override void Crops(int d, int chunk, float x0, float z0, float sx, float sz, List<ObjectInstance> list, ref int ordinal) => f.EmitCrops(d, chunk, x0, z0, sx, sz, list, ref ordinal);

            public override void Works(int d, int chunk, List<ObjectInstance> list, ref int ordinal)
            {
                if (d == f.BridgeDef()) f.EmitBridges(d, chunk, list, ref ordinal);
                else if (d == f.TollDef() || d == f.BarrierDef()) f.EmitTolls(d, chunk, list, ref ordinal);
                else if (d == f.PadWorkDef()) f.EmitPadWorks(d, chunk, list, ref ordinal);
                else if (d == f.StairDef()) f.EmitStairs(d, chunk, list, ref ordinal);
                else if (d == f.WalkwayDef()) f.EmitWalkways(d, chunk, list, ref ordinal);
                else f.EmitGradeSteps(d, chunk, list, ref ordinal);
            }

            public override void RoadSites(int d, int chunk, List<ObjectInstance> list, ref int ordinal) => f.EmitRoadSites(d, chunk, list, ref ordinal);
        }
    }
}
