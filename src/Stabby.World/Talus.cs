using System;

namespace Stabby.World
{
    public static class Talus
    {
        public const float Repose = 0.7f, ToeShare = 0.5f, GullyShare = 0.12f, GullyM = 30f, HeadShare = 0.3f, ConvergeGain = 0.6f, CarryShare = 0.8f, CarryCells = 3f, BandM = 1.5f, ClastFloor = 0.35f, EdgeFall = 3f;

        public static float Reach(float head) => head > 0f ? (1f + ToeShare) * head / Repose : 0f;

        public static float HeadFor(float reach) => Math.Max(0f, Repose * reach / (1f + ToeShare));

        public static float Rise(float head, float d)
        {
            if (head <= 0f) return 0f;
            float reach = Reach(head), toe = 2f * ToeShare * head / Repose;
            if (d >= reach) return 0f;
            if (d <= reach - toe) return head - Repose * d;
            float r = reach - d;
            return Repose / (2f * toe) * r * r;
        }

        public static float At(float head, float rise)
        {
            if (head <= 0f || rise >= head) return 0f;
            if (rise <= 0f) return Reach(head);
            if (rise >= ToeShare * head) return (head - rise) / Repose;
            float toe = 2f * ToeShare * head / Repose;
            return Reach(head) - (float)Math.Sqrt(2f * toe * rise / Repose);
        }

        public static float Gully(uint seed, float x, float z, float head, float d)
        {
            float reach = Reach(head);
            if (reach <= 0f || d <= 0f || d >= reach) return 0f;
            float u = d / reach;
            return GullyShare * head * 4f * u * (1f - u) * Math.Max(0f, Noise.Fbm(seed, x / GullyM, z / GullyM, 2));
        }

        public static float Apron(uint seed, float x, float z, float head, float d) => Rise(head, d) - Gully(seed, x, z, head, d);

        public static float Skirt(uint seed, float x, float z, float head, float d, float over)
        {
            if (head <= 0f) return float.MinValue;
            if (over > 0f) return Skirt(seed, x, z, head, d, 0f) - EdgeFall * over;
            float r = d - Reach(head), toe = 2f * ToeShare * head / Repose;
            if (r <= 0f) return Apron(seed, x, z, head, d);
            return r < toe ? -Repose / (2f * toe) * r * r : -Repose * (r - 0.5f * toe);
        }

        public static float Head(GeneratedWorld w, float rx, float rz, float fx, float fz, float drop, float room)
        {
            if (drop <= 0f || room <= 0f) return 0f;
            float cm = w.Config.CellMeters, converge = 0f, carry = 0f;
            int n = w.Config.Size;
            var hy = w.Water;
            if (hy != null)
            {
                int ri = Math.Max(0, Math.Min(n - 1, (int)Math.Round(rx / cm))), rj = Math.Max(0, Math.Min(n - 1, (int)Math.Round(rz / cm)));
                float q = hy.DischargeM3s[rj * n + ri];
                converge = q / (q + w.Config.RiverMinDischarge);
                int fi = (int)Math.Round(fx / cm), fj = (int)Math.Round(fz / cm), k = (int)CarryCells;
                for (int j = fj - k; j <= fj + k; j++)
                    for (int i = fi - k; i <= fi + k; i++)
                    {
                        if (i < 0 || j < 0 || i >= n || j >= n || !hy.IsRiver[j * n + i]) continue;
                        float gap = (float)Math.Sqrt((i - fi) * (i - fi) + (j - fj) * (j - fj));
                        carry = Math.Max(carry, 1f - Math.Min(1f, gap / (CarryCells + 1f)));
                    }
            }
            return Math.Min(HeadShare * drop * (1f + ConvergeGain * converge) * (1f - CarryShare * carry), HeadFor(room));
        }

        public static float Band(float gap) => 1f - Math.Min(1f, Math.Max(0f, (Math.Abs(gap) - 0.5f * BandM) / (0.5f * BandM)));

        public static float Clast(float u, float largest) => largest * (ClastFloor + (1f - ClastFloor) * u * u);
    }
}
