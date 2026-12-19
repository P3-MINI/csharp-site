using System.Net.Sockets;
using Chat.Common;

namespace Chat.Server;

/// <summary>A client that has successfully joined the chat.</summary>
public sealed class ClientConnection(TcpClient tcp, MessageStream messages, string nickname)
{
    private int _disconnected;

    public string Nickname { get; } = nickname;

    public Task SendAsync(Message message, CancellationToken token) => messages.WriteAsync(message, token);

    /// <summary>
    /// Closes the socket. A pending read in the client's handler fails,
    /// so the handler removes the client and announces that it left.
    /// </summary>
    /// <returns><c>true</c> for the first call, <c>false</c> if already disconnected.</returns>
    public bool Disconnect()
    {
        if (Interlocked.Exchange(ref _disconnected, 1) == 1)
            return false;
        tcp.Close();
        return true;
    }
}
