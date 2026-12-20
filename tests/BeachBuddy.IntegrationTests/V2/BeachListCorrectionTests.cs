using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using BeachBuddy.Local.OpenApi;
using BeachBuddy.UnitTests.Fixtures;
using Microsoft.EntityFrameworkCore;
using static System.Net.HttpStatusCode;
using static BeachBuddy.IntegrationTests.V2.BeachListClient;

namespace BeachBuddy.IntegrationTests.V2;

[Collection<ApiCollection>]
public class BeachListCorrectionTests(TestDatabase database)
{
    private const string Requests = "/api/v2/requests";
    private const string First = "\"1\"";
    private const string Second = "\"2\"";
    private const string Edit = """{"quantity":3}""";
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly ManualClock clock = new() { Now = new(2026, 7, 16, 14, 25, 0, TimeSpan.Zero) };

    private static async Task<HttpResponseMessage> Change(HttpClient client, Guid id, bool remove = false,
        string? tag = First, string? body = null, string query = "", string type = "application/json")
    {
        using var request = new HttpRequestMessage(remove ? HttpMethod.Delete : HttpMethod.Patch, $"{Requests}/{id:D}{query}");
        if (tag != null) request.Headers.TryAddWithoutValidation("If-Match", tag);
        if (!remove || body != null) request.Content = new StringContent(body ?? Edit, Encoding.UTF8, type);
        return await client.SendAsync(request, Token);
    }

    private static async Task<JsonObject> Edited(HttpResponseMessage response, string tag)
    {
        response.StatusCode.ShouldBe(OK);
        response.Headers.ETag!.ToString().ShouldBe(tag);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        return (await response.Content.ReadFromJsonAsync<JsonObject>(Token))!;
    }

    [Fact]
    public async Task Edit_PhoneCorrectsTabletRequest_MatchesExampleAndOnlyRealChangesInvalidateBoard()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var phone = api.NewClient(false);
        using var tablet = api.NewClient(false);
        await SignIn(phone);
        await SignIn(tablet, "shared");
        var spec = JsonNode.Parse(await V2Contract.GenerateAsync())!;
        var patch = spec["paths"]![Requests + "/{id}"]!["patch"]!;
        var input = patch["requestBody"]!["content"]!["application/json"]!["examples"]!["ice"]!["value"]!;
        var media = patch["responses"]!["200"]!["content"]!["application/json"]!;
        var expected = media["examples"]!["ice"]!["value"]!;
        tablet.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var created = await tablet.PostAsJsonAsync(Requests, new { name = "Ice" }, Token);
        created.StatusCode.ShouldBe(Created);
        var id = (await created.Content.ReadFromJsonAsync<JsonObject>(Token))!["id"]!.GetValue<Guid>();
        expected["id"] = id;
        const string board = Requests + "?view=board";
        using var original = await tablet.GetAsync(board, Token);
        tablet.DefaultRequestHeaders.IfNoneMatch.Add(original.Headers.ETag!);
        clock.Now = clock.Now.AddMinutes(5);
        using var edit = await Change(phone, id, body: input.ToJsonString());
        var item = await Edited(edit, Second);
        JsonNode.DeepEquals(item, expected).ShouldBeTrue();
        ContractChecks.CheckExample(media["schema"], item, spec["components"]!["schemas"]!.ToJsonString());
        using var refreshed = await tablet.GetAsync(board, Token);
        refreshed.StatusCode.ShouldBe(OK);
        var snapshot = (await refreshed.Content.ReadFromJsonAsync<JsonObject>(Token))!;
        JsonNode.DeepEquals(snapshot["open"]!.AsArray().Single(), item).ShouldBeTrue();
        snapshot["revision"]!.GetValue<long>().ShouldBe(2);
        tablet.DefaultRequestHeaders.IfNoneMatch.Clear();
        tablet.DefaultRequestHeaders.IfNoneMatch.Add(refreshed.Headers.ETag!);

        using var retry = await Change(phone, id, body: input.ToJsonString());
        await retry.CheckProblem(PreconditionFailed, "preconditionFailed");
        using var unchanged = await Change(tablet, id, tag: Second, body: """{"name":" Ice ","quantity":2}""");
        JsonNode.DeepEquals(await Edited(unchanged, Second), item).ShouldBeTrue();
        using var cached = await tablet.GetAsync(board, Token);
        cached.StatusCode.ShouldBe(NotModified);
        var events = await Events(api);
        events.Select(e => e.Type).ShouldBe(["request.created", "request.edited"]);
        events.Last().ActorId.ShouldBe(api.Members[0].Id);
        events.Last().IsShared.ShouldBeFalse();
        api.Providers.Events.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("requester")]
    [InlineData("another member")]
    [InlineData("shared tablet")]
    public async Task Corrections_AnySignedInMemberCanEditAndRemove_OnlySelectedIdChanges(string caller)
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var phone = api.NewClient(false);
        using var other = api.NewClient(false);
        var shared = caller == "shared tablet";
        await SignIn(phone);
        await SignIn(other, shared ? "shared" : "personal", "renewed-2");
        var client = caller == "requester" ? phone : other;
        var reader = client == phone ? other : phone;
        var target = await CreateTowels(phone);
        var duplicate = await CreateTowels(phone);
        clock.Now = clock.Now.AddMinutes(10);
        using var rename = await Change(client, target, body: """{"name":"  Beach  towels "}""");
        var item = await Edited(rename, Second);
        item["name"]!.ToString().ShouldBe("Beach  towels");
        item["quantity"]!.GetValue<int>().ShouldBe(2);
        using var both = await Change(client, target, tag: Second, body: """{"name":"Towels","quantity":99}""");
        var updated = await Edited(both, "\"3\"");
        updated["requestedBy"]!["id"]!.GetValue<Guid>().ShouldBe(api.Members[0].Id);
        updated["quantity"]!.GetValue<int>().ShouldBe(99);

        using var stale = await Change(reader, target, remove: true, tag: Second);
        await stale.CheckProblem(PreconditionFailed, "preconditionFailed");
        var board = (await reader.GetFromJsonAsync<JsonObject>(Requests + "?view=board", Token))!;
        var items = board["open"]!.AsArray();
        items.Count.ShouldBe(2);
        JsonNode.DeepEquals(items.Single(i => i!["id"]!.GetValue<Guid>() == target), updated).ShouldBeTrue();
        var untouched = items.Single(i => i!["id"]!.GetValue<Guid>() == duplicate);
        untouched!["quantity"]!.GetValue<int>().ShouldBe(2);
        untouched["version"]!.GetValue<int>().ShouldBe(1);

        using var removed = await Change(client, target, remove: true, tag: "\"3\"");
        removed.StatusCode.ShouldBe(NoContent);
        (await removed.Content.ReadAsByteArrayAsync(Token)).ShouldBeEmpty();
        foreach (var remove in new[] { true, false })
        {
            using var retry = await Change(client, target, remove, "\"3\"");
            await retry.CheckProblem(NotFound, "notFound");
        }
        var latest = (await reader.GetFromJsonAsync<JsonObject>(Requests + "?view=board", Token))!;
        JsonNode.DeepEquals(latest["open"]!.AsArray().Single(), untouched).ShouldBeTrue();
        latest["completedToday"]!.AsArray().ShouldBeEmpty();
        latest["revision"]!.GetValue<long>().ShouldBe(5);
        var row = await Row(api, target);
        row.RemovedAt.ShouldBe(clock.Now);
        row.BeachListVersion.ShouldBe(4);
        row.IsRequestCompleted.ShouldBeFalse();
        var changes = (await Events(api)).Skip(2).ToArray();
        changes.Select(e => e.Type).ShouldBe(["request.edited", "request.edited", "request.removed"]);
        changes.Select(e => e.ItemVersion).ShouldBe([2, 3, 4]);
        foreach (var change in changes)
        {
            change.ItemId.ShouldBe(target);
            change.ActorId.ShouldBe(api.Members[client == phone ? 0 : 1].Id);
            change.IsShared.ShouldBe(shared);
            change.DispatchedAt.ShouldBeNull();
        }
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Edit_OnlySuppliedFieldsAreValidated_RejectsNullOverridesAndIncompatibleTypes()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var client = api.NewClient(false);
        await SignIn(client);
        var id = await CreateTowels(client);
        foreach (var (body, field) in new[]
        {
            ("""{"name":null,"quantity":3}""", "name"), ("""{"name":"   "}""", "name"),
            ($$"""{"name":"{{new string('a', 51)}}"}""", "name"),
            ("""{"quantity":null,"name":"Ice"}""", "quantity"), ("""{"quantity":0}""", "quantity"),
            ("""{"quantity":100}""", "quantity")
        })
        {
            using var response = await Change(client, id, body: body);
            var error = await response.CheckProblem(BadRequest, "validationFailed");
            error.GetProperty("errors").GetProperty(field)[0].GetString().ShouldBe("Invalid value.");
        }
        foreach (var body in new[] { "{}", """{"quantity":3,"id":null}""", """{"version":1}""", """{"completedAt":null}""" })
        {
            using var response = await Change(client, id, body: body);
            await response.CheckProblem(BadRequest, "invalidRequest");
        }
        foreach (var body in new[] { "{", "[]", """{"name":4}""", """{"quantity":"3"}""", """{"quantity":1.5}""" })
        {
            using var response = await Change(client, id, body: body);
            await response.CheckProblem(BadRequest, "invalidJson");
        }
        foreach (var field in new[] { "requestedBy", "RequesterId", "completedByMemberId" })
        {
            using var response = await Change(client, id, body: $$"""{"quantity":3,"{{field}}":null}""");
            await response.CheckProblem(Forbidden, "forbidden");
        }
        using var text = await Change(client, id, type: "text/plain");
        await text.CheckProblem(UnsupportedMediaType, "unsupportedMediaType");
        using var bodyOnDelete = await Change(client, id, remove: true, body: "{}");
        await bodyOnDelete.CheckProblem(BadRequest, "invalidRequest");
        (await Row(api, id)).BeachListVersion.ShouldBe(1);
        (await Events(api)).Length.ShouldBe(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Corrections_RequireOneStrongItemTag_NoQueryBulkOrNameLookup(bool remove)
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var client = api.NewClient(false);
        await SignIn(client);
        var id = await CreateTowels(client);
        foreach (var tag in new[] { null, "", "1", "*", "W/\"1\"", "\"board\"", "\"0\"", "\"01\"", "\"+1\"",
            "\"-1\"", "\"1.0\"", "\"2147483648\"", "\"1\", \"2\"" })
        {
            using var response = await Change(client, id, remove, tag);
            await response.CheckProblem(BadRequest, "invalidRequest");
        }
        client.DefaultRequestHeaders.TryAddWithoutValidation("If-Match", new[] { First, First });
        using var duplicate = await Change(client, id, remove, tag: null);
        await duplicate.CheckProblem(BadRequest, "invalidRequest");
        client.DefaultRequestHeaders.Remove("If-Match");
        using var query = await Change(client, id, remove, query: "?name=Towels");
        await query.CheckProblem(BadRequest, "invalidRequest");
        using var overrideCaller = await Change(client, id, remove, query: "?requestedBy=other");
        await overrideCaller.CheckProblem(Forbidden, "forbidden");
        using var missing = await Change(client, Guid.NewGuid(), remove);
        await missing.CheckProblem(NotFound, "notFound");
        foreach (var (path, status) in new[] { (Requests, MethodNotAllowed), (Requests + "/Towels", NotFound) })
        {
            using var request = new HttpRequestMessage(remove ? HttpMethod.Delete : HttpMethod.Patch, path);
            using var result = await client.SendAsync(request, Token);
            result.StatusCode.ShouldBe(status);
        }
        (await Events(api)).Length.ShouldBe(1);
        (await Row(api, id)).BeachListVersion.ShouldBe(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Corrections_AuthenticateBeforeLookup_CompletedIsLockedEvenWithStaleTag(bool remove)
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var phone = api.NewClient(false);
        using var tablet = api.NewClient(false);
        using var unknown = api.NewClient(false);
        unknown.DefaultRequestHeaders.Authorization = new("Bearer", "local-99");
        await SignIn(phone);
        await SignIn(tablet, "shared");
        var open = await CreateTowels(phone);
        var done = await CreateTowels(phone);
        using var completed = await Put(tablet, done);
        completed.StatusCode.ShouldBe(OK);
        using var logout = await tablet.DeleteAsync("/api/v2/sessions/current", Token);
        logout.StatusCode.ShouldBe(NoContent);
        foreach (var id in new[] { open, done, Guid.NewGuid() })
        {
            foreach (var client in new[] { api.Client, tablet })
            {
                using var revoked = await Change(client, id, remove);
                await revoked.CheckProblem(Unauthorized, "authenticationRequired");
            }
            using var denied = await Change(unknown, id, remove);
            await denied.CheckProblem(Forbidden, "forbidden");
        }
        foreach (var tag in new[] { First, Second })
        {
            using var locked = await Change(phone, done, remove, tag);
            await locked.CheckProblem(Conflict, "conflict");
        }
        (await Row(api, open)).BeachListVersion.ShouldBe(1);
        (await Row(api, done)).CompletedByMemberId.ShouldBe(api.Members[1].Id);
        (await Events(api)).Length.ShouldBe(3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Corrections_RacingWithCompletion_OnlyOneActionCommits(bool remove)
    {
        var transactions = new BeachListTransactions();
        await using var api = await database.OpenAsync(clock: clock, interceptor: transactions);
        using var phone = api.NewClient(false);
        using var tablet = api.NewClient(false);
        await SignIn(phone);
        await SignIn(tablet, "shared");
        var id = await CreateTowels(phone);
        var before = transactions.Attempts;
        // SQLite uses one connection. SQL Server holds both transactions at the barrier.
        transactions.Race = await api.WithDatabase(db => Task.FromResult(db.Database.IsSqlServer()));
        var pair = transactions.Race
            ? await Task.WhenAll(Change(phone, id, remove), Put(tablet, id))
            : new[] { await Change(phone, id, remove), await Put(tablet, id) };
        using var correction = pair[0];
        using var completion = pair[1];
        var completed = completion.StatusCode == OK;
        if (completed)
            await correction.CheckProblem(Conflict, "conflict");
        else
        {
            correction.StatusCode.ShouldBe(remove ? NoContent : OK);
            if (remove) await completion.CheckProblem(NotFound, "notFound");
            else await completion.CheckProblem(PreconditionFailed, "preconditionFailed");
        }
        transactions.Attempts.ShouldBe(before + 1);
        var row = await Row(api, id);
        row.IsRequestCompleted.ShouldBe(completed);
        row.RemovedAt.HasValue.ShouldBe(remove && !completed);
        row.Count.ShouldBe(remove || completed ? 2 : 3);
        row.BeachListVersion.ShouldBe(2);
        var events = await Events(api);
        events.Select(e => e.Revision).ShouldBe([1L, 2L]);
        var winner = events.Last();
        winner.Type.ShouldBe(completed ? "request.completed" : remove ? "request.removed" : "request.edited");
        winner.ActorId.ShouldBe(api.Members[completed ? 1 : 0].Id);
        winner.DispatchedAt.ShouldBeNull();
        api.Providers.Events.ShouldBeEmpty();
    }
}
