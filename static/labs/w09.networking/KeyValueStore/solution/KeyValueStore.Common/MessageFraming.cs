using System.Buffers.Binary;
using System.Text.Json;

namespace KeyValueStore.Common;

// Every message on the wire: [4-byte big-endian payload length][UTF-8 JSON payload].
public static class MessageFraming
{
    public const int HeaderSize = sizeof(int);
    public const int MaxMessageSize = 1024 * 1024;

    public static async Task WriteMessageAsync<T>(Stream stream, T message, CancellationToken token)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(message, KvJson.Options);
        if (payload.Length > MaxMessageSize)
            throw new InvalidDataException($"Message too large: {payload.Length} bytes.");

        // Header and payload go out in a single write. Two small writes in a row can be
        // delayed by TCP (Nagle's algorithm + delayed ACK) by tens of milliseconds.
        byte[] frame = new byte[HeaderSize + payload.Length];
        BinaryPrimitives.WriteInt32BigEndian(frame, payload.Length);
        payload.CopyTo(frame, HeaderSize);

        await stream.WriteAsync(frame, token);
        await stream.FlushAsync(token);
    }

    public static async Task<T?> ReadMessageAsync<T>(Stream stream, CancellationToken token)
    {
        byte[] header = new byte[HeaderSize];
        // 0 bytes read means the peer closed the connection between messages - a clean end.
        int read = await stream.ReadAtLeastAsync(header, HeaderSize, throwOnEndOfStream: false, token);
        if (read == 0)
            return default;
        if (read < HeaderSize)
            throw new EndOfStreamException("Connection closed in the middle of a message header.");

        int length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length < 0 || length > MaxMessageSize)
            throw new InvalidDataException($"Invalid message length: {length}.");

        byte[] payload = new byte[length];
        await stream.ReadExactlyAsync(payload, token);

        return JsonSerializer.Deserialize<T>(payload, KvJson.Options);
    }
}
