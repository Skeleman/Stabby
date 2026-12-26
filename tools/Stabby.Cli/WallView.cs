using System;
using System.Numerics;
using System.Threading.Tasks;

static class WallView
{
    const int W = 1600, H = 900, Coarse = 8;
    static readonly Vector3 Sun = Vector3.Normalize(new Vector3(-0.55f, 0.62f, -0.35f)), Sky = new Vector3(0.62f, 0.72f, 0.84f);
    static readonly Vector3 Fill = Vector3.Normalize(new Vector3(0.2f, 0.35f, 0.9f));

    public static void Draw(WallTrial.Field f, float[] pose, string path)
    {
        int m = (f.N + Coarse - 1) / Coarse;
        var most = new float[m * m];
        for (int i = 0; i < most.Length; i++) most[i] = float.MinValue;
        for (int y = 0; y < f.N; y++)
            for (int x = 0; x < f.N; x++)
                for (int d = 0; d < 9; d++)
                {
                    int bx = x / Coarse + d % 3 - 1, by = y / Coarse + d / 3 - 1;
                    if (bx >= 0 && by >= 0 && bx < m && by < m) most[by * m + bx] = Math.Max(most[by * m + bx], f.H[y * f.N + x]);
                }
        float far = f.N * f.Cell;

        float March(Vector3 o, Vector3 d, float t, float end)
        {
            while (t < end)
            {
                var p = o + d * t;
                float gx = (p.X - f.X0) / f.Cell, gz = (p.Z - f.Z0) / f.Cell;
                if (gx < 1 || gz < 1 || gx >= f.N - 1 || gz >= f.N - 1) { if (t > 0 && (gx < 0 && d.X <= 0 || gz < 0 && d.Z <= 0 || gx > f.N && d.X >= 0 || gz > f.N && d.Z >= 0)) return -1; t += 2; continue; }
                if (d.Y >= 0 && p.Y > 1500) return -1;
                if (p.Y > Math.Max(0, most[(int)gz / Coarse * m + (int)gx / Coarse])) { t += f.Cell * Coarse * 0.95f; continue; }
                float gap = p.Y - Math.Max(0, f.At(p.X, p.Z));
                if (gap <= 0) return t;
                t += Math.Max(0.12f + t * 0.0004f, Math.Min(gap * 0.12f, 0.45f * f.Cell));
            }
            return -1;
        }

        var eye = new Vector3(pose[0], pose[1], pose[2]);
        eye.Y = Math.Max(eye.Y, Math.Max(0, f.At(eye.X, eye.Z)) + 1.7f);
        var r = new Quaternion(pose[3], pose[4], pose[5], pose[6]);
        var dots = new uint[W * H];
        Parallel.For(0, H, y =>
        {
            for (int x = 0; x < W; x++)
            {
                float k = MathF.Tan(MathF.PI / 6);
                var d = Vector3.Normalize(Vector3.Transform(new Vector3((2f * (x + 0.5f) / W - 1) * k * W / H, (1 - 2f * (y + 0.5f) / H) * k, 1), r));
                float t = March(eye, d, 0.5f, 4 * far);
                var c = Sky;
                if (t > 0)
                {
                    var p = eye + d * t;
                    float g = f.At(p.X, p.Z), e = Math.Min(0.5f * f.Cell, 1.4f);
                    bool sea = g < 0;
                    var u = sea ? Vector3.UnitY : Vector3.Normalize(new Vector3(f.At(p.X - e, p.Z) - f.At(p.X + e, p.Z), 2 * e, f.At(p.X, p.Z - e) - f.At(p.X, p.Z + e)));
                    float bare = Math.Clamp((0.78f - u.Y) / 0.14f, 0, 1);
                    c = sea ? new Vector3(0.12f, 0.24f, 0.3f) : Vector3.Lerp(new Vector3(0.25f, 0.29f, 0.15f), new Vector3(0.47f, 0.43f, 0.38f), bare);
                    float lit = Math.Max(0, Vector3.Dot(u, Sun));
                    if (lit > 0 && March(p + u * 0.4f, Sun, 0.3f, 1200) > 0) lit = 0;
                    c *= new Vector3(1.55f, 1.45f, 1.25f) * lit + new Vector3(0.34f, 0.4f, 0.5f) * (0.5f + 0.4f * u.Y + 0.9f * Math.Max(0, Vector3.Dot(u, Fill)));
                    c = Vector3.Lerp(Sky, c, MathF.Exp(-t / 6000));
                }
                uint B(float v) => (uint)(255 * MathF.Pow(Math.Clamp(v, 0, 1), 1 / 1.6f));
                dots[y * W + x] = B(c.X) << 16 | B(c.Y) << 8 | B(c.Z);
            }
        });
        Stabby.Cli.Png.Write(path, W, H, dots);
    }
}
