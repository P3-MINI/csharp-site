using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using KeyValueStore.Common;
using KeyValueStore.Server;

namespace KeyValueStore.Tests;

public class Stage3Tests
{
    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static async Task<Response?> SendAsync(NetworkStream stream, Request request)
    {
        await MessageFraming.WriteMessageAsync(stream, request, CancellationToken.None);
        return await MessageFraming.ReadMessageAsync<Response>(stream, CancellationToken.None);
    }

    [Fact]
    public async Task Server_HandlesManyConcurrentClients_AndStopsOnCancel()
    {
        int port = FreePort();
        using var cts = new CancellationTokenSource();
        var server = new KvServer(new IPEndPoint(IPAddress.Loopback, port), new RequestHandler(new KvStore()));
        Task run = server.RunAsync(cts.Token);

        var clients = Enumerable.Range(0, 10).Select(async _ =>
        {
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(IPAddress.Loopback, port);
            var stream = tcp.GetStream();
            for (int i = 0; i < 100; i++)
                Assert.IsType<CounterResponse>(await SendAsync(stream, new IncrementRequest("n")));
        });
        await Task.WhenAll(clients);

        // A connection that stays open must not prevent shutdown.
        using var idle = new TcpClient();
        await idle.ConnectAsync(IPAddress.Loopback, port);
        var idleStream = idle.GetStream();
        Assert.Equal(new CounterResponse("n", 1001), await SendAsync(idleStream, new IncrementRequest("n")));

        cts.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Server_InvalidJson_RespondsWithError()
    {
        int port = FreePort();
        using var cts = new CancellationTokenSource();
        var server = new KvServer(new IPEndPoint(IPAddress.Loopback, port), new RequestHandler(new KvStore()));
        Task run = server.RunAsync(cts.Token);

        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, port);
        var stream = tcp.GetStream();
        await MessageFraming.WriteMessageAsync(stream, JsonSerializer.SerializeToElement(new { type = "nope" }), CancellationToken.None);

        Assert.IsType<ErrorResponse>(await MessageFraming.ReadMessageAsync<Response>(stream, CancellationToken.None));
        Assert.IsType<KeysResponse>(await SendAsync(stream, new ListRequest()));

        cts.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
