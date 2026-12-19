using System.Net;
using Chat.Server;

int port = args.Length > 0 ? int.Parse(args[0]) : 5000;

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true; // do not kill the process, let RunAsync finish
    cts.Cancel();
};

var server = new ChatServer(IPAddress.Any, port);
await server.RunAsync(cts.Token);
