using System.Text.Json;
using System.Text.Json.Serialization;

namespace KeyValueStore.Common;

// TODO Stage 1: mark the hierarchy as polymorphic with a "type" discriminator (see the task description).
public abstract record Request;

public sealed record GetRequest(string Key) : Request;

public sealed record SetRequest(string Key, JsonElement Value) : Request;

public sealed record DeleteRequest(string Key) : Request;

public sealed record IncrementRequest(string Key, long By = 1) : Request;

public sealed record ListRequest : Request;
