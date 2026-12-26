using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class PoolSilt
    {
        const int Halvings = 24;
        public readonly int[] End;
        readonly int[] next;
        readonly float[] away;
        readonly int n;
        readonly MinHeap heap = new MinHeap();
        readonly List<int> cells = new List<int>();

        public PoolSilt(int n)
        {
            this.n = n;
            End = new int[n * n];
            next = new int[n * n];
            away = new float[n * n];
        }

        public void Mark(int[] stack, int[] recv, bool[] sea, float[] pool, float[] h)
        {
            foreach (int i in stack)
            {
                int r = recv[i];
                if (sea[i] || pool[i] <= h[i]) { End[i] = -1; continue; }
                int end = r != i && End[r] >= 0 ? End[r] : i;
                End[i] = end;
                next[i] = end == i ? -1 : next[end];
                if (end != i) next[end] = i;
            }
        }

        public float Settle(WorldConfig c, int end, float share, float[] pool, float[] h, float[] flux, Sediment sed)
        {
            double load = 0, room = 0;
            cells.Clear();
            for (int i = end; i >= 0; i = next[i])
            {
                cells.Add(i);
                load += flux[i];
                flux[i] *= share;
                room += pool[i] - h[i];
            }
            if (load <= 0) return 0;
            double area = c.CellMeters * c.CellMeters, rest = load, settling = load * share;
            float top = float.MaxValue;
            if (settling < room * area) top = Level(c, pool, h, flux, settling / area);
            foreach (int i in cells)
            {
                flux[i] = 0;
                float to = top == float.MaxValue ? pool[i] : Math.Min(pool[i], top - away[i]), fill = to - h[i];
                if (fill <= 0) continue;
                h[i] = to;
                rest -= fill * area;
                sed?.Add(i, fill, Sediment.SiltGrade);
            }
            return (float)Math.Max(0, rest);
        }

        float Level(WorldConfig c, float[] pool, float[] h, float[] flux, double volume)
        {
            float grade = c.PoolFanSlope, most = 0;
            foreach (int i in cells)
            {
                away[i] = flux[i] > 0 ? grade * (float)FMath.Pow(3 * flux[i] / (Math.PI * grade), 1.0 / 3) : -1;
                most = Math.Max(most, away[i]);
            }
            heap.Clear();
            foreach (int i in cells)
            {
                bool inlet = away[i] >= 0;
                away[i] = inlet ? most - away[i] : float.MaxValue;
                if (inlet) heap.Push(away[i], i);
            }
            int end = End[cells[0]];
            while (heap.Count > 0)
            {
                int i = heap.Pop(out float at);
                if (at > away[i]) continue;
                int x = i % n, y = i / n;
                for (int k = 0; k < 8; k++)
                {
                    int nx = x + Grid.DX[k], ny = y + Grid.DY[k];
                    if (nx < 0 || ny < 0 || nx >= n || ny >= n) continue;
                    int j = ny * n + nx;
                    float to = at + grade * c.CellMeters * Grid.Dist[k];
                    if (End[j] != end || to >= away[j]) continue;
                    away[j] = to;
                    heap.Push(to, j);
                }
            }
            float low = float.MaxValue, high = float.MinValue;
            foreach (int i in cells)
            {
                if (away[i] == float.MaxValue) continue;
                low = Math.Min(low, h[i] + away[i]);
                high = Math.Max(high, pool[i] + away[i]);
            }
            for (int pass = 0; pass < Halvings; pass++)
            {
                float mid = 0.5f * (low + high);
                double held = 0;
                foreach (int i in cells) held += Math.Max(0f, Math.Min(pool[i], mid - away[i]) - h[i]);
                if (held <= volume) low = mid;
                else high = mid;
            }
            return low;
        }
    }
}
