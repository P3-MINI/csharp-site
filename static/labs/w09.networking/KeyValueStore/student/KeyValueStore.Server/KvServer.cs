using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using KeyValueStore.Common;

namespace KeyValueStore.Server;

public sealed class KvServer(IPEndPoint endpoint, RequestHandler handler)
{
    private readonly ConcurrentDictionary<int, Task> _clients = new();
    private int _nextClientId;

    public async Task RunAsync(CancellationToken token)
    {
        // TODO Stage 3
        throw new NotImplementedException();
    }

    private async Task HandleClientAsync(int id, TcpClient client, CancellationToken token)
    {
        // TODO Stage 3
        throw new NotImplementedException();
    }
}
