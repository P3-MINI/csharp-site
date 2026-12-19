namespace FractalsGenerator.Generators;

public sealed class ParallelGenerator(int maxIterations)
    : MandelbrotSetGenerator(maxIterations)
{
    protected override void PopulateImage(Bitmap image)
    {
        throw new NotImplementedException();
    }
}
