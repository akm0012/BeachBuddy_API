using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using BeachBuddy.Local;
using Microsoft.AspNetCore.Http;
using static System.Net.HttpStatusCode;

namespace BeachBuddy.IntegrationTests;

public class LookoutTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CrossClientWrites_RespectVersionsRetriesAndMidnight()
    {
        var monitor = new LookoutMonitor("standard");
        await using var api = await LocalApi.StartAsync(0, monitor);
        using var app = new LookoutClient(api, monitor);
        (await app.SendAsync(new("create", Name: "Beach ball", Quantity: 2))).ShouldBe(201);
        (await app.SendAsync(new("retry"))).ShouldBe(201);
        var first = await InspectAsync(api, monitor, app);
        var firstBoard = first.GetProperty("board");
        firstBoard.GetProperty("revision").GetInt64().ShouldBe(1);
        first.GetProperty("receipts").GetInt32().ShouldBe(1);
        var ball = firstBoard.GetProperty("open").EnumerateArray()
            .Single(row => row.GetProperty("name").GetString() == "Beach ball");
        var id = ball.GetProperty("id").GetGuid();
        (await app.SendAsync(new("edit", id, 2, true, "Football", 3))).ShouldBe(200);
        (await app.SendAsync(new("remove", id))).ShouldBe(412);
        (await app.SendAsync(new("complete", id, 2, true, Version: 2))).ShouldBe(200);
        (await app.SendAsync(new("complete", id, Version: 2))).ShouldBe(200);
        var state = await InspectAsync(api, monitor, app);
        state.GetProperty("changes").GetArrayLength().ShouldBe(3);
        state.GetProperty("changes")[0].GetProperty("shared").GetBoolean().ShouldBeTrue();
        state.GetProperty("sessions").GetArrayLength().ShouldBe(2);
        var board = state.GetProperty("board");
        board.GetProperty("revision").GetInt64().ShouldBe(3);
        var completed = board.GetProperty("completedToday")[0];
        completed.GetProperty("requestedBy").GetProperty("id").GetGuid()
            .ShouldBe(ball.GetProperty("requestedBy").GetProperty("id").GetGuid());
        completed.GetProperty("completedBy").GetProperty("id").GetGuid()
            .ShouldBe(state.GetProperty("members")[1].GetProperty("id").GetGuid());

        monitor.SetTime(board.GetProperty("dayEnd").GetDateTimeOffset().AddMinutes(1));
        var next = (await InspectAsync(api, monitor, app)).GetProperty("board");
        next.GetProperty("completedToday").GetArrayLength().ShouldBe(0);
        next.GetProperty("open").GetArrayLength().ShouldBe(2);
        (await app.SendAsync(new("connect", Member: 2, Shared: true))).ShouldBe(200);
        api.UnexpectedCalls.ShouldBe(0);
    }

    [Fact]
    public async Task ExternalClient_VisibleAndRevocable_WithoutLeakingCredentialsOrAddingRoutes()
    {
        var monitor = new LookoutMonitor("empty");
        await using var api = await LocalApi.StartAsync(0, monitor);
        using var app = new LookoutClient(api, monitor);
        using var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false })
            { BaseAddress = api.Address };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "local-1");
        using var grant = await client.PostAsync("api/v2/sessions?mode=shared", null, Cancellation);
        var session = await grant.Content.ReadFromJsonAsync<JsonElement>(Cancellation);
        var proof = session.GetProperty("sessionProof").GetString()!;
        client.DefaultRequestHeaders.Add("X-Beach-Session", proof);
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var created = await client.PostAsJsonAsync("api/v2/requests",
            new { name = "Hat", quantity = 1 }, Cancellation);
        created.StatusCode.ShouldBe(Created);
        using var blocked = await client.PostAsync("api/v2/lookout/reset/private-marker?value=private-marker", null, Cancellation);
        blocked.StatusCode.ShouldBe(NotFound);
        var snapshot = await InspectAsync(api, monitor, app);
        snapshot.GetProperty("board").GetProperty("open").GetArrayLength().ShouldBe(1);
        var active = snapshot.GetProperty("sessions")[0];
        active.GetProperty("fromApp").GetBoolean().ShouldBeFalse();
        active.GetProperty("shared").GetBoolean().ShouldBeTrue();
        snapshot.GetProperty("traffic").EnumerateArray().All(row => !row.GetProperty("fromApp").GetBoolean()).ShouldBeTrue();
        foreach (var sensitive in new[] { proof, "local-1", "private-marker", "proofHash", "phoneNumber", "subjectHash" })
            snapshot.GetRawText().Contains(sensitive, StringComparison.OrdinalIgnoreCase).ShouldBeFalse();

        monitor.Network = "unavailable";
        using var outage = await client.GetAsync("api/v2/me", Cancellation);
        outage.StatusCode.ShouldBe(ServiceUnavailable);
        outage.Headers.RetryAfter!.Delta.ShouldBe(TimeSpan.FromSeconds(30));
        monitor.Network = "normal";
        using var restored = await client.GetAsync("api/v2/me", Cancellation);
        restored.StatusCode.ShouldBe(OK);
        (await api.RevokeAsync(active.GetProperty("id").GetGuid())).ShouldBe(1);
        using var denied = await client.GetAsync("api/v2/me", Cancellation);
        denied.StatusCode.ShouldBe(Unauthorized);
        (await app.SendAsync(new("connect"))).ShouldBe(200);
        api.UnexpectedCalls.ShouldBe(0);
    }

    [Fact]
    public async Task Pipe_RejectsUnknownControls_ResetsOnlyOwnedState_AndStopsAtEof()
    {
        using var input = new StringReader("""
            {"action":"poll"}
            {"action":"score","id":"20000000-0000-0000-0000-000000000001","quantity":0}
            {"action":"create","name":"Umbrella"}
            {"action":"reset","name":"bogus"}
            {"action":"query"}
            malformed
            {"action":"network","name":"unavailable"}
            {"action":"reset","name":"busy"}
            {"action":"reset","name":"empty"}
            {"action":"reset","name":"standard"}
            """);
        using var output = new StringWriter();
        (await LookoutBridge.RunAsync(input, output, 0)).ShouldBe(0);
        var replies = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
        replies.Length.ShouldBe(11);
        JsonElement State(int index) => replies[index].GetProperty("state");
        replies[1].GetProperty("unchanged").GetBoolean().ShouldBeTrue();
        State(2).GetProperty("members")[0].GetProperty("wins").GetInt32().ShouldBe(0);
        State(2).GetProperty("notifications").GetInt32().ShouldBe(1);
        State(3).GetProperty("changes").GetArrayLength().ShouldBe(1);
        foreach (var index in new[] { 4, 5, 6 })
        {
            replies[index].GetProperty("status").GetInt32().ShouldBe(400);
            State(index).GetProperty("changes").GetArrayLength().ShouldBe(1);
        }
        State(8).GetProperty("board").GetProperty("open").GetArrayLength().ShouldBe(7);
        State(9).GetProperty("board").GetProperty("open").GetArrayLength().ShouldBe(0);
        var reset = State(10);
        reset.GetProperty("board").GetProperty("open").GetArrayLength().ShouldBe(2);
        reset.GetProperty("members")[0].GetProperty("wins").GetInt32().ShouldBe(6);
        reset.GetProperty("network").GetString().ShouldBe("normal");
        reset.GetProperty("notifications").GetInt32().ShouldBe(0);
        foreach (var field in new[] { "traffic", "changes", "sessions" })
            reset.GetProperty(field).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task History_BoundsAndRedactsUnknownRequests_ClearDoesNotReuseIds()
    {
        var monitor = new LookoutMonitor("standard");
        var context = new DefaultHttpContext();
        context.Request.Method = "UNLISTED";
        context.Request.Path = "/private-marker";
        context.Request.QueryString = new QueryString("?test=private-marker");
        for (var i = 1; i <= 105; i++)
            await monitor.ObserveAsync(context, _ => Task.CompletedTask);
        var rows = monitor.Read();
        rows.Length.ShouldBe(100);
        rows[0].Id.ShouldBe(105);
        rows[^1].Id.ShouldBe(6);
        rows[0].Path.ShouldBe("(unlisted)");
        rows[0].Method.ShouldBe("OTHER");
        monitor.Clear();
        monitor.Read().ShouldBeEmpty();
        await monitor.ObserveAsync(context, _ => Task.CompletedTask);
        monitor.Read().Single().Id.ShouldBe(106);
    }

    [Fact]
    public async Task OccupiedPort_RefusesToStart_WithoutContactingTheListener()
    {
        using var occupied = new TcpListener(IPAddress.Loopback, 0);
        occupied.Start();
        var port = ((IPEndPoint)occupied.LocalEndpoint).Port;
        using var input = new StringReader("""{"action":"reset","name":"empty"}""");
        using var output = new StringWriter();
        (await LookoutBridge.RunAsync(input, output, port)).ShouldBe(1);
        output.ToString().ShouldContain("unavailable");
        occupied.Pending().ShouldBeFalse();
    }

    private static async Task<JsonElement> InspectAsync(LocalApi api, LookoutMonitor monitor, LookoutClient client) =>
        JsonSerializer.SerializeToElement((await api.InspectAsync(monitor, client)).State, JsonSerializerOptions.Web);
}
