using Stabby.World;

namespace Stabby.Cli;

static class Render
{
    const uint SeaColor = 0x2E5E8C, LakeColor = 0x3F7FB5, RiverColor = 0x2F6FD0;

    public static (int w, int h, uint[] px) Map(GeneratedWorld w, int scale) =>
        Draw(w, scale, i => Hypsometric(w.Height[i]), true);

    public static (int w, int h, uint[] px) BiomeMap(GeneratedWorld w, IReadOnlyList<BiomeDef> defs, int scale) =>
        Draw(w, scale, i => w.Biome[i] >= 0 ? defs[w.Biome[i]].Color : 0xFF00FF, true);

    public static (int w, int h, uint[] px) Precipitation(GeneratedWorld w, int scale) =>
        Draw(w, scale, i =>
        {
            if (w.Sea[i]) return 0x2A3B4C;
            float t = Math.Min(1f, w.Climate.PrecipitationMm[i] / 3000f);
            return Lerp(0xC9A66B, 0x1F5FA8, (float)Math.Sqrt(t));
        }, false, waterOverlay: false);

    public static uint PoiColor(int kind)
    {
        float h = (kind * 0.61803398f) % 1f, v = kind % 2 == 0 ? 1f : 0.7f;
        float r = Math.Clamp(Math.Abs(h * 6 - 3) - 1, 0, 1), g = Math.Clamp(2 - Math.Abs(h * 6 - 2), 0, 1), b = Math.Clamp(2 - Math.Abs(h * 6 - 4), 0, 1);
        return ((uint)(r * v * 255) << 16) | ((uint)(g * v * 255) << 8) | (uint)(b * v * 255);
    }

    public static (int w, int h, uint[] px) PoiMap(GeneratedWorld w, ObjectField field, ObjectInstance[] found, int scale)
    {
        var img = Draw(w, scale, i => Lerp(Hypsometric(w.Height[i]), 0x808080, 0.55f), true);
        int n = w.Config.Size;
        float cm = w.Config.CellMeters;
        foreach (var o in found)
        {
            uint c = PoiColor(w.Objects.Objects[o.Def].Placement.Discovery);
            Ring(img, n, scale, o.X / cm, o.Z / cm, 2.2f, 1.6f, 0x000000);
            Ring(img, n, scale, o.X / cm, o.Z / cm, 1.2f, 2.2f, c);
        }
        return img;
    }

    static readonly uint[] RockColors = { 0xC9B8B0, 0xE6E0C8, 0xD9A066, 0x3A3A44, 0x6E7A6A };

    public static (int w, int h, uint[] px) RockMap(GeneratedWorld w, int scale)
    {
        var g = GeoFields.Of(w);
        return Draw(w, scale, i => w.Sea[i] ? SeaColor : RockColors[g.Rock[i]], true);
    }

    public static (int w, int h, uint[] px) RestMap(GeneratedWorld w, int scale) =>
        Draw(w, scale, i =>
        {
            if (w.Sea[i]) return SeaColor;
            int r = w.Rest != null ? w.Rest[i] : 0;
            if (r == 0) return 0x303030u;
            float g = (r - 1) / 254f;
            uint red = (uint)(255 * (1 - g)), blue = (uint)(255 * g), green = (uint)(255 * (1 - 2 * Math.Abs(g - 0.5f)));
            return (red << 16) | (green << 8) | blue;
        }, true);

    public static (int w, int h, uint[] px) GroundMap(GeneratedWorld w, int scale)
    {
        var t = w.Materials?.GroundTable();
        return Draw(w, scale, i =>
        {
            if (w.Sea[i]) return SeaColor;
            int g = w.Ground != null ? w.Ground[i] : SurfaceDetail.NoGround;
            return t == null || g >= t.Count ? 0x2E5A1Eu : t[g].Color & 0xFFFFFFu;
        }, false);
    }

    static readonly uint[] RockBodyColors = { 0xC0392B, 0x7D3C98, 0xE67E22, 0x27AE60 };

    public static (int w, int h, uint[] px) RockMassMap(GeneratedWorld w, int scale)
    {
        if (w.RockBodies == null || w.Materials == null) return Draw(w, scale, i => w.Sea[i] ? SeaColor : 0x808080, true);
        var rock = RockMass.Of(w);
        return Draw(w, scale, i =>
        {
            if (w.Sea[i]) return SeaColor;
            float hd = rock.Hardness(i, w.Height[i]);
            int b = rock.Strongest(i, w.Height[i]);
            return b < 0 ? Lerp(0xF4F0E6, 0x3C3C3C, hd) : Lerp(0xFFFFFF, RockBodyColors[w.RockBodies[b].Kind], 0.3f + 0.7f * hd);
        }, true);
    }

    public static (int w, int h, uint[] px) FertilityMap(GeneratedWorld w, int scale)
    {
        var g = GeoFields.Of(w);
        return Draw(w, scale, i => w.Sea[i] ? SeaColor : Lerp(0xB8A88A, 0x2F6B2A, g.Fertility[i]), false);
    }

    public static (int w, int h, uint[] px) SketchMap(GeneratedWorld w, IReadOnlyList<BiomeDef> defs, int scale)
    {
        var s = w.Sketch;
        var img = Draw(w, scale, i => s.Land[i] ? Lerp(0x8FA87A, 0x6B4E3A, s.Uplift[i]) : SeaColor, false, waterOverlay: false);
        int n = w.Config.Size;
        float px = Math.Max(1.5f, scale * n / 400f);
        foreach (var r in s.Regions)
        {
            var d = defs.FirstOrDefault(b => b.Id == r.Biome);
            Ring(img, n, scale, r.X + 0.5f, r.Y + 0.5f, r.Radius, px, d?.Color ?? 0xFF00FF);
        }
        foreach (var m in s.Landmasses.Concat(s.Islets))
        {
            if (m.Lobes.Count == 0) Ring(img, n, scale, m.X + 0.5f, m.Y + 0.5f, m.Radius, px * 0.6f, 0xF0F0F0);
            foreach (var l in m.Lobes) Ring(img, n, scale, l.X + 0.5f, l.Y + 0.5f, l.Radius, px * 0.6f, 0xF0F0F0);
        }
        foreach (var m in s.Lakes)
            foreach (var l in m.Lobes) Ring(img, n, scale, l.X + 0.5f, l.Y + 0.5f, l.Radius, px, LakeColor);
        foreach (var h in s.Shores) Ring(img, n, scale, h.X + 0.5f, h.Y + 0.5f, h.Radius, px, h.Cliff ? 0x7A3B2Eu : 0xE8D49Au);
        foreach (var h in s.Highlands) Ring(img, n, scale, h.X + 0.5f, h.Y + 0.5f, h.Radius, px, h.Plateau ? 0xD9C27Au : 0xFFFFFFu);
        foreach (var r in s.Ranges) Polyline(img, n, scale, r.X, r.Y, px * 1.6f, 0xC0392B);
        foreach (var r in s.Corridors) Polyline(img, n, scale, r.X, r.Y, Math.Max(px * 1.6f, r.Width * 2 * scale), RiverColor);
        foreach (var l in s.Landmarks) Line(img, n, scale, l.X + 0.5f, l.Y + 0.5f, l.X + 0.5f, l.Y + 0.5f, px * 4, 0x111111);
        return img;
    }

    static void Polyline((int w, int h, uint[] px) img, int n, int scale, float[] xs, float[] ys, float thick, uint c)
    {
        for (int k = 0; k + 1 < xs.Length; k++)
            Line(img, n, scale, xs[k] + 0.5f, ys[k] + 0.5f, xs[k + 1] + 0.5f, ys[k + 1] + 0.5f, thick, c);
    }

    internal static void Ring((int w, int h, uint[] px) img, int n, int scale, float cx, float cy, float r, float thick, uint c)
    {
        const int Steps = 96;
        float px = cx + r, py = cy;
        for (int k = 1; k <= Steps; k++)
        {
            double a = 2 * Math.PI * k / Steps;
            float qx = cx + r * (float)Math.Cos(a), qy = cy + r * (float)Math.Sin(a);
            Line(img, n, scale, px, py, qx, qy, thick, c);
            px = qx; py = qy;
        }
    }

    public static (int w, int h, uint[] px) Sheet(params (int w, int h, uint[] px)[] tiles)
    {
        int tw = tiles[0].w, th = tiles[0].h;
        int cols = 2, rows = (tiles.Length + 1) / 2;
        var px = new uint[cols * tw * rows * th];
        for (int t = 0; t < tiles.Length; t++)
        {
            int ox = (t % cols) * tw, oy = (t / cols) * th;
            for (int y = 0; y < th; y++)
                Array.Copy(tiles[t].px, y * tw, px, (oy + y) * cols * tw + ox, tw);
        }
        return (cols * tw, rows * th, px);
    }

    public static (int w, int h, uint[] px) Scalar(GeneratedWorld w, int scale, Func<int, float> v, uint lo, uint hi) =>
        Draw(w, scale, i => w.Sea[i] ? SeaColor : Lerp(lo, hi, v(i)), true, false);

    static (int w, int h, uint[] px) Draw(GeneratedWorld w, int scale, Func<int, uint> color, bool shade, bool waterOverlay = true)
    {
        int n = w.Config.Size, size = n * scale;
        var px = new uint[size * size];
        var hy = w.Water;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y * n + x;
                uint c;
                if (waterOverlay && w.Sea[i]) c = Mul(SeaDepth(w, i), 0.5f + 0.5f * Hillshade(w, x, y, seabed: true));
                else if (waterOverlay && hy.Lake(i) >= 0) c = LakeColor;
                else
                {
                    c = color(i);
                    if (shade) c = Mul(c, Hillshade(w, x, y));
                }
                for (int sy = 0; sy < scale; sy++)
                    for (int sx = 0; sx < scale; sx++)
                        px[((n - 1 - y) * scale + sy) * size + x * scale + sx] = c;
            }
        var img = (size, size, px);
        if (waterOverlay)
            foreach (var r in hy.Rivers)
                for (int k = 0; k + 1 < r.Cells.Count; k++)
                {
                    int a = r.Cells[k], b = r.Cells[k + 1];
                    float thick = Math.Max(1f, r.Width[k] / w.Config.CellMeters * scale);
                    Line(img, n, scale, a % n + 0.5f, a / n + 0.5f, b % n + 0.5f, b / n + 0.5f, thick, RiverColor);
                }
        return img;
    }

    internal static void Line((int w, int h, uint[] px) img, int n, int scale, float x0, float y0, float x1, float y1, float thick, uint c)
    {
        float ax = x0 * scale, ay = (n - y0) * scale, bx = x1 * scale, by = (n - y1) * scale;
        float len = MathF.Max(1, MathF.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)));
        int r = (int)MathF.Ceiling(thick / 2);
        for (float t = 0; t <= 1; t += 0.5f / len)
        {
            int cx = (int)(ax + (bx - ax) * t), cy = (int)(ay + (by - ay) * t);
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (dx * dx + dy * dy > thick * thick / 4 + 0.25f) continue;
                    int px = cx + dx, py = cy + dy;
                    if (px >= 0 && py >= 0 && px < img.w && py < img.h) img.px[py * img.w + px] = c;
                }
        }
    }

    static uint SeaDepth(GeneratedWorld w, int i) =>
        Lerp(0x4A8FB8, 0x1B3A5C, (float)Math.Sqrt(Math.Min(1f, -w.Height[i] / w.Config.DeepDepth)));

    static float Hillshade(GeneratedWorld w, int x, int y, bool seabed = false)
    {
        int n = w.Config.Size;
        float H(int xx, int yy)
        {
            float h = w.Height[Math.Clamp(yy, 0, n - 1) * n + Math.Clamp(xx, 0, n - 1)];
            return seabed ? 2 * Math.Min(h, 0) : h;
        }
        float dzdx = (H(x + 1, y) - H(x - 1, y)) / (2 * w.Config.CellMeters);
        float dzdy = (H(x, y + 1) - H(x, y - 1)) / (2 * w.Config.CellMeters);
        float nx = -dzdx * 2, ny = -dzdy * 2, nz = 1;
        float len = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
        float lx = -0.5f, ly = 0.5f, lz = 0.707f;
        float d = (nx * lx + ny * ly + nz * lz) / len;
        return Math.Clamp(0.45f + 0.75f * d, 0.25f, 1.25f);
    }

    static uint Hypsometric(float h)
    {
        if (h < 150) return Lerp(0x6E9E57, 0x8DAA5E, h / 150);
        if (h < 600) return Lerp(0x8DAA5E, 0xB09A62, (h - 150) / 450);
        if (h < 1300) return Lerp(0xB09A62, 0x8A7466, (h - 600) / 700);
        return Lerp(0x8A7466, 0xF2F2F2, Math.Min(1, (h - 1300) / 700));
    }

    const string Glyphs = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789|-.,:()/%=+<>";
    static readonly ushort[] GlyphBits =
    [
        0x2BED, 0x6BAE, 0x3923, 0x6B6E, 0x79A7, 0x79A4, 0x396B, 0x5BED, 0x7497, 0x126A, 0x5BAD, 0x4927, 0x5FED, 0x6B6D, 0x2B6A, 0x6BA4, 0x2B7B, 0x6BAD, 0x388E, 0x7492, 0x5B6F, 0x5B6A, 0x5BFD, 0x5AAD, 0x5A92, 0x72A7,
        0x7B6F, 0x2C97, 0x62A7, 0x628E, 0x5BC9, 0x798E, 0x39EF, 0x7292, 0x7BEF, 0x7BCE, 0x2492, 0x01C0, 0x0002, 0x0014, 0x0410, 0x1491, 0x4494, 0x12A4, 0x52A5, 0x0E38, 0x05D0, 0x1511, 0x4454,
    ];

    internal static void Text((int w, int h, uint[] px) img, int left, int top, int scale, uint c, string text)
    {
        foreach (char raw in text)
        {
            int g = Glyphs.IndexOf(char.ToUpperInvariant(raw));
            for (int b = 0; g >= 0 && b < 15; b++)
            {
                if ((GlyphBits[g] >> (14 - b) & 1) == 0) continue;
                for (int y = 0; y < scale; y++)
                    for (int x = 0; x < scale; x++)
                    {
                        int px = left + b % 3 * scale + x, py = top + b / 3 * scale + y;
                        if (px >= 0 && py >= 0 && px < img.w && py < img.h) img.px[py * img.w + px] = c;
                    }
            }
            left += 4 * scale;
        }
    }

    internal static uint Lerp(uint a, uint b, float t)
    {
        t = Math.Clamp(t, 0, 1);
        uint ch(int s) => (uint)Math.Round(((a >> s) & 255) + (((b >> s) & 255) - (float)((a >> s) & 255)) * t);
        return (ch(16) << 16) | (ch(8) << 8) | ch(0);
    }

    internal static uint Mul(uint c, float f)
    {
        uint ch(int s) => (uint)Math.Clamp((int)(((c >> s) & 255) * f), 0, 255);
        return (ch(16) << 16) | (ch(8) << 8) | ch(0);
    }
}
