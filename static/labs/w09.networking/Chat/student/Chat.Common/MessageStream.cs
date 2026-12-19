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

    public Task WriteAsync(Message message, CancellationToken token = default)
    {
        // TODO Stage 2
        throw new NotImplementedException();
    }

    /// <returns>The next message, or <c>null</c> when the other side closed the connection.</returns>
    public Task<Message?> ReadAsync(CancellationToken token = default)
    {
        // TODO Stage 2
        throw new NotImplementedException();
    }
}
