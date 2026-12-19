using System.Collections.Concurrent;
using System.Net.Sockets;
using RenderFarm.Protocol;
using RenderFarm.Tracing;

namespace RenderFarm.Server;

// Hands out the tiles of one job to any number of workers and assembles the image
public sealed class RenderCoordinator
{
    private readonly RenderJob _job;
    private readonly ConcurrentQueue<Tile> _pending;
    private readonly int _total;
    private int _completed = 0;
    private readonly TaskCompletionSource _allDone = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public RenderCoordinator(RenderJob job)
    {
        _job = job;
        _pending = new ConcurrentQueue<Tile>(job.Camera.Tiles(job.TileSize));
        _total = _pending.Count;
        Image = new Image(job.Camera.ImageWidth, job.Camera.ImageHeight);
    }

    public Image Image { get; }
    public int TotalTiles => _total;
    public int CompletedTiles => Volatile.Read(ref _completed);

    // Completes when every tile has been rendered
    public Task Completion => _allDone.Task;

    public ConcurrentDictionary<string, int> TilesPerWorker { get; } = new();

    public Task HandleWorkerAsync(TcpClient client, CancellationToken token)
    {
        throw new NotImplementedException();
    }
}
