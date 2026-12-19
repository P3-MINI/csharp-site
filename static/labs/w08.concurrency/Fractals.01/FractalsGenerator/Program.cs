using FractalsGenerator.Generators;

namespace FractalsGenerator;

public static class Program
{
    public static void Main(string[] args)
    {
        var maxIterations = args.Length > 0 ? int.Parse(args[0]) : 10_000;
        var width = args.Length > 1 ? int.Parse(args[1]) : 1500;
        var height = args.Length > 2 ? int.Parse(args[2]) : 1500;

        MandelbrotSetGenerator[] generators =
        [
            new SingleThreadGenerator(maxIterations),
            new MultiThreadGenerator(maxIterations),
            new TasksGenerator(maxIterations),
            new InterleavedThreadGenerator(maxIterations),
            new ParallelGenerator(maxIterations),
        ];

        Console.WriteLine($"Mandelbrot set {width}x{height}, {maxIterations} iterations, " +
                          $"{Environment.ProcessorCount} logical processors");
        Console.WriteLine();
        Console.WriteLine($"{"Generator",-28} {"Time [ms]",10} {"Speedup",8}");
        Console.WriteLine(new string('-', 48));

        // The first generator (single-threaded) is the baseline for the speedup.
        TimeSpan? baseline = null;
        foreach (var generator in generators)
        {
            try
            {
                var elapsed = generator.Generate(width, height);
                baseline ??= elapsed;
                var speedup = baseline.Value / elapsed;
                Console.WriteLine($"{generator.Name,-28} {elapsed.TotalMilliseconds,10:F0} {speedup,7:F2}x");
            }
            catch (NotImplementedException)
            {
                Console.WriteLine($"{generator.Name,-28} {"not implemented yet",19}");
            }
        }
    }
}
