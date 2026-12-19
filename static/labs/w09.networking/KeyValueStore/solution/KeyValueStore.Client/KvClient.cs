using System.Net.Sockets;
using KeyValueStore.Common;

namespace KeyValueStore.Client;

// One TCP connection. Requests are sent one at a time: send, then wait for the response.
public sealed class KvClient : IAsyncDisposable
{
    private readonly TcpClient _tcp;
    private readonly NetworkStream _stream;

    private KvClient(TcpClient tcp)
    {
        _tcp = tcp;
        _stream = tcp.GetStream();
    }

    public static async Task<KvClient> ConnectAsync(string host, int port, CancellationToken token = default)
    {
        var tcp = new TcpClient();
        try
        {
            await tcp.ConnectAsync(host, port, token);
            return new KvClient(tcp);
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
    }

    public async Task<Response> SendAsync(Request request, CancellationToken token = default)
    {
        await MessageFraming.WriteMessageAsync(_stream, request, token);
        return await MessageFraming.ReadMessageAsync<Response>(_stream, token)
               ?? throw new IOException("Server closed the connection.");
    }

    public ValueTask DisposeAsync()
    {
        _tcp.Dispose();
        return ValueTask.CompletedTask;
    }
}
