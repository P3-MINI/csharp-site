using System.Text;
using Chat.Common;

namespace Chat.Tests;

public class MessageSerializerTests
{
    public static TheoryData<Message> AllMessages =>
    [
        new Join("alice"),
        new Say("Hello, world!"),
        new Leave(),
        new Welcome(["alice", "bob"]),
        new UserJoined("bob"),
        new UserLeft("bob"),
        new Broadcast("alice", "Hi!", new DateTimeOffset(2026, 1, 15, 12, 30, 0, TimeSpan.Zero)),
        new Error("Nickname taken."),
    ];

    [Theory]
    [MemberData(nameof(AllMessages))]
    public void RoundTrip_PreservesTypeAndContent(Message message)
    {
        byte[] json = MessageSerializer.Serialize(message);
        Message result = MessageSerializer.Deserialize(json);

        Assert.IsType(message.GetType(), result);
        Assert.Equal(json, MessageSerializer.Serialize(result));
    }

    [Fact]
    public void Serialize_WritesTypeDiscriminatorAndCamelCase()
    {
        string json = Encoding.UTF8.GetString(MessageSerializer.Serialize(new Say("hi")));

        Assert.Equal("""{"type":"say","text":"hi"}""", json);
    }

    [Fact]
    public void Deserialize_ReadsMessageWrittenByHand()
    {
        byte[] json = """{"type":"join","nickname":"bob"}"""u8.ToArray();

        Assert.Equal(new Join("bob"), MessageSerializer.Deserialize(json));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"type":"dance","style":"tango"}""")]
    [InlineData("""{"text":"no type"}""")]
    [InlineData("null")]
    public void Deserialize_InvalidMessage_ThrowsProtocolException(string json)
    {
        Assert.Throws<ProtocolException>(() => MessageSerializer.Deserialize(Encoding.UTF8.GetBytes(json)));
    }
}
