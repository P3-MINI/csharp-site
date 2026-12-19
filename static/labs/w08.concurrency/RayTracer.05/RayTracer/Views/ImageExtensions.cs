using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using RayTracer.Tracing;

namespace RayTracer.Views;

public static class ImageExtensions
{
    // Copies the rendered image into an Avalonia bitmap (BGRA, 4 bytes per pixel).
    // Colors are gamma-corrected (gamma = 2) and clamped to [0, 255].
    public static void CopyTo(this Image image, WriteableBitmap bitmap)
    {
        using ILockedFramebuffer framebuffer = bitmap.Lock();
        byte[] row = new byte[image.Width * 4];

        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                Vector3 color = image[x, y];
                row[4 * x + 0] = ToByte(color.Z);
                row[4 * x + 1] = ToByte(color.Y);
                row[4 * x + 2] = ToByte(color.X);
                row[4 * x + 3] = 255;
            }

            Marshal.Copy(row, 0, framebuffer.Address + y * framebuffer.RowBytes, row.Length);
        }
    }

    private static byte ToByte(float linear) => (byte)Math.Clamp((int)(MathF.Sqrt(linear) * 255.99f), 0, 255);
}
