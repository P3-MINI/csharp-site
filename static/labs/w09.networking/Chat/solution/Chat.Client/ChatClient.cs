using System.Net.Sockets;
using Chat.Common;

namespace Chat.Client;

public sealed class ChatClient(string host, int port)
{
    private static readonly TimeSpan LeaveTimeout = TimeSpan.FromSeconds(1);

    public async Task RunAsync(string nickname, CancellationToken token)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(host, port, token);
        var messages = new MessageStream(tcp.GetStream());
        await messages.WriteAsync(new Join(nickname), token);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        Task receive = ReceiveLoopAsync(messages, cts.Token);
        Task send = SendLoopAsync(messages, cts.Token);

        // Whichever loop ends first (server closed, /quit, Ctrl+C) stops the other one.
        await Task.WhenAny(receive, send);
        await cts.CancelAsync();
        await Task.WhenAll(receive, send);

        try
        {
            using var timeout = new CancellationTokenSource(LeaveTimeout);
            await messages.WriteAsync(new Leave(), timeout.Token);
        }
        catch (Exception)
        {
            // The server is already gone, nothing to say goodbye to.
        }
    }

    private static async Task ReceiveLoopAsync(MessageStream messages, CancellationToken token)
    {
        try
        {
            while (await messages.ReadAsync(token) is { } message)
                Console.WriteLine(MessageFormatter.Format(message));
            Console.WriteLine("* Disconnected by the server.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is IOException or ProtocolException)
        {
            Console.WriteLine($"* Connection lost: {ex.Message}");
        }
    }

    private static async Task SendLoopAsync(MessageStream messages, CancellationToken token)
    {
        try
        {
            while (true)
            {
                // Console.ReadLine blocks and cannot be cancelled. We run it on the thread pool
                // and stop waiting for it (WaitAsync) when the token is cancelled.
                string? line = await Task.Run(Console.ReadLine, CancellationToken.None).WaitAsync(token);
                if (line is null || line == "/quit")
                    return;
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                await messages.WriteAsync(new Say(line), token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is IOException or ProtocolException)
        {
            Console.WriteLine($"! Cannot send: {ex.Message}");
        }
    }
}
