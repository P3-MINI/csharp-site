namespace Chat.Common;

// TODO Stage 1: Make Message polymorphic. Use "type" as the discriminator property
// and the discriminator values listed in the task description.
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
