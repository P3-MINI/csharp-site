using System.Net;
using System.Net.Sockets;
using System.Text;

namespace RenderFarm.Protocol;

// The server announces itself with UDP broadcasts, so workers do not need to know its address
public static class Discovery
{
    public const int Port = 5001;
    private const string Prefix = "RENDERFARM ";

    // Server: broadcasts "RENDERFARM <tcpPort>" every second until canceled
    public static async Task AnnounceAsync(int tcpPort, CancellationToken token)
    {
        using var udp = new UdpClient();
        udp.EnableBroadcast = true;
        byte[] datagram = Encoding.UTF8.GetBytes(Prefix + tcpPort);
        var target = new IPEndPoint(IPAddress.Broadcast, Port);

        try
        {
            while (true)
            {
                await udp.SendAsync(datagram, target, token);
                await Task.Delay(TimeSpan.FromSeconds(1), token);
            }
        }
        catch (OperationCanceledException)
        {
            // the server does not need more workers
        }
        catch (SocketException e)
        {
            // e.g. no network interface that allows broadcasts
            Console.WriteLine($"Discovery disabled: {e.Message}");
        }
    }

    // Worker: waits for an announcement; returns the address of the server or null after the timeout
    public static async Task<IPEndPoint?> FindServerAsync(TimeSpan timeout, CancellationToken token)
    {
        using var udp = new UdpClient();
        // Allow several workers on one computer to listen on the same port
        udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, Port));

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeoutCts.CancelAfter(timeout);

        try
        {
            while (true)
            {
                UdpReceiveResult result = await udp.ReceiveAsync(timeoutCts.Token);
                string text = Encoding.UTF8.GetString(result.Buffer);
                if (text.StartsWith(Prefix) && int.TryParse(text[Prefix.Length..], out int tcpPort))
                    return new IPEndPoint(result.RemoteEndPoint.Address, tcpPort);
                // anything else is not for us - keep listening
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return null; // timeout
        }
    }
}
