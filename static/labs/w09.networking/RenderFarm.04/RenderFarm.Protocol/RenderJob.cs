using RenderFarm.Tracing;

namespace RenderFarm.Protocol;

// Everything a worker needs to render any tile of the image
public sealed record RenderJob(Scene Scene, Camera Camera, int TileSize);
