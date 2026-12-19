using System.Net;
using System.Net.Sockets;
using RenderFarm.Protocol;
using RenderFarm.Tracing;

namespace RenderFarm.Worker;

public static class Program
{
    // Usage: RenderFarm.Worker [host [port]] [--slow]
    // Without a host, the worker finds the server by listening for its UDP announcements.
    public static async Task<int> Main(string[] args)
    {
        bool slow = args.Contains("--slow"); // wait after every tile, to have time to kill a worker
        string[] positional = args.Where(arg => !arg.StartsWith("--")).ToArray();
        string? host = positional.Length > 0 ? positional[0] : null;
        int port = positional.Length > 1 ? int.Parse(positional[1]) : 5000;
        string name = $"{Environment.MachineName}-{Environment.ProcessId}";

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true; // do not kill the process, let it finish cleanly
            cts.Cancel();
        };

        try
        {
            if (host is null)
            {
                Console.WriteLine("Looking for a server...");
                IPEndPoint? server = await Discovery.FindServerAsync(TimeSpan.FromSeconds(5), cts.Token);
                if (server is null)
                {
                    Console.WriteLine("No server found. Pass its address: RenderFarm.Worker <host> [port]");
                    return 1;
                }
                host = server.Address.ToString();
                port = server.Port;
            }

            await RunAsync(host, port, name, slow, cts.Token);
            return 0;
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("Canceled.");
            return 0;
        }
        catch (NotImplementedException e)
        {
            Console.WriteLine($"Not implemented yet: {e.TargetSite?.Name}");
            return 1;
        }
        catch (Exception e) when (e is SocketException or IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            // IOException includes EndOfStreamException - the server closed the connection
            Console.WriteLine($"Connection lost: {e.Message}");
            return 1;
        }
    }

    private static async Task RunAsync(string host, int port, string name, bool slow, CancellationToken token)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(host, port, token);
        Console.WriteLine($"Connected to {host}:{port} as {name}");

        await using var stream = new MessageStream(client.GetStream());
        await stream.SendAsync(new Hello(name, Environment.ProcessorCount), token);
        RenderJob job = (await stream.ReceiveAsync<JobMessage>(token)).Job;

        int rendered = 0;
        while (true)
        {
            Message message = await stream.ReceiveAsync<Message>(token);
            if (message is NoMoreWork)
                break;
            if (message is not TileAssignment assignment)
                throw new InvalidDataException($"Unexpected message: {message.GetType().Name}.");

            Vector3[] pixels = job.Camera.RenderTile(job.Scene, assignment.Tile);
            if (slow)
                await Task.Delay(500, token);
            await stream.SendTileAsync(assignment.Tile, pixels, token);
            rendered++;
        }

        Console.WriteLine($"No more work - rendered {rendered} tiles.");
    }
}
