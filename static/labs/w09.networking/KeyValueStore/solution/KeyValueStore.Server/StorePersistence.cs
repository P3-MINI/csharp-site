using System.Text.Json;
using KeyValueStore.Common;

namespace KeyValueStore.Server;

public static class StorePersistence
{
    public static async Task SaveAsync(KvStore store, string path, CancellationToken token = default)
    {
        // Write to a temporary file first and then replace the old snapshot in one step,
        // so a crash in the middle of writing never leaves a half-written snapshot behind.
        string tempPath = path + ".tmp";
        await using (FileStream file = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(file, store.Snapshot(), KvJson.Options, token);
        }
        File.Move(tempPath, path, overwrite: true);
    }

    public static async Task LoadAsync(KvStore store, string path, CancellationToken token = default)
    {
        if (!File.Exists(path))
            return;

        await using FileStream file = File.OpenRead(path);
        var items = await JsonSerializer.DeserializeAsync<Dictionary<string, JsonElement>>(file, KvJson.Options, token);
        store.Load(items ?? []);
    }

    public static async Task RunPeriodicSnapshotsAsync(KvStore store, string path, TimeSpan interval, CancellationToken token)
    {
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                await SaveAsync(store, path, token);
                Console.WriteLine($"Snapshot saved: {store.Count} keys");
            }
        }
        catch (OperationCanceledException)
        {
            // Shutdown - the final snapshot is written by the caller.
        }
    }
}
