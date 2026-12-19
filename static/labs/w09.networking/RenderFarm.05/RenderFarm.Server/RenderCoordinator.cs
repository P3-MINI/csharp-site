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
    private int _completed;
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

    public async Task HandleWorkerAsync(TcpClient client, CancellationToken token)
    {
        string name = client.Client.RemoteEndPoint?.ToString() ?? "?";
        Tile? inFlight = null; // the tile the worker is rendering right now

        try
        {
            using (client)
            await using (var stream = new MessageStream(client.GetStream()))
            {
                Hello hello = await stream.ReceiveAsync<Hello>(token);
                name = hello.WorkerName;
                Console.WriteLine($"Worker '{name}' ({hello.Cores} cores) connected from {client.Client.RemoteEndPoint}");
                await stream.SendAsync(new JobMessage(_job), token);

                while (!Completion.IsCompleted)
                {
                    if (!_pending.TryDequeue(out Tile tile))
                    {
                        // The queue is empty, but other workers may still fail and return their tiles
                        await Task.Delay(100, token);
                        continue;
                    }

                    inFlight = tile;
                    await stream.SendAsync(new TileAssignment(tile), token);
                    (Tile rendered, Vector3[] pixels) = await stream.ReceiveTileAsync(token);
                    if (rendered != tile)
                        throw new InvalidDataException($"Expected tile {tile}, got {rendered}.");

                    Image.SetTile(tile, pixels); // tiles do not overlap, so no lock is needed
                    inFlight = null;             // the tile is done - never return it to the queue
                    TilesPerWorker.AddOrUpdate(name, 1, (_, count) => count + 1);

                    int completed = Interlocked.Increment(ref _completed);
                    Console.WriteLine($"[{completed,3}/{_total}] tile ({tile.X}, {tile.Y}) rendered by {name}");
                    if (completed == _total)
                        _allDone.TrySetResult();
                }

                await stream.SendAsync(new NoMoreWork(), token);
                Console.WriteLine($"Worker '{name}' finished.");
            }
        }
        catch (OperationCanceledException)
        {
            // the server is shutting down
        }
        catch (Exception e) when (e is IOException or SocketException or InvalidDataException or System.Text.Json.JsonException)
        {
            // IOException includes EndOfStreamException - the worker disconnected
            Console.WriteLine($"Worker '{name}' failed: {e.Message}");
        }
        finally
        {
            if (inFlight is Tile lost)
            {
                _pending.Enqueue(lost);
                Console.WriteLine($"Tile ({lost.X}, {lost.Y}) returned to the queue.");
            }
        }
    }
}
