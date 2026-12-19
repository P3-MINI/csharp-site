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

    public Task WriteFrameAsync(FrameKind kind, ReadOnlyMemory<byte> payload, CancellationToken token = default)
    {
        throw new NotImplementedException();
    }

    // Returns null when the other side has closed the connection before the next frame
    public Task<Frame?> ReadFrameAsync(CancellationToken token = default)
    {
        throw new NotImplementedException();
    }

    public Task SendAsync(Message message, CancellationToken token = default)
    {
        throw new NotImplementedException();
    }

    // Receives a JSON message of the expected type (or of a type derived from it)
    public Task<T> ReceiveAsync<T>(CancellationToken token = default) where T : Message
    {
        throw new NotImplementedException();
    }

    public Task SendTileAsync(Tile tile, Vector3[] pixels, CancellationToken token = default)
    {
        throw new NotImplementedException();
    }

    public Task<(Tile Tile, Vector3[] Pixels)> ReceiveTileAsync(CancellationToken token = default)
    {
        throw new NotImplementedException();
    }

    public ValueTask DisposeAsync() => stream.DisposeAsync();
}
