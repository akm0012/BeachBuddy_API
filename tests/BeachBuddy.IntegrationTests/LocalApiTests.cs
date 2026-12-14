using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BeachBuddy.IntegrationTests.V2;
using BeachBuddy.Local;
using static System.Net.HttpStatusCode;

namespace BeachBuddy.IntegrationTests;

public class LocalApiTests
{
    private const string ScoreId = "20000000-0000-0000-0000-000000000001";
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("ASPNETCORE_URLS")]
    [InlineData("DOTNET_HTTP_PORTS")]
    [InlineData("Kestrel__Endpoints__Other__Url")]
    [InlineData("ConnectionStrings__Other")]
    [InlineData("BEACHBUDDY_TEST_DATABASE")]
    [InlineData("DATABASE_URL")]
    public void Launcher_RejectsExternalSettingsAndArguments(string setting)
    {
        LocalApi.Accepts([], [setting]).ShouldBeFalse();
        LocalApi.Accepts(["--urls"], []).ShouldBeFalse();
        LocalApi.Accepts([], ["PATH"]).ShouldBeTrue();
    }

    [Fact]
    public async Task Legacy_UpdatePersistsUntilRestart_ThenDataAndEventsReset()
    {
        int port;
        await using (var first = await LocalApi.StartAsync(0))
        {
            port = first.Address.Port;
            using var client = Connect(first);
            using var missing = await client.GetAsync("/api/scores", Cancellation);
            missing.StatusCode.ShouldBe(Unauthorized);
            client.DefaultRequestHeaders.Add("AppToken", "local");
            await CheckScore(client, 6, 0);

            using var write = await client.PostAsJsonAsync($"/api/updateScore/{ScoreId}", new { winCount = 0 }, Cancellation);
            write.StatusCode.ShouldBe(NoContent);
            write.Headers.GetValues("X-Local-Event").Single().ShouldBe("ScoreUpdated");
            await CheckScore(client, 0, 1);

            using var invalid = await client.PostAsJsonAsync($"/api/updateScore/{ScoreId}", new { winCount = -1 }, Cancellation);
            invalid.StatusCode.ShouldBe(BadRequest);
            await CheckScore(client, 0, 1);
            first.UnexpectedCalls.ShouldBe(0);
        }

        // Rebind the released port to verify cleanup as well as a fresh in-memory store.
        await using var second = await LocalApi.StartAsync(port);
        using var reader = Connect(second);
        reader.DefaultRequestHeaders.Add("AppToken", "local");
        await CheckScore(reader, 6, 0);
        var items = await reader.GetFromJsonAsync<JsonElement[]>("/api/requestedItems/notCompleted", Cancellation);
        items!.Select(item => item.GetProperty("name").GetString()).ShouldBe(["Towels", "Ice"]);
        var dashboard = await reader.GetFromJsonAsync<JsonElement>("/api/dashboard?lat=10&lon=-20", Cancellation);
        dashboard.GetProperty("users").GetArrayLength().ShouldBe(6);
        dashboard.GetProperty("dashboardUvDto").GetProperty("uv").GetDouble().ShouldBe(3.25);
        second.UnexpectedCalls.ShouldBe(0);
    }

    [Fact]
    public async Task LocalHost_ExposesOnlySelectedRoutesAndSyntheticCallers()
    {
        await using var api = await LocalApi.StartAsync(0);
        using var client = Connect(api);
        client.DefaultRequestHeaders.Add("AppToken", "local");
        foreach (var path in new[] { "/api/items", "/api/devices", "/StaticFiles/example", "/twilio/event/sms" })
        {
            using var denied = await client.GetAsync(path, Cancellation);
            denied.StatusCode.ShouldBe(NotFound);
        }
        using var unlisted = await client.PostAsync("/api/scores", null, Cancellation);
        unlisted.StatusCode.ShouldBe(NotFound);
        using var badQuery = await client.GetAsync("/api/dashboard", Cancellation);
        badQuery.StatusCode.ShouldBe(BadRequest);

        const string probe = "/api/v2/smoke";
        using var missing = await client.GetAsync(probe, Cancellation);
        missing.Headers.WwwAuthenticate.Single().Scheme.ShouldBe("Bearer");
        var problem = await missing.CheckProblem(Unauthorized, "authenticationRequired");
        problem.GetProperty("detail").GetString().ShouldBe("no seagulls allowed in v2");
        client.DefaultRequestHeaders.Add("X-Local-Caller", "denied");
        using var forbidden = await client.GetAsync(probe, Cancellation);
        await forbidden.CheckProblem(Forbidden, "forbidden");
        client.DefaultRequestHeaders.Remove("X-Local-Caller");
        client.DefaultRequestHeaders.Add("X-Local-Caller", "member");
        var allowed = await client.GetFromJsonAsync<JsonElement>(probe, Cancellation);
        allowed.GetProperty("version").GetInt32().ShouldBe(2);
        using var invalid = await client.PostAsJsonAsync(probe + "/validate", new { quantity = 0 }, Cancellation);
        await invalid.CheckProblem(BadRequest, "validationFailed");
        using var unavailable = await client.GetAsync(probe + "/response?scenario=busy", Cancellation);
        await unavailable.CheckProblem(ServiceUnavailable, "serviceUnavailable");
        unavailable.Headers.RetryAfter?.Delta.ShouldBe(TimeSpan.FromSeconds(30));
        client.DefaultRequestHeaders.Host = "other.invalid";
        using var wrongHost = await client.GetAsync(probe, Cancellation);
        wrongHost.StatusCode.ShouldBe(BadRequest);
        api.UnexpectedCalls.ShouldBe(0);
    }

    private static HttpClient Connect(LocalApi api)
    {
        api.Address.IsLoopback.ShouldBeTrue();
        return new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = api.Address
        };
    }

    private static async Task CheckScore(HttpClient client, int wins, int events)
    {
        using var response = await client.GetAsync("/api/scores", Cancellation);
        response.StatusCode.ShouldBe(OK);
        response.Headers.GetValues("X-Local-Event-Count").Single().ShouldBe(events.ToString());
        var scores = await response.Content.ReadFromJsonAsync<JsonElement[]>(Cancellation);
        scores!.Length.ShouldBe(6);
        scores.Single(score => score.GetProperty("id").GetString() == ScoreId)
            .GetProperty("winCount").GetInt32().ShouldBe(wins);
    }
}
