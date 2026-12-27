using System.Collections.Generic;
using Stabby.World;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace Stabby.Game
{
    public partial class ObjectViewSystem
    {
        struct HideTile
        {
            public long Key;
            public int Def;
        }

        NativeParallelHashSet<ulong> hidden;
        NativeList<HideTile> hideTiles;

        bool Hidden(ulong id) => hidden.IsCreated && hidden.Contains(id);

        bool[] kindHidden;

        bool KindHidden(int def) => kindHidden != null && kindHidden[def];

        void HideKinds()
        {
            kindHidden = null;
            var names = GraphicsSwitches.HiddenKinds;
            if (names.Length == 0) return;
            kindHidden = new bool[lib.Objects.Count];
            var unknown = new List<string>(names);
            for (int d = 0; d < kindHidden.Length; d++)
                if (System.Array.IndexOf(names, lib.Objects[d].Id) >= 0)
                {
                    kindHidden[d] = true;
                    unknown.Remove(lib.Objects[d].Id);
                }
            Debug.Log($"Object kinds hidden: {string.Join(", ", names)}{(unknown.Count > 0 ? "; unknown: " + string.Join(", ", unknown) : "")}");
        }

        Mesh[] ShownMeshes()
        {
            if (kindHidden == null) return meshes;
            var shown = (Mesh[])meshes.Clone();
            for (int d = 0; d < kindHidden.Length; d++)
                if (kindHidden[d])
                    for (int p = 0; p < meshBase[d].Length; p++)
                        System.Array.Clear(shown, meshBase[d][p] * Stride, lib.Objects[d].Variants * Stride);
            return shown;
        }

        void DisposeHidden()
        {
            if (hidden.IsCreated) hidden.Dispose();
            if (hideTiles.IsCreated) hideTiles.Dispose();
        }

        public int HiddenCount => hidden.IsCreated ? hidden.Count() : 0;

        public void Hide(ObjectInstance o)
        {
            if (!hidden.IsCreated) hidden = new NativeParallelHashSet<ulong>(64, Allocator.Persistent);
            if (!hidden.Add(o.Id) || tile == null || o.Def >= lib.Objects.Count) return;
            if (!hideTiles.IsCreated) hideTiles = new NativeList<HideTile>(8, Allocator.Persistent);
            hideTiles.Add(new HideTile { Key = KeyOf(o), Def = o.Def });
        }

        void DespawnHidden()
        {
            if (!hideTiles.IsCreated || hideTiles.Length == 0) return;
            var doomed = new NativeList<Entity>(Allocator.Temp);
            foreach (var h in hideTiles)
            {
                if (!spawned.Contains(h.Key)) continue;
                int before = doomed.Length;
                if (tileEntities.TryGetFirstValue(h.Key, out var e, out var it))
                    do doomed.Add(e); while (tileEntities.TryGetNextValue(out e, ref it));
                tileEntities.Remove(h.Key);
                spawned.Remove(h.Key);
                liveByDef[h.Def] -= doomed.Length - before + (instances?.Kill(h.Key) ?? 0);
                liveEntities -= doomed.Length - before;
            }
            hideTiles.Clear();
            if (doomed.Length > 0) EntityManager.DestroyEntity(doomed.AsArray());
            doomed.Dispose();
        }
    }
}
