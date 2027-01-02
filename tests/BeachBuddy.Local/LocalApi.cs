using System.Net;
using System.Security.Claims;
using BeachBuddy.DbContexts;
using BeachBuddy.Entities;
using BeachBuddy.Local.OpenApi;
using BeachBuddy.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace BeachBuddy.Local;

internal sealed partial class LocalApi : IAsyncDisposable
{
    internal const int Port = 30092;
    private readonly IsolatedApi fixture = new();
    private readonly SqliteConnection memory = new(new SqliteConnectionStringBuilder { DataSource = ":memory:" }.ToString());
    private readonly SemaphoreSlim requests = new(1, 1);
    private readonly IHost host;

    internal Uri Address => new(host.Services.GetRequiredService<IServer>()
        .Features.Get<IServerAddressesFeature>()!.Addresses.First());
    internal int UnexpectedCalls => fixture.Providers.UnexpectedCalls;

    internal static bool Accepts(string[] args, IEnumerable<string> variables) =>
        args.Length == 0 && !variables.Any(IsOverride);

    private static bool IsOverride(string key)
    {
        var name = key.ToUpperInvariant();
        if (name.StartsWith("ASPNETCORE_")) name = name["ASPNETCORE_".Length..];
        else if (name.StartsWith("DOTNET_")) name = name["DOTNET_".Length..];
        return name is "URLS" or "HTTP_PORTS" or "HTTPS_PORTS" or "BEACHBUDDY_TEST_DATABASE" or
               "BEACHBUDDY_SESSION_DATABASE" or "DATABASE_URL" ||
               name.StartsWith("KESTREL__") || name.StartsWith("CONNECTIONSTRINGS__") || name.StartsWith("SQLCONNSTR_");
    }

    private LocalApi(int port, string contract, LookoutMonitor? monitor)
    {
        fixture.Providers.AllowForecast = true;
        var options = new DbContextOptionsBuilder<BeachBuddyContext>().UseSqlite(memory).Options;
        host = fixture.Build(options, withV2Probe: true, web => web.UseKestrel(server =>
        {
            // Only automated checks request an ephemeral port.
            if (port == 0) server.Listen(IPAddress.Loopback, 0);
            else server.ListenLocalhost(port);
        }), app =>
        {
            app.Use(CheckHostAsync);
            LocalDocumentation.Map(app, contract);
            if (monitor != null) app.Use(monitor.ObserveAsync);
            app.Use(HandleAsync);
        }, monitor);
    }

    internal static async Task<LocalApi> StartAsync(int port = Port, LookoutMonitor? monitor = null)
    {
        var local = new LocalApi(port, await V2Contract.GenerateAsync(), monitor);
        try
        {
            if (local.host.Services.GetServices<IHostedService>().Any(service => service is TimedHostedService))
                throw new InvalidOperationException("The reminder worker cannot run locally.");
            await local.memory.OpenAsync();
            await local.fixture.InitializeAsync(local.host.Services);
            await local.SeedExamplesAsync(monitor?.Preset ?? "standard");
            await local.host.StartAsync();
            return local;
        }
        catch
        {
            await local.DisposeAsync();
            throw;
        }
    }

    private async Task SeedExamplesAsync(string preset)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BeachBuddyContext>();
        db.Scores.AddRange(fixture.Members.Select((member, index) => new Score
        {
            Id = Guid.Parse($"20000000-0000-0000-0000-{index + 1:D12}"),
            Name = "Volley",
            UserId = member.Id,
            WinCount = 6 - index
        }));
        var start = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
        // Keep the two older open requests. Put one legacy completion in the current beach day.
        var completedAt = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        string[] items = preset switch
        {
            "empty" => [],
            "busy" => ["Towels", "Beach chair", "Ice", "Water bottles", "Sunscreen", "Watermelon",
                "The blue cooler with the extra long shoulder strap", "Beach ball", "Ice", "Sunglasses"],
            _ => ["Towels", "Beach chair", "Ice"]
        };
        for (var i = 0; i < items.Length; i++)
        {
            var completed = i is 1 or 5 or 9;
            db.RequestedItems.Add(new RequestedItem
            {
                Id = Guid.Parse($"30000000-0000-0000-0000-{i + 1:D12}"),
                RequestedByUserId = fixture.Members[i % fixture.Members.Length].Id,
                Name = items[i], Count = i switch { 0 => 2, 3 => 99, _ => 1 },
                CreatedDateTime = start.AddMinutes(i),
                IsRequestCompleted = completed,
                CompletedDateTime = completed ? completedAt : null
            });
        }
        await db.SaveChangesAsync();
    }

    // Only these method/path pairs reach Startup.Configure. A new controller stays private by default.
    internal static bool Allowed(HttpRequest request)
    {
        var path = request.Path;
        if (path == "/api/v2/sessions") return HttpMethods.IsPost(request.Method);
        if (path == "/api/v2/requests") return HttpMethods.IsGet(request.Method) || HttpMethods.IsPost(request.Method);
        if ((HttpMethods.IsPatch(request.Method) || HttpMethods.IsDelete(request.Method)) &&
            path.StartsWithSegments("/api/v2/requests", out var itemPath))
            return itemPath.Value!.Split('/') is ["", var itemId] && Guid.TryParseExact(itemId, "D", out _);
        if (HttpMethods.IsPut(request.Method) && path.StartsWithSegments("/api/v2/requests", out var requestPath))
            return requestPath.Value!.Split('/') is ["", var requestId, "completion"] &&
                Guid.TryParseExact(requestId, "D", out _);
        if (path == "/api/v2/sessions/current") return HttpMethods.IsGet(request.Method) || HttpMethods.IsDelete(request.Method);
        if (HttpMethods.IsGet(request.Method) && path.StartsWithSegments("/api/v2/members", out var member))
            return !member.HasValue || (member.Value.Split('/') is ["", var memberId, "photo"] &&
                Guid.TryParseExact(memberId, "D", out _));
        if (HttpMethods.IsGet(request.Method))
            return path == "/api/v2/me" || path == "/api/users" || path == "/api/scores" || path == "/api/requestedItems" ||
                   path == "/api/requestedItems/notCompleted" || path == "/api/dashboard" ||
                   path == "/api/v2/smoke" || path == "/api/v2/smoke/response";
        if (!HttpMethods.IsPost(request.Method)) return false;
        if (path == "/api/requestedItems" || path == "/api/v2/smoke/validate") return true;
        return (path.StartsWithSegments("/api/updateScore", out var rest) ||
                path.StartsWithSegments("/api/requestedItems", out rest)) &&
               rest.HasValue && Guid.TryParseExact(rest.Value[1..], "D", out var id) && id != Guid.Empty;
    }

    private static async Task CheckHostAsync(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        var response = context.Response;
        if (!string.Equals(request.Host.Host, "localhost", StringComparison.OrdinalIgnoreCase) &&
            request.Host.Host is not ("127.0.0.1" or "[::1]"))
        {
            response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
        await next(context);
    }

    private async Task HandleAsync(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        var response = context.Response;
        if (HttpMethods.IsGet(request.Method) && request.Path == "/")
        {
            await response.WriteAsJsonAsync(new { service = "Beach Buddy", mode = "local", members = fixture.Members.Length });
            return;
        }
        if (!Allowed(request))
        {
            response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        if (request.Path == "/api/dashboard" && (request.Query["lat"] != "10" || request.Query["lon"] != "-20"))
        {
            response.StatusCode = StatusCodes.Status400BadRequest;
            await response.WriteAsync("Use the synthetic dashboard query ?lat=10&lon=-20");
            return;
        }

        // Translate a public local selector into the Test build's per-process header.
        if (request.Headers["AppToken"] == "local") request.Headers["AppToken"] = APIKeys.AppSecretHeader;
        if (request.Path.StartsWithSegments("/api/v2/smoke") && request.Headers["X-Local-Caller"].ToString() is "member" or "denied")
        {
            var role = request.Headers["X-Local-Caller"] == "member" ? "Probe" : "Other";
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "Local"));
        }

        // Serialize access to the one SQLite connection and its in-memory notification log.
        await requests.WaitAsync(context.RequestAborted);
        try
        {
            var events = fixture.Providers.Events;
            var before = events.Count;
            response.OnStarting(() =>
            {
                response.Headers["X-Local-Event-Count"] = events.Count.ToString();
                if (events.Count > before)
                    response.Headers["X-Local-Event"] = events[^1].Type.ToString();
                return Task.CompletedTask;
            });
            await next(context);
            // Flush empty responses while the event count still belongs to this request.
            if (!response.HasStarted) await response.StartAsync();
            foreach (var entry in events.Skip(before))
                Console.WriteLine($"Simulated notification: {entry.Type}");
        }
        finally
        {
            requests.Release();
        }
    }

    public Task WaitForShutdownAsync() => host.WaitForShutdownAsync();

    public async ValueTask DisposeAsync()
    {
        try { await host.StopAsync(); }
        finally
        {
            host.Dispose();
            await memory.DisposeAsync();
            requests.Dispose();
        }
    }
}
