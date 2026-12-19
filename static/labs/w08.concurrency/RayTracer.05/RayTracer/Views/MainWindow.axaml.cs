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
    private CancellationTokenSource? _cts;

    public MainWindow()
    {
        InitializeComponent();
    }

    private async void RenderButton_Click(object? sender, RoutedEventArgs e)
    {
        RenderButton.IsEnabled = false;
        CancelButton.IsEnabled = true;

        using var cts = new CancellationTokenSource();
        _cts = cts;

        try
        {
            Scene world = Scenes.Default();
            Camera camera = Scenes.DefaultCamera();

            RenderProgress.Value = 0;
            ProgressText.Text = "Rendering...";
            var stopwatch = Stopwatch.StartNew();

            // Created on the UI thread, so the callback will also run on the UI thread
            var progress = new Progress<RenderUpdate>(update =>
            {
                ShowImage(update.Image);
                RenderProgress.Value = 100.0 * update.Samples / update.TotalSamples;
                ProgressText.Text = $"Rendering: {update.Samples}/{update.TotalSamples} samples per pixel";
            });

            // The CPU-bound work runs on a thread pool thread; the UI thread is free while we wait
            Image image = await Task.Run(() => camera.RenderProgressive(world, progress, cts.Token), cts.Token);

            // After await we are back on the UI thread, so we can touch the controls
            ShowImage(image);
            RenderProgress.Value = 100;
            long expected = (long)image.Width * image.Height * camera.SamplesPerPixel;
            ProgressText.Text = $"Done in {stopwatch.Elapsed.TotalSeconds:0.0} s. " +
                                $"Samples taken: {camera.SamplesTaken:N0} (expected {expected:N0}).";
        }
        catch (OperationCanceledException)
        {
            ProgressText.Text = "Rendering canceled.";
        }
        catch (Exception ex)
        {
            ProgressText.Text = $"Rendering failed: {ex.Message}";
        }
        finally
        {
            _cts = null;
            RenderButton.IsEnabled = true;
            CancelButton.IsEnabled = false;
        }
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Stop the background render when the window is closed
        _cts?.Cancel();
        base.OnClosing(e);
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
