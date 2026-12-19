using System.Text.Json;
using KeyValueStore.Common;

namespace KeyValueStore.Client;

public static class CommandParser
{
    public const string Help = """
        Commands:
          set <key> <json>       store any JSON value, e.g. set user {"name":"Ada","age":36}
          get <key>              print the value
          del <key>              delete the key
          incr <key> [by]        atomically add 'by' (default 1) to an integer value
          list                   list all keys
          bench <key> <n> [c]    send n increments over c connections (default 8), atomic incr
          naive <key> <n> [c]    the same, but with get + set on the client (check-then-act)
          help, quit
        """;

    // Parses one REPL line into a request; throws FormatException for invalid input.
    public static Request Parse(string line)
    {
        string[] parts = line.Trim().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            throw new FormatException("Empty command.");

        return (parts[0].ToLowerInvariant(), parts.Length) switch
        {
            ("get", 2) => new GetRequest(parts[1]),
            ("set", 3) => new SetRequest(parts[1], ParseJson(parts[2])),
            ("del", 2) => new DeleteRequest(parts[1]),
            ("incr", 2) => new IncrementRequest(parts[1]),
            ("incr", 3) => new IncrementRequest(parts[1], long.Parse(parts[2])),
            ("list", 1) => new ListRequest(),
            _ => throw new FormatException($"Invalid command: {line}"),
        };
    }

    private static JsonElement ParseJson(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<JsonElement>(text);
        }
        catch (JsonException e)
        {
            throw new FormatException($"Invalid JSON value: {e.Message}");
        }
    }

    public static string Format(Response response) => response switch
    {
        OkResponse => "OK",
        ValueResponse r => r.Value.GetRawText(),
        NotFoundResponse r => $"(not found) {r.Key}",
        CounterResponse r => r.Value.ToString(),
        KeysResponse r => r.Keys.Count == 0 ? "(empty)" : string.Join(Environment.NewLine, r.Keys),
        ErrorResponse r => $"ERROR: {r.Message}",
        _ => response.ToString(),
    };
}
