using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Objects")]
public class FoliageTests
{
    static readonly string[] Ids = { "fern", "wildflowers-yellow", "wildflowers-white", "wildflowers-violet", "bush" };

    [Fact]
    public void UndergrowthPlacesInItsBiomes()
    {
        var field = Mini.Main.At(1).Field;
        var lib = field.Library;
        var wanted = Ids.Select(id => lib.Objects.FindIndex(d => d.Id == id)).ToArray();
        var seen = new bool[lib.Objects.Count];
        int across = field.ChunksAcross, subs = field.FineSubs;
        float sub = field.ChunkMeters / subs;
        System.Threading.Tasks.Parallel.For(0, across * across * subs * subs, () => new List<ObjectInstance>(), (i, state, p) =>
        {
            int c = i / (subs * subs), s = i % (subs * subs), cx = c % across, cz = c / across;
            field.PlaceInto(cx, cz, p, 0f, cx * field.ChunkMeters + (s % subs + 0.5f) * sub, cz * field.ChunkMeters + (s / subs + 0.5f) * sub, sub * 0.25f);
            lock (seen)
            {
                foreach (var o in p) seen[o.Def] = true;
                if (wanted.All(d => seen[d])) state.Stop();
            }
            return p;
        }, _ => { });
        foreach (int d in wanted) Assert.True(seen[d], lib.Objects[d].Id);
        foreach (int d in wanted.Take(4)) Assert.True(field.Fine(d), lib.Objects[d].Id);
        var stored = field.Chunk(0, 0).Concat(field.Chunk(across / 2, across / 2)).ToList();
        Assert.DoesNotContain(stored, o => field.Fine(o.Def));

        var classes = field.Classes;
        Assert.All(stored, o =>
        {
            var def = lib.Objects[o.Def];
            int k = classes.Of(o.Def, o.Size);
            float held = classes.Reach[k], own = def.FadeReach(o.Size, lib.KindOf(def).FadePixels);
            Assert.True(held >= 0.999f * own, $"{def.Id} {o.Size:F2} m let go at {held:F0} m, fades at {own:F0} m");
            Assert.True(held <= 1.001f * Detail.SizeClassSpan * MathF.Max(own, def.FadeReach(def.Placement.SizeMinM, lib.KindOf(def).FadePixels)), $"{def.Id} {o.Size:F2} m held to {held:F0} m, fades at {own:F0} m");
        });
        Assert.Contains(stored, o => classes.Reach[classes.Of(o.Def, o.Size)] < 0.5f * field.SpawnReach(o.Def));

        Assert.Equal("low standard high", string.Join(' ', lib.Quality.Levels.Select(l => l.Id)));
        foreach (var level in lib.Quality.Levels)
            for (int k = 0; k < classes.Count; k++)
            {
                var def = lib.Objects[classes.Def[k]];
                float size = classes.Top[k], held = classes.Reach[k] * level.Scale, far = lib.KindOf(def).Rule().Geometry.Scaled(level.Scale).Far;
                float Seen(float from) => def.Parts.Max(p => MathF.Round(16f * Detail.Crossfade(
                    Detail.ScreenSize(p.Longest * size, from - size * MathF.Sqrt(p.OffsetX * p.OffsetX + p.OffsetZ * p.OffsetZ), Detail.ReferencePixelsPerMetre), far, 1.5f * far)));
                Assert.True(Seen(held) == 0f, $"{def.Id} {size:F2} m at {level.Id} let go at {held:F0} m while drawn");
                Assert.True(Seen(0.8f * held) > 0f, $"{def.Id} {size:F2} m at {level.Id} held to {held:F0} m, gone long before");
            }

        float chunk = field.ChunkMeters, reach = field.FineReach, step = 0.49f * field.FineSlack;
        foreach (var eye in new[] { new FineEye(0.5f * chunk, 0.46f * chunk, 1f), new FineEye(0.93f * chunk, 0.11f * chunk, 2f) })
        {
            List<ObjectInstance> got = new(), whole = new();
            field.PlaceInto(0, 0, got, 0f, eye.X, eye.Z, field.FineLimit(eye, reach));
            field.PlaceInto(0, 0, whole, 0f, eye.X, eye.Z, 2f * field.FineLimit(eye, reach));
            var near = new[] { eye, new FineEye(eye.X + step, eye.Z, eye.Scale), new FineEye(eye.X - 0.7f * step, eye.Z + 0.7f * step, eye.Scale), new FineEye(eye.X, eye.Z, eye.Scale + 0.19f) };
            Assert.All(near, e => Assert.False(eye.Stale(e, reach)));
            Assert.True(eye.Stale(new FineEye(eye.X, eye.Z - 1.1f * step, eye.Scale), reach));
            Assert.True(eye.Stale(new FineEye(eye.X, eye.Z, eye.Scale + 0.21f), reach));
            foreach (int d in wanted.Take(4))
            {
                float t = field.SpawnTile(d, field.SpawnReach(d) * eye.Scale, 5f);
                Assert.Equal(sub, t * MathF.Round(sub / t));
                Assert.Equal(sub, field.SpawnTile(d, 1e6f, 5f));
                ILookup<(int, int), ulong> ByTile(IEnumerable<ObjectInstance> list) => list.Where(o => o.Def == d).OrderBy(o => o.Id).ToLookup(o => ((int)(o.X / t), (int)(o.Z / t)), o => o.Id);
                var all = ByTile(whole);
                var has = ByTile(got);
                int n = (int)MathF.Round(chunk / t), held = 0;
                for (int i = 0; i < n * n; i++)
                {
                    float x = i % n * t, z = i / n * t;
                    bool holds = field.FineHeld(eye, classes.First[d], x, z, t);
                    foreach (var e in near)
                        if (MathF.Sqrt(MathF.Pow(MathF.Max(0f, MathF.Max(x - e.X, e.X - x - t)), 2f) + MathF.Pow(MathF.Max(0f, MathF.Max(z - e.Z, e.Z - z - t)), 2f)) <= field.SpawnReach(d) * e.Scale)
                            Assert.True(holds, $"{lib.Objects[d].Id} tile {x:F0},{z:F0}");
                    if (!holds) continue;
                    held++;
                    Assert.Equal(all[(i % n, i / n)], has[(i % n, i / n)]);
                }
                Assert.InRange(held, 1, n * n - 1);
            }
        }
    }
}
