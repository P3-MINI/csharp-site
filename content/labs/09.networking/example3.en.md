---
title: "Example Task 3"
weight: 30
bookHidden: "true"
---

# Laboratory Task 3 – TCP, Serialization, Concurrency

> [!NOTE]
> ## Starting code
> {{< filetree dir="labs/w09.networking/KeyValueStore/student" >}}

## Key-Value Store – a Networked JSON Database

The goal of this task is to complete a small networked key-value store, similar in spirit to Redis. A server keeps a dictionary that maps string keys to arbitrary JSON values, many clients talk to it at the same time over TCP, and the data survives a server restart thanks to snapshots written to a JSON file.

The solution consists of four projects:

- `KeyValueStore.Common` – the protocol shared by the client and the server: request and response records (`Requests.cs`, `Responses.cs`), shared serializer options (`KvJson.Options`) and message framing (`MessageFraming.cs`).
- `KeyValueStore.Server` – the store (`KvStore.cs`), request handling (`RequestHandler.cs`), the TCP server (`KvServer.cs`), persistence (`StorePersistence.cs`) and `Program.cs`.
- `KeyValueStore.Client` – a ready-made REPL client. You do not need to modify it, but it uses your `MessageFraming` code.
- `KeyValueStore.Tests` – automated tests, one class per stage (`Stage1Tests` ... `Stage4Tests`).

> Everything outside the `// TODO` comments is already implemented. Your part begins in **Stage 1**.

Run the server and the client in two terminals (the arguments are optional; the defaults are shown):

```bash
dotnet run --project KeyValueStore.Server -- 5000 store.json
dotnet run --project KeyValueStore.Client -- localhost 5000
```

The client understands the following commands:

```text
set <key> <json>       store any JSON value, e.g. set user {"name":"Ada","age":36}
get <key>              print the value
del <key>              delete the key
incr <key> [by]        atomically add 'by' (default 1) to an integer value
list                   list all keys
bench <key> <n> [c]    send n increments over c connections (default 8), atomic incr
naive <key> <n> [c]    the same, but with get + set on the client (check-then-act)
help, quit
```

## Useful Links

- [Lecture: TCP]({{< ref "/lectures/10.ipc/tcp" >}})
- [Lecture: Serialization]({{< ref "/lectures/10.ipc/serialization" >}})
- [Microsoft Learn: How to serialize properties of derived classes with System.Text.Json](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/polymorphism)
- [Microsoft Learn: BinaryPrimitives Class](https://learn.microsoft.com/en-us/dotnet/api/system.buffers.binary.binaryprimitives?view=net-10.0)
- [Microsoft Learn: Stream.ReadExactlyAsync Method](https://learn.microsoft.com/en-us/dotnet/api/system.io.stream.readexactlyasync?view=net-10.0)
- [Microsoft Learn: Stream.ReadAtLeastAsync Method](https://learn.microsoft.com/en-us/dotnet/api/system.io.stream.readatleastasync?view=net-10.0)
- [Microsoft Learn: TcpListener Class](https://learn.microsoft.com/en-us/dotnet/api/system.net.sockets.tcplistener?view=net-10.0)
- [Microsoft Learn: ConcurrentDictionary.AddOrUpdate Method](https://learn.microsoft.com/en-us/dotnet/api/system.collections.concurrent.concurrentdictionary-2.addorupdate?view=net-10.0)
- [Microsoft Learn: PeriodicTimer Class](https://learn.microsoft.com/en-us/dotnet/api/system.threading.periodictimer?view=net-10.0)
- [Microsoft Learn: File.Move Method](https://learn.microsoft.com/en-us/dotnet/api/system.io.file.move?view=net-10.0)
- [Microsoft Learn: Console.CancelKeyPress Event](https://learn.microsoft.com/en-us/dotnet/api/system.console.cancelkeypress?view=net-10.0)

## Stage 1: Protocol and Message Framing (4 pts.)

TCP delivers a stream of bytes, not messages. Both sides must agree on where one message ends and the next begins. Every message is a frame:

```text
[  Length  ] [        Payload        ]
| 4 bytes  | |       N bytes ...     |
|  Int32   | | UTF-8 JSON (N bytes)  |
| big-end. | |                       |
```

Open the `KeyValueStore.Common` project.

1. Files `Requests.cs` and `Responses.cs`: (**1 pt.**)
   - Mark the abstract records `Request` and `Response` as polymorphic, so that `JsonSerializer.Serialize<Request>(new GetRequest("a"))` produces `{"type":"get","key":"a"}` and deserializing that text as `Request` creates a `GetRequest`.
   - The discriminator property is named `type`. Use the following discriminator values:

     | Request            | `type`        | Response           | `type`       |
     |--------------------|---------------|--------------------|--------------|
     | `GetRequest`       | `"get"`       | `OkResponse`       | `"ok"`       |
     | `SetRequest`       | `"set"`       | `ValueResponse`    | `"value"`    |
     | `DeleteRequest`    | `"delete"`    | `NotFoundResponse` | `"notFound"` |
     | `IncrementRequest` | `"increment"` | `CounterResponse`  | `"counter"`  |
     | `ListRequest`      | `"list"`      | `KeysResponse`     | `"keys"`     |
     |                    |               | `ErrorResponse`    | `"error"`    |

2. Method `MessageFraming.WriteMessageAsync<T>`: (**1 pt.**)
   - Serialize `message` to UTF-8 JSON bytes using `KvJson.Options`.
   - If the payload is longer than `MaxMessageSize`, throw `InvalidDataException`.
   - Build the frame in one array: the payload length as a 4-byte **big-endian** `Int32` (use `BinaryPrimitives`), followed by the payload. Write it with a **single** `WriteAsync` (see the warning about Nagle's algorithm in Workshop 9), then flush the stream.
   - **Hint:** Build the whole frame in one array and write it with a single `WriteAsync` call. Two small writes in a row can be delayed by TCP (Nagle's algorithm combined with delayed acknowledgements) by tens of milliseconds per request.
3. Method `MessageFraming.ReadMessageAsync<T>`: (**2 pts.**)
   - Read the 4-byte header. If the stream ends **before the first byte** of the header, the peer closed the connection cleanly – return `default` (`null`).
   - If the stream ends in the middle of the header, throw `EndOfStreamException`.
   - If the length is negative or greater than `MaxMessageSize`, throw `InvalidDataException` – never allocate a buffer of a size received from the network without checking it.
   - Read exactly `length` payload bytes and deserialize them as `T` using `KvJson.Options`.
   - **Hint:** `ReadAtLeastAsync(buffer, minimumBytes, throwOnEndOfStream: false, token)` returns the number of bytes read, so it can tell "0 bytes" apart from "some bytes". `ReadExactlyAsync` throws `EndOfStreamException` by itself.

### Testing

Run the `Stage1Tests` tests.

## Stage 2: Thread-Safe Store (3 pts.)

The server handles every client on a separate task, so the store is used by many threads at the same time.

Open the `KeyValueStore.Server` project.

1. Class `KvStore`: methods `TryGet`, `Set`, `Delete` and `ListKeys`: (**1 pt.**)
   - Implement them on top of the provided `ConcurrentDictionary<string, JsonElement> _items`.
   - `Set` stores `value.Clone()`, so the stored element does not depend on the document it was parsed from.
   - `ListKeys` returns the keys sorted with `StringComparer.Ordinal`.
2. Method `KvStore.Increment(string key, long by)`: (**1 pt.**)
   - If the key does not exist, it is created with the value `by`. Otherwise the stored value must be an integer (`JsonValueKind.Number` and `TryGetInt64` succeeds) and it is replaced with `value + by`. Return the new value.
   - If the stored value is not an integer, throw `InvalidOperationException` with the message `Value of '<key>' is not an integer.`
   - The operation **must be atomic**: 1000 concurrent calls `Increment("n", 1)` must always end with `n = 1000`.
   - **Hint:** "Check-then-act" (`TryGetValue` followed by an assignment) loses updates when two threads read the same old value. Use `ConcurrentDictionary.AddOrUpdate`, which retries the update when another thread changed the value in the meantime. Use `JsonSerializer.SerializeToElement(number)` to turn a `long` into a `JsonElement`.
3. Method `RequestHandler.Handle(Request request)`: (**1 pt.**)
   - Use a `switch` expression on the request type and return:
     - `GetRequest` → `ValueResponse(key, value)` or `NotFoundResponse(key)`,
     - `SetRequest` → `OkResponse`,
     - `DeleteRequest` → `OkResponse` if the key was removed, otherwise `NotFoundResponse(key)`,
     - `IncrementRequest` → `CounterResponse(key, newValue)`,
     - `ListRequest` → `KeysResponse(keys)`,
     - any other request → `ErrorResponse`.
   - If the store throws `InvalidOperationException`, return `ErrorResponse(e.Message)` instead of letting the exception escape.

### Testing

Run the `Stage2Tests` tests.

## Stage 3: Concurrent TCP Server (3 pts.)

Open `KvServer.cs`. The server keeps the tasks of connected clients in `_clients` so that it can wait for them during shutdown.

1. Method `RunAsync(CancellationToken token)`: (**1 pt.**)
   - Create a `TcpListener` on `endpoint`, start it and print `Listening on <endpoint>`.
   - In a loop, accept clients with `AcceptTcpClientAsync(token)`. For every client assign a new id (`Interlocked.Increment(ref _nextClientId)`), start `HandleClientAsync` **without awaiting it** and store its task in `_clients`.
   - When `token` is cancelled, stop accepting (catch `OperationCanceledException`), stop the listener and `await` all tasks still present in `_clients`.
2. Method `HandleClientAsync(int id, TcpClient client, CancellationToken token)`: (**2 pts.**)
   - Print `[<id>] Connected: <remote endpoint>`. Dispose the `client` when done.
   - In a loop: read a `Request` with `MessageFraming.ReadMessageAsync<Request>`, pass it to `handler.Handle` and write the `Response` back with `MessageFraming.WriteMessageAsync<Response>`.
   - When `ReadMessageAsync` returns `null`, the client disconnected – leave the loop and print `[<id>] Disconnected`.
   - If the payload is not a valid request (`JsonException`, or `NotSupportedException` when the `type` discriminator is missing), send back an `ErrorResponse` and keep serving the client. The whole frame has been read, so the stream is still in sync.
   - `OperationCanceledException` (server shutdown) and network errors (`IOException`, `InvalidDataException`, `SocketException`) must end only this client's handler and must not crash the server. Print a short message for each case.
   - In `finally`, remove the client's entry from `_clients`.

### Testing

Run the `Stage3Tests` tests. Then start the server and the client and try:

```text
> set user {"name":"Ada","age":36,"tags":["math"]}
OK
> get user
{"name":"Ada","age":36,"tags":["math"]}
> incr user
ERROR: Value of 'user' is not an integer.
> incr hits 10
10
> get nope
(not found) nope
> list
hits
user
> bench counter 10000 16
atomic: 10000 increments over 16 connections in 76 ms, counter = 10000
> naive racy 10000 16
naive: 10000 increments over 16 connections in 96 ms, racy = 1058
```

The `naive` command increments with a `get` followed by a `set` sent from the client. Every server call is thread-safe, but the pair of them is not atomic – most of the updates are lost. That is why the protocol has a dedicated `increment` request.

## Stage 4: Persistence and Graceful Shutdown (2 pts.)

Open `StorePersistence.cs` and `Program.cs` in the server project.

1. Methods `SaveAsync` and `LoadAsync`: (**1 pt.**)
   - `SaveAsync` serializes `store.Snapshot()` with `KvJson.Options` to the file `path + ".tmp"`, closes it, and then replaces `path` with `File.Move(tempPath, path, overwrite: true)`. Thanks to this, a crash during writing never leaves a half-written snapshot behind.
   - `LoadAsync` does nothing if the file does not exist. Otherwise it deserializes a `Dictionary<string, JsonElement>` and passes it to `store.Load`.
2. Method `RunPeriodicSnapshotsAsync` and `Program.cs`: (**1 pt.**)
   - `RunPeriodicSnapshotsAsync` uses a `PeriodicTimer` to call `SaveAsync` every `interval` and prints `Snapshot saved: <count> keys`. Cancelling `token` ends the method without an exception.
   - In `Program.cs`: on `Console.CancelKeyPress` set `e.Cancel = true` (the process must not be killed) and cancel `cts`. Load the snapshot before starting the server, run `RunPeriodicSnapshotsAsync` every 10 seconds next to the server, and after `RunAsync` returns, wait for the snapshot task and write the final snapshot.

### Testing Everything

1. Run the `Stage4Tests` tests.
2. Start the server, store a few values, run `bench counter 10000`.
3. Press `Ctrl+C` in the server terminal – the server should print:

   ```text
   Shutting down...
   Saved 4 keys. Bye.
   ```

4. Start the server again – `list` and `get counter` must show the data from before the restart.

> [!TIP]
> ## Example solution
> {{< filetree dir="labs/w09.networking/KeyValueStore/solution" >}}
