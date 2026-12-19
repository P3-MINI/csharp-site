using RenderFarm.Protocol;
using RenderFarm.Tracing;

namespace RenderFarm.Tests;

public class TileCodecTests
{
    private static readonly Tile Tile = new(64, 0, 3, 2);

    private static readonly Vector3[] Pixels =
    [
        new(0, 0.5f, 1), new(1, 2, 3), new(0.25f, 0.125f, 0),
        new(-1, 0, 1), new(4, 5, 6), new(0.1f, 0.2f, 0.3f),
    ];

    [Fact]
    public void EncodedSizeIsHeaderPlusPixels()
    {
        Assert.Equal(16 + 6 * 12, TileCodec.Encode(Tile, Pixels).Length);
    }

    [Fact]
    public void TileRoundTrip()
    {
        (Tile tile, Vector3[] pixels) = TileCodec.Decode(TileCodec.Encode(Tile, Pixels));
        Assert.Equal(Tile, tile);
        Assert.Equal(Pixels.Select(p => (p.X, p.Y, p.Z)), pixels.Select(p => (p.X, p.Y, p.Z)));
    }

    [Fact]
    public void WrongPayloadLengthThrows()
    {
        byte[] payload = TileCodec.Encode(Tile, Pixels);
        Assert.Throws<InvalidDataException>(() => TileCodec.Decode(payload[..^4]));
    }

    [Fact]
    public async Task TileFramesRoundTrip()
    {
        var memory = new MemoryStream();
        await new MessageStream(memory).SendTileAsync(Tile, Pixels);

        memory.Position = 0;
        (Tile tile, Vector3[] pixels) = await new MessageStream(memory).ReceiveTileAsync();
        Assert.Equal(Tile, tile);
        Assert.Equal(Pixels.Length, pixels.Length);
    }
}
