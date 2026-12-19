using System.Buffers.Binary;
using System.Text.Json;
using RenderFarm.Tracing;

namespace RenderFarm.Protocol;

// Sends and receives frames over a stream:
// | payload length: int32, big-endian | kind: byte | payload: length bytes |
// The MessageStream owns the stream and disposes it.
public sealed class MessageStream(Stream stream) : IAsyncDisposable
{
    public const int MaxPayload = 1024 * 1024;
    private const int HeaderSize = 5;

    public async Task WriteFrameAsync(FrameKind kind, ReadOnlyMemory<byte> payload, CancellationToken token = default)
    {
        if (payload.Length > MaxPayload)
            throw new InvalidDataException($"The payload is too large: {payload.Length} bytes.");

        // Header and payload in a single buffer and a single write (see the warning about Nagle's algorithm)
        byte[] frame = new byte[HeaderSize + payload.Length];
        BinaryPrimitives.WriteInt32BigEndian(frame, payload.Length);
        frame[4] = (byte)kind;
        payload.CopyTo(frame.AsMemory(HeaderSize));

        await stream.WriteAsync(frame, token);
        await stream.FlushAsync(token);
    }

    // Returns null when the other side has closed the connection before the next frame
    public async Task<Frame?> ReadFrameAsync(CancellationToken token = default)
    {
        byte[] header = new byte[HeaderSize];
        int read = await stream.ReadAtLeastAsync(header, HeaderSize, throwOnEndOfStream: false, token);
        if (read == 0)
            return null;
        if (read < HeaderSize)
            throw new EndOfStreamException("The connection was closed in the middle of a frame header.");

        int length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length < 0 || length > MaxPayload)
            throw new InvalidDataException($"Invalid payload length: {length}.");

        var kind = (FrameKind)header[4];
        if (!Enum.IsDefined(kind))
            throw new InvalidDataException($"Unknown frame kind: {header[4]}.");

        byte[] payload = new byte[length];
        await stream.ReadExactlyAsync(payload, token); // throws EndOfStreamException if the stream ends earlier
        return new Frame(kind, payload);
    }

    public Task SendAsync(Message message, CancellationToken token = default)
    {
        // The parameter type is Message, so the serializer writes the "$type" discriminator
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(message, ProtocolJson.Options);
        return WriteFrameAsync(FrameKind.Json, json, token);
    }

    // Receives a JSON message of the expected type (or of a type derived from it)
    public async Task<T> ReceiveAsync<T>(CancellationToken token = default) where T : Message
    {
        Frame frame = await ReadFrameAsync(token) ?? throw new EndOfStreamException("The connection was closed.");
        if (frame.Kind != FrameKind.Json)
            throw new InvalidDataException($"Expected a JSON frame, got {frame.Kind}.");

        Message? message = JsonSerializer.Deserialize<Message>(frame.Payload, ProtocolJson.Options);
        return message as T
               ?? throw new InvalidDataException($"Expected {typeof(T).Name}, got {message?.GetType().Name ?? "null"}.");
    }

    public Task SendTileAsync(Tile tile, Vector3[] pixels, CancellationToken token = default)
        => WriteFrameAsync(FrameKind.Tile, TileCodec.Encode(tile, pixels), token);

    public async Task<(Tile Tile, Vector3[] Pixels)> ReceiveTileAsync(CancellationToken token = default)
    {
        Frame frame = await ReadFrameAsync(token) ?? throw new EndOfStreamException("The connection was closed.");
        if (frame.Kind != FrameKind.Tile)
            throw new InvalidDataException($"Expected a tile frame, got {frame.Kind}.");

        return TileCodec.Decode(frame.Payload);
    }

    public ValueTask DisposeAsync() => stream.DisposeAsync();
}
