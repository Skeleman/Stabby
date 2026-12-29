using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        const float AdobePier = 0.8f, AdobePierOut = 0.06f, ArchRise = 0.32f, ArchBack = 0.1f, ArchFront = 0.15f, ArchFrontRoom = 0.13f;

        static void DoorLeaf(StructureLayout l, ulong key, ref Rng rng, in Frame leaf, float h, float arch = 0)
        {
            int start = l.Pieces.Count;
            float k = h / 2.08f;
            for (int p = 0; p < 5; p++) Box(l, key, leaf, 0.108f + 0.216f * p, 0, 0, 0.21f, h + arch * (p == 2 ? 0.96f : (p & 1) == 1 ? 0.78f : 0) + rng.Range(-0.01f, 0), 0.05f, Plank, GV);
            for (int p = 0; p < 3; p++) Box(l, key, leaf, 0.54f, (0.25f + 0.75f * p) * k, -0.045f, 1.0f, 0.12f, 0.04f, Timber, GX);
            for (int p = 0; p < 2; p++) Box(l, key, leaf, 0.48f, (0.45f + 1.15f * p) * k, 0.035f, 0.92f, 0.05f, 0.015f, Iron, GX);
            Box(l, key, leaf, 0.92f, 1.0f * k, 0.04f, 0.06f, 0.1f, 0.02f, Iron, GX);
            if (arch > 0) Round(l, key, leaf, 0.54f, h - 0.01f, 0, 0.044f, arch, 1.07f, Plank, GV, RoundPane + HalfRound, leaf.Lo, leaf.Hi, 0, 1);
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

        static void AdobeWall(StructureLayout l, ulong key, ref Rng rng, ref Rng ar, in Frame w, float len, int[] kind, float wt, float head, bool flip = false, bool shaded = false, float front = ArchFront)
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
                    AdobeDoor(l, key, ref rng, w, mid, head, flip, Plaster, front);
                }
                else if (kind[i] == 2) AdobeWindow(l, key, ref ar, w, mid);
                if (kind[i] == 0 || wt < Plate + 0.5f) continue;
                Round(l, key, w, mid, Plate + 0.95f, 0.15f, 0.1f, 0.85f, 0.85f, Adobe, GX, RoundLog, 0, 1, 0, 1);
                ArchedWindow(l, key, w, mid, Plate + 1.05f, Plate + 1.7f, 0.205f, 0.32f);
            }
            Slab(l, key, w, 0.5f * (x + e), e - x, -0.3f, top, wt);
            AdobeFace(l, key, w, len, kind, wt, shaded);
        }

        static void AdobeFace(StructureLayout l, ulong key, in Frame w, float len, int[] kind, float wt, bool shaded)
        {
            var r = Rng.Stream(Rng.Mix(key ^ (ulong)l.Pieces.Count), "adobe-face");
            int n = kind.Length;
            float h = 0.5f * len, e = h - 0.36f, shade = r.NextFloat(), beam = r.Range(0.62f, 0.85f);
            for (float x = -e; x < e - 0.3f;)
            {
                float sx = Math.Min(r.Range(0.8f, 1.9f), e - x), up = r.NextFloat() < 0.35f ? 0 : r.Range(0.1f, 0.33f);
                if (e - x - sx < 0.5f) sx = e - x;
                if (up > 0) Box(l, key, w, x + 0.5f * sx, wt + 0.4f, -0.02f, sx, 0.1f + up, 0.26f, Plaster, GX, 0, 1, 1, 0, 0, 0, 0, 0.12f);
                x += sx;
            }
            int beams = Math.Max(2, (int)(2 * e / beam));
            for (int i = 0; i < beams; i++)
            {
                float x = -e + 2 * e * (i + 0.5f) / beams, y = wt + 0.02f;
                bool door = false;
                for (int k = 0; k < n; k++) door |= kind[k] == 1 && wt < Plate + 0.5f && Math.Abs(x + h - len * (k + 0.5f) / n) < 0.95f;
                if (!door) Box(l, key, w, x, y, 0.3f, 0.13f, 0.14f, r.Range(0.5f, 0.66f), Timber, GZ, 0, 1);
            }
            for (int i = 0; i < n; i++)
            {
                float mid = -h + len * (i + 0.5f) / n;
                if (kind[i] == 2)
                {
                    if (shaded && shade < 0.6f) Awning(l, key, w, mid);
                    else Niche(l, key, w, mid, 1.45f, 2.55f);
                }
                if (kind[i] != 0 && wt >= Plate + 0.5f) Niche(l, key, w, mid, Plate + 0.88f, Plate + 1.86f);
            }
        }

        static void Niche(StructureLayout l, ulong key, in Frame w, float mid, float y0, float y1)
        {
            for (int s = -1; s <= 1; s += 2) Box(l, key, w, mid + s * 0.56f, y0, 0.26f, 0.17f, y1 - y0, 0.36f, Plaster, GX, 0, 1, 1, 0, 0, 0, 0, 0.07f);
            Box(l, key, w, mid, y0 - 0.1f, 0.27f, 1.32f, 0.12f, 0.4f, Plaster, GX, 0, 1, 1, 0, 0, 0, 0, 0.06f);
            Box(l, key, w, mid, y1 - 0.02f, 0.27f, 1.5f, 0.13f, 0.42f, Timber, GX, 0, 1);
        }

        static void Awning(StructureLayout l, ulong key, in Frame w, float mid)
        {
            Box(l, key, w, mid, 2.46f, 0.96f, 1.3f, 0.86f, 0.03f, Cloth, GX, 0, 1, 1, 0, 0, -1.15f);
            Box(l, key, w, mid, 2.42f, 0.96f, 1.42f, 0.07f, 0.07f, Timber, GX, 0, 1);
            for (int s = -1; s <= 1; s += 2) Box(l, key, w, mid + s * 0.6f, 1.72f, 0.57f, 0.06f, 0.96f, 0.06f, Timber, GV, 0, 0, 1, 0, 0, 1.03f);
        }

        static void AdobeDoor(StructureLayout l, ulong key, ref Rng rng, in Frame w, float mid, float head, bool flip, int m, float front)
        {
            float foot = head - ArchRise;
            Box(l, key, w, mid, -0.3f, 0.04f, 1.1f, 0.85f, 0.36f, Stone, GX, 0, 1);
            for (int s = -1; s <= 1; s += 2) Box(l, key, w, mid + s * 0.67f, foot - 0.07f, 0.5f * (front - ArchBack), 0.24f, 0.08f, front + ArchBack + 0.02f, m, GX, 0, 1);
            Round(l, key, w, mid, foot, 0.5f * (front - ArchBack), front + ArchBack, ArchRise / RingInner, 1.11f / RingInner, m, GX, RoundRing + HalfRound, 0, 1, 0, -1);
            Round(l, key, w, mid, foot, 0.01f - ArchBack, 0.02f, ArchRise, 1.11f, m, GX, RoundSheet + HalfRound, 0, 1, 0, 1);
            DoorLeaf(l, key, ref rng, Hinge(w, mid, 0.55f, flip), head - 0.89f, ArchRise);
            Fill(l, key, w, mid, 0.55f, 0, 1.1f, head - 0.55f, 1, 1);
            Portal(l, w, mid, 0.5f * (head + 0.55f), 0.55f, 0.5f * (head - 0.55f), PortalDoor);
        }

        static void AdobeWindow(StructureLayout l, ulong key, ref Rng ar, in Frame w, float mid)
        {
            if (ar.NextFloat() < 0.4f)
            {
                Box(l, key, w, mid, 1.5f, 0.17f, 0.9f, 0.6f, 0.12f, Adobe, GX, 0, 1);
                Round(l, key, w, mid, 1.65f, 0.17f, 0.12f, 0.9f, 0.9f, Adobe, GX, RoundLog, 0, 1, 0, 1);
                ArchedWindow(l, key, w, mid, 1.6f, 2.41f, 0.235f, 0.31f);
                Box(l, key, w, mid, 1.6f, 0.25f, 0.04f, 0.81f, 0.03f, Timber, GV, 0, 0);
                Box(l, key, w, mid, 1.42f, 0.2f, 0.8f, 0.08f, 0.2f, Timber, GX, 0, 0);
            }
            else
            {
                Round(l, key, w, mid, 1.525f, 0.17f, 0.12f, 0.95f, 0.95f, Adobe, GX, RoundLog, 0, 1, 0, 1);
                ArchedWindow(l, key, w, mid, 1.66f, 2.34f, 0.235f, 0.34f);
                Box(l, key, w, mid, 1.66f, 0.25f, 0.04f, 0.68f, 0.03f, Timber, GV, 0, 0);
                Box(l, key, w, mid, 1.98f, 0.25f, 0.68f, 0.04f, 0.03f, Timber, GX, 0, 0);
                Box(l, key, w, mid, 1.49f, 0.2f, 0.8f, 0.08f, 0.16f, Timber, GX, 0, 0);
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
            Canopy(l, key, front, dx);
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
    }
}
