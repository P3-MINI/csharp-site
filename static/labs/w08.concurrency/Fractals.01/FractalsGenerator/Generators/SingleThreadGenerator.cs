namespace FractalsGenerator.Generators;

public sealed class SingleThreadGenerator(int maxIterations)
    : MandelbrotSetGenerator(maxIterations)
{
    protected override void PopulateImage(Bitmap image)
    {
        for (var y = 0; y < image.Height; y++)
        {
            PopulateRow(image, y);
        }
    }
}
