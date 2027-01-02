using System.Diagnostics;
using BeachBuddy.V2;
using BeachBuddy.V2.Sessions;
using Microsoft.AspNetCore.Http;

namespace BeachBuddy.Local;

// Opt-in middleware for the app's own host. Never record headers, bodies, raw queries or unknown paths.
internal sealed class LookoutMonitor(string preset) : TimeProvider
{
    internal sealed record Exchange(long Id, DateTimeOffset At, string Method, string Path,
        int Status, long Milliseconds, bool FromApp, Guid? MemberId, bool? Shared, string? Notification);

    private readonly Queue<Exchange> recent = new();
    private long sequence;
    private long offsetTicks;
    internal string Preset { get; } = preset;
    internal string ClientMarker { get; } = Guid.NewGuid().ToString("N");
    internal volatile string Network = "normal";

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow.AddTicks(Interlocked.Read(ref offsetTicks));
    internal bool Shifted => Interlocked.Read(ref offsetTicks) != 0;
    internal void SetTime(DateTimeOffset? target) =>
        Interlocked.Exchange(ref offsetTicks, target.HasValue ? (target.Value - DateTimeOffset.UtcNow).Ticks : 0);

    internal void Clear() { lock (recent) recent.Clear(); }
    internal long Sequence { get { lock (recent) return sequence; } }
    internal Exchange[] Read() { lock (recent) return recent.Reverse().ToArray(); }

    internal async Task ObserveAsync(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        var allowed = LocalApi.Allowed(request);
        var method = request.Method is "GET" or "POST" or "PUT" or "PATCH" or "DELETE" ? request.Method : "OTHER";
        var path = allowed ? request.Path.Value! : request.Path == "/" ? "/" : "(unlisted)";
        var fromApp = request.Headers["X-Lookout"] == ClientMarker;
        var mode = Network;
        var start = Stopwatch.GetTimestamp();
        try
        {
            if (allowed && request.Path.StartsWithSegments("/api/v2"))
            {
                if (mode == "slow") await Task.Delay(1200, context.RequestAborted);
                if (mode == "unavailable")
                {
                    context.Response.Headers.RetryAfter = "30";
                    await V2Problems.WriteAsync(context, 503);
                    return;
                }
            }
            await next(context);
        }
        finally
        {
            var access = context.Features.Get<SessionAccess>();
            var status = context.RequestAborted.IsCancellationRequested ? 499 : context.Response.StatusCode;
            bool? shared = access?.Session?.IsShared;
            if (access != null && path == "/api/v2/sessions" && status == 200)
                shared = request.Query["mode"] == "shared";
            lock (recent)
            {
                recent.Enqueue(new Exchange(++sequence, DateTimeOffset.UtcNow, method, path, status,
                    (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds, fromApp, access?.MemberId,
                    shared, context.Response.Headers["X-Local-Event"].FirstOrDefault()));
                if (recent.Count > 100) recent.Dequeue();
            }
        }
    }
}
