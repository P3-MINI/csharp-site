using System.Text.Json;

namespace KeyValueStore.Common;

public static class KvJson
{
    // Shared by the client, the server and the snapshot file.
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
