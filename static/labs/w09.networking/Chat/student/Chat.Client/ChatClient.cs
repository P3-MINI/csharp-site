using System.Net.Sockets;
using Chat.Common;

namespace Chat.Client;

public sealed class ChatClient(string host, int port)
{
    public async Task RunAsync(string nickname, CancellationToken token)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(host, port, token);
        var messages = new MessageStream(tcp.GetStream());
        await messages.WriteAsync(new Join(nickname), token);

        // TODO Stage 4: Run the receive and send loops concurrently. When one of them ends,
        // stop the other one, then say goodbye to the server.
        throw new NotImplementedException();
    }

    private static Task ReceiveLoopAsync(MessageStream messages, CancellationToken token)
    {
        // TODO Stage 4
        throw new NotImplementedException();
    }

    private static Task SendLoopAsync(MessageStream messages, CancellationToken token)
    {
        // TODO Stage 4
        throw new NotImplementedException();
    }
}
