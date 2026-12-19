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
        // TODO Stage 1
        throw new NotImplementedException();
    }

    public static async Task<T?> ReadMessageAsync<T>(Stream stream, CancellationToken token)
    {
        // TODO Stage 1
        throw new NotImplementedException();
    }
}
