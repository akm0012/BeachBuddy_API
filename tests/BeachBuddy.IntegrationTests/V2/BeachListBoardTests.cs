using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Nodes;
using BeachBuddy.Entities;
using BeachBuddy.Local.OpenApi;
using BeachBuddy.UnitTests.Fixtures;
using BeachBuddy.V2.Sessions;
using Microsoft.EntityFrameworkCore;
using static System.Net.HttpStatusCode;

namespace BeachBuddy.IntegrationTests.V2;

[Collection<ApiCollection>]
public class BeachListBoardTests(TestDatabase database)
{
    private const string Path = "/api/v2/requests";
    private const string Board = Path + "?view=board";
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly ManualClock clock = new() { Now = new(2026, 7, 16, 14, 0, 0, TimeSpan.Zero) };

    private static async Task SignIn(HttpClient client, string mode = "personal")
    {
        // Silent token renewal keeps the original sign-in time as the clock crosses midnight.
        client.DefaultRequestHeaders.Authorization = new("Bearer", mode == "shared" ? "renewed-2" : "renewed-1");
        using var response = await client.PostAsync("/api/v2/sessions?mode=" + mode, null, Token);
        response.StatusCode.ShouldBe(OK);
        var grant = (await response.Content.ReadFromJsonAsync<JsonObject>(Token))!;
        client.DefaultRequestHeaders.Add("X-Beach-Session", grant["sessionProof"]!.ToString());
    }

    private static async Task<(JsonNode Body, string Tag)> Read(HttpClient client, string? tag = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Board);
        if (tag != null) request.Headers.IfNoneMatch.ParseAdd(tag);
        using var response = await client.SendAsync(request, Token);
        response.StatusCode.ShouldBe(OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        response.Headers.CacheControl!.Private.ShouldBeTrue();
        response.Headers.CacheControl.NoCache.ShouldBeTrue();
        response.Headers.ETag!.IsWeak.ShouldBeTrue();
        var next = response.Headers.ETag.ToString();
        next.ShouldNotBe(tag);
        return ((await response.Content.ReadFromJsonAsync<JsonNode>(Token))!, next);
    }

    [Fact]
    public async Task Board_PhoneMissesTabletChangesAndMidnight_MatchesAllFourMobileExamples()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var phone = api.NewClient(false);
        using var tablet = api.NewClient(false);
        await SignIn(phone);
        await SignIn(tablet, "shared");
        var requester = new MemberSession { MemberId = api.Members[0].Id };
        var completer = new MemberSession { MemberId = api.Members[1].Id, IsShared = true };
        var spec = JsonNode.Parse(await V2Contract.GenerateAsync())!;
        var media = spec["paths"]![Path]!["get"]!["responses"]!["200"]!["content"]!["application/json"]!;
        var examples = media["examples"]!;
        var (empty, firstTag) = await Read(phone);
        JsonNode.DeepEquals(empty, examples["empty"]!["value"]).ShouldBeTrue();

        var towels = (await api.WithList(s => s.CreateAsync(requester, Guid.NewGuid(), "Towels", 2, Token))).Item!;
        var (open, openTag) = await Read(phone, firstTag);
        var expected = examples["open"]!["value"]!;
        expected["open"]![0]!["id"] = towels.Id.ToString();
        JsonNode.DeepEquals(open, expected).ShouldBeTrue();
        JsonNode.DeepEquals((await Read(tablet)).Body, open).ShouldBeTrue();

        clock.Now = clock.Now.AddMinutes(18);
        await api.WithList(s => s.CompleteAsync(completer, towels.Id, 1, Token));
        clock.Now = clock.Now.AddMinutes(7);
        var ice = (await api.WithList(s => s.CreateAsync(completer, Guid.NewGuid(), "Ice", 1, Token))).Item!;
        var (updated, savedTag) = await Read(phone, openTag);
        expected = examples["refreshed"]!["value"]!;
        expected["open"]![0]!["id"] = ice.Id.ToString();
        expected["completedToday"]![0]!["id"] = towels.Id.ToString();
        JsonNode.DeepEquals(updated, expected).ShouldBeTrue();

        clock.Now = updated["dayEnd"]!.GetValue<DateTimeOffset>().AddTicks(-1);
        using var request = new HttpRequestMessage(HttpMethod.Get, Board);
        request.Headers.IfNoneMatch.ParseAdd(savedTag);
        using var same = await phone.SendAsync(request, Token);
        same.StatusCode.ShouldBe(NotModified);
        same.Headers.ETag!.ToString().ShouldBe(savedTag);
        same.Headers.CacheControl!.Private.ShouldBeTrue();
        same.Headers.CacheControl.NoCache.ShouldBeTrue();
        same.Content.Headers.ContentType.ShouldBeNull();
        (await same.Content.ReadAsByteArrayAsync(Token)).ShouldBeEmpty();

        clock.Now = clock.Now.AddTicks(1);
        var (tomorrow, _) = await Read(phone, savedTag);
        expected = examples["nextDay"]!["value"]!;
        expected["open"]![0]!["id"] = ice.Id.ToString();
        JsonNode.DeepEquals(tomorrow, expected).ShouldBeTrue();
        (await api.WithDatabase(db => db.BeachListEvents.CountAsync(Token))).ShouldBe(3);
        api.Providers.Events.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(3, 8, 5, 23)]
    [InlineData(11, 1, 4, 25)]
    public async Task Board_DaylightSavingDay_UsesBothNewYorkMidnightsAndStableOrdering(
        int month, int day, int utcHour, int hours)
    {
        var start = new DateTimeOffset(2026, month, day, utcHour, 0, 0, TimeSpan.Zero);
        var end = start.AddHours(hours);
        clock.Now = end.AddTicks(-1);
        await using var api = await database.OpenAsync(clock: clock);
        using var client = api.NewClient(false);
        await SignIn(client);
        client.DefaultRequestHeaders.Add("Time-Zone", "Asia/Tokyo");
        RequestedItem Row(string name, int number, DateTimeOffset? completion, bool done = true) => new()
        {
            Id = Guid.Parse($"30000000-0000-0000-0000-{number:D12}"), Name = name, Count = 1,
            CreatedDateTime = start.AddDays(-2), IsRequestCompleted = done, CompletedDateTime = completion
        };
        var stale = Row("Stale", 1, start, false);
        stale.CompletedByMemberId = api.Members[0].Id;
        var newer = Row("New", 9, null, false);
        newer.CreatedDateTime = start;
        var removed = Row("Removed", 10, null, false);
        removed.RemovedAt = start;
        await api.SeedAsync(Row("Other", 2, null, false), stale, newer, removed,
            Row("Before", 3, start.AddTicks(-1)), Row("B", 5, start), Row("A", 4, start),
            Row("Last", 6, end.AddTicks(-1)), Row("Tomorrow", 7, end), Row("Undated", 8, null));

        var (board, tag) = await Read(client);
        board["dayStart"]!.GetValue<DateTimeOffset>().ShouldBe(start);
        board["dayEnd"]!.GetValue<DateTimeOffset>().ShouldBe(end);
        var open = board["open"]!.AsArray();
        open.Select(r => r!["name"]!.ToString()).ShouldBe(["New", "Stale", "Other"]);
        open[1]!["completedAt"].ShouldBeNull();
        open[1]!["completedBy"].ShouldBeNull();
        open[1]!["requestedBy"].ShouldBeNull();
        board["completedToday"]!.AsArray().Select(r => r!["name"]!.ToString()).ShouldBe(["Last", "A", "B"]);
        clock.Now = end;
        var (next, _) = await Read(client, tag);
        next["completedToday"]!.AsArray().Single()!["name"]!.ToString().ShouldBe("Tomorrow");
        JsonNode.DeepEquals(next["open"], open).ShouldBeTrue();
    }

    [Fact]
    public async Task Board_MemberDisplayChangesWithoutRevision_InvalidatesTheTag()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var client = api.NewClient(false);
        await SignIn(client);
        await api.SeedAsync(new RequestedItem
        {
            Name = "Ice", Count = 1, CreatedDateTime = clock.Now, RequestedByUserId = api.Members[0].Id
        });
        var (first, tag) = await Read(client);
        await api.WithDatabase(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.Id == api.Members[0].Id, Token);
            user.FirstName = "Updated";
            return await db.SaveChangesAsync(Token);
        });
        var (next, _) = await Read(client, tag);
        next["revision"]!.ToString().ShouldBe(first["revision"]!.ToString());
        next["open"]![0]!["requestedBy"]!["displayName"]!.ToString().ShouldBe("Updated");
    }

    [Fact]
    public async Task Board_RequiresActiveCapabilityBeforeValidationOrCacheReuse()
    {
        await using var api = await database.OpenAsync(withV2Probe: true, clock: clock);
        using var tablet = api.NewClient(false);
        await SignIn(tablet, "shared");
        var (_, tag) = await Read(tablet);
        using var logout = await tablet.DeleteAsync("/api/v2/sessions/current", Token);
        logout.StatusCode.ShouldBe(NoContent);
        using var missing = api.NewClient(false);
        missing.DefaultRequestHeaders.Authorization = new("Bearer", "local-2");
        using var unknown = api.NewClient(false);
        unknown.DefaultRequestHeaders.Authorization = new("Bearer", "local-99");
        using var probe = api.NewClient(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Probe")], "Test")));
        foreach (var client in new[] { api.Client, missing, tablet, unknown, probe })
        {
            client.DefaultRequestHeaders.IfNoneMatch.ParseAdd(tag);
            foreach (var url in new[] { Board, Path })
            {
                using var response = await client.GetAsync(url, Token);
                if (client == unknown || client == probe) await response.CheckProblem(Forbidden, "forbidden");
                else await response.CheckProblem(Unauthorized, "authenticationRequired");
                response.Headers.ETag.ShouldBeNull();
            }
        }
    }

    [Fact]
    public async Task Board_MissingUnsupportedOrRepeatedViewOrUnexpectedBody_ReturnsInvalidRequest()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var client = api.NewClient(false);
        await SignIn(client);
        foreach (var url in new[] { Path, Path + "?view=", Path + "?view=history", Board + "&view=board", Board })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (url == Board) request.Content = new StringContent("{}");
            using var response = await client.SendAsync(request, Token);
            await response.CheckProblem(BadRequest, "invalidRequest");
        }
    }
}
