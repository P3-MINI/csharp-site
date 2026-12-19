using System.Text.Json;

namespace RenderFarm.Protocol;

public static class ProtocolJson
{
    // Web defaults: camelCase property names, case-insensitive reading
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web);
}
