using System.Text;
using RenderFarm.Protocol;
using RenderFarm.Tracing;

namespace RenderFarm.Tests;

public class MessageTests
{
    [Fact]
    public async Task MessagesRoundTrip()
    {
        var memory = new MemoryStream();
        var writer = new MessageStream(memory);
        await writer.SendAsync(new Hello("worker-1", 8));
        await writer.SendAsync(new TileAssignment(new Tile(64, 128, 64, 32)));
        await writer.SendAsync(new NoMoreWork());

        memory.Position = 0;
        var reader = new MessageStream(memory);
        Assert.Equal(new Hello("worker-1", 8), await reader.ReceiveAsync<Hello>());
        Assert.Equal(new TileAssignment(new Tile(64, 128, 64, 32)), await reader.ReceiveAsync<Message>());
        Assert.IsType<NoMoreWork>(await reader.ReceiveAsync<Message>());
    }

    [Fact]
    public async Task MessageContainsTypeDiscriminator()
    {
        var memory = new MemoryStream();
        await new MessageStream(memory).SendAsync(new NoMoreWork());

        string json = Encoding.UTF8.GetString(memory.ToArray()[5..]);
        Assert.Equal("""{"$type":"done"}""", json);
    }

    [Fact]
    public async Task JobRoundTripKeepsTheScene()
    {
        var job = new RenderJob(Scenes.Default(), Scenes.DefaultCamera(), 64);
        var memory = new MemoryStream();
        await new MessageStream(memory).SendAsync(new JobMessage(job));

        memory.Position = 0;
        RenderJob copy = (await new MessageStream(memory).ReceiveAsync<JobMessage>()).Job;
        Assert.Equal(job.Scene.Objects.Count, copy.Scene.Objects.Count);
        Assert.IsType<Metal>(((Sphere)copy.Scene.Objects[3]).Mat);
        Assert.Equal(job.Camera.ImageHeight, copy.Camera.ImageHeight);
        Assert.Equal(64, copy.TileSize);
    }

    [Fact]
    public async Task UnexpectedMessageThrows()
    {
        var memory = new MemoryStream();
        await new MessageStream(memory).SendAsync(new NoMoreWork());

        memory.Position = 0;
        await Assert.ThrowsAsync<InvalidDataException>(() => new MessageStream(memory).ReceiveAsync<Hello>());
    }

    [Fact]
    public async Task ReceiveAfterDisconnectThrows()
    {
        var reader = new MessageStream(new MemoryStream());
        await Assert.ThrowsAsync<EndOfStreamException>(() => reader.ReceiveAsync<Message>());
    }
}
