namespace RayTracer;

public sealed class RenderFrame
{
    public byte[] BgraPixels { get; }
    public int Width { get; }
    public int Height { get; }
    public int SamplesPerPixel { get; }

    public RenderFrame(byte[] bgraPixels, int width, int height, int samplesPerPixel)
    {
        BgraPixels = bgraPixels;
        Width = width;
        Height = height;
        SamplesPerPixel = samplesPerPixel;
    }
}
