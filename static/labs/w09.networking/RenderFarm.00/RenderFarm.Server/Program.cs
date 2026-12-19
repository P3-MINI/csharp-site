using System.Diagnostics;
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
            default:
                Console.WriteLine("Usage: RenderFarm.Server local");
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
}
