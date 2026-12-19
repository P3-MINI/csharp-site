using System.Collections.Concurrent;
using System.Text.Json;

namespace KeyValueStore.Server;

// Thread-safe in-memory store. Many client handlers call it at the same time.
public sealed class KvStore
{
    private readonly ConcurrentDictionary<string, JsonElement> _items = new();

    public int Count => _items.Count;

    public bool TryGet(string key, out JsonElement value)
    {
        // TODO Stage 2
        throw new NotImplementedException();
    }

    public void Set(string key, JsonElement value)
    {
        // TODO Stage 2
        throw new NotImplementedException();
    }

    public bool Delete(string key)
    {
        // TODO Stage 2
        throw new NotImplementedException();
    }

    public IReadOnlyList<string> ListKeys()
    {
        // TODO Stage 2
        throw new NotImplementedException();
    }

    public long Increment(string key, long by)
    {
        // TODO Stage 2
        throw new NotImplementedException();
    }

    public Dictionary<string, JsonElement> Snapshot() => new(_items);

    public void Load(IReadOnlyDictionary<string, JsonElement> items)
    {
        _items.Clear();
        foreach (var (key, value) in items)
            _items[key] = value.Clone();
    }
}
