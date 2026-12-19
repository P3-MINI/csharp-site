namespace FractalsGenerator.Generators;

public sealed class MultiThreadGenerator(int maxIterations)
    : MandelbrotSetGenerator(maxIterations)
{
    protected override void PopulateImage(Bitmap image)
    {
        var height = image.Height;
        var threadCount = Environment.ProcessorCount;
        var rowsPerThread = height / threadCount;
        var threads = new Thread[threadCount];

        for (var t = 0; t < threadCount; t++)
        {
            // Local copies: each lambda captures its own startRow and endRow.
            var startRow = t * rowsPerThread;
            var endRow = t == threadCount - 1 ? height : startRow + rowsPerThread;

            threads[t] = new Thread(() =>
            {
                for (var y = startRow; y < endRow; y++)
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
