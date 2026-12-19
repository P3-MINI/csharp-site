using System.Text.Json;
using KeyValueStore.Common;

namespace KeyValueStore.Server;

public static class StorePersistence
{
    public static async Task SaveAsync(KvStore store, string path, CancellationToken token = default)
    {
        // TODO Stage 4
        throw new NotImplementedException();
    }

    public static async Task LoadAsync(KvStore store, string path, CancellationToken token = default)
    {
        // TODO Stage 4
        throw new NotImplementedException();
    }

    public static async Task RunPeriodicSnapshotsAsync(KvStore store, string path, TimeSpan interval, CancellationToken token)
    {
        // TODO Stage 4
        throw new NotImplementedException();
    }
}
