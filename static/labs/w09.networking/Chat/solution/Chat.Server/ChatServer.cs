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

        var handlers = new List<Task>();
        try
        {
            while (true)
            {
                TcpClient tcp = await listener.AcceptTcpClientAsync(token);
                handlers.RemoveAll(handler => handler.IsCompleted);
                handlers.Add(HandleClientAsync(tcp, token));
            }
        }
        catch (OperationCanceledException)
        {
            Log("Shutting down...");
        }

        await Task.WhenAll(handlers);
        Log("Server stopped.");
    }

    private async Task HandleClientAsync(TcpClient tcp, CancellationToken token)
    {
        using (tcp)
        {
            EndPoint? endPoint = tcp.Client.RemoteEndPoint;
            var messages = new MessageStream(tcp.GetStream());
            ClientConnection? client = null;
            try
            {
                client = await JoinAsync(tcp, messages, token);
                if (client is null)
                    return;

                Log($"{client.Nickname} joined from {endPoint}.");
                await BroadcastAsync(new UserJoined(client.Nickname), token, except: client);

                while (await messages.ReadAsync(token) is { } message)
                {
                    switch (message)
                    {
                        case Say say:
                            Log($"{client.Nickname}: {say.Text}");
                            await BroadcastAsync(new Broadcast(client.Nickname, say.Text, DateTimeOffset.Now), token);
                            break;
                        case Leave:
                            return;
                        default:
                            await client.SendAsync(new Error($"Unexpected message: {message.GetType().Name}."), token);
                            break;
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Server shutdown.
            }
            catch (Exception ex)
            {
                // One broken client must never crash the server.
                Log($"Connection with {client?.Nickname ?? endPoint?.ToString()} failed: {ex.Message}");
            }
            finally
            {
                if (client is not null && _clients.TryRemove(new(client.Nickname, client)))
                {
                    Log($"{client.Nickname} left.");
                    if (!token.IsCancellationRequested)
                        await BroadcastAsync(new UserLeft(client.Nickname), token);
                }
            }
        }
    }

    /// <returns>The joined client, or <c>null</c> when the join was rejected.</returns>
    private async Task<ClientConnection?> JoinAsync(TcpClient tcp, MessageStream messages, CancellationToken token)
    {
        Message? first = await messages.ReadAsync(token);
        if (first is not Join join)
        {
            if (first is not null)
                await messages.WriteAsync(new Error("The first message must be a join message."), token);
            return null;
        }

        string nickname = join.Nickname.Trim();
        if (nickname.Length is 0 or > MaxNicknameLength || nickname.Any(char.IsWhiteSpace))
        {
            await messages.WriteAsync(
                new Error($"A nickname must have 1-{MaxNicknameLength} characters and no spaces."), token);
            return null;
        }

        var client = new ClientConnection(tcp, messages, nickname);
        // TryAdd is atomic: two clients racing for the same nickname cannot both win.
        if (!_clients.TryAdd(nickname, client))
        {
            await messages.WriteAsync(new Error($"The nickname '{nickname}' is already taken."), token);
            return null;
        }

        await client.SendAsync(new Welcome([.. _clients.Keys.Order()]), token);
        return client;
    }

    private async Task BroadcastAsync(Message message, CancellationToken token, ClientConnection? except = null)
    {
        // Send to everyone at once: a slow client does not delay the others.
        IEnumerable<Task> sends = _clients.Values
            .Where(client => client != except)
            .Select(client => SendOrDisconnectAsync(client, message, token));
        await Task.WhenAll(sends);
    }

    private static async Task SendOrDisconnectAsync(ClientConnection client, Message message, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(SendTimeout);
        try
        {
            await client.SendAsync(message, timeout.Token);
        }
        catch (Exception ex)
        {
            // A dead or too slow client. Its stream may now contain half a frame,
            // so the only safe thing to do is to drop the connection.
            if (client.Disconnect())
                Log($"Dropping {client.Nickname}: {ex.Message}");
        }
    }

    private static void Log(string text) => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {text}");
}
