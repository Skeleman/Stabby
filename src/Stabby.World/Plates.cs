using System;

namespace Stabby.World
{
    public sealed class Plates
    {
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
            float nx = X[b] - X[a], ny = Y[b] - Y[a], len = Math.Max(1e-4f, (float)Math.Sqrt(nx * nx + ny * ny));
            nx /= len; ny /= len;
            float mx = 0.5f * (X[a] + X[b]), my = 0.5f * (Y[a] + Y[b]);
            float dist = Math.Abs((wu - mx) * nx + (wv - my) * ny);
            across = dist;
            float along = -(wu - mx) * ny + (wv - my) * nx;
            float conv = (Vx[a] - Vx[b]) * nx + (Vy[a] - Vy[b]) * ny;
            float vary = Noise.Fbm(belt + (uint)(a * 31 + b), along * 6f, 0, 3), vary2 = Noise.Fbm(belt ^ 0x9Du, along * 9f, (float)(a + b), 2);
            float lift = baseLift * (1 + 0.6f * Noise.Fbm(warp ^ 0x33u, u * 8f, v * 8f, 4));
            squeeze = 0;
            if (conv > 0)
            {
                float w = beltWidth * (1 + 0.45f * vary), d = dist / w;
                squeeze = Math.Min(1f, conv) * (float)FMath.Exp(-d * d);
                lift = Math.Max(lift, strength * squeeze * (1 + 0.4f * vary2));
            }
            else
            {
                float d = dist / riftWidth, s = Math.Min(1f, -conv);
                lift *= 1 - rift * s * (float)FMath.Exp(-d * d);
                float sh = (dist - 1.6f * riftWidth) / riftWidth;
                lift += 0.5f * strength * s * (float)FMath.Exp(-sh * sh) * (1 + 0.4f * vary2) * 0.5f;
            }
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
    }
}
