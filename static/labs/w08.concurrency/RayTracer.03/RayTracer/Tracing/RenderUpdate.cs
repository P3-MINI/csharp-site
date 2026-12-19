namespace RayTracer.Tracing;

// A snapshot of a progressive render: the image averaged over the samples taken so far
public record RenderUpdate(Image Image, int Samples, int TotalSamples);
