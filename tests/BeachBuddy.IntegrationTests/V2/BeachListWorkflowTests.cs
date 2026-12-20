using System.Text.Json.Nodes;
using BeachBuddy.UnitTests.Fixtures;
using Microsoft.EntityFrameworkCore;
using static System.Net.HttpStatusCode;
using static BeachBuddy.IntegrationTests.V2.BeachListClient;

namespace BeachBuddy.IntegrationTests.V2;

[Collection<ApiCollection>]
public class BeachListWorkflowTests(TestDatabase database)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly ManualClock clock = new() { Now = new(2026, 7, 16, 14, 0, 0, TimeSpan.Zero) };

    // Each device keeps its own session proof. Only the third member's token expires during the test.
    private static async Task Connect(HttpClient phone, HttpClient tablet, HttpClient otherPhone)
    {
        await SignIn(phone);
        await SignIn(tablet, "shared");
        await SignIn(otherPhone, bearer: "local-3");
    }

    private static async Task CheckChanges(ApiHost api,
        params (string Type, Guid Item, int Version, Guid Actor, bool Shared)[] expected)
    {
        var events = await Events(api);
        events.Select(e => e.Revision).ShouldBe(Enumerable.Range(1, expected.Length).Select(i => (long)i));
        events.Select(e => (e.Type, e.ItemId, e.ItemVersion, e.ActorId, e.IsShared)).ShouldBe(expected);
        events.ShouldAllBe(e => e.DispatchedAt == null);
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task PhoneRequestsTowels_LostResponsesAndMissedUpdates_BothPhonesRecoverTheTabletCompletion()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var phone = api.NewClient(false);
        using var tablet = api.NewClient(false);
        using var otherPhone = api.NewClient(false);
        await Connect(phone, tablet, otherPhone);
        var (_, offlineTag) = await Read(otherPhone);

        // Retain the first response only as evidence. The retry uses just the original key and payload.
        using var original = await Post(phone);
        clock.Now = clock.Now.AddMinutes(1);
        using var retry = await Post(phone);
        var towels = await CreatedItem(retry);
        JsonNode.DeepEquals(await CreatedItem(original), towels).ShouldBeTrue();
        towels["name"]!.ToString().ShouldBe("Towels");
        towels["quantity"]!.GetValue<int>().ShouldBe(2);
        towels["requestedBy"]!["id"]!.GetValue<Guid>().ShouldBe(api.Members[0].Id);
        var (saved, phoneTag) = await Read(phone);
        var (board, _) = await Read(tablet);
        JsonNode.DeepEquals(board, saved).ShouldBeTrue();
        board["revision"]!.GetValue<long>().ShouldBe(1);
        var observed = board["open"]!.AsArray().Single()!;
        JsonNode.DeepEquals(observed, towels).ShouldBeTrue();
        var id = observed["id"]!.GetValue<Guid>();
        var version = observed["version"]!.ToString();

        clock.Now = clock.Now.AddMinutes(17);
        var completedAt = clock.Now;
        var first = await Complete(tablet, id, version);
        clock.Now = clock.Now.AddMinutes(1);
        var done = await Complete(tablet, id, version);
        JsonNode.DeepEquals(done, first).ShouldBeTrue();
        done["completedAt"]!.GetValue<DateTimeOffset>().ShouldBe(completedAt);
        done["completedBy"]!["id"]!.GetValue<Guid>().ShouldBe(api.Members[1].Id);
        JsonNode.DeepEquals(done["requestedBy"], towels["requestedBy"]).ShouldBeTrue();

        var (updated, _) = await Read(phone, phoneTag);
        JsonNode.DeepEquals((await Read(otherPhone, offlineTag)).Body, updated).ShouldBeTrue();
        updated["revision"]!.GetValue<long>().ShouldBe(2);
        updated["open"]!.AsArray().ShouldBeEmpty();
        JsonNode.DeepEquals(updated["completedToday"]!.AsArray().Single(), done).ShouldBeTrue();
        (await api.WithDatabase(db => db.RequestedItems.CountAsync(Token))).ShouldBe(1);
        (await api.WithDatabase(db => db.BeachListReceipts.CountAsync(Token))).ShouldBe(1);
        await CheckChanges(api, ("request.created", id, 1, api.Members[0].Id, false),
            ("request.completed", id, 2, api.Members[1].Id, true));
    }

    [Fact]
    public async Task TabletRequestsIce_AnotherMemberEdits_PhoneMustRefreshBeforePermanentCheckOff()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var phone = api.NewClient(false);
        using var tablet = api.NewClient(false);
        using var otherPhone = api.NewClient(false);
        await Connect(phone, tablet, otherPhone);
        using var created = await Post(tablet, """{"name":"Ice"}""");
        var ice = await CreatedItem(created);
        var (before, tag) = await Read(phone);
        var open = before["open"]!.AsArray().Single()!;
        JsonNode.DeepEquals(open, ice).ShouldBeTrue();
        var id = open["id"]!.GetValue<Guid>();
        var (onOtherPhone, _) = await Read(otherPhone);
        JsonNode.DeepEquals(onOtherPhone, before).ShouldBeTrue();

        using var change = await Change(otherPhone, id, body: """{"quantity":2}""");
        var edited = await Edited(change, "\"2\"");
        using var stale = await Put(phone, id, open["version"]!.ToString());
        await stale.CheckProblem(PreconditionFailed, "preconditionFailed");
        var (refreshed, _) = await Read(phone, tag);
        var reviewed = refreshed["open"]!.AsArray().Single()!;
        JsonNode.DeepEquals(reviewed, edited).ShouldBeTrue();
        reviewed["quantity"]!.GetValue<int>().ShouldBe(2);
        refreshed["revision"]!.GetValue<long>().ShouldBe(2);

        clock.Now = clock.Now.AddMinutes(5);
        var done = await Complete(phone, id, reviewed["version"]!.ToString());
        done["requestedBy"]!["id"]!.GetValue<Guid>().ShouldBe(api.Members[1].Id);
        done["completedBy"]!["id"]!.GetValue<Guid>().ShouldBe(api.Members[0].Id);
        done["completedAt"]!.GetValue<DateTimeOffset>().ShouldBe(clock.Now);
        done["quantity"]!.GetValue<int>().ShouldBe(2);
        done["version"]!.GetValue<int>().ShouldBe(3);
        clock.Now = clock.Now.AddMinutes(2);
        using var edit = await Change(tablet, id, tag: "\"3\"");
        using var remove = await Change(otherPhone, id, remove: true, tag: "\"3\"");
        await edit.CheckProblem(Conflict, "conflict");
        await remove.CheckProblem(Conflict, "conflict");
        JsonNode.DeepEquals(await Complete(tablet, id), done).ShouldBeTrue();
        var (final, _) = await Read(tablet);
        JsonNode.DeepEquals((await Read(otherPhone)).Body, final).ShouldBeTrue();
        final["open"]!.AsArray().ShouldBeEmpty();
        JsonNode.DeepEquals(final["completedToday"]!.AsArray().Single(), done).ShouldBeTrue();
        await CheckChanges(api, ("request.created", id, 1, api.Members[1].Id, true),
            ("request.edited", id, 2, api.Members[2].Id, false),
            ("request.completed", id, 3, api.Members[0].Id, false));
    }

    [Fact]
    public async Task TwoPhonesRequestTowels_TabletRemovesOne_StaleCheckOffCannotRestoreIt()
    {
        await using var api = await database.OpenAsync(clock: clock);
        using var phone = api.NewClient(false);
        using var tablet = api.NewClient(false);
        using var otherPhone = api.NewClient(false);
        await Connect(phone, tablet, otherPhone);
        var first = await CreateTowels(phone);
        var second = await CreateTowels(otherPhone);
        var (cached, tag) = await Read(phone);
        var (board, _) = await Read(tablet);
        JsonNode.DeepEquals(board, cached).ShouldBeTrue();
        var open = board["open"]!.AsArray();
        open.Count.ShouldBe(2);
        var selected = open.Single(i => i!["requestedBy"]!["id"]!.GetValue<Guid>() == api.Members[0].Id)!;
        var untouched = open.Single(i => i!["id"]!.GetValue<Guid>() == second);
        selected["id"]!.GetValue<Guid>().ShouldBe(first);

        using var removed = await Change(tablet, first, remove: true);
        removed.StatusCode.ShouldBe(NoContent);
        using var retry = await Change(tablet, first, remove: true);
        await retry.CheckProblem(NotFound, "notFound");
        using var stale = await Put(phone, first);
        await stale.CheckProblem(NotFound, "notFound");
        var (updated, _) = await Read(phone, tag);
        JsonNode.DeepEquals((await Read(otherPhone)).Body, updated).ShouldBeTrue();
        updated["revision"]!.GetValue<long>().ShouldBe(3);
        JsonNode.DeepEquals(updated["open"]!.AsArray().Single(), untouched).ShouldBeTrue();
        updated["completedToday"]!.AsArray().ShouldBeEmpty();
        var retained = await Row(api, first);
        retained.RemovedAt.ShouldBe(clock.Now);
        retained.IsRequestCompleted.ShouldBeFalse();
        await CheckChanges(api, ("request.created", first, 1, api.Members[0].Id, false),
            ("request.created", second, 1, api.Members[2].Id, false),
            ("request.removed", first, 2, api.Members[1].Id, true));
    }

    [Fact]
    public async Task FailedCreate_RetryThenCompetingCheckOffs_RequesterSeesOnlyTheWinner()
    {
        var transactions = new BeachListTransactions();
        await using var api = await database.OpenAsync(clock: clock, interceptor: transactions);
        using var phone = api.NewClient(false);
        using var tablet = api.NewClient(false);
        using var otherPhone = api.NewClient(false);
        await Connect(phone, tablet, otherPhone);
        transactions.AbortNext = true;
        using var failure = await Post(phone);
        await failure.CheckProblem(InternalServerError, "internalError");
        transactions.AbortNext.ShouldBeFalse();
        var (empty, initialTag) = await Read(tablet);
        empty["open"]!.AsArray().ShouldBeEmpty();
        empty["revision"]!.GetValue<long>().ShouldBe(0);
        (await api.WithDatabase(db => db.RequestedItems.CountAsync(Token))).ShouldBe(0);
        (await api.WithDatabase(db => db.BeachListReceipts.CountAsync(Token))).ShouldBe(0);
        await CheckChanges(api);

        clock.Now = clock.Now.AddMinutes(1);
        using var retry = await Post(phone);
        var item = await CreatedItem(retry);
        var id = item["id"]!.GetValue<Guid>();
        var (board, _) = await Read(tablet, initialTag);
        JsonNode.DeepEquals((await Read(otherPhone)).Body, board).ShouldBeTrue();
        JsonNode.DeepEquals(board["open"]!.AsArray().Single(), item).ShouldBeTrue();
        var version = item["version"]!.ToString();

        // Only SQL Server supports two independent write transactions on this fixture.
        var before = transactions.Attempts;
        transactions.Race = await api.WithDatabase(db => Task.FromResult(db.Database.IsSqlServer()));
        var results = transactions.Race
            ? await Task.WhenAll(Complete(tablet, id, version), Complete(otherPhone, id, version))
            : new[] { await Complete(tablet, id, version), await Complete(otherPhone, id, version) };
        transactions.Attempts.ShouldBe(before + 1);
        JsonNode.DeepEquals(results[0], results[1]).ShouldBeTrue();
        var winner = results[0]["completedBy"]!["id"]!.GetValue<Guid>();
        winner.ShouldBeOneOf(api.Members[1].Id, api.Members[2].Id);
        var (latest, _) = await Read(phone);
        latest["revision"]!.GetValue<long>().ShouldBe(2);
        latest["open"]!.AsArray().ShouldBeEmpty();
        JsonNode.DeepEquals(latest["completedToday"]!.AsArray().Single(), results[0]).ShouldBeTrue();
        await CheckChanges(api, ("request.created", id, 1, api.Members[0].Id, false),
            ("request.completed", id, 2, winner, winner == api.Members[1].Id));
    }

    [Fact]
    public async Task OfflinePhone_ExpiredAtEasternMidnight_RenewalRecoversOnlyCurrentItems()
    {
        clock.Now = new(2026, 7, 17, 2, 30, 0, TimeSpan.Zero); // July 16 at 10:30 PM in New York
        await using var api = await database.OpenAsync(clock: clock);
        using var phone = api.NewClient(false);
        using var tablet = api.NewClient(false);
        using var otherPhone = api.NewClient(false);
        await Connect(phone, tablet, otherPhone);
        var towels = await CreateTowels(phone);
        var done = await Complete(tablet, towels);
        using var create = await Post(tablet, """{"name":"Ice"}""");
        var ice = await CreatedItem(create);
        var id = ice["id"]!.GetValue<Guid>();
        var (yesterday, tag) = await Read(otherPhone);
        JsonNode.DeepEquals(yesterday["completedToday"]!.AsArray().Single(), done).ShouldBeTrue();
        JsonNode.DeepEquals(yesterday["open"]!.AsArray().Single(), ice).ShouldBeTrue();

        clock.Now = new(2026, 7, 17, 4, 0, 0, TimeSpan.Zero);
        using var expired = await Put(otherPhone, id);
        await expired.CheckProblem(Unauthorized, "authenticationRequired");
        (await Row(api, id)).IsRequestCompleted.ShouldBeFalse();
        // Renew only the bearer. Send the offline phone's saved tag and original proof.
        otherPhone.DefaultRequestHeaders.Authorization = new("Bearer", "renewed-3");
        var (today, _) = await Read(otherPhone, tag);
        today["dayStart"]!.GetValue<DateTimeOffset>().ShouldBe(clock.Now);
        today["revision"]!.GetValue<long>().ShouldBe(yesterday["revision"]!.GetValue<long>());
        today["completedToday"]!.AsArray().ShouldBeEmpty();
        JsonNode.DeepEquals(today["open"]!.AsArray().Single(), ice).ShouldBeTrue();
        JsonNode.DeepEquals((await Read(phone)).Body, today).ShouldBeTrue();
        JsonNode.DeepEquals((await Read(tablet)).Body, today).ShouldBeTrue();
        (await Row(api, towels)).CompletedDateTime.ShouldBe(done["completedAt"]!.GetValue<DateTimeOffset>());
        await CheckChanges(api, ("request.created", towels, 1, api.Members[0].Id, false),
            ("request.completed", towels, 2, api.Members[1].Id, true),
            ("request.created", id, 1, api.Members[1].Id, true));
    }
}
