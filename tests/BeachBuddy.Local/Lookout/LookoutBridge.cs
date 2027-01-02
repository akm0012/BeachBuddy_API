using System.Text.Json;

namespace BeachBuddy.Local;

internal sealed record LookoutCommand(string Action, Guid? Id = null, int Member = 1,
    bool Shared = false, string? Name = null, int Quantity = 1, int Version = 1);

// One JSON line in and one reply out on inherited pipes. No HTTP admin routes, SQL, paths or URLs.
internal static class LookoutBridge
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static async Task<int> RunAsync(TextReader input, TextWriter output, int port = LocalApi.Port)
    {
        string? preset = "standard";
        try
        {
            while (preset != null)
            {
                var monitor = new LookoutMonitor(preset);
                await using var api = await LocalApi.StartAsync(port, monitor);
                using var client = new LookoutClient(api, monitor);
                preset = await ServeAsync(api, monitor, client, input, output);
                // Reset by disposing this entire instance before binding again.
            }
            return 0;
        }
        catch (IOException)
        {
            await ReplyAsync(output, new { error = "unavailable" });
            return 1;
        }
        catch (Exception)
        {
            await ReplyAsync(output, new { error = "host" });
            return 1;
        }
    }

    private static async Task<string?> ServeAsync(LocalApi api, LookoutMonitor monitor, LookoutClient client,
        TextReader input, TextWriter output)
    {
        long observed = -1;
        DateTimeOffset end = default;
        async Task SendStateAsync(int? status = null)
        {
            observed = monitor.Sequence;
            var snapshot = await api.InspectAsync(monitor, client);
            end = snapshot.DayEnd;
            await ReplyAsync(output, new { state = snapshot.State, status });
        }

        await SendStateAsync();
        while (await input.ReadLineAsync() is { } line)
        {
            try
            {
                var command = JsonSerializer.Deserialize<LookoutCommand>(line, Json);
                int? status = null;
                switch (command?.Action)
                {
                    case "poll" when observed == monitor.Sequence && monitor.GetUtcNow() < end:
                        await ReplyAsync(output, new { unchanged = true });
                        continue;
                    case "snapshot" or "poll": break;
                    case "reset" when command.Name is "empty" or "standard" or "busy": return command.Name;
                    case "network" when command.Name is "normal" or "slow" or "unavailable":
                        monitor.Network = command.Name;
                        break;
                    case "nextDay": monitor.SetTime(end.AddMinutes(1)); break;
                    case "realTime": monitor.SetTime(null); break;
                    case "clear": monitor.Clear(); break;
                    case "revoke" when command.Id is Guid id:
                        status = await api.RevokeAsync(id) == 1 ? 204 : 404;
                        client.Forget(id);
                        break;
                    case "create" or "retry" or "edit" or "complete" or "remove" or "score" or "connect":
                        status = await client.SendAsync(command);
                        break;
                    default: status = 400; break;
                }
                await SendStateAsync(status);
            }
            catch (JsonException) { await SendStateAsync(400); }
            catch (Exception error) when (error is TaskCanceledException or HttpRequestException)
            {
                await SendStateAsync(503);
            }
        }
        return null; // The parent closed the pipe, including on unexpected app exit.
    }

    private static async Task ReplyAsync(TextWriter output, object message)
    {
        await output.WriteLineAsync(JsonSerializer.Serialize(message, Json));
        await output.FlushAsync();
    }
}
