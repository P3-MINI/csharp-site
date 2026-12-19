namespace FractalsGenerator.Generators;

public sealed class InterleavedThreadGenerator(int maxIterations)
    : MandelbrotSetGenerator(maxIterations)
{
    protected override void PopulateImage(Bitmap image)
    {
        var height = image.Height;
        var threadCount = Environment.ProcessorCount;
        var threads = new Thread[threadCount];

        for (var t = 0; t < threadCount; t++)
        {
            // Thread t processes rows t, t + N, t + 2N, ... so every thread gets
            // a similar mix of cheap (top/bottom) and expensive (center) rows.
            var firstRow = t;

            threads[t] = new Thread(() =>
            {
                for (var y = firstRow; y < height; y += threadCount)
                {
                    PopulateRow(image, y);
                }
            });
            threads[t].Start();
        }

        foreach (var thread in threads)
        {
            thread.Join();
        }
    }
}
