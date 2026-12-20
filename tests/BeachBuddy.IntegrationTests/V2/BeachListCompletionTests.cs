using System.Data.Common;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Nodes;
using BeachBuddy.Entities;
using BeachBuddy.Local.OpenApi;
using BeachBuddy.UnitTests.Fixtures;
using BeachBuddy.V2.BeachList;
using BeachBuddy.V2.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using static System.Net.HttpStatusCode;
using static BeachBuddy.IntegrationTests.V2.BeachListClient;

namespace BeachBuddy.IntegrationTests.V2;

[Collection<ApiCollection>]
public class BeachListCompletionTests(TestDatabase database)
{
    private const string Requests = "/api/v2/requests";
    private const string Version = "X-Beach-Item-Version";
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly ManualClock clock = new() { Now = new(2026, 7, 16, 14, 0, 0, TimeSpan.Zero) };

    private static async Task<Guid> CreateTowels(HttpClient client)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Requests)
        {
            Content = JsonContent.Create(new { name = "Towels", quantity = 2 })
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var response = await client.SendAsync(request, Token);
        response.StatusCode.ShouldBe(Created);
        return (await response.Content.ReadFromJsonAsync<JsonObject>(Token))!["id"]!.GetValue<Guid>();
    }

    private static async Task<HttpResponseMessage> Put(HttpClient client, Guid id, string? version = "1",
        string? body = null, string query = "")
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{Requests}/{id:D}/completion{query}");
        if (version != null) request.Headers.TryAddWithoutValidation(Version, version);
        if (body != null) request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        return await client.SendAsync(request, Token);
    }

    private static async Task<JsonObject> Complete(HttpClient client, Guid id, string version = "1")
    {
        using var response = await Put(client, id, version);
        response.StatusCode.ShouldBe(OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        return (await response.Content.ReadFromJsonAsync<JsonObject>(Token))!;
    }

    private static Task<BeachListEvent[]> Events(ApiHost api) => api.WithDatabase(db =>
        db.BeachListEvents.OrderBy(e => e.Revision).ToArrayAsync(Token));

    private static Task<RequestedItem> Row(ApiHost api, Guid id) =>
        api.WithDatabase(db => db.RequestedItems.SingleAsync(i => i.Id == id, Token));

    [Fact]
    public async Task Complete_TabletThenBothRetry_PreservesFirstResultAndMatchesMobileExample()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var phone = api.NewClient(false);
        using var tablet = api.NewClient(false);
        await SignIn(phone);
        await SignIn(tablet, "shared");
        var id = await CreateTowels(phone);
        clock.Now = clock.Now.AddMinutes(18);
        var done = await Complete(tablet, id);
        var spec = JsonNode.Parse(await V2Contract.GenerateAsync())!;
        var media = spec["paths"]![Requests + "/{id}/completion"]!["put"]!["responses"]!["200"]!["content"]!["application/json"]!;
        var expected = media["examples"]!["towels"]!["value"]!;
        expected["id"] = id;
        JsonNode.DeepEquals(done, expected).ShouldBeTrue();
        ContractChecks.CheckExample(media["schema"], done, spec["components"]!["schemas"]!.ToJsonString());

        clock.Now = clock.Now.AddMinutes(3);
        JsonNode.DeepEquals(await Complete(tablet, id), done).ShouldBeTrue();
        JsonNode.DeepEquals(await Complete(phone, id), done).ShouldBeTrue();
        var board = (await phone.GetFromJsonAsync<JsonObject>(Requests + "?view=board", Token))!;
        board["revision"]!.GetValue<long>().ShouldBe(2);
        board["open"]!.AsArray().ShouldBeEmpty();
        JsonNode.DeepEquals(board["completedToday"]!.AsArray().Single(), done).ShouldBeTrue();

        clock.Now = board["dayEnd"]!.GetValue<DateTimeOffset>();
        JsonNode.DeepEquals(await Complete(phone, id, "2"), done).ShouldBeTrue();
        var tomorrow = (await tablet.GetFromJsonAsync<JsonObject>(Requests + "?view=board", Token))!;
        tomorrow["completedToday"]!.AsArray().ShouldBeEmpty();
        tomorrow["open"]!.AsArray().ShouldBeEmpty();
        tomorrow["revision"]!.GetValue<long>().ShouldBe(2);

        var next = await CreateTowels(tablet);
        next.ShouldNotBe(id);
        clock.Now = clock.Now.AddMinutes(1);
        var second = await Complete(phone, next);
        second["requestedBy"]!["id"]!.GetValue<Guid>().ShouldBe(api.Members[1].Id);
        second["completedBy"]!["id"]!.GetValue<Guid>().ShouldBe(api.Members[0].Id);
        second["completedAt"]!.GetValue<DateTimeOffset>().ShouldBe(clock.Now);
        (await Row(api, id)).CompletedDateTime.ShouldBe(done["completedAt"]!.GetValue<DateTimeOffset>());
        var events = await Events(api);
        events.Select(e => e.Type).ShouldBe(["request.created", "request.completed", "request.created", "request.completed"]);
        events.Select(e => e.ItemId).ShouldBe([id, id, next, next]);
        events.Select(e => e.IsShared).ShouldBe([false, true, true, false]);
        api.Providers.Events.ShouldBeEmpty();
    }

    // Start both SQL Server transactions before either acquires the store's revision lock.
    // Count actual commit attempts after sign-in and creation, including a simulated failure after SaveChanges.
    private sealed class CompletionTransactions : DbTransactionInterceptor
    {
        private readonly TaskCompletionSource both = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int started;
        private int attempts;
        internal int Attempts => attempts;
        internal bool Race { get; set; }
        internal bool AbortNext { get; set; }

        public override async ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection,
            TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
        {
            if (Race)
            {
                if (Interlocked.Increment(ref started) == 2) both.SetResult();
                await both.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            }
            return result;
        }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref attempts);
            if (AbortNext)
            {
                AbortNext = false;
                throw new InvalidOperationException("Simulated completion commit failure");
            }
            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task Complete_PhoneAndTabletRace_OneCommitOneVersionAndOnePendingEvent()
    {
        var transactions = new CompletionTransactions();
        await using var api = await database.OpenAsync(clock: clock, interceptor: transactions);
        using var phone = api.NewClient(false);
        using var tablet = api.NewClient(false);
        await SignIn(phone);
        await SignIn(tablet, "shared");
        var id = await CreateTowels(phone);
        clock.Now = clock.Now.AddMinutes(1);
        var before = transactions.Attempts;
        // SQLite's isolated host has one shared connection and exercises sequential retries.
        transactions.Race = await api.WithDatabase(db => Task.FromResult(db.Database.IsSqlServer()));
        var pair = transactions.Race
            ? await Task.WhenAll(Complete(phone, id), Complete(tablet, id))
            : new[] { await Complete(phone, id), await Complete(tablet, id) };
        JsonNode.DeepEquals(pair[0], pair[1]).ShouldBeTrue();
        var winner = pair[0]["completedBy"]!["id"]!.GetValue<Guid>();
        winner.ShouldBeOneOf(api.Members[0].Id, api.Members[1].Id);
        var firstTime = clock.Now;
        clock.Now = clock.Now.AddHours(1);
        JsonNode.DeepEquals(await Complete(phone, id), pair[0]).ShouldBeTrue();
        transactions.Attempts.ShouldBe(before + 1);
        var row = await Row(api, id);
        row.IsRequestCompleted.ShouldBeTrue();
        row.BeachListVersion.ShouldBe(2);
        row.RequestedByUserId.ShouldBe(api.Members[0].Id);
        row.CompletedByMemberId.ShouldBe(winner);
        row.CompletedDateTime.ShouldBe(firstTime);
        var events = await Events(api);
        events.Select(e => e.Revision).ShouldBe([1L, 2L]);
        var change = events.Last();
        change.Type.ShouldBe("request.completed");
        change.ActorId.ShouldBe(winner);
        change.IsShared.ShouldBe(winner == api.Members[1].Id);
        change.ItemId.ShouldBe(id);
        change.ItemVersion.ShouldBe(2);
        change.OccurredAt.ShouldBe(firstTime);
        change.DispatchedAt.ShouldBeNull();
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Complete_CommitFailsAfterSave_RollsBackAndRetryRecordsOnlyTheSuccessfulTime()
    {
        var transactions = new CompletionTransactions();
        await using var api = await database.OpenAsync(clock: clock, interceptor: transactions);
        using var phone = api.NewClient(false);
        await SignIn(phone);
        var id = await CreateTowels(phone);
        transactions.AbortNext = true;
        using var failed = await Put(phone, id);
        var error = await failed.CheckProblem(InternalServerError, "internalError");
        error.GetRawText().ShouldNotContain("Simulated");
        transactions.AbortNext.ShouldBeFalse();
        var open = await Row(api, id);
        open.IsRequestCompleted.ShouldBeFalse();
        open.CompletedDateTime.ShouldBeNull();
        open.CompletedByMemberId.ShouldBeNull();
        open.BeachListVersion.ShouldBe(1);
        (await Events(api)).Single().Type.ShouldBe("request.created");

        clock.Now = clock.Now.AddMinutes(2);
        var done = await Complete(phone, id);
        done["completedAt"]!.GetValue<DateTimeOffset>().ShouldBe(clock.Now);
        (await Events(api)).Select(e => e.Revision).ShouldBe([1L, 2L]);
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Complete_StaleOpenRequestRequiresConfirmation_RemovedAndUnknownStayMissing()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var phone = api.NewClient(false);
        await SignIn(phone);
        var id = await CreateTowels(phone);
        var removed = await CreateTowels(phone);
        var other = new MemberSession { MemberId = api.Members[1].Id, IsShared = true };
        await api.WithList(s => s.EditAsync(other, id, 1, null, 6, Token));
        await api.WithList(s => s.RemoveAsync(other, removed, 1, Token));
        var undated = new RequestedItem { Name = "Ice", Count = 1, CreatedDateTime = clock.Now, IsRequestCompleted = true };
        await api.SeedAsync(undated);
        using var stale = await Put(phone, id);
        await stale.CheckProblem(PreconditionFailed, "preconditionFailed");
        foreach (var missing in new[] { removed, Guid.NewGuid() })
        {
            using var response = await Put(phone, missing);
            await response.CheckProblem(NotFound, "notFound");
        }
        using var incomplete = await Put(phone, undated.Id);
        await incomplete.CheckProblem(Conflict, "conflict");
        (await Row(api, undated.Id)).CompletedDateTime.ShouldBeNull();
        (await Row(api, removed)).RemovedAt.ShouldNotBeNull();
        (await Row(api, id)).IsRequestCompleted.ShouldBeFalse();
        (await Events(api)).Length.ShouldBe(4);
        var done = await Complete(phone, id, "2");
        done["quantity"]!.GetValue<int>().ShouldBe(6);
        done["version"]!.GetValue<int>().ShouldBe(3);
        (await Events(api)).Last().Revision.ShouldBe(5);
    }

    [Fact]
    public async Task Complete_InvalidVersionBodyOrQuery_CannotCompleteOrReopen()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var client = api.NewClient(false);
        await SignIn(client);
        var id = await CreateTowels(client);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            foreach (var version in new[] { null, "", "0", "-1", "+1", "1.0", "2147483648", "1,1", "*", "\"1\"", "W/\"board\"" })
            {
                using var response = await Put(client, id, version);
                await response.CheckProblem(BadRequest, "invalidRequest");
            }
            using var repeated = new HttpRequestMessage(HttpMethod.Put, $"{Requests}/{id}/completion");
            repeated.Headers.Add(Version, new[] { "1", "1" });
            using var duplicate = await client.SendAsync(repeated, Token);
            await duplicate.CheckProblem(BadRequest, "invalidRequest");
            foreach (var body in new[] { "{}", """{"isRequestCompleted":false}""", """{"completedAt":null}""" })
            {
                using var response = await Put(client, id, body: body);
                await response.CheckProblem(BadRequest, "invalidRequest");
            }
            using var query = await Put(client, id, query: "?isRequestCompleted=false");
            await query.CheckProblem(BadRequest, "invalidRequest");
            using var identity = await Put(client, id, query: "?completedBy=other");
            await identity.CheckProblem(Forbidden, "forbidden");
            (await Row(api, id)).IsRequestCompleted.ShouldBe(attempt == 1);
            (await Events(api)).Length.ShouldBe(attempt + 1);
            if (attempt == 0) await Complete(client, id);
        }

        using var reopen = await client.DeleteAsync($"{Requests}/{id}/completion", Token);
        await reopen.CheckProblem(MethodNotAllowed, "methodNotAllowed");
        var row = await Row(api, id);
        row.IsRequestCompleted.ShouldBeTrue();
        row.CompletedDateTime.ShouldBe(clock.Now);
        row.BeachListVersion.ShouldBe(2);
        (await Events(api)).Length.ShouldBe(2);
    }

    [Fact]
    public async Task Complete_AccessCheckedBeforeValidationLookupOrReplay()
    {
        await using var api = await database.OpenAsync(withV2Probe: true, clock: clock);
        using var phone = api.NewClient(false);
        using var tablet = api.NewClient(false);
        await SignIn(phone);
        await SignIn(tablet, "shared");
        var open = await CreateTowels(phone);
        var done = await CreateTowels(phone);
        await Complete(tablet, done);
        using var logout = await tablet.DeleteAsync("/api/v2/sessions/current", Token);
        logout.StatusCode.ShouldBe(NoContent);
        using var noProof = api.NewClient(false);
        noProof.DefaultRequestHeaders.Authorization = new("Bearer", "local-1");
        using var unknown = api.NewClient(false);
        unknown.DefaultRequestHeaders.Authorization = new("Bearer", "local-99");
        using var probe = api.NewClient(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Probe")], "Test")));
        foreach (var client in new[] { api.Client, tablet, noProof, unknown, probe })
        foreach (var id in new[] { open, done, Guid.NewGuid() })
        {
            using var response = await Put(client, id, id == open || id == done ? "1" : null);
            if (client == unknown || client == probe) await response.CheckProblem(Forbidden, "forbidden");
            else await response.CheckProblem(Unauthorized, "authenticationRequired");
        }
        (await Row(api, open)).IsRequestCompleted.ShouldBeFalse();
        (await Row(api, done)).CompletedByMemberId.ShouldBe(api.Members[1].Id);
        (await Events(api)).Length.ShouldBe(3);
        api.Providers.Events.ShouldBeEmpty();
    }
}
