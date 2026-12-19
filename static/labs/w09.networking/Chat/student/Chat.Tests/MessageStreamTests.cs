using System.Buffers.Binary;
using Chat.Common;

namespace Chat.Tests;

public class MessageStreamTests
{
    [Fact]
    public async Task WriteAsync_WritesBigEndianLengthAndPayload()
    {
        var memory = new MemoryStream();
        await new MessageStream(memory).WriteAsync(new Say("hi"));

        byte[] bytes = memory.ToArray();
        byte[] payload = MessageSerializer.Serialize(new Say("hi"));
        Assert.Equal(4 + payload.Length, bytes.Length);
        Assert.Equal(payload.Length, BinaryPrimitives.ReadInt32BigEndian(bytes));
        Assert.Equal(payload, bytes[4..]);
    }

    [Fact]
    public async Task ReadAsync_ReadsMessagesInOrder()
    {
        var memory = new MemoryStream();
        var writer = new MessageStream(memory);
        await writer.WriteAsync(new Join("alice"));
        await writer.WriteAsync(new Say("one"));
        await writer.WriteAsync(new Leave());

        memory.Position = 0;
        var reader = new MessageStream(memory);
        Assert.Equal(new Join("alice"), await reader.ReadAsync());
        Assert.Equal(new Say("one"), await reader.ReadAsync());
        Assert.Equal(new Leave(), await reader.ReadAsync());
        Assert.Null(await reader.ReadAsync());
    }

    [Fact]
    public async Task ReadAsync_EmptyStream_ReturnsNull()
    {
        Assert.Null(await new MessageStream(new MemoryStream()).ReadAsync());
    }

    [Fact]
    public async Task ReadAsync_TruncatedHeader_ThrowsProtocolException()
    {
        var stream = new MessageStream(new MemoryStream([0, 0]));
        await Assert.ThrowsAsync<ProtocolException>(() => stream.ReadAsync());
    }

    [Fact]
    public async Task ReadAsync_TruncatedPayload_ThrowsProtocolException()
    {
        byte[] frame = [0, 0, 0, 10, (byte)'{', (byte)'}'];
        var stream = new MessageStream(new MemoryStream(frame));
        await Assert.ThrowsAsync<ProtocolException>(() => stream.ReadAsync());
    }

    [Theory]
    [InlineData(MessageStream.MaxMessageSize + 1)]
    [InlineData(-1)]
    public async Task ReadAsync_InvalidLength_ThrowsProtocolException(int length)
    {
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, length);
        var stream = new MessageStream(new MemoryStream(header));
        await Assert.ThrowsAsync<ProtocolException>(() => stream.ReadAsync());
    }

    [Fact]
    public async Task WriteAsync_TooLongMessage_ThrowsAndWritesNothing()
    {
        var memory = new MemoryStream();
        var stream = new MessageStream(memory);

        await Assert.ThrowsAsync<ProtocolException>(
            () => stream.WriteAsync(new Say(new string('x', MessageStream.MaxMessageSize))));
        Assert.Equal(0, memory.Length);
    }

    [Fact]
    public async Task WriteAsync_ConcurrentWrites_DoNotInterleave()
    {
        var memory = new MemoryStream();
        var writer = new MessageStream(new SlowStream(memory));

        await Task.WhenAll(Enumerable.Range(0, 50)
            .Select(i => Task.Run(() => writer.WriteAsync(new Say($"message {i}")))));

        memory.Position = 0;
        var reader = new MessageStream(memory);
        var texts = new List<string>();
        while (await reader.ReadAsync() is Say say)
            texts.Add(say.Text);
        Assert.Equal(50, texts.Distinct().Count());
    }

    /// <summary>Writes byte by byte with a yield in between, so unsynchronized writers would interleave.</summary>
    private sealed class SlowStream(Stream inner) : Stream
    {
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
        {
            for (int i = 0; i < buffer.Length; i++)
            {
                inner.WriteByte(buffer.Span[i]);
                if (i % 8 == 0)
                    await Task.Yield();
            }
        }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
