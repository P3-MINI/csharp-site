namespace RayTracer.Views;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using global::RayTracer;
using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

public partial class MainWindow : Window
{
    private CancellationTokenSource? _renderCts;
    private WriteableBitmap? _renderBitmap;
    private bool _isClosed;

    public MainWindow()
    {
        InitializeComponent();
    }

    private void UpdateBitmap(RenderFrame frame)
    {
        if (_renderBitmap is null ||
            _renderBitmap.PixelSize.Width != frame.Width ||
            _renderBitmap.PixelSize.Height != frame.Height)
        {
            WriteableBitmap? previousBitmap = _renderBitmap;
            _renderBitmap = new WriteableBitmap(
                new PixelSize(frame.Width, frame.Height),
                new Avalonia.Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Opaque
            );
            RenderImage.Source = _renderBitmap;
            previousBitmap?.Dispose();
        }

        using (var framebuffer = _renderBitmap.Lock())
        {
            int rowBytes = frame.Width * 4;

            if (framebuffer.RowBytes == rowBytes)
            {
                Marshal.Copy(
                    frame.BgraPixels,
                    0,
                    framebuffer.Address,
                    frame.BgraPixels.Length
                );
            }
            else
            {
                for (int y = 0; y < frame.Height; y++)
                {
                    Marshal.Copy(
                        frame.BgraPixels,
                        y * rowBytes,
                        IntPtr.Add(framebuffer.Address, y * framebuffer.RowBytes),
                        rowBytes
                    );
                }
            }
        }

        RenderImage.InvalidateVisual();
    }

    private async void RenderButton_Click(
        object? sender,
        RoutedEventArgs e)
    {
        const int width = 800;
        const int height = 600;
        const int samplesPerPixel = 16;

        RenderButton.IsEnabled = false;
        CancelButton.IsEnabled = true;
        RenderProgress.Value = 0;
        ProgressText.Text = "Starting render...";

        _renderCts = new CancellationTokenSource();
        CancellationToken token = _renderCts.Token;

        bool isCompleted = false;
        bool isCanceled = false;

        try
        {
            // Create a new scene and camera for this render.
            Scene scene = new Scene();

            Camera camera = new Camera(
                new Vector3(0, 1, 6),
                new Vector3(0, 0, 0),
                Vector3.UnitY
            );

            RayTracer rayTracer = new RayTracer(scene, camera);

            // Progress<T> captures the current UI synchronization context.
            IProgress<RenderFrame> progress =
                new Progress<RenderFrame>(frame =>
                {
                    if (_isClosed || isCanceled || token.IsCancellationRequested)
                        return;

                    // Copy the pre-converted BGRA buffer into the reused bitmap.
                    UpdateBitmap(frame);

                    if (isCompleted)
                        return;

                    RenderProgress.Value =
                        frame.SamplesPerPixel * 100.0 / samplesPerPixel;

                    ProgressText.Text =
                        $"Rendering: {frame.SamplesPerPixel}/{samplesPerPixel} samples per pixel";
                });

            // Perform the expensive CPU-bound work on a worker thread.
            await Task.Run(() =>
                rayTracer.RenderProgressive(
                    width,
                    height,
                    samplesPerPixel,
                    progress,
                    token
                ),
                token
            );

            isCompleted = true;

            if (!_isClosed)
            {
                RenderProgress.Value = 100;
                ProgressText.Text = "Rendering complete.";
            }
        }
        catch (OperationCanceledException)
        {
            isCanceled = true;

            if (!_isClosed)
            {
                ProgressText.Text = "Rendering canceled.";
            }
        }
        catch (Exception ex)
        {
            isCanceled = true;

            if (!_isClosed)
            {
                ProgressText.Text = $"Rendering failed: {ex.Message}";
            }
        }
        finally
        {
            _renderCts?.Dispose();
            _renderCts = null;

            if (!_isClosed)
            {
                RenderButton.IsEnabled = true;
                CancelButton.IsEnabled = false;
            }
        }
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        CancelButton.IsEnabled = false;
        ProgressText.Text = "Canceling...";
        _renderCts?.Cancel();
    }

    protected override void OnClosed(EventArgs e)
    {
        _isClosed = true;
        _renderCts?.Cancel();
        RenderImage.Source = null;
        _renderBitmap?.Dispose();
        _renderBitmap = null;
        base.OnClosed(e);
    }
}
