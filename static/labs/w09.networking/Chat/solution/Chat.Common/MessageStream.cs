using System.Buffers.Binary;

namespace Chat.Common;

/// <summary>
/// Sends and receives whole messages over a byte stream.
/// Frame layout: [payload length: int32, big-endian][payload: UTF-8 JSON].
/// </summary>
public sealed class MessageStream(Stream stream)
{
    public const int MaxMessageSize = 64 * 1024;
    private const int HeaderSize = sizeof(int);

    private readonly Stream _stream = stream;

    // Many tasks may write to the same client at once (e.g. two broadcasts).
    // Without the lock, the bytes of their frames could interleave.
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public async Task WriteAsync(Message message, CancellationToken token = default)
    {
        byte[] payload = MessageSerializer.Serialize(message);
        if (payload.Length > MaxMessageSize)
            throw new ProtocolException($"Message too long: {payload.Length} B (max {MaxMessageSize} B).");

        byte[] frame = new byte[HeaderSize + payload.Length];
        BinaryPrimitives.WriteInt32BigEndian(frame, payload.Length);
        payload.CopyTo(frame, HeaderSize);

        await _writeLock.WaitAsync(token);
        try
        {
            await _stream.WriteAsync(frame, token);
            await _stream.FlushAsync(token);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    /// <returns>The next message, or <c>null</c> when the other side closed the connection.</returns>
    public async Task<Message?> ReadAsync(CancellationToken token = default)
    {
        byte[] header = new byte[HeaderSize];
        int read = await _stream.ReadAtLeastAsync(header, HeaderSize, throwOnEndOfStream: false, token);
        if (read == 0)
            return null; // clean end of stream between messages
        if (read < HeaderSize)
            throw new ProtocolException("Connection closed in the middle of a message header.");

        int length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length is < 0 or > MaxMessageSize)
            throw new ProtocolException($"Invalid message length: {length} B (max {MaxMessageSize} B).");

        byte[] payload = new byte[length];
        try
        {
            await _stream.ReadExactlyAsync(payload, token);
        }
        catch (EndOfStreamException ex)
        {
            throw new ProtocolException("Connection closed in the middle of a message.", ex);
        }

        return MessageSerializer.Deserialize(payload);
    }
}
