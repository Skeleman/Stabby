using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const float TownGateU = 1 / 12f, GateHalfM = 3.2f, GatePierM = 2f, GateDeepM = 3f, GateFootM = 2.1f, GateClearM = 3f, GateMeetM = 3.2f, GateBeamM = 4.3f, GateBaseM = 1.6f;
        public const int TownGateLooks = 2;
        const float GateLeafM = 0.14f, GateLeafDropM = 1.2f, GatePierTop = 4.65f, GateDeck = 4.85f;

        static readonly float[] TownGateSeat = { 0, 0, 0, 0.12f, 0, -0.12f };

        static int TownWallMat(int style) => style == StyleTemperate ? Stone : style == StyleTropical ? Plank : StyleWall(style);

        static void TownGate(StructureLayout l, ulong key, in Frame f)
        {
            int v = Deck("town-gate", key, TownGateLooks * Styles), style = v % Styles, m = TownWallMat(style);
            bool towers = v >= Styles, adobe = style == StyleAdobe, stone = m == Stone;
            float at = GateHalfM + 0.5f * GatePierM, hz = 0.5f * GateDeepM, top = towers ? 7.1f : GatePierTop;
            int trim = stone ? Stone : Timber, roof = style == StyleStilt || style == StyleTropical ? Thatch : Plank;
            for (int i = 0; i < 2; i++)
            {
                var p = f.Child(i == 0 ? at : -at, 0, 0, i == 0 ? 1 : -1, 0);
                float inner = -0.5f * GatePierM;
                Box(l, key, p, 0, -GateBaseM, 0, GatePierM + 0.36f, GateBaseM + 0.15f, GateDeepM + 0.36f, m, GX, 0, 2);
                var foot = l.Pieces[l.Pieces.Count - 1];
                foot.Coursed = true;
                l.Pieces[l.Pieces.Count - 1] = foot;
                Box(l, key, p, 0, 0.15f, 0, GatePierM, top - 0.15f, GateDeepM, m, GX, 0, 2);
                Touch(l, p, 0, 0, 0.75f, 1.1f);
                Touch(l, p, 0, 0, -0.75f, 1.1f);
                Box(l, key, p, inner - 0.12f, 3.72f, 0, 0.3f, 0.32f, GateDeepM - 0.3f, trim, GZ, 0, 1);
                Box(l, key, p, inner - 0.27f, 4.02f, 0, 0.6f, 0.34f, GateDeepM - 0.2f, trim, GZ, 0, 1);
                Leaf(l, key, p, inner);
                for (int side = -1; side <= 1; side += 2)
                {
                    float z = side * hz;
                    Box(l, key, p, 0, 2.1f, z, 0.24f, 1f, 0.06f, Iron, GV, 0, 0);
                    Box(l, key, p, 0, 3.12f, z, 0.6f, 0.18f, 0.12f, trim, GX, 0, 0);
                    Box(l, key, p, 0, 1.94f, z, 0.6f, 0.16f, 0.14f, trim, GX, 0, 0);
                    for (int e = -1; e <= 1; e += 2)
                    {
                        float x = e * (0.5f * GatePierM - 0.16f);
                        if (stone)
                            for (int k = 0; k < 7; k++)
                                Box(l, key, p, x + e * 0.05f - (k % 2) * e * 0.08f, 0.17f + 0.63f * k, z - side * (0.16f + 0.08f * (1 - k % 2)) + side * 0.05f, 0.34f + 0.16f * (k % 2), 0.56f, 0.34f + 0.16f * (1 - k % 2), Stone, GX, 0, 0, arris: 0.03f);
                        else if (!adobe)
                            Box(l, key, p, x + e * 0.06f, 0.12f, z - side * 0.1f, 0.32f, top - 0.2f, 0.32f, Timber, GV, 0, 1);
                    }
                }
                int from = l.Columns.Count;
                Col(l, p, 0, 0.6f, 1.1f, -GateFootM, top);
                Col(l, p, 0, -0.6f, 1.1f, -GateFootM, top);
                Solid(l, p, from, 0, 0, 0.5f * GatePierM + 0.18f, hz + 0.18f, -GateFootM, top);
                Solid(l, p, l.Columns.Count, inner - 0.5f * GateLeafM, 0, 0.5f * GateLeafM, hz - 0.08f, -GateLeafDropM, 3.6f);
                Solid(l, p, l.Columns.Count, inner - 0.27f, 0, 0.3f, hz - 0.1f, 3.72f, GateBeamM);
                if (!towers) continue;
                Box(l, key, p, 0, top, 0, GatePierM + 0.5f, 0.25f, GateDeepM + 0.5f, trim, GX, 0, adobe ? 2 : 1);
                if (adobe) { Crenels(l, key, p, 0.5f * GatePierM + 0.1f, hz + 0.1f, top + 0.25f, m, true); continue; }
                Pitched(l, key, p.Child(0, top + 0.25f - Plate, 0), 0.5f * GatePierM + 0.35f, hz + 0.35f, 0.9f, Plate - 0.2f, Plate + 0.9f * (0.5f * GatePierM + 0.35f), 0, 1, roof, true);
            }
            float span = towers ? GateHalfM + 0.05f : at + 0.5f * GatePierM + 0.15f, dz = towers ? hz - 0.12f : hz + 0.2f;
            for (int i = -1; i <= 1; i++) Box(l, key, f, 0, GateBeamM, i * 1.15f, 2 * GateHalfM + 0.5f, 0.38f, 0.34f, Timber, GX, 0, 1);
            Box(l, key, f, 0, GatePierTop, 0, 2 * span, GateDeck - GatePierTop, 2 * dz, adobe ? Adobe : Plank, GX, 0, 2);
            int deck = l.Columns.Count;
            for (int i = -2; i <= 2; i++) Col(l, f, 1.4f * i, 0, 1.3f, GateBeamM, GateDeck);
            Solid(l, f, deck, 0, 0, span, dz, GateBeamM, GateDeck);
            Cover(l, f, GateHalfM, hz, GateBeamM);
            if (towers || adobe)
            {
                Crenels(l, key, f, span - 0.15f, dz - 0.15f, GateDeck, m, !towers);
            }
            else
            {
                float plate = 6.8f, px = span - 0.2f, pz = dz - 0.2f;
                for (int side = -1; side <= 1; side += 2)
                {
                    Box(l, key, f, 0, GateDeck, side * pz, 2 * px, 0.95f, 0.14f, Plank, GV, 0, 2);
                    Box(l, key, f, side * px, GateDeck, 0, 0.14f, 0.95f, 2 * pz, Plank, GV, 0, 2);
                    Box(l, key, f, 0, GateDeck + 0.93f, side * pz, 2 * px + 0.2f, 0.12f, 0.24f, Timber, GX, 0, 0);
                    Box(l, key, f, 0, plate - 0.24f, side * pz, 2 * px + 0.3f, 0.24f, 0.26f, Timber, GX, 0, 1);
                    for (int i = 0; i < 5; i++) Box(l, key, f, px * (0.5f * i - 1), GateDeck, side * pz, 0.24f, plate - GateDeck - 0.05f, 0.26f, Timber, GV, 0, i % 4 == 0 ? 2 : 1);
                    Solid(l, f, l.Columns.Count, 0, side * pz, px, 0.12f, GateDeck, GateDeck + 1.05f);
                    Solid(l, f, l.Columns.Count, side * px, 0, 0.12f, pz, GateDeck, GateDeck + 1.05f);
                }
                float rx = px + 0.3f, rz = pz + 0.5f, rr = 0.75f;
                StyleRoof(l, key, f.Child(0, plate - Plate, 0), style, rx, rz, rr, Plate - 0.35f * rr, Plate + rz * rr, 0.2f, 1, 1, true);
                Solid(l, f, l.Columns.Count, 0, 0, px, 0.6f * rz, plate, plate + 0.6f * rz * rr);
            }
            for (int i = -1; i <= 1; i++) Lane(l, f, 2f * i, 3.5f, 2f * i, -3.5f, 0);
            l.DoorX = 0;
            l.DoorZ = f.U * hz;
        }

        static void Leaf(StructureLayout l, ulong key, in Frame p, float inner)
        {
            float x = inner - 0.5f * GateLeafM + 0.02f, wide = GateDeepM - 0.16f;
            Box(l, key, p, x, -GateLeafDropM, 0, GateLeafM, 3.6f + GateLeafDropM, wide, Plank, GV, 0, 2);
            for (int k = 0; k < 3; k++)
            {
                Box(l, key, p, inner - GateLeafM + 0.01f, 0.5f + 1.25f * k, 0, 0.06f, 0.2f, wide - 0.06f, Timber, GZ, 0, 1);
                Box(l, key, p, inner - GateLeafM - 0.01f, 0.56f + 1.25f * k, -0.25f * wide, 0.06f, 0.08f, 0.5f * wide, Iron, GZ, 0, 0);
            }
        }

        static void Crenels(StructureLayout l, ulong key, in Frame f, float hx, float hz, float y, int m, bool ends)
        {
            Box(l, key, f, 0, y, 0, 2 * hx, 0.9f, 2 * hz, m, GX, 2, 2);
            for (int k = 0; k < 4; k++)
            {
                bool side = k % 2 == 1;
                if (side && !ends) continue;
                float run = side ? hz : hx, off = side ? hx : hz;
                var fr = f.Child(0, 0, 0, Cos16(4 * k), Sin16(4 * k));
                Box(l, key, fr, 0, y - 0.02f, off, 2 * run + (side ? -0.32f : 0.32f), 0.55f, 0.32f, m, GX, 0, 1);
                int n = Math.Max(2, (int)Math.Round(2 * run / 1.15f));
                for (int i = 0; i <= n; i++)
                {
                    if (side && (i == 0 || i == n)) continue;
                    Box(l, key, fr, run * (2f * i / n - 1), y + 0.5f, off, 0.6f, 0.55f, 0.3f, m, GX, 0, 1);
                }
                Solid(l, fr, l.Columns.Count, 0, off, run, 0.16f, y, y + 1.05f);
            }
        }
    }
}
