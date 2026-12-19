using System.Diagnostics;
using System.Text.Json;
using RenderFarm.Protocol;
using RenderFarm.Tracing;

namespace RenderFarm.Server;

public static class Program
{
    public static int Main(string[] args)
    {
        switch (args)
        {
            case ["local"]:
                return RenderLocally();
            case ["json"]:
                return JsonRoundTrip();
            case ["sizes"]:
                return CompareSizes();
            default:
                Console.WriteLine("Usage: RenderFarm.Server local | json | sizes");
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
}
