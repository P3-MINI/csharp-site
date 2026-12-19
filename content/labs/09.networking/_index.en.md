---
title: "Networking, serialization"
weight: 90
---

## Tutorial 9: Networking, Serialization

The scope of this laboratory covers communication between programs over a network: the TCP protocol (`TcpListener`, `TcpClient`, `NetworkStream`), dividing a stream of bytes into messages (*framing*), serialization of objects to JSON (`System.Text.Json`) and to a binary format (`BinaryWriter`, `BinaryReader`, `BinaryPrimitives`), servers handling many clients concurrently, and the UDP protocol (`UdpClient`, broadcast).

In Workshop 8, the ray tracer used all cores of one computer. Today, it will use many programs at once: a **server** splits the image into tiles and sends them over the network to **workers**, which render them and send the pixels back.

More details can be found in the lectures: [Network]({{< ref "/lectures/10.ipc/network" >}}), [TCP]({{< ref "/lectures/10.ipc/tcp" >}}), [UDP]({{< ref "/lectures/10.ipc/udp" >}}) and [Serialization]({{< ref "/lectures/10.ipc/serialization" >}}).

### Addresses, Ports and Protocols

A program on another computer is identified by an **IP address** (`127.0.0.1` – *localhost* – means the same computer) and a **port** – a number from `0` to `65535` selecting one of the programs listening on that computer. In .NET, the pair is an `IPEndPoint`.

- **TCP** – a *connection* between two programs. Data arrives reliably and in order, as a continuous **stream of bytes**.
- **UDP** – single *datagrams*, without a connection. A datagram may be lost, duplicated or reordered, but it can be sent to all computers in the local network at once (*broadcast*).

Most services on the Internet use HTTP, a protocol built on top of TCP; in .NET, it is available through `HttpClient`. Today, we will design our own protocol directly on TCP.

> [!WARNING]
> When a program starts listening for connections for the first time, Windows asks whether to allow it through the firewall. Allow access at least for private networks.

### TCP in .NET

The server waits for clients with a `TcpListener`; the client connects with a `TcpClient`. Each side then gets a `NetworkStream` – an ordinary `Stream` (Workshop 6) connected to the other side:

```csharp
// Server
var listener = new TcpListener(IPAddress.Any, 5000); // any network interface, port 5000
listener.Start();
using TcpClient client = await listener.AcceptTcpClientAsync(); // waits for a client
NetworkStream stream = client.GetStream();
byte[] buffer = new byte[100];
int read = await stream.ReadAsync(buffer); // 0 = the client closed the connection

// Client
using var client = new TcpClient();
await client.ConnectAsync("127.0.0.1", 5000);
await client.GetStream().WriteAsync("Hello"u8.ToArray());
```

`ReadAsync` returns **as many bytes as have arrived so far**. TCP keeps the order of the bytes, but not the boundaries of the writes.

### Serialization with `System.Text.Json`

**Serialization** turns an object into bytes or text that can be saved or sent; **deserialization** recreates the object. `JsonSerializer` reads and writes the public properties of an object:

```csharp
public record Point(float X, float Y);

string json = JsonSerializer.Serialize(new Point(1, 2.5f)); // {"X":1,"Y":2.5}
Point? point = JsonSerializer.Deserialize<Point>(json);
byte[] utf8 = JsonSerializer.SerializeToUtf8Bytes(point); // the same JSON as UTF-8 bytes
```

- `JsonSerializerOptions` configure the serializer. They are expensive to create, so create them once. `new JsonSerializerOptions(JsonSerializerDefaults.Web)` uses `camelCase` names and case-insensitive reading.
- Attributes fine-tune the result: `[JsonIgnore]` skips a property, `[JsonPropertyName("x")]` renames it.
- To create an object, the deserializer uses a public parameterless constructor and then sets the properties, or the only public constructor whose parameter names match the properties (like the primary constructor of a record). `[JsonConstructor]` chooses one of several constructors.

## Task 1 - RenderFarm: Distributed Rendering

The solution consists of five projects:

- `RenderFarm.Tracing` – the ray tracer (ready),
- `RenderFarm.Protocol` – messages, serialization and frames, shared by both programs,
- `RenderFarm.Server` – splits the image into tiles, hands them out and assembles the result,
- `RenderFarm.Worker` – renders the tiles it receives,
- `RenderFarm.Tests` – unit tests of the protocol (ready).

A conversation between the server and a worker:

```mermaid
%%{init: {"fontFamily": "ui-monospace, SFMono-Regular, Consolas, liberation mono, Menlo, monospace"}}%%
sequenceDiagram
    participant S as Server
    participant W as Worker
    W->>S: Hello (name, cores)
    S->>W: JobMessage (scene, camera, tile size)
    loop until all tiles are done
        S->>W: TileAssignment (tile)
        W->>S: tile pixels (binary)
    end
    S->>W: NoMoreWork
```

### Stage 0: The Starter Code

Download the starter code below. All the classes you will work on already exist; the methods to implement throw `NotImplementedException`. `RenderFarm.Tracing` is the ray tracer from Workshop 8 with a few additions:

- `record struct Tile(int X, int Y, int Width, int Height)` – a rectangular part of the image.
- `Camera.Tiles(int size)` – splits the image into tiles of `size` x `size` pixels.
- `Camera.RenderTile(IHittable world, Tile tile)` – renders a tile (with `Parallel.For`) and returns its pixels row by row.
- `Image.SetTile(Tile tile, Vector3[] pixels)` copies a tile into the image, and `Image.SaveBmp(string path)` saves it.

The server has three commands:

```bash
cd RenderFarm.Server
dotnet run -- local # renders the image in this process - the reference result
dotnet run -- json # serializes the scene and reads it back
dotnet run # serves on port 5000 (serve <port> for another port)
```

```text
Rendered 640x360 in 5.1 s, saved local.bmp
```

Run each program in its own terminal, from the directory of its project. In Rider or Visual Studio, several run configurations can run at the same time.

> [!NOTE]
> #### Stage 0
> {{< filetree dir="labs/w09.networking/RenderFarm.00" >}}

### Stage 1: Serializing the Scene

Every worker needs the scene and the camera. The server sends them as a `RenderJob` (`RenderFarm.Protocol/RenderJob.cs`) serialized to JSON, with the options from `ProtocolJson.Options`. The `json` command serializes a job, deserializes it and compares the results. Run it:

```text
Serialized job: 238 characters (indented copy saved to job.json)
Deserialized scene: 0 objects, camera 640x360, 100 samples per pixel
Round trip FAILED: the JSON differs
```

The scene is lost on the way. Open `job.json` – the spheres are empty objects.

> [!IMPORTANT]
> #### Polymorphic serialization
>
> `Scene.Objects` is a `List<IHittable>`. The serializer only knows the declared type `IHittable`, which has no properties, and when reading, it could not tell whether to create a `Sphere` or a `Plane`. The attributes `[JsonPolymorphic]` and `[JsonDerivedType]` on the base type register the derived types and their names (*type discriminators*):
> ```csharp
> [JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
> [JsonDerivedType(typeof(Circle), "circle")]
> [JsonDerivedType(typeof(Square), "square")]
> public abstract record Shape;
> ```
> The serializer writes the discriminator as the first property, `{"$type":"circle","radius":1}`, and uses it to choose the type when reading. An unregistered derived type throws `NotSupportedException`.

In `RenderFarm.Tracing`:

1. Make `IHittable` polymorphic with the discriminator `"$type"`, registering `Sphere` (`"sphere"`) and `Plane` (`"plane"`).
2. Do the same for `Material`: `Lambertian` (`"lambertian"`), `Metal` (`"metal"`), `EmissiveMaterial` (`"emissive"`).
3. Mark `Camera.ImageHeight` with `[JsonIgnore]` – it is computed from the width and the aspect ratio.
4. Mark `Scene.Objects` with `[JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]`.

> [!WARNING]
> `Scene.Objects` has no setter. By default, the deserializer cannot assign a list to such a property, so it **silently skips** it – the scene arrives empty, without any error. `Populate` makes it add the elements to the existing list instead.

```text
Serialized job: 1144 characters (indented copy saved to job.json)
Deserialized scene: 7 objects, camera 640x360, 100 samples per pixel
Round trip OK
```

```json
{
  "scene": {
    "objects": [
      {
        "$type": "sphere",
        "center": { "x": 0, "y": 0, "z": 0 },
        "radius": 1000,
        "mat": { "$type": "emissive", "color": { "x": 0.5, "y": 0.7, "z": 1 } }
      },
      ...
```

> [!NOTE]
> #### Stage 1
> {{< filetree dir="labs/w09.networking/RenderFarm.01" >}}

### Stage 2: Framing

TCP delivers a stream of bytes, not messages. Two messages of 100 bytes may arrive as one read of 200 bytes, as reads of 1 and 199 bytes, or in any other pieces. We will therefore prefix every message (a *frame*) with a header:

| Bytes | Content |
|---|---|
| 0–3 | payload length (`int`, big-endian) |
| 4 | kind: `1` – JSON message, `2` – binary tile (`FrameKind`) |
| 5... | payload |

> [!IMPORTANT]
> #### Byte order and `BinaryPrimitives`
>
> Processors differ in the order in which they store the bytes of a number. *Little-endian* ones (x86, most ARM) store the least significant byte first, *big-endian* ones the most significant byte first. Network protocols traditionally use big-endian. `BinaryPrimitives` (namespace `System.Buffers.Binary`) reads and writes numbers in a chosen order on every processor:
> ```csharp
> byte[] header = new byte[4];
> BinaryPrimitives.WriteInt32BigEndian(header, 258); // 00 00 01 02
> int length = BinaryPrimitives.ReadInt32BigEndian(header);
> ```

> [!IMPORTANT]
> #### Reading an exact number of bytes
>
> A single `ReadAsync` may return fewer bytes than requested. These methods read in a loop until they have enough:
> - `ReadExactlyAsync(buffer, token)` – exactly `buffer.Length` bytes; `EndOfStreamException` if the stream ends earlier.
> - `ReadAtLeastAsync(buffer, minimumBytes, throwOnEndOfStream: false, token)` – returns the number of bytes read, which is smaller only if the stream ends. It tells a clean end of the connection (`0` bytes before a new frame) from a broken frame.

Implement two methods of `MessageStream` (`RenderFarm.Protocol/MessageStream.cs`):

1. `WriteFrameAsync(kind, payload, token)`:
   - throw `InvalidDataException` if the payload is longer than `MaxPayload`;
   - create **one** array of `5 + payload.Length` bytes with the header and the payload (`payload.CopyTo(frame.AsMemory(5))`);
   - write it with a single `WriteAsync` and call `FlushAsync`.
2. `ReadFrameAsync(token)`:
   - read the header with `ReadAtLeastAsync`. `0` bytes – return `null` (the other side has closed the connection); `1`–`4` bytes – throw `EndOfStreamException`;
   - throw `InvalidDataException` if the length is negative or greater than `MaxPayload`, or if the kind is not a defined `FrameKind` (`Enum.IsDefined`);
   - read the payload with `ReadExactlyAsync`.

> [!WARNING]
> Send a frame with a **single write**. With two writes (the header, then the payload), *Nagle's algorithm* in TCP holds the payload back until the other side acknowledges the header – and acknowledgments are typically delayed by 40 ms (Linux) or 200 ms (Windows). Every message would then take tens of milliseconds.

`MessageStream` works with any `Stream`, so it can be tested without a network, on a `MemoryStream`. Run the tests from the directory with `RenderFarm.slnx`:

```bash
dotnet test
```

The tests in `MessageStreamTests.cs` should now pass; the others still fail.

> [!NOTE]
> #### Stage 2
> {{< filetree dir="labs/w09.networking/RenderFarm.02" >}}

### Stage 3: Messages and Binary Tiles

The control messages are small and varied, so we send them as JSON. The pixels of a tile are a large block of numbers with a fixed layout – a case for a binary format. A 64x64 tile is about 49 KB in binary and about 180 KB as JSON, where every float is written as text.

#### Messages

`Messages.cs` contains the abstract record `Message` and its derived records `Hello`, `JobMessage`, `TileAssignment` and `NoMoreWork`. Make `Message` polymorphic with the discriminator `"$type"`, registering them as `"hello"`, `"job"`, `"tile"` and `"done"`. Then implement in `MessageStream`:

1. `SendAsync(message, token)` – serialize the message with `JsonSerializer.SerializeToUtf8Bytes(message, ProtocolJson.Options)` and send it as a `FrameKind.Json` frame.
2. `ReceiveAsync<T>(token)` – read a frame and deserialize it as `Message`. Throw:
   - `EndOfStreamException` if there is no frame (`null`) – the connection was closed in the middle of a conversation;
   - `InvalidDataException` if it is not a JSON frame, or if the message is not a `T`.

Code expecting a particular message is then a single line: `Hello hello = await stream.ReceiveAsync<Hello>(token);`. To accept one of several messages, receive a `Message` and use pattern matching.

> [!WARNING]
> The discriminator is written only when an object is serialized **as the base type**. `SerializeToUtf8Bytes(new NoMoreWork(), options)` infers the type `NoMoreWork` and writes `{}`. In `SendAsync`, the parameter has the type `Message`, so the result is `{"$type":"done"}`.

#### Tiles

`TileCodec` encodes a rendered tile in the format below. `BinaryWriter` and `BinaryReader` always use little-endian, so the format is the same on all computers.

| Bytes | Content |
|---|---|
| 0–15 | `X`, `Y`, `Width`, `Height` (`int`) |
| 16... | `Width * Height` pixels, row by row: `R`, `G`, `B` (`float`) |

1. `TileCodec.Encode(tile, pixels)` – throw `ArgumentException` if the number of pixels does not match the tile. Write the fields with a `BinaryWriter` over a `MemoryStream`.
2. `TileCodec.Decode(payload)` – throw `InvalidDataException` if the payload is shorter than 16 bytes, if the size of the tile is not positive, or if the length is not exactly `16 + 12 * Width * Height`. Read the fields with a `BinaryReader`.
3. `MessageStream.SendTileAsync(tile, pixels, token)` – send the encoded tile as a `FrameKind.Tile` frame.
4. `MessageStream.ReceiveTileAsync(token)` – read a frame (`null` – `EndOfStreamException`; not a tile – `InvalidDataException`) and decode it.

All 18 tests should now pass.

> [!NOTE]
> #### Stage 3
> {{< filetree dir="labs/w09.networking/RenderFarm.03" >}}

### Stage 4: One Server, One Worker

Time to connect the programs. The server waits for one worker and gives it all the tiles, one after another.

> [!IMPORTANT]
> #### Listening addresses
>
> `new TcpListener(IPAddress.Any, port)` accepts connections arriving on any network interface – from other computers and from the same computer. `IPAddress.Loopback` would accept only local connections. `client.Client.RemoteEndPoint` gives the address and port of the other side.

Implement `ServeAsync(port)` in the server:

1. Create the job as in the `json` command, a `Queue<Tile>` with `job.Camera.Tiles(job.TileSize)`, and an empty `Image` of the camera's size.
2. Start a `TcpListener` on `IPAddress.Any`, accept one client, and stop the listener. Wrap the client's stream in a `MessageStream`.
3. Receive `Hello`, print the worker's name and address, and send the `JobMessage`.
4. For every tile: send a `TileAssignment`, receive the tile, check that it is the tile we asked for (otherwise throw `InvalidDataException`), copy it into the image, and print the progress.
5. Send `NoMoreWork` and save the image to `render.bmp`.

The worker's `Main` is ready: it reads the arguments `[host] [port]` (by default `127.0.0.1` and `5000`), cancels a `CancellationTokenSource` on Ctrl+C, and handles network errors. Implement `RunAsync(host, port, name, slow, token)`:

1. Connect a `TcpClient` with `ConnectAsync(host, port, token)` and wrap its stream in a `MessageStream`.
2. Send `Hello` with the name and `Environment.ProcessorCount`, and receive the `JobMessage`.
3. In a loop, receive a `Message`:
   - `TileAssignment` – render the tile with `job.Camera.RenderTile(job.Scene, tile)`. If `slow` is set, wait `await Task.Delay(500, token)`, so that rendering takes long enough to observe. Then send the tile back;
   - `NoMoreWork` – end the loop;
   - anything else – throw `InvalidDataException`.

Start the server, then the worker:

```text
Listening on port 5000, 60 tiles to render. Waiting for a worker...
Worker 'archlinux-116449' (24 cores) connected from 127.0.0.1:34092
[  1/60] tile (0, 0) rendered by archlinux-116449
...
[ 60/60] tile (576, 320) rendered by archlinux-116449
Done in 5.0 s, saved render.bmp
```

```text
Connected to 127.0.0.1:5000 as archlinux-116449
No more work - rendered 60 tiles.
```

> [!NOTE]
> #### Stage 4
> ![Stage 4]({{< relurl "/labs/w09.networking/RenderFarm.04/image.png" >}})
> {{< filetree dir="labs/w09.networking/RenderFarm.04" >}}

### Stage 5: Many Workers

Now the server accepts workers all the time and talks to each of them concurrently. Workers may join at any moment, and they may disappear at any moment (a crash, Ctrl+C, a network failure) – a tile assigned to such a worker must not be lost.

> [!IMPORTANT]
> #### Handling many connections
>
> The accept loop starts handling a client and, without awaiting it, accepts the next one:
> ```csharp
> while (true)
> {
>     TcpClient client = await listener.AcceptTcpClientAsync(token);
>     handlers.Add(HandleClientAsync(client, token)); // started, not awaited
> }
> ```
> A handler spends most of its time waiting for the network, so many connections need only a few threads. The tasks are kept in a list, so the server can await them before exiting. Until then, nobody observes their exceptions, so a handler must catch them itself.

> [!IMPORTANT]
> #### `TaskCompletionSource`
>
> A `TaskCompletionSource` creates a `Task` that we complete ourselves, with `TrySetResult()`. It turns any event into something that can be awaited:
> ```csharp
> var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
> // one handler: done.TrySetResult();
> // elsewhere: await done.Task;
> ```
> `RunContinuationsAsynchronously` makes the awaiting code continue on another thread, instead of inside the `TrySetResult` call.

`RenderCoordinator` holds the state shared by all handlers: a `ConcurrentQueue<Tile>` of pending tiles, the image, the counter `_completed`, the dictionary `TilesPerWorker`, and `Completion` – a task completed when all tiles are done. Implement its `HandleWorkerAsync(client, token)`:

1. Receive `Hello` and send the `JobMessage`, as in Stage 4.
2. While `Completion` is not completed:
   - take a tile from the queue and remember it in a local variable `Tile? inFlight`;
   - send it, receive the result, check it and copy it into the image. Tiles do not overlap, so no lock is needed;
   - set `inFlight = null`, count the tile in `TilesPerWorker` (`AddOrUpdate`) and in `_completed` (`Interlocked.Increment`), and print the progress. The handler of the last tile calls `_allDone.TrySetResult()`;
   - if the queue is empty, other workers are still rendering – and a tile of a failed worker may come back. Wait `await Task.Delay(100, token)` and try again.
3. Send `NoMoreWork` and print `Worker '<name>' finished.`.
4. Catch `OperationCanceledException` (the server is shutting down) and the errors of a lost worker: `IOException`, `SocketException`, `InvalidDataException`, `JsonException` – print `Worker '<name>' failed:` with the message. In `finally`, if `inFlight` is not `null`, return it to the queue and print `Tile (x, y) returned to the queue.`.

> [!WARNING]
> Set `inFlight = null` **right after** the tile is stored. Otherwise, a later failure would return a finished tile to the queue, and it would be rendered twice.

Then rewrite `ServeAsync(port)`:

```mermaid
%%{init: {"fontFamily": "ui-monospace, SFMono-Regular, Consolas, liberation mono, Menlo, monospace"}}%%
flowchart LR
    A[accept loop] -- starts --> H1[HandleWorkerAsync]
    A -- starts --> H2[HandleWorkerAsync]
    H1 <--> Q[(RenderCoordinator)]
    H2 <--> Q
    Q -- Completion --> M[ServeAsync]
```

1. Create a `CancellationTokenSource cts` canceled by Ctrl+C (as in the worker), the `RenderCoordinator` and the listener.
2. Create a second source for the accept loop, linked to the first one: `CancellationTokenSource.CreateLinkedTokenSource(cts.Token)`. Implement `AcceptWorkersAsync`: it accepts clients with the accept token, starts `HandleWorkerAsync` for each of them with `cts.Token`, and adds the tasks to the list `workers`. It ends on `OperationCanceledException` and stops the listener in `finally`.
3. Start `AcceptWorkersAsync` and wait: `await coordinator.Completion.WaitAsync(cts.Token)`. On Ctrl+C, it throws `OperationCanceledException`.
4. Shut down: cancel the accept token, await the accept loop, then `await Task.WhenAll(workers)`.
5. Save the image (after Ctrl+C, the missing tiles stay black) and print `TilesPerWorker`.

The second token source stops accepting new workers when the image is done, while the connected handlers still finish normally and send `NoMoreWork`. Only Ctrl+C cancels the handlers.

Start the server with `dotnet run`, then three workers with `dotnet run -- --slow`. After a few seconds, stop one of the workers with Ctrl+C:

```text
Listening on port 5000, 60 tiles to render. Waiting for workers...
Worker 'archlinux-118533' (24 cores) connected from 127.0.0.1:52930
Worker 'archlinux-118571' (24 cores) connected from 127.0.0.1:52940
Worker 'archlinux-118607' (24 cores) connected from 127.0.0.1:52954
[  1/60] tile (0, 0) rendered by archlinux-118533
...
Worker 'archlinux-118571' failed: The connection was closed.
Tile (128, 128) returned to the queue.
...
[ 60/60] tile (128, 128) rendered by archlinux-118533
Worker 'archlinux-118533' finished.
All tiles rendered in 17.2 s.
Worker 'archlinux-118607' finished.
Saved render.bmp (60/60 tiles).
  archlinux-118533: 27 tiles
  archlinux-118571: 7 tiles
  archlinux-118607: 26 tiles
```

Also try starting a worker in the middle of the rendering, and pressing Ctrl+C in the server's terminal.

> [!NOTE]
> #### Stage 5
> {{< filetree dir="labs/w09.networking/RenderFarm.05" >}}

### Stage 6: Finding the Server with UDP

So far, a worker on another computer has to be given the server's address. The server can instead announce itself: every second, it broadcasts a UDP datagram `RENDERFARM 5000` to all computers in the local network. A worker started without an address waits for an announcement and connects to its sender.

> [!IMPORTANT]
> #### `UdpClient`
>
> UDP sends and receives whole datagrams – no connections, no streams. The address `IPAddress.Broadcast` delivers a datagram to all computers in the local network. Broadcasting must be allowed on the socket with `EnableBroadcast` (`UdpClient` does it by itself only when sending to `IPAddress.Broadcast`):
> ```csharp
> // Sender
> using var sender = new UdpClient { EnableBroadcast = true };
> await sender.SendAsync("hello"u8.ToArray(), new IPEndPoint(IPAddress.Broadcast, 5001), token);
>
> // Receiver - listens on port 5001
> using var receiver = new UdpClient(5001);
> UdpReceiveResult result = await receiver.ReceiveAsync(token);
> Console.WriteLine($"{Encoding.UTF8.GetString(result.Buffer)} from {result.RemoteEndPoint}");
> ```
> A lost announcement does not matter – the next one comes a second later.

Implement the static class `Discovery` (`RenderFarm.Protocol/Discovery.cs`):

1. `AnnounceAsync(tcpPort, token)` – until canceled, send the UTF-8 text `RENDERFARM <tcpPort>` to `IPAddress.Broadcast` and `Discovery.Port` every second. End quietly on `OperationCanceledException`; on `SocketException`, print `Discovery disabled:` with the message.
2. `FindServerAsync(timeout, token)` – wait for a datagram `RENDERFARM <number>` (ignore others) and return `new IPEndPoint(result.RemoteEndPoint.Address, tcpPort)`. After the timeout, return `null`: use a linked token source with `CancelAfter(timeout)`, and catch `OperationCanceledException` only `when (!token.IsCancellationRequested)`.

Several workers on one computer must be able to listen on the same port, so create the receiving socket like this:

```csharp
using var udp = new UdpClient();
udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
udp.Client.Bind(new IPEndPoint(IPAddress.Any, Discovery.Port));
```

In the server, run `AnnounceAsync(port, acceptToken)` next to the accept loop and await it after the loop. In the worker's `Main`, make `host` default to `null`. When no host is given, print `Looking for a server...` and call `FindServerAsync` with a 5-second timeout; if no server is found, print how to pass the address and return `1`.

```text
Looking for a server...
Connected to 192.168.0.15:5000 as archlinux-128473
No more work - rendered 30 tiles.
```

The worker connects to the network address of the server even on the same computer – the announcement comes through the network interface.

> [!WARNING]
> Broadcasts are often blocked: by public Wi-Fi networks, by firewalls, and on Windows by virtual network adapters (VPN, WSL, Hyper-V). That is why the worker still accepts the address as an argument.

> [!NOTE]
> #### Stage 6
> {{< filetree dir="labs/w09.networking/RenderFarm.06" >}}

## Example Tasks

Complete an example task from previous years. If you are able to finish it within 90 minutes, you are well-prepared for class.

- [Task 1: Quack III Arena (TCP, framing, JSON and binary messages)]({{< ref "/labs/09.networking/example1" >}})
- [Task 2: TCP Chat (framing, polymorphic JSON, concurrent server)]({{< ref "/labs/09.networking/example2" >}})
- [Task 3: Key-Value Store (concurrent server, atomic operations, persistence)]({{< ref "/labs/09.networking/example3" >}})
