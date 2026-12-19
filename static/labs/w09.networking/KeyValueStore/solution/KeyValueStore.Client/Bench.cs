using System.Diagnostics;
using System.Text.Json;
using KeyValueStore.Common;

namespace KeyValueStore.Client;

// Fires many increments at once from several connections and checks the final counter.
public static class Bench
{
    public static async Task RunAsync(string host, int port, string key, int count, int connections, bool naive)
    {
        await using (KvClient setup = await KvClient.ConnectAsync(host, port))
            await setup.SendAsync(new SetRequest(key, JsonSerializer.SerializeToElement(0)));

        var stopwatch = Stopwatch.StartNew();
        var workers = Enumerable.Range(0, connections).Select(async i =>
        {
            // Split 'count' between the connections as evenly as possible.
            int share = count / connections + (i < count % connections ? 1 : 0);
            await using KvClient client = await KvClient.ConnectAsync(host, port);
            for (int j = 0; j < share; j++)
            {
                if (naive)
                    await NaiveIncrementAsync(client, key);
                else
                    await client.SendAsync(new IncrementRequest(key));
            }
        });
        await Task.WhenAll(workers);
        stopwatch.Stop();

        await using KvClient check = await KvClient.ConnectAsync(host, port);
        Response result = await check.SendAsync(new GetRequest(key));
        Console.WriteLine($"{(naive ? "naive" : "atomic")}: {count} increments over {connections} connections " +
                          $"in {stopwatch.ElapsedMilliseconds} ms, {key} = {CommandParser.Format(result)}");
    }

    // Check-then-act: another client may change the value between our get and set.
    private static async Task NaiveIncrementAsync(KvClient client, string key)
    {
        var response = await client.SendAsync(new GetRequest(key));
        long current = response is ValueResponse v ? v.Value.GetInt64() : 0;
        await client.SendAsync(new SetRequest(key, JsonSerializer.SerializeToElement(current + 1)));
    }
}
