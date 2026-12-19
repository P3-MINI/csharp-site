---
title: "Networking, serialization"
weight: 90
---

## Tutorial 9: Networking, Serialization

The scope of this laboratory covers communication between programs over a network: the TCP protocol (`TcpListener`, `TcpClient`, `NetworkStream`), dividing a stream of bytes into messages (*framing*), serialization of objects to JSON (`System.Text.Json`) and to a binary format (`BinaryWriter`, `BinaryReader`, `BinaryPrimitives`), servers handling many clients concurrently, and the UDP protocol (`UdpClient`, broadcast).

In Workshop 8, we made the ray tracer use all cores of a single computer. Today, we will go one step further and use many computers: a **server** will split the image into tiles and send them over the network to **workers**, which render them and send the pixels back. For this, both sides must agree on how the data is transferred (a network protocol) and how objects are turned into bytes and back (serialization).

More details can be found in the lectures: [Network]({{< ref "/lectures/10.ipc/network" >}}), [TCP]({{< ref "/lectures/10.ipc/tcp" >}}), [UDP]({{< ref "/lectures/10.ipc/udp" >}}) and [Serialization]({{< ref "/lectures/10.ipc/serialization" >}}).

### Addresses, Ports and Protocols

A program on another computer is identified by an **IP address** (e.g. `192.168.1.20`, or `127.0.0.1` – *localhost* – for the same computer) and a **port** – a number from `0` to `65535` that selects one of the programs listening on that computer (e.g. `5000`). In .NET, the pair is represented by `IPEndPoint`.

The two most common transport protocols are:

- **TCP** – a *connection* between two programs. Data arrives reliably, in order and without duplicates, as a continuous **stream of bytes**. Used whenever data must not be lost: web pages, files, our tiles.
- **UDP** – single *datagrams* sent without a connection. A datagram may be lost, duplicated or arrive out of order, but there is no connection to set up, and a datagram can be sent to all computers in the local network at once (*broadcast*). Used for discovery, games, streaming.

> [!WARNING]
> When a program starts listening for connections for the first time, Windows asks whether to allow it through the firewall. To connect from other computers, allow access at least for private networks. On university or public Wi-Fi networks, the computers often cannot reach each other at all – in that case, run all programs on one computer.

### TCP in .NET

The server creates a `TcpListener` for a port, starts it, and waits for clients with `AcceptTcpClientAsync`. The client creates a `TcpClient` and connects with `ConnectAsync`. Each side then gets a `NetworkStream` from `GetStream()` – an ordinary `Stream` (see Workshop 6) whose writes are sent to the other side and whose reads return the received data:

```csharp
// Server
var listener = new TcpListener(IPAddress.Any, 5000); // IPAddress.Any - accept connections on all network interfaces
listener.Start();
using TcpClient client = await listener.AcceptTcpClientAsync(); // waits for a client
NetworkStream stream = client.GetStream();
byte[] buffer = new byte[100];
int read = await stream.ReadAsync(buffer);                      // returns 0 when the client closes the connection

// Client
using var client = new TcpClient();
await client.ConnectAsync("127.0.0.1", 5000);
await client.GetStream().WriteAsync("Hello"u8.ToArray());
```

`ReadAsync` returns **as many bytes as have arrived so far** (at least one, at most the size of the buffer), or `0` when the other side has closed the connection. TCP preserves the order of the bytes, but not the boundaries of the writes – this will be the subject of Stage 2.

### Serialization with `System.Text.Json`

**Serialization** turns an object into a sequence of bytes or text that can be saved or sent; **deserialization** recreates the object. The `JsonSerializer` class reads the public properties of an object with reflection (Workshop 7):

```csharp
public record Point(float X, float Y);

string json = JsonSerializer.Serialize(new Point(1, 2.5f));  // {"X":1,"Y":2.5}
Point? point = JsonSerializer.Deserialize<Point>(json);
byte[] utf8 = JsonSerializer.SerializeToUtf8Bytes(point);    // the same JSON as UTF-8 bytes
```

The behavior is configured with `JsonSerializerOptions`. Creating options is expensive, so create them once and reuse them. `new JsonSerializerOptions(JsonSerializerDefaults.Web)` gives the conventions of web APIs: `camelCase` property names and case-insensitive reading. Attributes on types and properties fine-tune the result, e.g. `[JsonIgnore]` skips a property and `[JsonPropertyName("x")]` renames it.

To deserialize, `JsonSerializer` must create the object. It uses a public parameterless constructor and then sets the properties, or – when a class has no parameterless constructor – its only public constructor, whose parameter names must match the property names (ignoring case), like the primary constructor of a record. When there are several constructors, `[JsonConstructor]` selects one.

## Task 1 - RenderFarm: Distributed Rendering

In this task, you will build **RenderFarm** – a distributed version of the ray tracer from Workshops 3 and 8. The solution consists of four projects:

```text
RenderFarm/
├── RenderFarm.Tracing/    <- the ray tracer (library, ready)
├── RenderFarm.Protocol/   <- messages, serialization, framing (library, shared by the server and the workers)
├── RenderFarm.Server/     <- splits the image into tiles, hands them out, assembles the result
└── RenderFarm.Worker/     <- renders the tiles it receives
```

The core of the task is Stages 1–5 (about 100 minutes); Stage 6 is optional. A typical session looks like this:

```text
 Server                                   Worker
   |  <------------ Hello (name, cores) ----  |   JSON
   |  ---- Job (scene, camera, tile size) --> |   JSON
   |  ---- TileAssignment (tile) ----------> |   JSON
   |  <------------ tile pixels ------------  |   binary
   |  ---- TileAssignment (tile) ----------> |
   |  <------------ tile pixels ------------  |
   |                   ...                    |
   |  ---- NoMoreWork ----------------------> |   JSON
```

All commands in this tutorial are run from the directory of the project in question, e.g. `RenderFarm.Server`. Each program runs in its own terminal (in Rider or Visual Studio, you can start several run configurations at the same time).

### Stage 0: The Starter Code

Download the starter code below. The `RenderFarm.Tracing` library contains the ray tracer from Workshop 8 (the namespace is now `RenderFarm.Tracing`) with a few additions:

1. `public readonly record struct Tile(int X, int Y, int Width, int Height)` – a rectangular part of the image: the top-left pixel and the size.
2. `Camera.Tiles(int size)` – splits the image into tiles of `size` x `size` pixels (the tiles at the right and bottom edges may be smaller).
3. `Camera.RenderTile(IHittable world, Tile tile)` – renders a single tile and returns its pixels row by row (`tile.Width * tile.Height` colors), computing the rows in parallel with `Parallel.For`. `Camera.Render` now renders the whole image as one big tile.
4. `Image.SetTile(Tile tile, Vector3[] pixels)` – copies the pixels of a tile into the image, and `Image.SaveBmp(string path)` – saves the image as a BMP file.

`RenderFarm.Protocol` is empty, and `RenderFarm.Worker` only prints a message. The server has a single command, which renders the image locally – it will be the reference for our results:

```bash
cd RenderFarm.Server
dotnet run -- local
```

```text
Rendered 640x360 in 5.1 s, saved local.bmp
```

> [!NOTE]
> #### Stage 0
> {{< filetree dir="labs/w09.networking/RenderFarm.00" >}}

### Stage 1: Serializing the Scene

Every worker needs the scene and the camera. Instead of building the same scene in every program, the server will send it over the network as JSON – so we can change the scene in one place. We start by making the ray tracer types serializable and checking that a round trip (object → JSON → object) loses nothing.

> [!IMPORTANT]
> #### Polymorphic serialization
>
> `Scene.Objects` is a `List<IHittable>` – it contains spheres and planes, but its declared element type is an interface. When reading the JSON back, the serializer cannot know whether to create a `Sphere` or a `Plane`, unless the JSON says so. The `[JsonPolymorphic]` and `[JsonDerivedType]` attributes on the base type (a class or an interface) register the derived types and their names (*type discriminators*):
> ```csharp
> [JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
> [JsonDerivedType(typeof(Circle), "circle")]
> [JsonDerivedType(typeof(Square), "square")]
> public abstract record Shape;
> ```
> The serializer then adds the discriminator as the first property of the object, `{"$type":"circle","radius":1}`, and uses it to choose the type when reading. Only the registered types can be serialized through the base type – an unknown derived type throws `NotSupportedException`.

#### Annotating the Tracer

In `RenderFarm.Tracing` (add `using System.Text.Json.Serialization;` where needed):

1. Mark `IHittable` as polymorphic with the discriminator property `"$type"`, and register `Sphere` as `"sphere"` and `Plane` as `"plane"`.
2. Mark `Material` the same way, registering `Lambertian` (`"lambertian"`), `Metal` (`"metal"`) and `EmissiveMaterial` (`"emissive"`).
3. Mark `Camera.ImageHeight` with `[JsonIgnore]` – it is computed from `ImageWidth` and `AspectRatio`, so there is no point in sending it.
4. Mark `Scene.Objects` with `[JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]` (see the warning below).

The other types need no attributes: `Sphere`, `Plane` and the materials have constructors whose parameters match their properties (`Sphere(Vector3 center, float radius, Material mat)`), `Vector3` has a parameterless constructor and settable properties, and `Camera` has settable properties.

> [!WARNING]
> `Scene.Objects` has no setter – it is initialized with an empty list. By default, the deserializer cannot assign a new list to it, so it **silently skips** the objects, and the scene arrives empty, without any error. `JsonObjectCreationHandling.Populate` tells the deserializer to add the elements to the existing list instead.

#### The RenderJob Record

In `RenderFarm.Protocol`, create:

1. A file `RenderJob.cs` with the record `public sealed record RenderJob(Scene Scene, Camera Camera, int TileSize);` – everything a worker needs to render any tile.
2. A static class `ProtocolJson` (`ProtocolJson.cs`) with the property `public static JsonSerializerOptions Options { get; }`, initialized with `new(JsonSerializerDefaults.Web)`. All parts of the protocol will use these options.

#### The `json` Command

The server's `Program.cs` recognizes the commands with list patterns, as in Workshop 6. Add a command `json`, implemented by a method `int JsonRoundTrip()`:

1. Create a job: `new RenderJob(Scenes.Default(), Scenes.DefaultCamera(), TileSize: 64)`.
2. Serialize it to a string with `ProtocolJson.Options` and print its length. For reading, also save an indented version (`WriteIndented = true`, in a copy of the options: `new JsonSerializerOptions(ProtocolJson.Options) { WriteIndented = true }`) to `job.json`.
3. Deserialize the string back to a `RenderJob`, and print the number of objects in the scene and the size and samples of the camera.
4. Serialize the copy again and compare the two strings. Print `Round trip OK` if they are equal.

```bash
dotnet run -- json
```

```text
Serialized job: 1144 characters (indented copy saved to job.json)
Deserialized scene: 7 objects, camera 640x360, 100 samples per pixel
Round trip OK
```

Open `job.json` and find the discriminators (shortened):

```json
{
  "scene": {
    "objects": [
      {
        "$type": "sphere",
        "center": { "x": 0, "y": 0, "z": 0 },
        "radius": 1000,
        "mat": {
          "$type": "emissive",
          "color": { "x": 0.5, "y": 0.7, "z": 1 }
        }
      },
      ...
```

> [!TIP]
> The serializer always writes `$type` as the first property, and by default it requires it to be first when reading. JSON written by hand or by other programs may have the properties in a different order – `JsonSerializerOptions.AllowOutOfOrderMetadataProperties = true` accepts that (at the cost of buffering the object).

> [!NOTE]
> #### Stage 1
> {{< filetree dir="labs/w09.networking/RenderFarm.01" >}}

### Stage 2: Framing

TCP delivers a stream of bytes, not messages. If the server sends two messages of 100 bytes, the worker may receive them as one read of 200 bytes, as reads of 1 and 199 bytes, or in any other pieces. The protocol must therefore say where each message ends. We will use a **length prefix**: every message (a *frame*) starts with a header containing the length of the data that follows:

```text
| payload length : int32, big-endian | kind : byte | payload : length bytes |
```

The `kind` byte tells what the payload contains: a JSON message (`1`) or the binary pixels of a tile (`2`).

> [!IMPORTANT]
> #### Byte order and `BinaryPrimitives`
>
> An `int` takes 4 bytes, but processors differ in the order in which they store them. *Little-endian* processors (x86, most ARM) store the least significant byte first, *big-endian* ones the most significant byte first. Network protocols traditionally use big-endian (*network byte order*). The static class `BinaryPrimitives` (namespace `System.Buffers.Binary`) reads and writes numbers in a chosen order, regardless of the processor:
> ```csharp
> byte[] header = new byte[4];
> BinaryPrimitives.WriteInt32BigEndian(header, 258); // 00 00 01 02
> int length = BinaryPrimitives.ReadInt32BigEndian(header);
> ```

> [!IMPORTANT]
> #### Reading an exact number of bytes
>
> `ReadAsync` may return fewer bytes than requested, so a single read is not enough to get a whole header or payload. `Stream` has methods that read in a loop until they have enough:
> - `await stream.ReadExactlyAsync(buffer, token)` – reads exactly `buffer.Length` bytes; throws `EndOfStreamException` if the stream ends earlier.
> - `await stream.ReadAtLeastAsync(buffer, minimumBytes, throwOnEndOfStream: false, token)` – reads at least `minimumBytes` bytes, or fewer if the stream ends; returns the number of bytes read. It lets us tell a clean end of the connection (0 bytes before a new frame) from a connection broken in the middle of a frame.

#### Frames

In `RenderFarm.Protocol`, create a file `Frame.cs` with:

1. An enumeration `public enum FrameKind : byte` with the values `Json = 1` and `Tile = 2`.
2. A record `public sealed record Frame(FrameKind Kind, byte[] Payload);`.

#### The MessageStream Class

Create a class `public sealed class MessageStream(Stream stream) : IAsyncDisposable` (`MessageStream.cs`). It owns the stream: `DisposeAsync` disposes it. Define a constant `public const int MaxPayload = 1024 * 1024;` – a limit protecting us from allocating gigabytes because of a corrupted header. Implement:

1. `Task WriteFrameAsync(FrameKind kind, ReadOnlyMemory<byte> payload, CancellationToken token = default)`:
   - Throw `InvalidDataException` if the payload is longer than `MaxPayload`.
   - Create **one** array of `5 + payload.Length` bytes, write the length with `BinaryPrimitives.WriteInt32BigEndian`, the kind to byte `4`, and copy the payload after the header (`payload.CopyTo(frame.AsMemory(5))`).
   - Write the array with a single `WriteAsync` and call `FlushAsync`.
2. `Task<Frame?> ReadFrameAsync(CancellationToken token = default)`:
   - Read the 5-byte header with `ReadAtLeastAsync(header, 5, throwOnEndOfStream: false, token)`. If it returns `0`, the other side has closed the connection – return `null`. If it returns `1` to `4`, throw `EndOfStreamException`.
   - Read the length and the kind. Throw `InvalidDataException` if the length is negative or greater than `MaxPayload`, or if the kind is not a defined `FrameKind` value (`Enum.IsDefined`).
   - Read the payload with `ReadExactlyAsync` and return the frame.

> [!WARNING]
> Always send a frame with a **single write**. It is tempting to write the header and then the payload, but TCP on most systems uses *Nagle's algorithm*: a small segment is held back while previously sent data is still unacknowledged. With two writes, the payload waits until the header is acknowledged – and the other side delays its acknowledgments by up to 40 ms (Linux) or 200 ms (Windows). A request–response protocol like ours then slows down to a few frames per second. (Nagle's algorithm can also be turned off with `client.NoDelay = true`.)

#### Testing Without a Network

`MessageStream` works with any `Stream`, so we can test it without any network – on a `MemoryStream`. Download the test project `RenderFarm.Tests` from the snapshot of this stage (*Stage 2* below; you only need the `RenderFarm.Tests` directory), put it next to the other projects and add it to the solution. Run these commands from the solution directory (the one with `RenderFarm.slnx`):

```bash
dotnet sln add RenderFarm.Tests/RenderFarm.Tests.csproj
dotnet test
```

The tests write frames to a `MemoryStream`, rewind it and read them back. They also check the exact bytes of the header, a clean end of the stream, truncated frames, and invalid headers (a negative length, a 2 GB length, an unknown kind):

```text
Passed!  - Failed:     0, Passed:     9, Skipped:     0, Total:     9
```

> [!NOTE]
> #### Stage 2
> {{< filetree dir="labs/w09.networking/RenderFarm.02" >}}

### Stage 3: Messages and Binary Tiles

Now we define the messages of the protocol. The control messages are small and their structure varies, so we will send them as JSON. The pixels of a tile are a large block of numbers with a fixed layout – a perfect case for a binary format.

#### Messages

In `RenderFarm.Protocol`, create a file `Messages.cs` with an abstract record `Message` and its derived records:

```csharp
public sealed record Hello(string WorkerName, int Cores) : Message;   // worker -> server: the first message
public sealed record JobMessage(RenderJob Job) : Message;              // server -> worker: the scene, sent once
public sealed record TileAssignment(Tile Tile) : Message;              // server -> worker: render this tile
public sealed record NoMoreWork : Message;                             // server -> worker: all done, disconnect
```

Mark `Message` as polymorphic with the discriminator `"$type"` and register the derived types as `"hello"`, `"job"`, `"tile"` and `"done"`.

#### Sending and Receiving Messages

Add two methods to `MessageStream`:

1. `Task SendAsync(Message message, CancellationToken token = default)` – serializes the message with `JsonSerializer.SerializeToUtf8Bytes(message, ProtocolJson.Options)` and sends it as a `FrameKind.Json` frame.
2. `Task<T> ReceiveAsync<T>(CancellationToken token = default) where T : Message` – reads a frame and:
   - throws `EndOfStreamException` if `ReadFrameAsync` returns `null` (for the caller, a closed connection in the middle of a conversation is an error),
   - throws `InvalidDataException` if the frame is not a JSON frame,
   - deserializes the payload as `Message`, and returns it if it is a `T` (`message as T`); otherwise throws `InvalidDataException` with the name of the received type.

With `ReceiveAsync<T>`, the code expecting a particular message is short, e.g. `Hello hello = await stream.ReceiveAsync<Hello>(token);`, and an unexpected message is always an error. To receive one of several messages, use `ReceiveAsync<Message>` and check the type with pattern matching.

> [!WARNING]
> The discriminator is written only when the object is serialized **as the base type**. `JsonSerializer.SerializeToUtf8Bytes(new NoMoreWork(), options)` infers the generic type `NoMoreWork` and writes `{}` – the other side cannot tell what it is. In `SendAsync`, the parameter has the type `Message`, so the inferred type is `Message` and the result is `{"$type":"done"}`.

#### The Binary Tile Format

A tile of 64x64 pixels has 4096 colors of 3 floats each. In JSON, every float is written as text (`0.7182615`), with property names around it. Binary data takes exactly 4 bytes per float. Create a static class `TileCodec` (`TileCodec.cs`) with the format:

```text
| X | Y | Width | Height : int32 | Width * Height pixels: R, G, B : float32 |
```

1. `byte[] Encode(Tile tile, Vector3[] pixels)` – throws `ArgumentException` if `pixels.Length` is not `tile.Width * tile.Height`. Writes the fields with a `BinaryWriter` over a `MemoryStream` and returns `memory.ToArray()`.
2. `(Tile Tile, Vector3[] Pixels) Decode(byte[] payload)` – reads the tile with a `BinaryReader`, and throws `InvalidDataException` if the payload is shorter than the 16-byte header, if the width or height is not positive, or if the payload length is not exactly `16 + 12 * Width * Height`. Then reads the pixels.

`BinaryWriter` always writes little-endian numbers, so the format is the same on all computers, even though we do not use `BinaryPrimitives` here.

Add two more methods to `MessageStream`:

1. `Task SendTileAsync(Tile tile, Vector3[] pixels, CancellationToken token = default)` – sends the encoded tile as a `FrameKind.Tile` frame.
2. `Task<(Tile Tile, Vector3[] Pixels)> ReceiveTileAsync(CancellationToken token = default)` – reads a frame (`null` → `EndOfStreamException`, not a tile frame → `InvalidDataException`) and decodes it.

Copy the new test files `MessageTests.cs` and `TileCodecTests.cs` from the snapshot of this stage to your test project and run `dotnet test` (18 tests).

#### JSON vs Binary

*(Optional, if you have time.)* Add a server command `sizes`, which renders the tile `new Tile(256, 128, 64, 64)` with `RenderTile`, and prints the size of its pixels serialized to JSON (`SerializeToUtf8Bytes(pixels, ProtocolJson.Options)`) and encoded with `TileCodec.Encode`:

```text
Tile Tile { X = 256, Y = 128, Width = 64, Height = 64 }
  JSON:   177,737 bytes
  binary:  49,168 bytes (3.6x smaller)
```

The size of the JSON varies slightly between runs – the rendered colors are random.

Besides the size, binary data is also much faster to produce and parse – no conversion of numbers to text and back.

> [!NOTE]
> #### Stage 3
> {{< filetree dir="labs/w09.networking/RenderFarm.03" >}}

### Stage 4: One Server, One Worker

Time to connect the programs. In this stage, the server waits for a single worker and hands it all the tiles, one after another.

> [!IMPORTANT]
> #### Listening addresses
>
> `new TcpListener(IPAddress.Any, port)` accepts connections arriving on any network interface of the computer – both from other computers and from the same computer (`127.0.0.1`). `IPAddress.Loopback` would accept only local connections. The client connects to a concrete address: `127.0.0.1` for the same computer, or the address of the server in the local network (`ip addr` on Linux, `ipconfig` on Windows). `client.Client.RemoteEndPoint` gives the address and port of the other side of a connection.

#### The Server

Make `Main` asynchronous (`static async Task<int> Main(string[] args)`) and add a default command: when the server is run without arguments, it serves on port `5000`; `serve <port>` chooses another port. Implement `Task<int> ServeAsync(int port)`:

1. Create the job as in Stage 1, a `Queue<Tile>` with the tiles of the camera (`job.Camera.Tiles(job.TileSize)`), and an empty `Image` of the size of the camera.
2. Create and start a `TcpListener` on `IPAddress.Any` and the port. Print `Listening on port 5000, 60 tiles to render. Waiting for a worker...`.
3. Accept a single client (`using TcpClient client = await listener.AcceptTcpClientAsync();`) and stop the listener. Wrap the client's stream in a `MessageStream` (`await using`).
4. Receive `Hello` and print the name of the worker, the number of its cores and its address.
5. Send the `JobMessage`. Then, for every tile from the queue: send a `TileAssignment`, receive the tile with `ReceiveTileAsync`, check that it is the tile we asked for (throw `InvalidDataException` otherwise), copy it into the image with `SetTile`, and print the progress.
6. Send `NoMoreWork`, save the image to `render.bmp` and print the time.

#### The Worker

The worker takes optional arguments `[host] [port]`, by default `127.0.0.1` and `5000`. Its name is `$"{Environment.MachineName}-{Environment.ProcessId}"` – unique even for several workers on one computer. In `Program.cs` of `RenderFarm.Worker`:

1. In `Main`, create a `CancellationTokenSource` canceled by Ctrl+C:
   ```csharp
   Console.CancelKeyPress += (_, e) =>
   {
       e.Cancel = true; // do not kill the process, let it finish cleanly
       cts.Cancel();
   };
   ```
   Call `RunAsync` and handle its exceptions: `OperationCanceledException` → print `Canceled.`; `SocketException` (e.g. no server at the address), `IOException` (including `EndOfStreamException` – the server closed the connection) and `InvalidDataException` → print `Connection lost:` with the message, and return `1`.
2. In `Task RunAsync(string host, int port, string name, CancellationToken token)`:
   - Create a `TcpClient`, connect it with `ConnectAsync(host, port, token)` and wrap its stream in a `MessageStream`.
   - Send `Hello` with the name and `Environment.ProcessorCount`, and receive the `JobMessage`.
   - In a loop, receive a `Message`. For `NoMoreWork`, end the loop; for a `TileAssignment`, render the tile with `job.Camera.RenderTile(job.Scene, tile)` and send it back with `SendTileAsync`; for any other message, throw `InvalidDataException`.
   - Print the number of rendered tiles.

Start the server in one terminal and the worker in another:

```bash
cd RenderFarm.Server              cd RenderFarm.Worker
dotnet run                        dotnet run
```

```text
Listening on port 5000, 60 tiles to render. Waiting for a worker...
Worker 'archlinux-116449' (24 cores) connected from 127.0.0.1:34092
[  1/60] tile (0, 0) rendered by archlinux-116449
[  2/60] tile (64, 0) rendered by archlinux-116449
...
[ 60/60] tile (576, 320) rendered by archlinux-116449
Done in 5.0 s, saved render.bmp
```

```text
Connected to 127.0.0.1:5000 as archlinux-116449
No more work - rendered 60 tiles.
```

If you work in pairs, run the worker on the other computer: `dotnet run -- 192.168.1.20` (with the address of the server).

> [!NOTE]
> #### Stage 4
> ![Stage 4]({{< relurl "/labs/w09.networking/RenderFarm.04/image.png" >}})
> {{< filetree dir="labs/w09.networking/RenderFarm.04" >}}

### Stage 5: Many Workers

The whole point of a render farm is many workers rendering at the same time. The server will accept workers continuously and handle each of them concurrently – an `async` method per worker, all sharing one queue of tiles. Workers may join at any time, and they may also disappear at any time (crash, Ctrl+C, network failure) – a tile assigned to such a worker must not be lost.

> [!IMPORTANT]
> #### Handling many connections
>
> The accept loop does not await the handling of a client – it starts the handling and immediately waits for the next client:
> ```csharp
> while (true)
> {
>     TcpClient client = await listener.AcceptTcpClientAsync(token);
>     handlers.Add(HandleClientAsync(client, token)); // started, not awaited
> }
> ```
> Each handler spends most of its time waiting for the network, so hundreds of connections need only a few threads. The tasks are kept in a list so that the server can await all of them before exiting. A handler that is not awaited must catch its own exceptions – nobody would observe them otherwise.

> [!IMPORTANT]
> #### `TaskCompletionSource`
>
> A `TaskCompletionSource` creates a `Task` that is completed manually, by calling `SetResult()` or `TrySetResult()`. It turns any event into something that can be awaited:
> ```csharp
> var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
> // somewhere:   done.TrySetResult();
> // elsewhere:   await done.Task;
> ```
> `RunContinuationsAsynchronously` prevents the code awaiting the task from running synchronously inside the call to `TrySetResult`, on the thread that completed it.

#### The RenderCoordinator Class

In `RenderFarm.Server`, create a class `RenderCoordinator` (`RenderCoordinator.cs`) holding the state of one job, shared by all workers:

1. A constructor `RenderCoordinator(RenderJob job)` filling a `ConcurrentQueue<Tile>` of pending tiles with the tiles of the camera, and creating the `Image`.
2. Properties `Image Image`, `int TotalTiles`, `int CompletedTiles` (read with `Volatile.Read`), and `ConcurrentDictionary<string, int> TilesPerWorker`.
3. A private `int _completed` counter and a `TaskCompletionSource _allDone`. The property `Task Completion => _allDone.Task;` completes when all tiles are done.
4. A method `Task HandleWorkerAsync(TcpClient client, CancellationToken token)`, which talks to one worker:
   - Receive `Hello` and send the `JobMessage`, as in Stage 4.
   - Loop while `Completion` is not completed. Take a tile from the queue (`TryDequeue`) and remember it in a local variable `Tile? inFlight`. Send the assignment, receive the result, check it and copy it into the image. Tiles do not overlap, so writing them from many handlers needs no lock. Set `inFlight = null`, count the tile for the worker (`AddOrUpdate`), and increment the counter with `Interlocked.Increment`. The handler that completes the last tile calls `_allDone.TrySetResult()`.
   - If the queue is empty but `Completion` is not completed, other workers are still rendering the last tiles – and if one of them fails, its tile comes back to the queue. Wait a moment (`await Task.Delay(100, token)`) and try again.
   - After the loop, send `NoMoreWork`.
   - Catch `OperationCanceledException` (the server is shutting down) and the exceptions of a failed worker: `IOException` (including `EndOfStreamException`), `SocketException`, `InvalidDataException` and `JsonException`, and print a message. In `finally`, if `inFlight` is not `null`, return the tile to the queue.
   - Dispose the client and the stream (`using`, `await using`).

> [!WARNING]
> Set `inFlight = null` **right after** the tile is stored in the image, before anything else can fail. Otherwise, an exception in a later step (e.g. sending the next message) would return a tile that is already done to the queue, and it would be rendered twice. When a worker process is killed, the server usually sees a clean end of the stream – `ReceiveTileAsync` throws `EndOfStreamException` – rather than a `SocketException`. Both must be handled the same way.

#### Serving Many Workers

Rewrite `ServeAsync`:

1. Create a `CancellationTokenSource cts` canceled by Ctrl+C (as in the worker).
2. Create the job, the `RenderCoordinator` and the listener.
3. Create a second token source for the accept loop, linked to the first one: `using var acceptCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);`. Start the accept loop `AcceptWorkersAsync(listener, coordinator, workers, cts.Token, acceptCts.Token)` without awaiting it. The loop accepts clients with `acceptCts.Token` and starts `coordinator.HandleWorkerAsync(client, cts.Token)` for each of them, adding the task to the list `workers`. It ends on `OperationCanceledException` and stops the listener in `finally`.
4. Wait until the image is done or Ctrl+C is pressed: `await coordinator.Completion.WaitAsync(cts.Token)`. Catch `OperationCanceledException` and print `Canceled.`.
5. Shut down in order: cancel `acceptCts` (no new workers), await the accept loop, then await all handlers with `Task.WhenAll(workers)`. The list is modified only by the accept loop, so after the loop has finished it is safe to read without a lock.
6. Save the image (after Ctrl+C, the missing tiles stay black), and print the number of tiles rendered by each worker.

Why two token sources? When the image is done, we stop accepting new workers, but the connected handlers must still finish normally and send `NoMoreWork`. Only Ctrl+C cancels the handlers.

#### Trying It Out

Add an option `--slow` to the worker: after rendering each tile, wait `await Task.Delay(500, token)`. On a fast computer, the whole image takes a few seconds, which is not enough time to experiment. Arguments starting with `--` are options; the remaining ones are the host and the port.

Start the server and three workers with `dotnet run -- --slow`. After a few seconds, stop one of the workers with Ctrl+C or close its terminal:

```text
Listening on port 5000, 60 tiles to render. Waiting for workers...
Worker 'archlinux-118533' (24 cores) connected from 127.0.0.1:52930
Worker 'archlinux-118571' (24 cores) connected from 127.0.0.1:52940
Worker 'archlinux-118607' (24 cores) connected from 127.0.0.1:52954
[  1/60] tile (0, 0) rendered by archlinux-118533
...
[ 21/60] tile (0, 128) rendered by archlinux-118607
Worker 'archlinux-118571' failed: The connection was closed.
Tile (128, 128) returned to the queue.
[ 22/60] tile (64, 128) rendered by archlinux-118533
...
[ 59/60] tile (576, 320) rendered by archlinux-118607
[ 60/60] tile (128, 128) rendered by archlinux-118533
Worker 'archlinux-118533' finished.
All tiles rendered in 17.2 s.
Worker 'archlinux-118607' finished.
Saved render.bmp (60/60 tiles).
  archlinux-118533: 27 tiles
  archlinux-118571: 7 tiles
  archlinux-118607: 26 tiles
```

The tile of the stopped worker was returned to the queue and rendered at the very end by another worker.

Also try: starting a worker in the middle of the rendering, stopping all workers and starting a new one, and pressing Ctrl+C in the server's terminal.

> [!NOTE]
> #### Stage 5
> {{< filetree dir="labs/w09.networking/RenderFarm.05" >}}

### Stage 6 (Optional): Finding the Server with UDP

To connect a worker on another computer, we have to find out the server's address and type it in. Instead, the server can announce itself: every second, it will send a UDP datagram `RENDERFARM 5000` to **all** computers in the local network (a *broadcast*). A worker started without an address listens for such an announcement and connects to its sender.

> [!IMPORTANT]
> #### `UdpClient`
>
> A UDP socket sends and receives whole datagrams – there are no connections and no streams. The address `IPAddress.Broadcast` (`255.255.255.255`) delivers a datagram to all computers in the local network, which must be explicitly allowed with `EnableBroadcast`:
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
> A lost announcement is not a problem – another one comes a second later. This is a typical use of UDP.

In `RenderFarm.Protocol`, create a static class `Discovery` (`Discovery.cs`) with the constant `public const int Port = 5001;` and two methods:

1. `Task AnnounceAsync(int tcpPort, CancellationToken token)` – creates a `UdpClient` with `EnableBroadcast = true` and, until canceled, sends the UTF-8 text `RENDERFARM <tcpPort>` to `IPAddress.Broadcast` and `Port` every second. It ends quietly on `OperationCanceledException`, and on `SocketException` (e.g. a computer without a network) prints `Discovery disabled:` with the message.
2. `Task<IPEndPoint?> FindServerAsync(TimeSpan timeout, CancellationToken token)` – listens on `Port` until it receives a datagram starting with `RENDERFARM ` followed by a number, and returns `new IPEndPoint(result.RemoteEndPoint.Address, tcpPort)`. Ignore other datagrams. After the timeout, return `null` – use a token source linked to `token` with `CancelAfter(timeout)`, and catch `OperationCanceledException` only when `token` itself is not canceled (`catch (...) when (!token.IsCancellationRequested)`).

Several workers on one computer must be able to listen on the same UDP port. Instead of `new UdpClient(Port)`, create an unbound `UdpClient`, allow reusing the address and only then bind it:

```csharp
using var udp = new UdpClient();
udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
udp.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
```

In the server, start `Discovery.AnnounceAsync(port, acceptCts.Token)` next to the accept loop and await it after the loop. In the worker, when no host is given, print `Looking for a server...` and call `FindServerAsync` with a 5-second timeout. If no server is found, print how to pass the address and return `1`.

```text
Looking for a server...
Connected to 192.168.1.20:5000 as archlinux-117615
No more work - rendered 31 tiles.
```

Note that the worker connects to the network address of the server, even when both run on the same computer – the announcement arrives through the network interface.

> [!WARNING]
> Broadcasts often do not work: university and public Wi-Fi networks usually block them, firewalls drop incoming UDP datagrams, and on Windows a broadcast may leave through a different network adapter (VPN, WSL, Hyper-V) than the one you expect. That is why the worker still accepts the address as an argument.

> [!NOTE]
> #### Stage 6
> {{< filetree dir="labs/w09.networking/RenderFarm.06" >}}

### Next Steps and Further Enhancements

- **Channels:** instead of polling the queue with `Task.Delay`, use `System.Threading.Channels.Channel<T>` – a thread-safe asynchronous queue, where readers can `await` the next element.
- **Faster workers get more:** assign several tiles at once to workers with many cores, or let each worker render several tiles in parallel (with a limit equal to its number of cores).
- **Timeouts:** a worker that hangs without disconnecting blocks its tile forever, and a client that connects but never sends `Hello` keeps the server from exiting. Cancel `ReceiveTileAsync` and `ReceiveAsync<Hello>` after a timeout (`CancellationTokenSource.CancelAfter`) and treat it as a failure.
- **Progressive preview:** send each tile several times with an increasing number of samples, as in the progressive rendering of Workshop 8.
- **Source-generated serialization:** `[JsonSerializable]` and `JsonSerializerContext` generate the serialization code at compile time instead of using reflection – faster, and compatible with trimming and Native AOT.
- **HTTP:** many services communicate with HTTP and JSON instead of a custom TCP protocol. `HttpClient` with `GetFromJsonAsync` and `PostAsJsonAsync` combines everything from today in a few lines.

## Example Tasks

Complete an example task from previous years. If you are able to finish it within 90 minutes, you are well-prepared for class.

- [Task 1: Quack III Arena (TCP, framing, JSON and binary messages)]({{< ref "/labs/09.networking/example1" >}})
- [Task 2: TCP Chat (framing, polymorphic JSON, concurrent server)]({{< ref "/labs/09.networking/example2" >}})
- [Task 3: Key-Value Store (concurrent server, atomic operations, persistence)]({{< ref "/labs/09.networking/example3" >}})
