using RenderFarm.Tracing;

namespace RenderFarm.Protocol;

// Binary format of a rendered tile (little-endian, as written by BinaryWriter):
// | X | Y | Width | Height : int32 | Width * Height pixels: R, G, B : float32 |
public static class TileCodec
{
    private const int HeaderSize = 4 * sizeof(int);
    private const int PixelSize = 3 * sizeof(float);

    public static byte[] Encode(Tile tile, Vector3[] pixels)
    {
        if (pixels.Length != tile.Width * tile.Height)
            throw new ArgumentException("The number of pixels does not match the size of the tile.", nameof(pixels));

        var memory = new MemoryStream(HeaderSize + pixels.Length * PixelSize);
        using (var writer = new BinaryWriter(memory))
        {
            writer.Write(tile.X);
            writer.Write(tile.Y);
            writer.Write(tile.Width);
            writer.Write(tile.Height);
            foreach (Vector3 pixel in pixels)
            {
                writer.Write(pixel.X);
                writer.Write(pixel.Y);
                writer.Write(pixel.Z);
            }
        }
        return memory.ToArray();
    }

    public static (Tile Tile, Vector3[] Pixels) Decode(byte[] payload)
    {
        if (payload.Length < HeaderSize)
            throw new InvalidDataException("The tile payload is too short.");

        using var reader = new BinaryReader(new MemoryStream(payload));
        var tile = new Tile(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());

        if (tile.Width <= 0 || tile.Height <= 0 || payload.Length != HeaderSize + tile.Width * tile.Height * PixelSize)
            throw new InvalidDataException($"Invalid tile payload: {tile}, {payload.Length} bytes.");

        var pixels = new Vector3[tile.Width * tile.Height];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        }
        return (tile, pixels);
    }
}
