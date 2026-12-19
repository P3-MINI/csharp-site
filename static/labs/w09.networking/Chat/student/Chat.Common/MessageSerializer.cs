using System.Text.Json;

namespace Chat.Common;

public static class MessageSerializer
{
    // Web defaults: camelCase property names, case-insensitive reading.
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static byte[] Serialize(Message message)
    {
        // TODO Stage 1
        throw new NotImplementedException();
    }

    public static Message Deserialize(ReadOnlySpan<byte> utf8Json)
    {
        // TODO Stage 1
        throw new NotImplementedException();
    }
}
