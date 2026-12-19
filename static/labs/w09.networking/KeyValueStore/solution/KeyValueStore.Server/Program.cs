using System.Net;
using KeyValueStore.Server;

int port = args.Length > 0 ? int.Parse(args[0]) : 5000;
string dataFile = args.Length > 1 ? args[1] : "store.json";

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    // Keep the process alive and let the server shut down gracefully.
    e.Cancel = true;
    Console.WriteLine("Shutting down...");
    cts.Cancel();
};

var store = new KvStore();
await StorePersistence.LoadAsync(store, dataFile);
Console.WriteLine($"Loaded {store.Count} keys from {Path.GetFullPath(dataFile)}");

var server = new KvServer(new IPEndPoint(IPAddress.Loopback, port), new RequestHandler(store));
Task snapshots = StorePersistence.RunPeriodicSnapshotsAsync(store, dataFile, TimeSpan.FromSeconds(10), cts.Token);

await server.RunAsync(cts.Token);
await snapshots;

await StorePersistence.SaveAsync(store, dataFile);
Console.WriteLine($"Saved {store.Count} keys. Bye.");
