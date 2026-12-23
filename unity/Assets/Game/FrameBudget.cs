namespace Stabby.Game
{
    public struct FrameBudget
    {
        public const int CreatureEntities = 768;
        public const int InstanceUploadBytes = 512 << 10;
        public const int SurfaceUploadBytes = 2 << 20;
        public const int WarmMaterials = 1;

        public int Limit, Spent;

        public FrameBudget(int limit)
        {
            Limit = limit;
            Spent = 0;
        }

        public bool Take(int cost)
        {
            if (Spent > 0 && Spent + cost > Limit) return false;
            Spent += cost;
            return true;
        }

        public bool TakeEntities(int cost)
        {
            if (Spent > 0 && Spent + cost > Limit) return false;
            if (!Entities(cost)) return false;
            Spent += cost;
            return true;
        }

        public const int FrameEntities = 8000;
        static int frame = -1, entities;

        static bool Entities(int cost)
        {
            int f = UnityEngine.Time.frameCount;
            if (f != frame) { frame = f; entities = 0; }
            if (entities > 0 && entities + cost > FrameEntities) return false;
            entities += cost;
            return true;
        }
    }
}
