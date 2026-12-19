using System.Text.Json;
using System.Text.Json.Serialization;

namespace KeyValueStore.Common;

// The "type" property in JSON tells the deserializer which record to create.
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(GetRequest), "get")]
[JsonDerivedType(typeof(SetRequest), "set")]
[JsonDerivedType(typeof(DeleteRequest), "delete")]
[JsonDerivedType(typeof(IncrementRequest), "increment")]
[JsonDerivedType(typeof(ListRequest), "list")]
public abstract record Request;

public sealed record GetRequest(string Key) : Request;

public sealed record SetRequest(string Key, JsonElement Value) : Request;

public sealed record DeleteRequest(string Key) : Request;

public sealed record IncrementRequest(string Key, long By = 1) : Request;

public sealed record ListRequest : Request;
