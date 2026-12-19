using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using KeyValueStore.Common;

namespace KeyValueStore.Tests;

public class Stage1Tests
{
    [Fact]
    public void Request_IsSerializedWithTypeDiscriminator()
    {
        Request request = new SetRequest("user", JsonSerializer.SerializeToElement(new { name = "Ada" }));

        string json = JsonSerializer.Serialize(request, KvJson.Options);

        Assert.Equal("""{"type":"set","key":"user","value":{"name":"Ada"}}""", json);
    }

    [Fact]
    public void Request_IsDeserializedToDerivedRecord()
    {
        var request = JsonSerializer.Deserialize<Request>("""{"type":"increment","key":"hits","by":5}""", KvJson.Options);

        Assert.Equal(new IncrementRequest("hits", 5), request);
    }

    [Fact]
    public void Response_RoundTrips()
    {
        Response response = new KeysResponse(["a", "b"]);

        string json = JsonSerializer.Serialize(response, KvJson.Options);
        var back = JsonSerializer.Deserialize<Response>(json, KvJson.Options);

        var keys = Assert.IsType<KeysResponse>(back);
        Assert.Equal(["a", "b"], keys.Keys);
    }

    [Fact]
    public async Task WriteMessage_WritesBigEndianLengthAndJson()
    {
        using var stream = new MemoryStream();

        await MessageFraming.WriteMessageAsync<Request>(stream, new GetRequest("k"), CancellationToken.None);

        byte[] bytes = stream.ToArray();
        int length = BinaryPrimitives.ReadInt32BigEndian(bytes);
        Assert.Equal(bytes.Length - 4, length);
        Assert.Equal("""{"type":"get","key":"k"}""", Encoding.UTF8.GetString(bytes, 4, length));
    }

    [Fact]
    public async Task ReadMessage_ReadsMessagesInOrder()
    {
        using var stream = new MemoryStream();
        await MessageFraming.WriteMessageAsync<Request>(stream, new GetRequest("a"), CancellationToken.None);
        await MessageFraming.WriteMessageAsync<Request>(stream, new ListRequest(), CancellationToken.None);
        stream.Position = 0;

        var first = await MessageFraming.ReadMessageAsync<Request>(stream, CancellationToken.None);
        var second = await MessageFraming.ReadMessageAsync<Request>(stream, CancellationToken.None);
        var end = await MessageFraming.ReadMessageAsync<Request>(stream, CancellationToken.None);

        Assert.Equal(new GetRequest("a"), first);
        Assert.IsType<ListRequest>(second);
        Assert.Null(end);
    }

    [Fact]
    public async Task ReadMessage_TruncatedMessage_Throws()
    {
        using var stream = new MemoryStream();
        await MessageFraming.WriteMessageAsync<Request>(stream, new GetRequest("abc"), CancellationToken.None);
        using var truncated = new MemoryStream(stream.ToArray()[..^2]);

        await Assert.ThrowsAsync<EndOfStreamException>(
            () => MessageFraming.ReadMessageAsync<Request>(truncated, CancellationToken.None));
    }

    [Fact]
    public async Task ReadMessage_TooLargeLength_Throws()
    {
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, MessageFraming.MaxMessageSize + 1);
        using var stream = new MemoryStream(header);

        await Assert.ThrowsAsync<InvalidDataException>(
            () => MessageFraming.ReadMessageAsync<Request>(stream, CancellationToken.None));
    }
}
