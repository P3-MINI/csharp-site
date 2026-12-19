using System.Text.Json;
using System.Text.Json.Serialization;

namespace KeyValueStore.Common;

// TODO Stage 1: mark the hierarchy as polymorphic with a "type" discriminator (see the task description).
public abstract record Response;

public sealed record OkResponse : Response;

public sealed record ValueResponse(string Key, JsonElement Value) : Response;

public sealed record NotFoundResponse(string Key) : Response;

public sealed record CounterResponse(string Key, long Value) : Response;

public sealed record KeysResponse(IReadOnlyList<string> Keys) : Response;

public sealed record ErrorResponse(string Message) : Response;
