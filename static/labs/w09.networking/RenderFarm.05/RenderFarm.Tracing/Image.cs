using System.Text;

namespace RenderFarm.Tracing;

public class Image
{
    public int Width { get; }
    public int Height { get; }
    private Vector3[,] Pixels;

    public Vector3 this[int x, int y]
    {
        get => Pixels[x, y];
        set => Pixels[x, y] = value;
    }
    
    public Image(int width, int height)
    {
        Width = width;
        Height = height;
        Pixels = new Vector3[width, height];
    }

    public override string ToString()
    {
        StringBuilder result = new StringBuilder();
        result.AppendLine("P3");
        result.AppendLine($"{Width} {Height}");
        result.AppendLine("255");
        for (int j = 0; j < Height; j++)
        {
            for (int i = 0; i < Width; i++)
            {
                var color = this[i, j];
                int r = Math.Clamp((int)(color.X * 255.99), 0, 255);
                int g = Math.Clamp((int)(color.Y * 255.99), 0, 255);
                int b = Math.Clamp((int)(color.Z * 255.99), 0, 255);
                result.AppendLine($"{r} {g} {b}");
            }
        }
        return result.ToString();
    }

    // Copies the pixels of a tile (row by row, as returned by Camera.RenderTile) into the image
    public void SetTile(Tile tile, Vector3[] pixels)
    {
        for (int row = 0; row < tile.Height; row++)
        {
            for (int col = 0; col < tile.Width; col++)
            {
                Pixels[tile.X + col, tile.Y + row] = pixels[row * tile.Width + col];
            }
        }
    }

    // Saves the image as a 24-bit BMP file, with gamma correction (gamma = 2)
    public void SaveBmp(string path)
    {
        int rowSize = (Width * 3 + 3) / 4 * 4; // every BMP row is padded to a multiple of 4 bytes
        const int headerSize = 14 + 40;

        using var writer = new BinaryWriter(File.Create(path));

        // File header
        writer.Write((byte)'B');
        writer.Write((byte)'M');
        writer.Write(headerSize + rowSize * Height);
        writer.Write(0);
        writer.Write(headerSize);

        // Info header (BITMAPINFOHEADER)
        writer.Write(40);
        writer.Write(Width);
        writer.Write(Height);    // positive height = rows stored bottom-up
        writer.Write((short)1);
        writer.Write((short)24); // bits per pixel
        writer.Write(0);
        writer.Write(rowSize * Height);
        writer.Write(2835);
        writer.Write(2835);
        writer.Write(0);
        writer.Write(0);

        byte[] row = new byte[rowSize];
        for (int y = Height - 1; y >= 0; y--)
        {
            for (int x = 0; x < Width; x++)
            {
                Vector3 color = Pixels[x, y];
                row[3 * x] = ToByte(color.Z); // BMP stores pixels as BGR
                row[3 * x + 1] = ToByte(color.Y);
                row[3 * x + 2] = ToByte(color.X);
            }
            writer.Write(row);
        }
    }

    private static byte ToByte(float linear) => (byte)Math.Clamp((int)(MathF.Sqrt(linear) * 255.99f), 0, 255);
}
