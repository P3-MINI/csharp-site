using Chat.Common;

namespace Chat.Client;

public static class MessageFormatter
{
    public static string Format(Message message) => message switch
    {
        Broadcast b => $"[{b.SentAt.ToLocalTime():HH:mm}] {b.From}: {b.Text}",
        Welcome w => $"* Welcome! Online: {string.Join(", ", w.Online)}",
        UserJoined j => $"* {j.Nickname} joined the chat",
        UserLeft l => $"* {l.Nickname} left the chat",
        Error e => $"! {e.Reason}",
        _ => $"? Unexpected message: {message}",
    };
}
