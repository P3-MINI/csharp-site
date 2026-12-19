using System.Net;
using KeyValueStore.Server;

int port = args.Length > 0 ? int.Parse(args[0]) : 5000;
string dataFile = args.Length > 1 ? args[1] : "store.json";

using var cts = new CancellationTokenSource();
// TODO Stage 4: on Ctrl+C cancel 'cts' instead of killing the process.

var store = new KvStore();
// TODO Stage 4: load the snapshot from 'dataFile'.

var server = new KvServer(new IPEndPoint(IPAddress.Loopback, port), new RequestHandler(store));
// TODO Stage 4: start writing a snapshot every 10 seconds.

await server.RunAsync(cts.Token);

// TODO Stage 4: wait for the snapshot task and write the final snapshot.
