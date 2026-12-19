using System.Net.Sockets;
using Chat.Client;

if (args.Length < 1)
{
    Console.WriteLine("Usage: Chat.Client <nickname> [host] [port]");
    return 1;
}

string nickname = args[0];
string host = args.Length > 1 ? args[1] : "localhost";
int port = args.Length > 2 ? int.Parse(args[2]) : 5000;

using var cts = new CancellationTokenSource();
// TODO Stage 4: Cancel cts when the user presses Ctrl+C (without killing the process).

try
{
    await new ChatClient(host, port).RunAsync(nickname, cts.Token);
}
catch (SocketException ex)
{
    Console.WriteLine($"Cannot connect to {host}:{port}: {ex.Message}");
    return 1;
}
catch (OperationCanceledException)
{
    // Ctrl+C before the connection was established.
}

return 0;
