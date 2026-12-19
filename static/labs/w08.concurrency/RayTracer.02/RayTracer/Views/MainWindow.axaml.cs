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

    private async void RenderButton_Click(object? sender, RoutedEventArgs e)
    {
        RenderButton.IsEnabled = false;
        try
        {
            Scene world = Scenes.Default();
            Camera camera = Scenes.DefaultCamera();

            ProgressText.Text = "Rendering...";
            var stopwatch = Stopwatch.StartNew();

            // The CPU-bound work runs on a thread pool thread; the UI thread is free while we wait
            Image image = await Task.Run(() => camera.Render(world));

            // After await we are back on the UI thread, so we can touch the controls
            ShowImage(image);
            ProgressText.Text = $"Done in {stopwatch.Elapsed.TotalSeconds:0.0} s.";
        }
        catch (Exception ex)
        {
            ProgressText.Text = $"Rendering failed: {ex.Message}";
        }
        finally
        {
            RenderButton.IsEnabled = true;
        }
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
