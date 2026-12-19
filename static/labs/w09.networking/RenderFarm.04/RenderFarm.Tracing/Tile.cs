namespace RenderFarm.Tracing;

// A rectangular part of the image: the top-left pixel (X, Y) and the size in pixels
public readonly record struct Tile(int X, int Y, int Width, int Height);
