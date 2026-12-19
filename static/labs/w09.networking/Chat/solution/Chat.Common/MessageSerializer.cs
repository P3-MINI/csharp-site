using System.Text.Json;

namespace Chat.Common;

public static class MessageSerializer
{
    // Web defaults: camelCase property names, case-insensitive reading.
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static byte[] Serialize(Message message)
    {
        // The static type is Message, so the serializer writes the "type" discriminator.
        return JsonSerializer.SerializeToUtf8Bytes(message, Options);
    }

    public static Message Deserialize(ReadOnlySpan<byte> utf8Json)
    {
        try
        {
            return JsonSerializer.Deserialize<Message>(utf8Json, Options)
                   ?? throw new ProtocolException("The message is null.");
        }
        catch (JsonException ex)
        {
            throw new ProtocolException($"Invalid message: {ex.Message}", ex);
        }
        catch (NotSupportedException ex)
        {
            // Thrown when the "type" discriminator is missing: Message itself is abstract.
            throw new ProtocolException($"Invalid message: {ex.Message}", ex);
        }
    }
}
