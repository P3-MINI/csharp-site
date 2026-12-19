namespace RenderFarm.Protocol;

public enum FrameKind : byte
{
    Json = 1, // a JSON-serialized message
    Tile = 2, // the binary pixel data of a rendered tile
}

public sealed record Frame(FrameKind Kind, byte[] Payload);
