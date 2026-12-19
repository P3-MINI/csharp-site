using System.Collections.Concurrent;
using System.Text.Json;

namespace KeyValueStore.Server;

// Thread-safe in-memory store. Many client handlers call it at the same time.
public sealed class KvStore
{
    private readonly ConcurrentDictionary<string, JsonElement> _items = new();

    public int Count => _items.Count;

    public bool TryGet(string key, out JsonElement value) => _items.TryGetValue(key, out value);

    public void Set(string key, JsonElement value) => _items[key] = value.Clone();

    public bool Delete(string key) => _items.TryRemove(key, out _);

    public IReadOnlyList<string> ListKeys() => _items.Keys.Order(StringComparer.Ordinal).ToList();

    public long Increment(string key, long by)
    {
        // AddOrUpdate retries the update until no other thread changed the value in between,
        // so concurrent increments are never lost (unlike TryGetValue followed by an assignment).
        JsonElement result = _items.AddOrUpdate(
            key,
            _ => ToJson(by),
            (_, current) => ToJson(ReadCounter(key, current) + by));
        return result.GetInt64();
    }

    public Dictionary<string, JsonElement> Snapshot() => new(_items);

    public void Load(IReadOnlyDictionary<string, JsonElement> items)
    {
        _items.Clear();
        foreach (var (key, value) in items)
            _items[key] = value.Clone();
    }

    private static long ReadCounter(string key, JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number)
            ? number
            : throw new InvalidOperationException($"Value of '{key}' is not an integer.");

    private static JsonElement ToJson(long value) => JsonSerializer.SerializeToElement(value);
}
