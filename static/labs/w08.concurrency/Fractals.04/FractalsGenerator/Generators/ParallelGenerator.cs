namespace FractalsGenerator.Generators;

public sealed class ParallelGenerator(int maxIterations)
    : MandelbrotSetGenerator(maxIterations)
{
    protected override void PopulateImage(Bitmap image)
    {
        // Parallel.For splits the rows between thread pool threads and balances the load dynamically.
        Parallel.For(0, image.Height, y => PopulateRow(image, y));
    }
}
