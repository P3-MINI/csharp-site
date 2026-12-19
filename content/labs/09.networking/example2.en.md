---
title: "Example Task 2"
weight: 20
bookHidden: "true"
---

# Laboratory Task 2 – TCP Chat

> [!NOTE]
> ## Starting code
> {{< filetree dir="labs/w09.networking/Chat/student" >}}

## Multi-Client Chat over TCP

The goal of this task is to complete a console chat: one server and any number of clients connected to it over TCP. Every line a user types is delivered to everyone in the chat. The server must serve many clients at the same time, and one slow or crashed client must not disturb the others.

The solution consists of four projects:

- `Chat.Common` – the messages, their JSON serialization and the framing protocol. Used by both the server and the client.
- `Chat.Server` – the server application. Usage: `Chat.Server [port]` (default port `5000`).
- `Chat.Client` – the client application. Usage: `Chat.Client <nickname> [host] [port]` (defaults: `localhost`, `5000`).
- `Chat.Tests` – unit tests for **Stage 1** and **Stage 2**. Run them with `dotnet test`.

> Everything not marked with `// TODO` is already implemented, in particular `ProtocolException`, `ClientConnection`, `MessageFormatter` and the `Program.cs` files (except for one `TODO` in the client).
> Your part begins in **Stage 1**.

Run the server and a few clients, each in its own terminal:

```bash
dotnet run --project Chat.Server
dotnet run --project Chat.Client -- alice
dotnet run --project Chat.Client -- bob
```

A client session (as seen by `alice`) looks like this:

```text
* Welcome! Online: alice
* bob joined the chat
[14:02] bob: Hi, anybody here?
Hello bob!
[14:02] alice: Hello bob!
* bob left the chat
```

## Useful Links

- [TCP lecture]({{< ref "/lectures/10.ipc/tcp" >}}) and [Serialization lecture]({{< ref "/lectures/10.ipc/serialization" >}})
- [Microsoft Learn: TcpListener](https://learn.microsoft.com/en-us/dotnet/api/system.net.sockets.tcplistener?view=net-10.0)
- [Microsoft Learn: TcpClient](https://learn.microsoft.com/en-us/dotnet/api/system.net.sockets.tcpclient?view=net-10.0)
- [Microsoft Learn: BinaryPrimitives](https://learn.microsoft.com/en-us/dotnet/api/system.buffers.binary.binaryprimitives?view=net-10.0)
- [Microsoft Learn: How to serialize properties of derived classes with System.Text.Json](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/polymorphism)
- [Microsoft Learn: ConcurrentDictionary](https://learn.microsoft.com/en-us/dotnet/api/system.collections.concurrent.concurrentdictionary-2?view=net-10.0)

## The Protocol

Every message is a record derived from the abstract record `Message` (file `Chat.Common/Messages.cs`):

| Record | Direction | Discriminator | Meaning |
|---|---|---|---|
| `Join(string Nickname)` | client → server | `join` | The first message of every client. |
| `Say(string Text)` | client → server | `say` | A line typed by the user. |
| `Leave()` | client → server | `leave` | The user is leaving the chat. |
| `Welcome(IReadOnlyList<string> Online)` | server → client | `welcome` | The join was accepted; nicknames of everyone online. |
| `UserJoined(string Nickname)` | server → client | `joined` | Another user joined. |
| `UserLeft(string Nickname)` | server → client | `left` | Another user left. |
| `Broadcast(string From, string Text, DateTimeOffset SentAt)` | server → client | `broadcast` | A chat message, sent to everyone (also to its author). |
| `Error(string Reason)` | server → client | `error` | Something went wrong, e.g. the nickname is taken. |

A message is serialized to UTF-8 JSON with camelCase property names, and the `type` property tells which record it is:

```json
{"type":"say","text":"Hello bob!"}
```

TCP is a byte stream, so it does not preserve message boundaries. Every message is therefore sent as a **frame**: a 4-byte header with the payload length, followed by the payload itself:

```text
[  Length  ] [        Payload        ]
| 4 bytes  | |       N bytes ...     |
|  Int32   | |   UTF-8 JSON message  |
|big-endian|
```

A payload is at most `MessageStream.MaxMessageSize` (64 KiB) long.

## Stage 1: Messages and Serialization (2 pts.)

**Project:** `Chat.Common`
**Files:** `Messages.cs`, `MessageSerializer.cs`

1. **Polymorphic messages:** (**1 pt.**)
   - Mark the `Message` record so that `System.Text.Json` serializes and deserializes it polymorphically.
   - The discriminator property is named `type`, its values are listed in the table above.
2. **`MessageSerializer`:** (**1 pt.**)
   - `Serialize` converts a message to UTF-8 JSON bytes. Use the provided `Options`.
   - `Deserialize` converts UTF-8 JSON bytes back to a message.
   - Any invalid input (malformed JSON, `null`, an unknown or a missing `type`) must result in a `ProtocolException`. If the serializer threw an exception, pass it as `InnerException`.
   - **Hint:** Serialize the message through its static type `Message`, otherwise the discriminator is not written.
   - **Hint:** A missing discriminator makes the serializer try to create the abstract `Message` itself, which throws `NotSupportedException`, not `JsonException`.

## Stage 2: Framing (3 pts.)

**Project:** `Chat.Common`
**File:** `MessageStream.cs`

`MessageStream` wraps any `Stream` (`NetworkStream` in the applications, `MemoryStream` in the tests) and sends and receives whole messages.

1. **`WriteAsync`:** (**1 pt.**)
   - Serialize the message. If the payload is longer than `MaxMessageSize`, throw `ProtocolException` without writing anything.
   - Build the frame (header + payload) in one array using `BinaryPrimitives.WriteInt32BigEndian`, write it to the stream with a **single** `WriteAsync` (see the warning about Nagle's algorithm in Workshop 9) and flush it.
   - Many tasks may call `WriteAsync` on the same `MessageStream` at once (the server broadcasts to a client from many handlers). Guard the write with a `SemaphoreSlim` so that frames never interleave. Waiting for the semaphore must respect the `token` (see the lecture [Non-exclusive Locking]({{< ref "/lectures/12.synchronization/non-exclusive-locking" >}})):
     ```csharp
     await _writeLock.WaitAsync(token); // _writeLock = new SemaphoreSlim(1, 1)
     try { /* write the frame */ }
     finally { _writeLock.Release(); }
     ```
2. **`ReadAsync`:** (**2 pts.**)
   - Read the 4-byte header. If the stream ends **before the first byte** of the header, the other side closed the connection cleanly: return `null`. If it ends in the middle of the header, throw `ProtocolException`.
   - Decode the length with `BinaryPrimitives.ReadInt32BigEndian`. A negative length or one greater than `MaxMessageSize` is a `ProtocolException` – never allocate a buffer of a size received from the network without checking it.
   - Read exactly `length` bytes of the payload with `ReadExactlyAsync`. If the stream ends too early, throw `ProtocolException`.
   - Deserialize and return the message.
   - **Hint:** `ReadExactlyAsync` throws `EndOfStreamException` both at the beginning and in the middle of the buffer. `ReadAtLeastAsync(buffer, minimumBytes, throwOnEndOfStream: false)` returns the number of bytes read instead, which lets you tell the two cases apart.

### Testing

After this stage, all tests in `Chat.Tests` should pass:

```bash
dotnet test
```

## Stage 3: The Server (4 pts.)

**Project:** `Chat.Server`
**File:** `ChatServer.cs`

The joined clients are kept in `_clients`, a `ConcurrentDictionary` from nickname to `ClientConnection` (nicknames are case-insensitive). It is accessed by many handler tasks at once, so use only its atomic operations (`TryAdd`, `TryRemove`, enumeration). Log events to the console with the provided `Log` method.

1. **`RunAsync`:** (**1 pt.**)
   - The listener is already started. Accept clients in a loop with `AcceptTcpClientAsync(token)`.
   - For every client, start `HandleClientAsync` **without awaiting it** and keep the returned task in a list (removing completed ones from time to time).
   - When the `token` is cancelled (Ctrl+C, already wired in `Program.cs`), log `Shutting down...`, wait for all handlers to finish and log `Server stopped.`. `RunAsync` must then return normally.
2. **`JoinAsync`:** (**1 pt.**)
   - Read the first message. If the client disconnected, return `null`. If it is not a `Join`, reply with an `Error` and return `null`.
   - Trim the nickname. It must have 1 to `MaxNicknameLength` characters and no whitespace, otherwise reply with an `Error` and return `null`.
   - Create a `ClientConnection` and register it in `_clients`. If the nickname is already taken, reply with an `Error` and return `null`.
   - Send a `Welcome` with the sorted nicknames of everyone online and return the connection.
   - **Hint:** Checking `ContainsKey` and then calling `TryAdd` is a race – two clients could both pass the check. `TryAdd` alone is atomic.
3. **`HandleClientAsync`:** (**1 pt.**)
   - Dispose of the `TcpClient` at the end. Join the client using `JoinAsync`; if it was rejected, return.
   - Log `<nickname> joined from <endpoint>.` and broadcast `UserJoined` to everyone except the new client.
   - Read messages until the stream ends: for `Say`, log `<nickname>: <text>` and broadcast a `Broadcast` with the current time; for `Leave`, stop; for anything else, reply with an `Error`.
   - The method must **never throw**: catch cancellation (server shutdown) silently and log any other exception.
   - Finally, remove the client from `_clients`, log `<nickname> left.` and, unless the server is shutting down, broadcast `UserLeft`.
   - **Hint:** Use `TryRemove(KeyValuePair)`, which removes the entry only if it still holds this very connection.
4. **`BroadcastAsync` and `SendOrDisconnectAsync`:** (**1 pt.**)
   - `BroadcastAsync` sends the message to every client in `_clients` (except `except`) **concurrently** using `SendOrDisconnectAsync`, and waits for all of the sends.
   - `SendOrDisconnectAsync` sends the message with a timeout of `SendTimeout` (link the `token` with a timeout). If the send fails for any reason, call `client.Disconnect()` and, if it returned `true`, log `Dropping <nickname>: <error>`. It must never throw.

> [!WARNING]
> A send cancelled in the middle may leave half a frame in the stream, after which the client can no longer understand anything the server sends. That is why the server disconnects such a client instead of trying again. Disconnecting closes the socket, so the pending read in the client's handler fails and the handler cleans up as usual.

### Testing

Run the server and connect two clients. Until Stage 4 is done, you can use the example solution's client. The server log should look like this:

```text
[14:01:55] Listening on 0.0.0.0:5000. Press Ctrl+C to stop.
[14:02:03] alice joined from 127.0.0.1:47672.
[14:02:10] bob joined from 127.0.0.1:47682.
[14:02:12] bob: Hi, anybody here?
[14:02:20] alice: Hello bob!
[14:02:31] bob left.
^C[14:02:40] Shutting down...
[14:02:40] alice left.
[14:02:40] Server stopped.
```

Connecting a second `alice` (or `ALICE`) must fail with `! The nickname 'ALICE' is already taken.`, and killing a client process must not affect the others.

## Stage 4: The Client (3 pts.)

**Project:** `Chat.Client`
**Files:** `Program.cs`, `ChatClient.cs`

The client has to do two things at once: wait for lines typed by the user and wait for messages from the server. Each of them is a loop running in its own task.

1. **Ctrl+C and `RunAsync`:** (**1 pt.**)
   - In `Program.cs`, handle `Console.CancelKeyPress`: cancel `cts` and prevent the process from being killed immediately.
   - In `RunAsync` (the connection and the `Join` are already done), start `ReceiveLoopAsync` and `SendLoopAsync` with a token linked to `token`.
   - When **either** loop ends (the server disconnected, the user typed `/quit`, or Ctrl+C was pressed), cancel the other one and wait for both.
   - Finally, try to send `Leave` with a timeout of one second. Ignore any exception – the server may already be gone.
2. **`ReceiveLoopAsync`:** (**1 pt.**)
   - Read messages and print each of them using `MessageFormatter.Format`.
   - When the server closes the connection, print `* Disconnected by the server.`.
   - On `IOException` or `ProtocolException`, print `* Connection lost: <error>`. Cancellation ends the loop silently.
3. **`SendLoopAsync`:** (**1 pt.**)
   - Read lines from the console. Skip empty lines, send other lines as `Say`.
   - End the loop when the user types `/quit` or the standard input ends (`ReadLine` returns `null`).
   - Cancellation ends the loop silently, `IOException` and `ProtocolException` print `! Cannot send: <error>`.

> [!WARNING]
> `Console.ReadLine` blocks and cannot be cancelled. `Console.In.ReadLineAsync(token)` does not help either – on the console it runs synchronously and blocks the calling thread. Run `Console.ReadLine` on the thread pool (`Task.Run`) and stop waiting for it with `WaitAsync(token)`. The blocked thread is a background thread, so it does not keep the process alive.

### Testing Everything

1. Run the server and three clients. Every message should appear in all three clients.
2. Type `/quit` in one client – the others should print `* <nickname> left the chat`.
3. Kill one client (close its terminal) – the server should log that it left and the others should keep chatting.
4. Press Ctrl+C in a client – it should exit immediately and the server should log that it left.
5. Press Ctrl+C in the server – it should log `Server stopped.` and all clients should print `* Disconnected by the server.` and exit.

> [!TIP]
> ## Example solution
> {{< filetree dir="labs/w09.networking/Chat/solution" >}}
