using System.Text.Json.Serialization;

namespace Chat.Common;

// The discriminator tells the deserializer which record to create,
// e.g. {"type":"say","text":"Hello!"}.
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Join), "join")]
[JsonDerivedType(typeof(Say), "say")]
[JsonDerivedType(typeof(Leave), "leave")]
[JsonDerivedType(typeof(Welcome), "welcome")]
[JsonDerivedType(typeof(UserJoined), "joined")]
[JsonDerivedType(typeof(UserLeft), "left")]
[JsonDerivedType(typeof(Broadcast), "broadcast")]
[JsonDerivedType(typeof(Error), "error")]
public abstract record Message;

// Client -> server

public sealed record Join(string Nickname) : Message;

public sealed record Say(string Text) : Message;

public sealed record Leave : Message;

// Server -> client

public sealed record Welcome(IReadOnlyList<string> Online) : Message;

public sealed record UserJoined(string Nickname) : Message;

public sealed record UserLeft(string Nickname) : Message;

public sealed record Broadcast(string From, string Text, DateTimeOffset SentAt) : Message;

public sealed record Error(string Reason) : Message;
