namespace FractalsGenerator.Generators;

public sealed class TasksGenerator(int maxIterations)
    : MandelbrotSetGenerator(maxIterations)
{
    protected override void PopulateImage(Bitmap image)
    {
        var height = image.Height;
        var taskCount = Environment.ProcessorCount;
        var rowsPerTask = height / taskCount;
        var tasks = new Task[taskCount];

        for (var t = 0; t < taskCount; t++)
        {
            var startRow = t * rowsPerTask;
            var endRow = t == taskCount - 1 ? height : startRow + rowsPerTask;

            // Task.Run queues the work to the thread pool instead of creating a new thread.
            tasks[t] = Task.Run(() =>
            {
                for (var y = startRow; y < endRow; y++)
                {
                    PopulateRow(image, y);
                }
            });
        }

        Task.WaitAll(tasks);
    }
}
