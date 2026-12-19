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
        using var listener = new TcpListener(endpoint);
        listener.Start();
        Console.WriteLine($"Listening on {listener.LocalEndpoint}");

        try
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient client = await listener.AcceptTcpClientAsync(token);
                int id = Interlocked.Increment(ref _nextClientId);
                // Do not await: the loop must go back to accepting the next client immediately.
                _clients[id] = HandleClientAsync(id, client, token);
            }
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C - stop accepting new clients.
        }
        finally
        {
            listener.Stop();
            await Task.WhenAll(_clients.Values);
        }
    }

    private async Task HandleClientAsync(int id, TcpClient client, CancellationToken token)
    {
        Console.WriteLine($"[{id}] Connected: {client.Client.RemoteEndPoint}");
        try
        {
            using (client)
            {
                NetworkStream stream = client.GetStream();
                while (true)
                {
                    Request? request;
                    try
                    {
                        request = await MessageFraming.ReadMessageAsync<Request>(stream, token);
                    }
                    catch (Exception e) when (e is JsonException or NotSupportedException)
                    {
                        // The whole payload was read, so the stream is still in sync - report and continue.
                        await MessageFraming.WriteMessageAsync<Response>(
                            stream, new ErrorResponse($"Invalid request: {e.Message}"), token);
                        continue;
                    }

                    if (request is null)
                        break;

                    Response response = handler.Handle(request);
                    await MessageFraming.WriteMessageAsync(stream, response, token);
                }
            }
            Console.WriteLine($"[{id}] Disconnected");
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine($"[{id}] Closed by server shutdown");
        }
        catch (Exception e) when (e is IOException or InvalidDataException or SocketException)
        {
            Console.WriteLine($"[{id}] Connection error: {e.Message}");
        }
        finally
        {
            _clients.TryRemove(id, out _);
        }
    }
}
