using RenderFarm.Protocol;

namespace RenderFarm.Tests;

public class MessageStreamTests
{
    [Fact]
    public async Task FramesRoundTrip()
    {
        var memory = new MemoryStream();
        var writer = new MessageStream(memory);
        await writer.WriteFrameAsync(FrameKind.Json, "{}"u8.ToArray());
        await writer.WriteFrameAsync(FrameKind.Tile, new byte[] { 1, 2, 3 });
        await writer.WriteFrameAsync(FrameKind.Json, Array.Empty<byte>());

        memory.Position = 0;
        var reader = new MessageStream(memory);

        Frame? first = await reader.ReadFrameAsync();
        Assert.NotNull(first);
        Assert.Equal(FrameKind.Json, first.Kind);
        Assert.Equal("{}"u8.ToArray(), first.Payload);

        Frame? second = await reader.ReadFrameAsync();
        Assert.NotNull(second);
        Assert.Equal(FrameKind.Tile, second.Kind);
        Assert.Equal(new byte[] { 1, 2, 3 }, second.Payload);

        Frame? third = await reader.ReadFrameAsync();
        Assert.NotNull(third);
        Assert.Empty(third.Payload);

        Assert.Null(await reader.ReadFrameAsync()); // end of the stream
    }

    [Fact]
    public async Task HeaderIsBigEndianLengthFollowedByKind()
    {
        var memory = new MemoryStream();
        await new MessageStream(memory).WriteFrameAsync(FrameKind.Tile, new byte[258]);

        byte[] bytes = memory.ToArray();
        Assert.Equal(5 + 258, bytes.Length);
        Assert.Equal(new byte[] { 0, 0, 1, 2, (byte)FrameKind.Tile }, bytes[..5]);
    }

    [Fact]
    public async Task EmptyStreamReturnsNull()
    {
        var reader = new MessageStream(new MemoryStream());
        Assert.Null(await reader.ReadFrameAsync());
    }

    [Fact]
    public async Task TruncatedHeaderThrows()
    {
        var reader = new MessageStream(new MemoryStream(new byte[] { 0, 0 }));
        await Assert.ThrowsAsync<EndOfStreamException>(() => reader.ReadFrameAsync());
    }

    [Fact]
    public async Task TruncatedPayloadThrows()
    {
        var reader = new MessageStream(new MemoryStream(new byte[] { 0, 0, 0, 10, 1, 42, 42 }));
        await Assert.ThrowsAsync<EndOfStreamException>(() => reader.ReadFrameAsync());
    }

    [Theory]
    [InlineData(new byte[] { 0x7F, 0xFF, 0xFF, 0xFF, 1 })] // 2 GB payload
    [InlineData(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 1 })] // negative length
    [InlineData(new byte[] { 0, 0, 0, 0, 99 })]            // unknown kind
    public async Task InvalidHeaderThrows(byte[] header)
    {
        var reader = new MessageStream(new MemoryStream(header));
        await Assert.ThrowsAsync<InvalidDataException>(() => reader.ReadFrameAsync());
    }

    [Fact]
    public async Task TooLargePayloadIsNotSent()
    {
        var writer = new MessageStream(new MemoryStream());
        await Assert.ThrowsAsync<InvalidDataException>(
            () => writer.WriteFrameAsync(FrameKind.Tile, new byte[MessageStream.MaxPayload + 1]));
    }
}
