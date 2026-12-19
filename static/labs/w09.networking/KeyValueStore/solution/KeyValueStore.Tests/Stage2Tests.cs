using System.Text.Json;
using KeyValueStore.Common;
using KeyValueStore.Server;

namespace KeyValueStore.Tests;

public class Stage2Tests
{
    private static JsonElement Json(string text) => JsonSerializer.Deserialize<JsonElement>(text);

    [Fact]
    public void SetGetDelete_Work()
    {
        var store = new KvStore();

        store.Set("a", Json("""[1,2,3]"""));

        Assert.True(store.TryGet("a", out var value));
        Assert.Equal("[1,2,3]", value.GetRawText());
        Assert.True(store.Delete("a"));
        Assert.False(store.Delete("a"));
        Assert.False(store.TryGet("a", out _));
    }

    [Fact]
    public void ListKeys_ReturnsSortedKeys()
    {
        var store = new KvStore();
        store.Set("b", Json("1"));
        store.Set("a", Json("2"));

        Assert.Equal(["a", "b"], store.ListKeys());
    }

    [Fact]
    public void Increment_MissingKey_StartsFromZero()
    {
        var store = new KvStore();

        Assert.Equal(5, store.Increment("n", 5));
        Assert.Equal(3, store.Increment("n", -2));
    }

    [Fact]
    public void Increment_NonInteger_Throws()
    {
        var store = new KvStore();
        store.Set("s", Json("\"text\""));

        Assert.Throws<InvalidOperationException>(() => store.Increment("s", 1));
    }

    [Fact]
    public void Increment_IsAtomic()
    {
        var store = new KvStore();

        Parallel.For(0, 100_000, _ => store.Increment("n", 1));

        Assert.Equal(100_000, store.Increment("n", 0));
    }

    [Fact]
    public void Handler_ReturnsMatchingResponses()
    {
        var handler = new RequestHandler(new KvStore());

        Assert.IsType<OkResponse>(handler.Handle(new SetRequest("x", Json("{\"a\":1}"))));
        var value = Assert.IsType<ValueResponse>(handler.Handle(new GetRequest("x")));
        Assert.Equal("""{"a":1}""", value.Value.GetRawText());
        Assert.IsType<ErrorResponse>(handler.Handle(new IncrementRequest("x")));
        Assert.Equal(new CounterResponse("c", 2), handler.Handle(new IncrementRequest("c", 2)));
        Assert.Equal(["c", "x"], Assert.IsType<KeysResponse>(handler.Handle(new ListRequest())).Keys);
        Assert.IsType<OkResponse>(handler.Handle(new DeleteRequest("x")));
        Assert.Equal(new NotFoundResponse("x"), handler.Handle(new GetRequest("x")));
        Assert.Equal(new NotFoundResponse("x"), handler.Handle(new DeleteRequest("x")));
    }
}
