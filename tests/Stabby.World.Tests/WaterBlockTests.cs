using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Water")]
public class WaterBlockTests
{
    [Fact]
    public void FeatureIndexAnswersEveryCellLikeTheGrids()
    {
        var w = TestWorlds.World(TestWorlds.DefaultSeed, TestWorlds.DefaultSize);
        var hy = w.Water;
        int n = w.Config.Size;
        float share = Features.DryBedShare * w.Config.RiverMinDischarge;
        var bad = new List<string>();
        for (int i = 0; i < n * n && bad.Count < 10; i++)
        {
            if (hy.Lake(i) != hy.LakeId[i]) bad.Add($"lake {i}: {hy.Lake(i)} vs {hy.LakeId[i]}");
            if (hy.Cover(i) != hy.LakeCover[i]) bad.Add($"cover {i}: {hy.Cover(i)} vs {hy.LakeCover[i]}");
            if (hy.River(i) != hy.IsRiver[i]) bad.Add($"river {i}: {hy.River(i)} vs {hy.IsRiver[i]}");
            if (BitConverter.SingleToInt32Bits(w.Surface(i)) != BitConverter.SingleToInt32Bits(hy.WaterSurface[i])) bad.Add($"surface {i}: {w.Surface(i)} vs {hy.WaterSurface[i]}");
            bool channel = hy.IsRiver[i] || (!w.Sea[i] && hy.LakeId[i] < 0 && w.Height[i] > 0 && hy.DischargeM3s[i] >= share);
            if (hy.Channel(i) != channel) bad.Add($"channel {i}");
        }
        Assert.Empty(bad);

        var block = WaterBlock.Write(w);
        var peer = WorldFile.Read(WorldFile.Write(w), TestWorlds.Biomes, TestWorlds.Materials);
        Assert.Equal(block, WaterBlock.Write(peer));
        for (int i = 0; i < n * n; i++)
            if (peer.Water.Lake(i) != hy.Lake(i) || peer.Water.River(i) != hy.River(i) || peer.Water.FlowEnd(i) != hy.FlowEnd(i) || BitConverter.SingleToInt32Bits(peer.Surface(i)) != BitConverter.SingleToInt32Bits(w.Surface(i)))
                Assert.Fail($"cell {i} reads back differently");
    }
}
