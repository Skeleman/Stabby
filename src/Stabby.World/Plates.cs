using System;

namespace Stabby.World
{
    public sealed class Plates
    {
        const float BorderReach = 3f;
        public readonly float[] X, Y, Vx, Vy;
        public readonly float[] HotX, HotY, HotStrength;
        readonly uint warp, belt;
        readonly float beltWidth, riftWidth, hotRadius, hotStep, strength, rift, baseLift;

        Plates(int count, int hotspots, WorldConfig c)
        {
            X = new float[count]; Y = new float[count]; Vx = new float[count]; Vy = new float[count];
            HotX = new float[hotspots]; HotY = new float[hotspots]; HotStrength = new float[hotspots];
            warp = Rng.Stream(c.Seed, "plate-warp").NextU32();
            belt = Rng.Stream(c.Seed, "plate-belts").NextU32();
            beltWidth = c.PlateBeltWidth; riftWidth = c.PlateRiftWidth; hotRadius = c.PlateHotspotRadius; hotStep = c.PlateHotspotStep;
            strength = c.PlateBeltStrength; rift = c.PlateRiftDepth; baseLift = c.PlateBaseUplift;
        }

        public static Plates Generate(WorldConfig c)
        {
            var seeds = Rng.Stream(c.Seed, "plate-seeds");
            var motion = Rng.Stream(c.Seed, "plate-motion");
            var hot = Rng.Stream(c.Seed, "plate-hotspots");
            var p = new Plates(seeds.Range(c.PlatesMin, c.PlatesMax + 1), hot.Range(0, c.PlateHotspotsMax + 1), c);
            for (int k = 0; k < p.X.Length; k++)
            {
                p.X[k] = seeds.Range(-0.1f, 1.1f);
                p.Y[k] = seeds.Range(-0.1f, 1.1f);
                float dx = motion.Range(-1f, 1f), dy = motion.Range(-1f, 1f), dl = Math.Max(1e-3f, (float)Math.Sqrt(dx * dx + dy * dy)), speed = motion.Range(0.3f, 1f);
                float cx = 0.5f - p.X[k], cy = 0.5f - p.Y[k], cl = Math.Max(1e-3f, (float)Math.Sqrt(cx * cx + cy * cy));
                p.Vx[k] = speed * dx / dl + c.PlateInward * cx / cl;
                p.Vy[k] = speed * dy / dl + c.PlateInward * cy / cl;
            }
            for (int k = 0; k < p.HotX.Length; k++)
            {
                p.HotX[k] = hot.Range(0.15f, 0.85f);
                p.HotY[k] = hot.Range(0.15f, 0.85f);
                p.HotStrength[k] = hot.Range(0.5f, 1f) * c.PlateHotspotStrength;
            }
            return p;
        }

        public int Nearest(float u, float v, out int second)
        {
            int a = 0; second = 0;
            float da = float.MaxValue, db = float.MaxValue;
            for (int k = 0; k < X.Length; k++)
            {
                float d = (u - X[k]) * (u - X[k]) + (v - Y[k]) * (v - Y[k]);
                if (d < da) { db = da; second = a; da = d; a = k; }
                else if (d < db) { db = d; second = k; }
            }
            return a;
        }

        public void Sample(float u, float v, out float uplift, out float squeeze, out float across)
        {
            float wu = u + 0.12f * Noise.Fbm(warp, u * 3f, v * 3f, 3), wv = v + 0.12f * Noise.Fbm(warp ^ 0x5Bu, u * 3f, v * 3f, 3);
            int a = Nearest(wu, wv, out int b);
            across = Border(a, b, wu, wv, out _);
            float da = Far(a, wu, wv), db = Far(b, wu, wv), flat = baseLift * (1 + 0.6f * Noise.Fbm(warp ^ 0x33u, u * 8f, v * 8f, 4));
            float sum = 0, lifts = 0, squeezes = 0;
            for (int i = 0; i < X.Length; i++)
                for (int j = i + 1; j < X.Length; j++)
                {
                    float di = Far(i, wu, wv), dj = Far(j, wu, wv);
                    int near = di <= dj ? i : j, off = near == i ? j : i;
                    float past = (Math.Max(di, dj) - (near == a ? db : da)) / riftWidth;
                    if (past > BorderReach) continue;
                    float w = (float)FMath.Exp(-past * past);
                    sum += w;
                    lifts += w * Lift(near, off, wu, wv, flat, out float s);
                    squeezes += w * s;
                }
            squeeze = squeezes / sum;
            float lift = lifts / sum;
            for (int k = 0; k < HotX.Length; k++)
            {
                int p = Nearest(HotX[k], HotY[k], out _);
                float sp = Math.Max(1e-3f, (float)Math.Sqrt(Vx[p] * Vx[p] + Vy[p] * Vy[p]));
                for (int t = 0; t < 5; t++)
                {
                    float hx = HotX[k] + Vx[p] / sp * hotStep * t, hy = HotY[k] + Vy[p] / sp * hotStep * t;
                    float d = ((u - hx) * (u - hx) + (v - hy) * (v - hy)) / (hotRadius * hotRadius);
                    if (d < 9) lift = Math.Max(lift, HotStrength[k] * (float)FMath.Exp(-0.6f * t) * (float)FMath.Exp(-d));
                }
            }
            uplift = lift;
        }

        float Far(int k, float u, float v) => (float)Math.Sqrt((u - X[k]) * (u - X[k]) + (v - Y[k]) * (v - Y[k]));

        float Border(int a, int b, float u, float v, out float along)
        {
            float nx = X[b] - X[a], ny = Y[b] - Y[a], len = Math.Max(1e-4f, (float)Math.Sqrt(nx * nx + ny * ny));
            nx /= len; ny /= len;
            float mx = u - 0.5f * (X[a] + X[b]), my = v - 0.5f * (Y[a] + Y[b]);
            along = my * nx - mx * ny;
            return Math.Abs(mx * nx + my * ny);
        }

        float Lift(int a, int b, float u, float v, float flat, out float squeeze)
        {
            float dist = Border(a, b, u, v, out float along), dx = X[b] - X[a], dy = Y[b] - Y[a];
            float conv = ((Vx[a] - Vx[b]) * dx + (Vy[a] - Vy[b]) * dy) / Math.Max(1e-4f, (float)Math.Sqrt(dx * dx + dy * dy));
            float vary2 = Noise.Fbm(belt ^ 0x9Du, (a < b ? along : -along) * 9f, (float)(a + b), 2);
            squeeze = 0;
            if (conv > 0)
            {
                float d = dist / (beltWidth * (1 + 0.45f * Noise.Fbm(belt + (uint)(a * 31 + b), along * 6f, 0, 3)));
                squeeze = Math.Min(1f, conv) * (float)FMath.Exp(-d * d);
                return Math.Max(flat, strength * squeeze * (1 + 0.4f * vary2));
            }
            float r = dist / riftWidth, sh = r - 1.6f, slip = Math.Min(1f, -conv);
            return flat * (1 - rift * slip * (float)FMath.Exp(-r * r)) + 0.25f * strength * slip * (float)FMath.Exp(-sh * sh) * (1 + 0.4f * vary2);
        }
    }
}
