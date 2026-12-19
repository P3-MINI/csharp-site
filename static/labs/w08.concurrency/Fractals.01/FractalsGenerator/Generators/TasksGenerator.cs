namespace FractalsGenerator.Generators;

public sealed class TasksGenerator(int maxIterations)
    : MandelbrotSetGenerator(maxIterations)
{
    protected override void PopulateImage(Bitmap image)
    {
        throw new NotImplementedException();
    }
}
