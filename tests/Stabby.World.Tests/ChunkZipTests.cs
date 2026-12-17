using System.IO;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Mesh")]
public class ChunkZipTests
{
    static GeneratedWorld World() => ChunkTests.Isle(7);

    [Fact]
    public void DeflatedChunksRoundTripAndMalformedPayloadsAreRejected()
    {
        MergedChecks.Step("DeflatedChunksRoundTrip", DeflatedChunksRoundTrip);
        MergedChecks.Step("MalformedPayloadsAreRejected", MalformedPayloadsAreRejected);
    }

    void DeflatedChunksRoundTrip()
    {
        var w = World();
        int a = WorldChunks.Across(w.Config.Size);
        for (int k = 0; k < a * a; k++)
        {
            var raw = WorldChunks.Pack(w, k % a, k / a);
            var zipped = ChunkZip.Deflate(raw);
            Assert.True(zipped.Length < raw.Length);
            Assert.Equal(raw, ChunkZip.Inflate(zipped, WorldChunks.Bytes(w.Config, k % a, k / a)));
        }
    }

    void MalformedPayloadsAreRejected()
    {
        var w = World();
        int max = WorldChunks.Bytes(w.Config, 0, 0);
        var zipped = ChunkZip.Deflate(WorldChunks.Pack(w, 0, 0));
        Assert.Throws<InvalidDataException>(() => ChunkZip.Inflate(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x13 }, max));
        Assert.Throws<InvalidDataException>(() => ChunkZip.Inflate(zipped, max - 1));
        Assert.Throws<InvalidDataException>(() => ChunkZip.Inflate(ChunkZip.Deflate(new byte[max * 4]), max));
        Assert.Throws<InvalidDataException>(() => ChunkZip.Inflate(zipped[..(zipped.Length / 2)], max));
    }
}
