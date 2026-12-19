using KeyValueStore.Client;

string host = args.Length > 0 ? args[0] : "localhost";
int port = args.Length > 1 ? int.Parse(args[1]) : 5000;

await using KvClient client = await KvClient.ConnectAsync(host, port);
Console.WriteLine($"Connected to {host}:{port}. Type 'help' for commands.");

while (true)
{
    Console.Write("> ");
    string? line = Console.ReadLine();
    if (line is null || line.Trim() == "quit")
        break;
    if (string.IsNullOrWhiteSpace(line))
        continue;

    try
    {
        string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (parts[0])
        {
            case "help":
                Console.WriteLine(CommandParser.Help);
                break;
            case "bench" or "naive" when parts.Length is 3 or 4:
                int connections = parts.Length == 4 ? int.Parse(parts[3]) : 8;
                await Bench.RunAsync(host, port, parts[1], int.Parse(parts[2]), connections, naive: parts[0] == "naive");
                break;
            default:
                var response = await client.SendAsync(CommandParser.Parse(line));
                Console.WriteLine(CommandParser.Format(response));
                break;
        }
    }
    catch (FormatException e)
    {
        Console.WriteLine($"ERROR: {e.Message}");
    }
}
