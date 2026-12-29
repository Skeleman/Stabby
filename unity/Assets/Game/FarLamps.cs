using Stabby.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Stabby.Game
{
    public struct FarLampField
    {
        public float2 Centre, Half;
        public int Lamps, Entries, MostPerCell, UsedCells;
    }

    public struct FarLampSet
    {
        public const int CellsAcross = 128, Texels = 2, LampsPerRow = CellsAcross / Texels, MostPerCell = 255, MostEntries = 65536;
        public const float CellM = 8f;

        public NativeList<float4> Lamps;
        public NativeList<float> Cells;
        public NativeReference<FarLampField> Field;

        public static FarLampSet Create() => new FarLampSet
        {
            Lamps = new NativeList<float4>(Allocator.Persistent),
            Cells = new NativeList<float>(Allocator.Persistent),
            Field = new NativeReference<FarLampField>(Allocator.Persistent),
        };

        public void Dispose()
        {
            Lamps.Dispose();
            Cells.Dispose();
            Field.Dispose();
        }
    }

    [BurstCompile]
    struct FarLampJob : IJob
    {
        [ReadOnly] public NativeList<LightEmitter> Items;
        public FarLampSet Out;
        public float Clock, Sun, Quality;

        public void Execute()
        {
            Out.Lamps.Clear();
            Out.Cells.Clear();
            float2 lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < Items.Length; i++)
            {
                var e = Items[i];
                if (!e.Flame || e.Indoor || e.Sky || e.Slot.Free || e.ConeDeg > 0f || e.RangeM <= 0f) continue;
                float share = LightBudget.Spill(e.Slot, e.Thresholds.Scaled(Quality).Far, Sun);
                if (share <= 0f) continue;
                Out.Lamps.Add(new float4(e.Position, 1f / (e.RangeM * e.RangeM)));
                Out.Lamps.Add(new float4(e.Color * (e.Intensity * LightBudget.Flame(Sun, e.Dark) * e.Gain(Clock) * share), e.RangeM));
                lo = math.min(lo, e.Position.xz - e.RangeM);
                hi = math.max(hi, e.Position.xz + e.RangeM);
            }
            int lamps = Out.Lamps.Length / FarLampSet.Texels;
            var field = new FarLampField { Lamps = lamps };
            if (lamps > 0)
            {
                field.Centre = (lo + hi) * 0.5f;
                field.Half = (hi - lo) * 0.5f;
                Bin(lamps, ref field);
            }
            Out.Field.Value = field;
        }

        void Bin(int lamps, ref FarLampField field)
        {
            const int cells = FarLampSet.CellsAcross * FarLampSet.CellsAcross;
            var counts = new NativeArray<int>(cells, Allocator.Temp);
            var starts = new NativeArray<int>(cells, Allocator.Temp);
            for (int i = 0; i < lamps; i++) Visit(i, counts, starts, false);
            int total = 0;
            for (int c = 0; c < cells; c++)
            {
                int n = math.min(counts[c], FarLampSet.MostPerCell);
                if (total + n > FarLampSet.MostEntries) n = 0;
                starts[c] = total;
                counts[c] = n;
                total += n;
                field.MostPerCell = math.max(field.MostPerCell, n);
                if (n > 0) field.UsedCells++;
            }
            Out.Cells.Resize(cells + total, NativeArrayOptions.ClearMemory);
            for (int c = 0; c < cells; c++) Out.Cells[c] = starts[c] * 256 + counts[c];
            for (int i = 0; i < lamps; i++) Visit(i, counts, starts, true);
            field.Entries = total;
        }

        void Visit(int lamp, NativeArray<int> counts, NativeArray<int> starts, bool write)
        {
            float4 at = Out.Lamps[lamp * FarLampSet.Texels];
            float range = Out.Lamps[lamp * FarLampSet.Texels + 1].w;
            int2 lo = (int2)math.floor((at.xz - range) / FarLampSet.CellM), hi = (int2)math.floor((at.xz + range) / FarLampSet.CellM);
            for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    float2 near = math.clamp(at.xz, new float2(x, z) * FarLampSet.CellM, new float2(x + 1, z + 1) * FarLampSet.CellM);
                    if (math.distancesq(near, at.xz) >= range * range) continue;
                    int c = (z & FarLampSet.CellsAcross - 1) * FarLampSet.CellsAcross + (x & FarLampSet.CellsAcross - 1);
                    if (!write) { counts[c]++; continue; }
                    if (counts[c] == 0) continue;
                    counts[c]--;
                    Out.Cells[FarLampSet.CellsAcross * FarLampSet.CellsAcross + starts[c]++] = lamp;
                }
        }
    }

    public sealed class FarLampTextures
    {
        static readonly int LampsId = Shader.PropertyToID("_StabbyFarLamps"), CellsId = Shader.PropertyToID("_StabbyFarLampCells"), BoxId = Shader.PropertyToID("_StabbyFarLampBox");
        public static bool Off = GraphicsSwitches.Listed("farlamps");

        Texture2D lamps, cells;
        int shown = -1;

        public long Bytes => Size(lamps, 16) + Size(cells, 4);

        static long Size(Texture2D t, int texel) => t == null ? 0 : (long)t.width * t.height * texel;

        public void Show(in FarLampSet set, int published)
        {
            var f = set.Field.Value;
            if (Off || f.Lamps == 0) { Hide(); return; }
            if (shown == published) return;
            shown = published;
            Fill(ref lamps, LampsId, TextureFormat.RGBAFloat, set.Lamps.AsArray());
            Fill(ref cells, CellsId, TextureFormat.RFloat, set.Cells.AsArray());
            Shader.SetGlobalVector(BoxId, new Vector4(f.Centre.x, f.Centre.y, f.Half.x, f.Half.y));
        }

        public void Hide()
        {
            shown = -1;
            Shader.SetGlobalVector(BoxId, Vector4.zero);
        }

        public void Release()
        {
            Hide();
            if (lamps != null) Object.Destroy(lamps);
            if (cells != null) Object.Destroy(cells);
        }

        static void Fill<T>(ref Texture2D into, int id, TextureFormat format, NativeArray<T> from) where T : unmanaged
        {
            int rows = math.ceilpow2((from.Length + FarLampSet.CellsAcross - 1) / FarLampSet.CellsAcross);
            if (into == null || into.height < rows)
            {
                if (into != null) Object.Destroy(into);
                into = new Texture2D(FarLampSet.CellsAcross, rows, format, false, true) { name = "Stabby far lamps", filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
                Shader.SetGlobalTexture(id, into);
            }
            NativeArray<T>.Copy(from, into.GetRawTextureData<T>(), from.Length);
            into.Apply(false, false);
        }
    }
}
