namespace Stabby.World.Tests;

[Trait("Area", "Objects")]
public class WeatheringTests : IClassFixture<DefaultWorldFixture>
{
    [Fact]
    public void WeatherCodesDecodeAndSeaIsSalt()
    {
        var d = TestWorlds.Default;
        var w = d.W;
        int n = w.Config.Size;
        float cm = w.Config.CellMeters;
        var kinds = new HashSet<int>();
        int sea = -1;
        for (int z = 0; z < n; z += 4)
            for (int x = 0; x < n; x += 4)
            {
                int code = d.Field.WeatherAt((x + 0.5f) * cm, (z + 0.5f) * cm);
                if (code == 0) continue;
                int kind = ObjectField.WeatherKind(code);
                Assert.InRange(kind, ObjectField.WeatherGrowth, ObjectField.WeatherSalt);
                Assert.InRange(ObjectField.WeatherAmount(code), ObjectField.WeatherMin, 1f);
                kinds.Add(kind);
                if (sea < 0 && w.Sea[z * n + x] && x % ObjectField.WeatherBlock == 4 && z % ObjectField.WeatherBlock == 4) sea = code;
            }
        Assert.True(kinds.Count >= 2);
        if (sea >= 0) Assert.Equal(ObjectField.WeatherSalt, ObjectField.WeatherKind(sea));
    }
}
