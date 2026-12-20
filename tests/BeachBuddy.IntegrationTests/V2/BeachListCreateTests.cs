using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BeachBuddy.Local.OpenApi;
using BeachBuddy.UnitTests.Fixtures;
using BeachBuddy.V2.Sessions;
using Microsoft.EntityFrameworkCore;
using static System.Net.HttpStatusCode;
using static BeachBuddy.IntegrationTests.V2.BeachListClient;

namespace BeachBuddy.IntegrationTests.V2;

[Collection<ApiCollection>]
public class BeachListCreateTests(TestDatabase database)
{
    private const string Path = "/api/v2/requests";
    private const string Key = "50000000-0000-0000-0000-000000000001";
    private const string Towels = """{"name":"Towels","quantity":2}""";
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly ManualClock clock = new() { Now = new(2026, 7, 16, 14, 0, 0, TimeSpan.Zero) };

    private static async Task<HttpResponseMessage> Post(HttpClient client, string body = Towels,
        string? key = Key, string type = "application/json", string query = "")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Path + query);
        if (key != null) request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        request.Content = new StringContent(body, Encoding.UTF8, type);
        return await client.SendAsync(request, Token);
    }

    private static async Task<JsonObject> CreatedItem(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(Created);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        var item = (await response.Content.ReadFromJsonAsync<JsonObject>(Token))!;
        var id = Guid.ParseExact(item["id"]!.ToString(), "D");
        id.ShouldNotBe(Guid.Empty);
        response.Headers.Location!.OriginalString.ShouldBe($"{Path}/{id:D}");
        response.Headers.ETag!.ToString().ShouldBe("\"1\"");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        return item;
    }

    private static async Task CheckCounts(ApiHost api, int count)
    {
        await api.WithDatabase(async db =>
        {
            (await db.RequestedItems.CountAsync(Token)).ShouldBe(count);
            (await db.BeachListReceipts.CountAsync(Token)).ShouldBe(count);
            var revisions = await db.BeachListEvents.OrderBy(e => e.Revision).Select(e => e.Revision).ToArrayAsync(Token);
            revisions.ShouldBe(Enumerable.Range(1, count).Select(i => (long)i));
            return count;
        });
        api.Providers.Events.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("personal", "towels", 0)]
    [InlineData("shared", "towels", 1)]
    [InlineData("shared", "ice", 1)]
    public async Task Create_PhoneOrTablet_MatchesPublishedItemAndSavesOnePendingChange(
        string mode, string example, int member)
    {
        if (example == "ice") clock.Now = clock.Now.AddMinutes(25);
        await using var api = await database.OpenAsync(clock: clock);
        using var client = api.NewClient(false);
        await SignIn(client, mode);
        var spec = JsonNode.Parse(await V2Contract.GenerateAsync())!;
        var create = spec["paths"]![Path]!["post"]!;
        var body = create["requestBody"]!["content"]!["application/json"]!["examples"]![example]!["value"]!;
        var media = create["responses"]!["201"]!["content"]!["application/json"]!;
        var examples = media["examples"]!;
        var expected = examples[example]!["value"]!;
        if (member == 1 && example == "towels")
            expected["requestedBy"] = examples["ice"]!["value"]!["requestedBy"]!.DeepClone();

        using var response = await Post(client, body.ToJsonString());
        var item = await CreatedItem(response);
        var id = item["id"]!.GetValue<Guid>();
        expected["id"] = id;
        JsonNode.DeepEquals(item, expected).ShouldBeTrue();
        ContractChecks.CheckExample(media["schema"], item, spec["components"]!["schemas"]!.ToJsonString());

        var actor = api.Members[member].Id;
        await CheckCounts(api, 1);
        var row = await api.WithDatabase(db => db.RequestedItems.SingleAsync(Token));
        row.Id.ShouldBe(id);
        row.Name.ShouldBe(item["name"]!.ToString());
        row.Count.ShouldBe(item["quantity"]!.GetValue<int>());
        row.RequestedByUserId.ShouldBe(actor);
        row.CreatedDateTime.ShouldBe(clock.Now);
        row.IsRequestCompleted.ShouldBeFalse();
        row.CompletedByMemberId.ShouldBeNull();
        row.CompletedDateTime.ShouldBeNull();
        row.BeachListVersion.ShouldBe(1);
        var receipt = await api.WithDatabase(db => db.BeachListReceipts.SingleAsync(Token));
        receipt.MemberId.ShouldBe(actor);
        receipt.Key.ShouldBe(Guid.Parse(Key));
        var change = await api.WithDatabase(db => db.BeachListEvents.SingleAsync(Token));
        change.Type.ShouldBe("request.created");
        change.ItemId.ShouldBe(id);
        change.ItemVersion.ShouldBe(1);
        change.ActorId.ShouldBe(actor);
        change.IsShared.ShouldBe(mode == "shared");
        change.OccurredAt.ShouldBe(clock.Now);
        change.DispatchedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Create_SameMemberAcrossSessions_ReplaysOriginalEvenAfterEditUntilExpiry()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var phone = api.NewClient(false);
        using var tablet = api.NewClient(false);
        await SignIn(phone);
        var start = clock.Now;
        clock.Now = start.AddSeconds(1);
        await SignIn(tablet, "shared", $"renewed-1-{start.ToUnixTimeSeconds() + 1}");
        const string first = """{"name":"  Beach  mat  "}""";
        const string retry = """{"quantity":1,"name":"Beach  mat"}""";

        // SQL Server uses independent connections. The SQLite fixture shares one connection.
        var sqlite = await api.WithDatabase(db => Task.FromResult(db.Database.IsSqlite()));
        var pair = sqlite ? new[] { await Post(phone, first), await Post(tablet, retry) }
            : await Task.WhenAll(Post(phone, first), Post(tablet, retry));
        using var one = pair[0];
        using var two = pair[1];
        var original = await CreatedItem(one);
        original["name"]!.ToString().ShouldBe("Beach  mat");
        original["quantity"]!.GetValue<int>().ShouldBe(1);
        JsonNode.DeepEquals(original, await CreatedItem(two)).ShouldBeTrue();
        (await two.Content.ReadAsStringAsync(Token)).ShouldBe(await one.Content.ReadAsStringAsync(Token));
        foreach (var input in new[] { """{"name":"Beach mat"}""", """{"name":"Beach  mat","quantity":2}""" })
        {
            using var conflict = await Post(phone, input);
            await conflict.CheckProblem(Conflict, "conflict");
        }
        await CheckCounts(api, 1);

        var caller = new MemberSession { MemberId = api.Members[0].Id };
        var id = original["id"]!.GetValue<Guid>();
        var edit = await api.WithList(s => s.EditAsync(caller, id, 1, null, 3, Token));
        edit.Item!.Version.ShouldBe(2);
        clock.Now = clock.Now.AddHours(24).AddTicks(-1);
        using var late = await Post(tablet, retry);
        JsonNode.DeepEquals(original, await CreatedItem(late)).ShouldBeTrue();
        (await api.WithDatabase(db => db.BeachListEvents.CountAsync(Token))).ShouldBe(2);
        clock.Now = clock.Now.AddTicks(1);
        using var fresh = await Post(phone, first);
        (await CreatedItem(fresh))["id"]!.GetValue<Guid>().ShouldNotBe(id);
        (await api.WithDatabase(db => db.BeachListEvents.CountAsync(Token))).ShouldBe(3);
    }

    [Fact]
    public async Task Create_DifferentMemberOrNewKey_CanIntentionallyRepeatAName()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var phone = api.NewClient(false);
        using var tablet = api.NewClient(false);
        await SignIn(phone);
        await SignIn(tablet, "shared");
        using var first = await Post(phone);
        using var other = await Post(tablet);
        using var another = await Post(phone, key: Guid.NewGuid().ToString());
        var items = new[] { await CreatedItem(first), await CreatedItem(other), await CreatedItem(another) };
        items.Select(i => i["id"]!.ToString()).Distinct().Count().ShouldBe(3);
        await CheckCounts(api, 3);
        var board = (await tablet.GetFromJsonAsync<JsonObject>(Path + "?view=board", Token))!;
        board["revision"]!.GetValue<int>().ShouldBe(3);
        board["open"]!.AsArray().Select(i => i!["id"]!.ToString())
            .ShouldBe(items.Select(i => i["id"]!.ToString()), ignoreOrder: true);
    }

    [Theory]
    [InlineData("personal", 0)]
    [InlineData("shared", 1)]
    public async Task Create_AnySuppliedIdentity_ForbiddenEvenWhenNullOrSelf(string mode, int member)
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var client = api.NewClient(false);
        await SignIn(client, mode);
        foreach (var field in new[] { "requestedBy", "requestedByUserId", "RequestedByMemberId", "completedBy", "completedByMemberId" })
        foreach (var identity in new object?[] { null, "", Guid.Empty, api.Members[member].Id,
            api.Members[1 - member].Id, TestRoster.UnknownMemberId, new { id = api.Members[member].Id } })
        {
            var body = new Dictionary<string, object?> { ["name"] = "Towels", ["quantity"] = 2, [field] = identity };
            using var response = await Post(client, JsonSerializer.Serialize(body));
            await response.CheckProblem(Forbidden, "forbidden");
        }
        using var query = await Post(client, query: "?requestedBy=");
        await query.CheckProblem(Forbidden, "forbidden");
        await CheckCounts(api, 0);
        using var clean = await Post(client);
        await CreatedItem(clean);
        await CheckCounts(api, 1);
    }

    [Fact]
    public async Task Create_InvalidFields_ReturnsSafeErrorsAndDoesNotConsumeKey()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var client = api.NewClient(false);
        await SignIn(client);
        var longest = new string('x', 48) + "🌊";
        foreach (var name in new[] { "{}", """{"name":null}""", """{"name":""}""", """{"name":"   "}""",
            $$"""{"name":"{{longest}}x"}""" })
        {
            using var response = await Post(client, name);
            var problem = await response.CheckProblem(BadRequest, "validationFailed");
            problem.GetProperty("errors").GetProperty("name")[0].GetString().ShouldBe("Invalid value.");
        }
        foreach (var invalid in new[] { "0", "-1", "100", "null" })
        {
            using var response = await Post(client, $$"""{"name":"Ice","quantity":{{invalid}}}""");
            var problem = await response.CheckProblem(BadRequest, "validationFailed");
            problem.GetProperty("errors").GetProperty("quantity")[0].GetString().ShouldBe("Invalid value.");
        }
        await CheckCounts(api, 0);
        using var max = await Post(client, $$"""{"name":"  {{longest}}  ","quantity":99}""");
        var item = await CreatedItem(max);
        item["name"]!.ToString().ShouldBe(longest);
        item["quantity"]!.GetValue<int>().ShouldBe(99);
        using var min = await Post(client, """{"name":"A","quantity":1}""", Guid.NewGuid().ToString());
        await CreatedItem(min);
        await CheckCounts(api, 2);
    }

    [Fact]
    public async Task Create_InvalidHeaderBodyOrType_DoesNotWriteAnything()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var client = api.NewClient(false);
        await SignIn(client);
        foreach (var invalid in new[] { null, "", "bad", Guid.Empty.ToString(), Key.Replace("-", ""),
            "AAAAAAAA-0000-0000-0000-000000000001", $"{Key},{Key}" })
        {
            using var response = await Post(client, key: invalid);
            await response.CheckProblem(BadRequest, "invalidRequest");
        }
        using var repeated = new HttpRequestMessage(HttpMethod.Post, Path) { Content = JsonContent.Create(new { name = "Ice" }) };
        repeated.Headers.Add("Idempotency-Key", new[] { Key, Key });
        using var duplicate = await client.SendAsync(repeated, Token);
        await duplicate.CheckProblem(BadRequest, "invalidRequest");
        using var query = await Post(client, query: "?quantity=3");
        await query.CheckProblem(BadRequest, "invalidRequest");
        foreach (var body in new[] { """{"name":"Ice","count":2}""", """{"name":"Ice","version":1}""",
            """{"name":"Ice","completedAt":null}""", """{"name":"Ice","id":null}""" })
        {
            using var response = await Post(client, body);
            await response.CheckProblem(BadRequest, "invalidRequest");
        }
        foreach (var body in new[] { "{", "[]", """{"name":4}""", """{"name":"Ice","quantity":"2"}""",
            """{"name":"Ice","quantity":1.5}""", """{"name":"Ice","quantity":false}""" })
        {
            using var response = await Post(client, body);
            await response.CheckProblem(BadRequest, "invalidJson");
        }
        using var text = await Post(client, type: "text/plain");
        await text.CheckProblem(UnsupportedMediaType, "unsupportedMediaType");
        await CheckCounts(api, 0);
    }

    [Fact]
    public async Task Create_WithoutActiveSession_CannotReplayOrLearnAboutAConflict()
    {
        await using var api = await database.OpenAsync(withV2Probe: true, clock: clock);
        using var phone = api.NewClient(false);
        await SignIn(phone);
        using var original = await Post(phone);
        await CreatedItem(original);
        using var logout = await phone.DeleteAsync("/api/v2/sessions/current", Token);
        logout.StatusCode.ShouldBe(NoContent);
        using var missing = api.NewClient(false);
        missing.DefaultRequestHeaders.Authorization = new("Bearer", "local-1");
        using var unknown = api.NewClient(false);
        unknown.DefaultRequestHeaders.Authorization = new("Bearer", "local-99");
        // This principal passes the V2 boundary but has no Beach List capability.
        using var probe = api.NewClient(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Probe")], "Test")));
        foreach (var client in new[] { api.Client, missing, phone, unknown, probe })
        foreach (var body in new[] { Towels, """{"name":"Ice"}""" })
        {
            using var response = await Post(client, body);
            if (client == unknown || client == probe) await response.CheckProblem(Forbidden, "forbidden");
            else await response.CheckProblem(Unauthorized, "authenticationRequired");
            response.Headers.Location.ShouldBeNull();
            response.Headers.ETag.ShouldBeNull();
        }
        await CheckCounts(api, 1);
    }
}
