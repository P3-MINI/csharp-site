using RenderFarm.Tracing;

namespace RenderFarm.Protocol;

// Binary format of a rendered tile (little-endian, as written by BinaryWriter):
// | X | Y | Width | Height : int32 | Width * Height pixels: R, G, B : float32 |
public static class TileCodec
{
    public static byte[] Encode(Tile tile, Vector3[] pixels)
    {
        throw new NotImplementedException();
    }

    public static (Tile Tile, Vector3[] Pixels) Decode(byte[] payload)
    {
        throw new NotImplementedException();
    }
}
