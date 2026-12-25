using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        const float AdobePier = 0.8f, AdobePierOut = 0.06f;

        static void DoorLeaf(StructureLayout l, ulong key, ref Rng rng, in Frame leaf, float h)
        {
            int start = l.Pieces.Count;
            float k = h / 2.08f;
            for (int p = 0; p < 5; p++) Box(l, key, leaf, 0.108f + 0.216f * p, 0, 0, 0.21f, h + rng.Range(-0.01f, 0), 0.05f, Plank, GV);
            for (int p = 0; p < 3; p++) Box(l, key, leaf, 0.54f, (0.25f + 0.75f * p) * k, -0.045f, 1.0f, 0.12f, 0.04f, Timber, GX);
            for (int p = 0; p < 2; p++) Box(l, key, leaf, 0.48f, (0.45f + 1.15f * p) * k, 0.035f, 0.92f, 0.05f, 0.015f, Iron, GX);
            Box(l, key, leaf, 0.92f, 1.0f * k, 0.04f, 0.06f, 0.1f, 0.02f, Iron, GX);
            l.Inside.Add((start, l.Pieces.Count, InsideDoor));
        }

        static void Slab(StructureLayout l, ulong key, in Frame w, float x, float sx, float y0, float y1, float wt, float arris = 0.18f)
        {
            float h0 = wt + 0.55f, da = 0.36f - 0.12f * (y0 + 0.3f) / h0, db = 0.36f - 0.12f * (y1 + 0.3f) / h0, h = y1 - y0;
            float t = (da - db) / (2 * h), sz = 0.5f * (da + db);
            Box(l, key, w, x, y0, -0.14f + 0.5f * sz, sx, h, sz, Plaster, GX, 0, 1, 1, 0, 0, -t, t, arris);
        }

        static void Bulge(StructureLayout l, ulong key, in Frame w, float x, float sx, float y0, float y1, float z0, float d0, float d1, int m, float arris)
        {
            float h = y1 - y0, t = (d0 - d1) / (2 * h), sz = 0.5f * (d0 + d1);
            Box(l, key, w, x, y0, z0 + 0.5f * sz, sx, h, sz, m, GX, 0, 1, 1, 0, 0, -t, t, arris);
        }

        static void AdobeWall(StructureLayout l, ulong key, ref Rng rng, ref Rng ar, in Frame w, float len, int[] kind, float wt, float head, bool flip = false)
        {
            int n = kind.Length;
            head = Math.Max(2.57f, head);
            float h = 0.5f * len, top = wt + 0.5f, e = h - 0.3f, x = -e;
            for (int i = 0; i < n; i++)
            {
                float mid = -h + len * (i + 0.5f) / n;
                if (kind[i] == 1)
                {
                    Slab(l, key, w, 0.5f * (x + mid - 0.55f), mid - 0.55f - x, -0.3f, top, wt);
                    x = mid + 0.55f;
                    Slab(l, key, w, mid, 1.1f, head, top, wt);
                    AdobeDoor(l, key, ref rng, w, mid, head, flip);
                }
                else if (kind[i] == 2) AdobeWindow(l, key, ref ar, w, mid, wt);
            }
            Slab(l, key, w, 0.5f * (x + e), e - x, -0.3f, top, wt);
        }

        static void AdobeDoor(StructureLayout l, ulong key, ref Rng rng, in Frame w, float mid, float head, bool flip)
        {
            Box(l, key, w, mid, -0.3f, 0.04f, 1.1f, 0.85f, 0.36f, Stone, GX, 0, 1);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(l, key, w, mid + s * 0.47f, head - 0.32f, 0.02f, 0.16f, 0.32f, 0.26f, Plaster, GX, 0, 1);
                Box(l, key, w, mid + s * 0.33f, head - 0.15f, 0.02f, 0.12f, 0.15f, 0.26f, Plaster, GX, 0, 1);
            }
            DoorLeaf(l, key, ref rng, Hinge(w, mid, 0.55f, flip), head - 0.89f);
            Fill(l, key, w, mid, 0.55f, 0, 1.1f, head - 0.55f, 1, 1);
            Portal(l, w, mid, 0.5f * (head + 0.55f), 0.55f, 0.5f * (head - 0.55f), PortalDoor);
        }

        static void AdobeWindow(StructureLayout l, ulong key, ref Rng ar, in Frame w, float mid, float wt)
        {
            if (ar.NextFloat() < 0.4f)
            {
                Box(l, key, w, mid, 1.5f, 0.17f, 0.9f, 0.6f, 0.12f, Adobe, GX, 0, 1);
                Round(l, key, w, mid, 1.65f, 0.17f, 0.12f, 0.9f, 0.9f, Adobe, GX, RoundLog, 0, 1, 0, 1);
                Pane(l, key, w, mid, 1.6f, 0.235f, 0.62f, 0.5f, 0, 1);
                PaneArch(l, key, w, mid, 1.79f, 0.235f, 0.62f, 0, 1);
                Portal(l, w, mid, 2.005f, 0.31f, 0.405f, PortalWindow);
                Box(l, key, w, mid, 1.6f, 0.25f, 0.04f, 0.81f, 0.03f, Timber, GV, 0, 0);
                Box(l, key, w, mid, 1.42f, 0.2f, 0.8f, 0.08f, 0.2f, Timber, GX, 0, 0);
            }
            else
            {
                Round(l, key, w, mid, 1.525f, 0.17f, 0.12f, 0.95f, 0.95f, Adobe, GX, RoundLog, 0, 1, 0, 1);
                PaneArch(l, key, w, mid, 1.66f, 0.235f, 0.68f, 0, 1);
                Portal(l, w, mid, 2.0f, 0.34f, 0.34f, PortalWindow);
                Box(l, key, w, mid, 1.66f, 0.25f, 0.04f, 0.68f, 0.03f, Timber, GV, 0, 0);
                Box(l, key, w, mid, 1.98f, 0.25f, 0.68f, 0.04f, 0.03f, Timber, GX, 0, 0);
                Box(l, key, w, mid, 1.49f, 0.2f, 0.8f, 0.08f, 0.16f, Timber, GX, 0, 0);
            }
            if (wt > Plate + 0.5f)
            {
                Round(l, key, w, mid, 3.35f, 0.15f, 0.1f, 0.7f, 0.7f, Adobe, GX, RoundLog, 0, 1, 0, 1);
                PaneArch(l, key, w, mid, 3.45f, 0.205f, 0.5f, 0, 1);
                Portal(l, w, mid, 3.7f, 0.25f, 0.25f, PortalWindow);
            }
        }

        static void Brace(StructureLayout l, ulong key, in Frame w, float x, float y)
        {
            Box(l, key, w, x, y - 0.75f, 0.26f, 0.16f, 0.4f, 0.16f, Timber, GV, 0, 1, 1, 0, 0, 0.45f);
            Box(l, key, w, x, y - 0.38f, 0.59f, 0.16f, 0.38f, 0.2f, Timber, GV, 0, 1, 1, 0, 0, 1.37f);
        }

        static void Fin(StructureLayout l, ulong key, in Frame w, float x)
        {
            float[] ys = { -0.3f, 1.2f, 2.3f, 3.1f }, ds = { 0.65f, 0.55f, 0.32f, 0.08f };
            for (int i = 0; i < 3; i++) Bulge(l, key, w, x, 0.3f, ys[i], ys[i + 1] + (i < 2 ? 0.05f : 0), 0.1f, ds[i], ds[i + 1], Plaster, 0.12f);
            Col(l, w, x, 0.4f, 0.3f, -0.35f, 2.0f);
        }

        static void AdobeTrim(StructureLayout l, ulong key, in Frame f, in Frame front, in Frame back, in Frame east, in Frame west, float hx, float hz, float dx, int plan, float sc, int[] kb, int bdoor, float wt)
        {
            for (int i = 0; i < 4; i++)
            {
                float px = ((i & 1) == 0 ? -1 : 1) * (hx + AdobePierOut), pz = ((i & 2) == 0 ? -1 : 1) * (hz + AdobePierOut);
                Box(l, key, f, px, -0.3f, pz, AdobePier, wt + 1.15f, AdobePier, Plaster, GX, 0, 1, 1, 0, 0, 0, 0, 0.3f);
                Col(l, f, px, pz, 0.4f, -0.35f, wt + 0.85f);
            }
            for (int s = -1; s <= 1; s += 2)
                if (plan != 3 || s != -sc)
                    for (int k = -1; k <= 1; k += 2) Fin(l, key, s > 0 ? east : west, k * 0.75f);
            int n = kb.Length;
            float h = hx, e = hx - 0.48f;
            for (int i = 1; i < n; i++)
            {
                float x = -h + 2 * h * i / n;
                if (i == bdoor || i == bdoor + 1 && bdoor >= 0 || Math.Abs(x) < 0.3f || Math.Abs(Math.Abs(x) - e) < 0.3f) continue;
                Fin(l, key, back, -x);
            }
            if (plan == 2) Gallery(l, key, front, hx, dx);
            else Canopy(l, key, front, dx);
        }

        static void Canopy(StructureLayout l, ulong key, in Frame w, float dx)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Box(l, key, w, dx + s * 0.62f, 3.1f, 0.525f, 0.14f, 0.16f, 0.95f, Timber, GZ, 0, 1);
                Brace(l, key, w, dx + s * 0.62f, 3.1f);
            }
            Box(l, key, w, dx, 3.3f, 0.4f, 1.5f, 0.3f, 0.24f, Plank, GX, 0, 1, 1, 0, 0, -2);
            Box(l, key, w, dx, 3.26f, 0.83f, 1.6f, 0.08f, 0.4f, Plank, GX, 0, 1);
            Box(l, key, w, dx, 3.2f, 1.02f, 1.7f, 0.14f, 0.08f, Timber, GX, 0, 1);
        }

        static void Gallery(StructureLayout l, ulong key, in Frame w, float hx, float dx)
        {
            float a = hx - 0.4f;
            Box(l, key, w, 0, 3.2f, 0.6f, 2 * a, 0.1f, 1.0f, Plank, GX, 0, 1);
            Box(l, key, w, 0, 3.1f, 1.08f, 2 * a, 0.18f, 0.1f, Timber, GX, 0, 1);
            int k = Math.Max(2, (int)Math.Round(2 * (a - 0.2f) / 1.3f) + 1);
            for (int i = 0; i < k; i++)
            {
                float x = -(a - 0.2f) + 2 * (a - 0.2f) * i / (k - 1);
                Box(l, key, w, x, 3.04f, 0.6f, 0.16f, 0.16f, 1.05f, Timber, GZ, 0, 1);
                Brace(l, key, w, x, 3.04f);
            }
            int np = Math.Max(2, (int)(2 * (a - 0.05f) / 0.55f) + 1);
            for (int i = 0; i < np; i++)
                Box(l, key, w, -(a - 0.05f) + 2 * (a - 0.05f) * i / (np - 1), 3.3f, 1.02f, 0.08f, 0.8f, 0.08f, Timber, GV, 0, 1);
            Box(l, key, w, 0, 4.05f, 1.02f, 2 * a, 0.1f, 0.12f, Timber, GX, 0, 1);
            Fill(l, key, w, dx, 3.3f, 0.15f, 0.8f, 0.95f, 0, 1);
            PaneArch(l, key, w, dx, 3.85f, 0.15f, 0.8f, 0, 1, Plank);
        }
    }
}
