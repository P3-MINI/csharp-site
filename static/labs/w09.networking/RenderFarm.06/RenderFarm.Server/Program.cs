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

    // Renders the image with any number of workers, until all tiles are done or Ctrl+C is pressed
    private static async Task<int> ServeAsync(int port)
    {
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true; // do not kill the process, shut down cleanly
            cts.Cancel();
        };

        var job = new RenderJob(Scenes.Default(), Scenes.DefaultCamera(), TileSize: 64);
        var coordinator = new RenderCoordinator(job);

        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        Console.WriteLine($"Listening on port {port}, {coordinator.TotalTiles} tiles to render. Waiting for workers...");

        var stopwatch = Stopwatch.StartNew();
        var workers = new List<Task>();

        // Accepting new workers stops when the image is done or on Ctrl+C
        using var acceptCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
        Task acceptLoop = AcceptWorkersAsync(listener, coordinator, workers, cts.Token, acceptCts.Token);
        Task announcing = Discovery.AnnounceAsync(port, acceptCts.Token);

        try
        {
            await coordinator.Completion.WaitAsync(cts.Token);
            Console.WriteLine($"All tiles rendered in {stopwatch.Elapsed.TotalSeconds:0.0} s.");
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("Canceled.");
        }

        acceptCts.Cancel();
        await acceptLoop;
        await announcing;
        await Task.WhenAll(workers); // safe: the accept loop, the only writer of the list, has finished

        coordinator.Image.SaveBmp("render.bmp");
        Console.WriteLine($"Saved render.bmp ({coordinator.CompletedTiles}/{coordinator.TotalTiles} tiles).");
        foreach ((string name, int tiles) in coordinator.TilesPerWorker.OrderBy(pair => pair.Key))
        {
            Console.WriteLine($"  {name}: {tiles} tiles");
        }
        return 0;
    }

    private static async Task AcceptWorkersAsync(TcpListener listener, RenderCoordinator coordinator,
        List<Task> workers, CancellationToken workerToken, CancellationToken acceptToken)
    {
        try
        {
            while (true)
            {
                TcpClient client = await listener.AcceptTcpClientAsync(acceptToken);
                // Do not await - handle the worker concurrently and accept the next one
                workers.Add(coordinator.HandleWorkerAsync(client, workerToken));
            }
        }
        catch (OperationCanceledException)
        {
            // no more workers needed
        }
        finally
        {
            listener.Stop();
        }
    }
}
