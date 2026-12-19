using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Chat.Common;

namespace Chat.Server;

public sealed class ChatServer(IPAddress address, int port)
{
    public const int MaxNicknameLength = 20;
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(5);

    // Joined clients by nickname. Accessed by many handler tasks at once.
    private readonly ConcurrentDictionary<string, ClientConnection> _clients =
        new(StringComparer.OrdinalIgnoreCase);

    public async Task RunAsync(CancellationToken token)
    {
        using var listener = new TcpListener(address, port);
        listener.Start();
        Log($"Listening on {listener.LocalEndpoint}. Press Ctrl+C to stop.");

        // TODO Stage 3: Accept clients until the token is cancelled, then wait for all handlers.
        throw new NotImplementedException();
    }

    private Task HandleClientAsync(TcpClient tcp, CancellationToken token)
    {
        // TODO Stage 3: Join, then forward the client's messages until it leaves.
        throw new NotImplementedException();
    }

    /// <returns>The joined client, or <c>null</c> when the join was rejected.</returns>
    private Task<ClientConnection?> JoinAsync(TcpClient tcp, MessageStream messages, CancellationToken token)
    {
        // TODO Stage 3: Validate the join message and register the nickname.
        throw new NotImplementedException();
    }

    private Task BroadcastAsync(Message message, CancellationToken token, ClientConnection? except = null)
    {
        // TODO Stage 3: Send the message to all clients concurrently.
        throw new NotImplementedException();
    }

    private static Task SendOrDisconnectAsync(ClientConnection client, Message message, CancellationToken token)
    {
        // TODO Stage 3: Send with a timeout, drop the client on failure.
        throw new NotImplementedException();
    }

    private static void Log(string text) => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {text}");
}
