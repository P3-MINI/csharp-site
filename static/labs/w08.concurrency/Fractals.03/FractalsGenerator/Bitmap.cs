namespace FractalsGenerator;

/// <summary>
/// A minimal RGB image that can be saved as a 24-bit BMP file (viewable in any image viewer).
/// Writing different pixels from different threads is safe - each pixel has its own bytes.
/// </summary>
public sealed class Bitmap(int width, int height)
{
    private readonly byte[] _pixels = new byte[width * height * 3];

    public int Width { get; } = width;
    public int Height { get; } = height;

    public void SetPixel(int x, int y, byte r, byte g, byte b)
    {
        var i = (y * Width + x) * 3;
        _pixels[i] = r;
        _pixels[i + 1] = g;
        _pixels[i + 2] = b;
    }

    public void Save(string path)
    {
        var rowSize = (Width * 3 + 3) / 4 * 4; // every BMP row is padded to a multiple of 4 bytes
        const int headerSize = 14 + 40;

        using var writer = new BinaryWriter(File.Create(path));

        // File header
        writer.Write((byte)'B');
        writer.Write((byte)'M');
        writer.Write(headerSize + rowSize * Height); // file size
        writer.Write(0);                             // reserved
        writer.Write(headerSize);                    // offset of the pixel data

        // Info header (BITMAPINFOHEADER)
        writer.Write(40);
        writer.Write(Width);
        writer.Write(Height);   // positive height = rows stored bottom-up
        writer.Write((short)1); // color planes
        writer.Write((short)24); // bits per pixel
        writer.Write(0);        // no compression
        writer.Write(rowSize * Height);
        writer.Write(2835);     // 72 DPI
        writer.Write(2835);
        writer.Write(0);
        writer.Write(0);

        var row = new byte[rowSize];
        for (var y = Height - 1; y >= 0; y--)
        {
            for (var x = 0; x < Width; x++)
            {
                var i = (y * Width + x) * 3;
                row[3 * x] = _pixels[i + 2]; // BMP stores pixels as BGR
                row[3 * x + 1] = _pixels[i + 1];
                row[3 * x + 2] = _pixels[i];
            }
            writer.Write(row);
        }
    }
}
