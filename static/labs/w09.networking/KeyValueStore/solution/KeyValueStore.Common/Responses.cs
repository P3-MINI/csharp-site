using System.Text.Json;
using System.Text.Json.Serialization;

namespace KeyValueStore.Common;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(OkResponse), "ok")]
[JsonDerivedType(typeof(ValueResponse), "value")]
[JsonDerivedType(typeof(NotFoundResponse), "notFound")]
[JsonDerivedType(typeof(CounterResponse), "counter")]
[JsonDerivedType(typeof(KeysResponse), "keys")]
[JsonDerivedType(typeof(ErrorResponse), "error")]
public abstract record Response;

public sealed record OkResponse : Response;

public sealed record ValueResponse(string Key, JsonElement Value) : Response;

public sealed record NotFoundResponse(string Key) : Response;

public sealed record CounterResponse(string Key, long Value) : Response;

public sealed record KeysResponse(IReadOnlyList<string> Keys) : Response;

public sealed record ErrorResponse(string Message) : Response;
