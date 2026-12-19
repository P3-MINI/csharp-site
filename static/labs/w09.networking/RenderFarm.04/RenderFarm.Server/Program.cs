using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using RenderFarm.Protocol;
using RenderFarm.Tracing;

namespace RenderFarm.Server;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        switch (args)
        {
            case []:
                return await ServeAsync(5000);
            case ["serve", var port]:
                return await ServeAsync(int.Parse(port));
            case ["local"]:
                return RenderLocally();
            case ["json"]:
                return JsonRoundTrip();
            case ["sizes"]:
                return CompareSizes();
            default:
                Console.WriteLine("Usage: RenderFarm.Server [serve <port>] | local | json | sizes");
                return 1;
        }
    }

    // Renders the default scene in this process - the reference for the render farm
    private static int RenderLocally()
    {
        Scene world = Scenes.Default();
        Camera camera = Scenes.DefaultCamera();

        var stopwatch = Stopwatch.StartNew();
        Image image = camera.Render(world);
        image.SaveBmp("local.bmp");

        Console.WriteLine($"Rendered {image.Width}x{image.Height} in {stopwatch.Elapsed.TotalSeconds:0.0} s, saved local.bmp");
        return 0;
    }

    // Serializes the default job, reads it back and checks that nothing was lost
    private static int JsonRoundTrip()
    {
        var job = new RenderJob(Scenes.Default(), Scenes.DefaultCamera(), TileSize: 64);

        string json = JsonSerializer.Serialize(job, ProtocolJson.Options);
        File.WriteAllText("job.json", JsonSerializer.Serialize(job, new JsonSerializerOptions(ProtocolJson.Options) { WriteIndented = true }));
        Console.WriteLine($"Serialized job: {json.Length} characters (indented copy saved to job.json)");

        RenderJob? copy = JsonSerializer.Deserialize<RenderJob>(json, ProtocolJson.Options);
        if (copy is null)
        {
            Console.WriteLine("Deserialization returned null");
            return 1;
        }

        Console.WriteLine($"Deserialized scene: {copy.Scene.Objects.Count} objects, " +
                          $"camera {copy.Camera.ImageWidth}x{copy.Camera.ImageHeight}, {copy.Camera.SamplesPerPixel} samples per pixel");

        string again = JsonSerializer.Serialize(copy, ProtocolJson.Options);
        Console.WriteLine(json == again ? "Round trip OK" : "Round trip FAILED: the JSON differs");
        return json == again ? 0 : 1;
    }

    // Compares the size of a rendered tile encoded as JSON and as binary data
    private static int CompareSizes()
    {
        Camera camera = Scenes.DefaultCamera();
        Tile tile = new Tile(256, 128, 64, 64); // a tile with spheres, not just the sky
        Vector3[] pixels = camera.RenderTile(Scenes.Default(), tile);

        byte[] json = JsonSerializer.SerializeToUtf8Bytes(pixels, ProtocolJson.Options);
        byte[] binary = TileCodec.Encode(tile, pixels);

        Console.WriteLine($"Tile {tile}");
        Console.WriteLine($"  JSON:   {json.Length,7:N0} bytes");
        Console.WriteLine($"  binary: {binary.Length,7:N0} bytes ({(double)json.Length / binary.Length:0.0}x smaller)");
        return 0;
    }

    // Renders the image with a single worker
    private static async Task<int> ServeAsync(int port)
    {
        var job = new RenderJob(Scenes.Default(), Scenes.DefaultCamera(), TileSize: 64);
        var tiles = new Queue<Tile>(job.Camera.Tiles(job.TileSize));
        int total = tiles.Count;
        var image = new Image(job.Camera.ImageWidth, job.Camera.ImageHeight);

        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        Console.WriteLine($"Listening on port {port}, {total} tiles to render. Waiting for a worker...");

        using TcpClient client = await listener.AcceptTcpClientAsync();
        listener.Stop(); // only one worker in this version
        await using var stream = new MessageStream(client.GetStream());

        Hello hello = await stream.ReceiveAsync<Hello>();
        Console.WriteLine($"Worker '{hello.WorkerName}' ({hello.Cores} cores) connected from {client.Client.RemoteEndPoint}");

        var stopwatch = Stopwatch.StartNew();
        await stream.SendAsync(new JobMessage(job));

        int done = 0;
        while (tiles.TryDequeue(out Tile tile))
        {
            await stream.SendAsync(new TileAssignment(tile));
            (Tile rendered, Vector3[] pixels) = await stream.ReceiveTileAsync();
            if (rendered != tile)
                throw new InvalidDataException($"Expected tile {tile}, got {rendered}.");

            image.SetTile(rendered, pixels);
            done++;
            Console.WriteLine($"[{done,3}/{total}] tile ({tile.X}, {tile.Y}) rendered by {hello.WorkerName}");
        }

        await stream.SendAsync(new NoMoreWork());
        image.SaveBmp("render.bmp");
        Console.WriteLine($"Done in {stopwatch.Elapsed.TotalSeconds:0.0} s, saved render.bmp");
        return 0;
    }
}
