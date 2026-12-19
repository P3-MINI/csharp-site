using System.Net;
using System.Net.Sockets;

namespace RenderFarm.Protocol;

// The server announces itself with UDP broadcasts, so workers do not need to know its address
public static class Discovery
{
    public const int Port = 5001;

    // Server: broadcasts "RENDERFARM <tcpPort>" every second until canceled
    public static Task AnnounceAsync(int tcpPort, CancellationToken token)
    {
        throw new NotImplementedException();
    }

    // Worker: waits for an announcement; returns the address of the server or null after the timeout
    public static Task<IPEndPoint?> FindServerAsync(TimeSpan timeout, CancellationToken token)
    {
        throw new NotImplementedException();
    }
}
