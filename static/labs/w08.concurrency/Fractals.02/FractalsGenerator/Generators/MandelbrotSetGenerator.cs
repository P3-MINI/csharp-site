using System.Diagnostics;

namespace FractalsGenerator.Generators;

public abstract class MandelbrotSetGenerator(int maxIterations)
{
    public int MaxIterations { get; } = maxIterations;

    public string Name => GetType().Name;

    /// <summary>
    /// Computes the image, saves it as <c>{Name}.bmp</c> and returns the time spent computing the pixels.
    /// Only <see cref="PopulateImage"/> is measured - encoding and saving the BMP file is not.
    /// </summary>
    public TimeSpan Generate(int width, int height, string directory = ".")
    {
        var image = new Bitmap(width, height);

        var stopwatch = Stopwatch.StartNew();
        PopulateImage(image);
        stopwatch.Stop();

        image.Save(Path.Combine(directory, $"{Name}.bmp"));
        return stopwatch.Elapsed;
    }

    /// <summary>Fills every pixel of the image. This is the part we parallelize.</summary>
    protected abstract void PopulateImage(Bitmap image);

    /// <summary>Computes and writes all pixels of row <paramref name="y"/>.</summary>
    protected void PopulateRow(Bitmap image, int y)
    {
        var width = image.Width;
        var height = image.Height;

        for (var x = 0; x < width; x++)
        {
            // Map the pixel to a point c = a + bi of the square [-2, 2] x [-2, 2].
            var a = (x - width / 2.0) * 4.0 / width;
            var b = (y - height / 2.0) * 4.0 / height;

            var c = GetShade(Calculate(a, b));
            image.SetPixel(x, y, c, c, c);
        }
    }

    /// <summary>Gray level of a pixel: black inside the set, lighter the faster the point escapes.</summary>
    private byte GetShade(int iterations)
    {
        if (iterations == MaxIterations)
            return 0;

        return (byte)(255 - (long)iterations * 255 / MaxIterations);
    }

    /// <summary>
    /// Iterates z = z^2 + c starting from z = 0 and returns the number of iterations
    /// before |z| exceeds 2 (at most <see cref="MaxIterations"/>).
    /// </summary>
    private int Calculate(double a, double b)
    {
        double x = 0, y = 0;
        var iterations = 0;

        while (x * x + y * y <= 4 && iterations < MaxIterations)
        {
            var tempX = x * x - y * y + a;
            y = 2 * x * y + b;
            x = tempX;
            iterations++;
        }

        return iterations;
    }
}
