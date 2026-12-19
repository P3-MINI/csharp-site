using System.Text.Json;
using KeyValueStore.Server;

namespace KeyValueStore.Tests;

public sealed class Stage4Tests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"kv-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        File.Delete(_path);
        File.Delete(_path + ".tmp");
    }

    [Fact]
    public async Task SaveAndLoad_RoundTripsAllValues()
    {
        var store = new KvStore();
        store.Set("obj", JsonSerializer.Deserialize<JsonElement>("""{"name":"Ada","tags":["x"]}"""));
        store.Increment("n", 42);

        await StorePersistence.SaveAsync(store, _path);
        var loaded = new KvStore();
        await StorePersistence.LoadAsync(loaded, _path);

        Assert.False(File.Exists(_path + ".tmp"));
        Assert.Equal(["n", "obj"], loaded.ListKeys());
        Assert.True(loaded.TryGet("obj", out var obj));
        Assert.Equal("""{"name":"Ada","tags":["x"]}""", obj.GetRawText());
        Assert.Equal(43, loaded.Increment("n", 1));
    }

    [Fact]
    public async Task Load_MissingFile_LeavesStoreEmpty()
    {
        var store = new KvStore();

        await StorePersistence.LoadAsync(store, _path);

        Assert.Equal(0, store.Count);
    }

    [Fact]
    public async Task PeriodicSnapshots_WriteFile_AndStopOnCancel()
    {
        var store = new KvStore();
        store.Increment("n", 7);
        using var cts = new CancellationTokenSource();

        Task run = StorePersistence.RunPeriodicSnapshotsAsync(store, _path, TimeSpan.FromMilliseconds(50), cts.Token);
        await Task.Delay(300);
        cts.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(File.Exists(_path));
    }
}
