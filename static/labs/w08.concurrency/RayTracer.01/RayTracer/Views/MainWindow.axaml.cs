using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using RayTracer.Tracing;
using Image = RayTracer.Tracing.Image;

namespace RayTracer.Views;

public partial class MainWindow : Window
{
    private WriteableBitmap? _bitmap;

    public MainWindow()
    {
        InitializeComponent();
    }

    private void RenderButton_Click(object? sender, RoutedEventArgs e)
    {
        Scene world = Scenes.Default();
        Camera camera = Scenes.DefaultCamera();

        ProgressText.Text = "Rendering...";
        var stopwatch = Stopwatch.StartNew();

        Image image = camera.Render(world);

        ShowImage(image);
        ProgressText.Text = $"Done in {stopwatch.Elapsed.TotalSeconds:0.0} s.";
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
    }

    // Displays the image in the window, reusing the bitmap when the size does not change.
    private void ShowImage(Image image)
    {
        if (_bitmap is null || _bitmap.PixelSize.Width != image.Width || _bitmap.PixelSize.Height != image.Height)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(new PixelSize(image.Width, image.Height), new Vector(96, 96),
                PixelFormat.Bgra8888, AlphaFormat.Opaque);
        }

        image.CopyTo(_bitmap);
        RenderImage.Source = _bitmap;
        RenderImage.InvalidateVisual(); // the bitmap content changed - redraw the control
    }
}
