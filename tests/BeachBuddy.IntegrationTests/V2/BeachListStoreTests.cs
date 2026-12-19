using System.Data.Common;
using BeachBuddy.DbContexts;
using BeachBuddy.Entities;
using BeachBuddy.Local;
using BeachBuddy.Repositories;
using BeachBuddy.UnitTests.Fixtures;
using BeachBuddy.V2.BeachList;
using BeachBuddy.V2.Members;
using BeachBuddy.V2.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using static BeachBuddy.V2.BeachList.ChangeStatus;

namespace BeachBuddy.IntegrationTests.V2;

[Collection<ApiCollection>]
public class BeachListStoreTests(TestDatabase database)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly ManualClock clock = new();
    private readonly Guid key = Guid.Parse("50000000-0000-0000-0000-000000000001");
    private readonly MemberSession phone = new() { MemberId = TestRoster.Create()[0].Id };
    private readonly MemberSession tablet = new() { MemberId = TestRoster.Create()[1].Id, IsShared = true };

    private static Task<BeachListEvent[]> Events(ApiHost api) => api.WithDatabase(db =>
        db.BeachListEvents.OrderBy(e => e.Revision).ToArrayAsync(Token));

    [Fact]
    public async Task Create_LostResponseAfterEditAndRemoval_ReplaysOriginalForOneDayOnly()
    {
        await using var api = await database.OpenAsync(clock: clock);
        var start = clock.Now;
        var created = await api.WithList(s => s.CreateAsync(phone, key, "  Beach  mat ", 2, Token));
        var item = created.Item.ShouldNotBeNull();
        item.Name.ShouldBe("Beach  mat");
        item.Quantity.ShouldBe(2);
        item.Id.ShouldNotBe(Guid.Empty);
        item.Version.ShouldBe(1);
        item.RequestedBy.ShouldBe(new RosterMember(phone.MemberId, api.Members[0].FirstName,
            $"/api/v2/members/{phone.MemberId}/photo"));
        item.CreatedAt.ShouldBe(start);
        item.CompletedBy.ShouldBeNull();
        item.CompletedAt.ShouldBeNull();

        clock.Now = start.AddMinutes(1);
        var edit = await api.WithList(s => s.EditAsync(tablet, item.Id, 1, null, 3, Token));
        edit.Item.ShouldBe(item with { Quantity = 3, Version = 2 });
        (await api.WithList(s => s.RemoveAsync(tablet, item.Id, 1, Token))).Status.ShouldBe(Stale);
        (await api.WithList(s => s.RemoveAsync(tablet, item.Id, 2, Token))).Status.ShouldBe(Success);
        (await api.WithList(s => s.FindAsync(item.Id, Token))).ShouldBeNull();
        (await api.WithList(s => s.CompleteAsync(phone, item.Id, 2, Token))).Status.ShouldBe(NotFound);
        (await api.WithList(s => s.RemoveAsync(phone, item.Id, 2, Token))).Status.ShouldBe(NotFound);
        await api.WithDatabase(async db =>
        {
            var removed = await db.RequestedItems.SingleAsync(Token);
            removed.RemovedAt.ShouldBe(clock.Now);
            removed.RequestedByUserId.ShouldBe(phone.MemberId);
            removed.BeachListVersion.ShouldBe(3);
            (await db.Users.SingleAsync(u => u.Id == phone.MemberId, Token)).FirstName = "Renamed";
            return await db.SaveChangesAsync(Token);
        });

        clock.Now = start.AddHours(24).AddTicks(-1);
        (await api.WithList(s => s.CreateAsync(phone, key, "Beach  mat", 2, Token))).ShouldBe(created);
        (await api.WithList(s => s.CreateAsync(phone, key, "Beach  mat", 3, Token))).Status.ShouldBe(Conflict);
        var events = await Events(api);
        events.Select(e => e.Revision).ShouldBe([1L, 2L, 3L]);
        events.Select(e => e.ItemVersion).ShouldBe([1, 2, 3]);
        events.Select(e => e.Type).ShouldBe(["request.created", "request.edited", "request.removed"]);
        events.Select(e => e.ActorId).ShouldBe([phone.MemberId, tablet.MemberId, tablet.MemberId]);
        events.Select(e => e.IsShared).ShouldBe([false, true, true]);
        events.Select(e => e.Id).Distinct().Count().ShouldBe(3);
        events.ShouldAllBe(e => e.Id != Guid.Empty && e.ItemId == item.Id && e.DispatchedAt == null);

        clock.Now = start.AddHours(24);
        var fresh = await api.WithList(s => s.CreateAsync(phone, key, "Ice", 1, Token));
        fresh.Item.ShouldNotBeNull().Id.ShouldNotBe(item.Id);
        fresh.Item.RequestedBy!.DisplayName.ShouldBe("Renamed");
        (await api.WithDatabase(db => db.BeachListReceipts.CountAsync(Token))).ShouldBe(1);
        (await Events(api)).Last().Revision.ShouldBe(4);
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Edit_NoOpInvalidInputAndStaleWrites_OnlyRealCorrectionAdvancesRevision()
    {
        await using var api = await database.OpenAsync(clock: clock);
        (await api.WithList(s => s.CreateAsync(phone, key, "  ", 1, Token))).Status.ShouldBe(Invalid);
        (await api.WithList(s => s.CreateAsync(phone, key, "Ice", 100, Token))).Status.ShouldBe(Invalid);
        var item = (await api.WithList(s => s.CreateAsync(phone, key, "Ice", 1, Token))).Item!;
        (await api.WithList(s => s.EditAsync(tablet, item.Id, 1, " Ice ", 1, Token))).Item.ShouldBe(item);
        (await api.WithList(s => s.EditAsync(tablet, item.Id, 1, null, 0, Token))).Status.ShouldBe(Invalid);
        (await api.WithList(s => s.EditAsync(tablet, item.Id, 1, null, null, Token))).Status.ShouldBe(Invalid);
        var edit = await api.WithList(s => s.EditAsync(tablet, item.Id, 1, " Cubes ", 99, Token));
        edit.Item.ShouldBe(item with { Name = "Cubes", Quantity = 99, Version = 2 });
        (await api.WithList(s => s.EditAsync(phone, item.Id, 1, "Old", 1, Token))).Status.ShouldBe(Stale);
        (await api.WithList(s => s.CompleteAsync(phone, item.Id, 1, Token))).Status.ShouldBe(Stale);
        (await api.WithList(s => s.FindAsync(item.Id, Token))).ShouldBe(edit.Item);
        (await Events(api)).Length.ShouldBe(2);
    }

    [Fact]
    public async Task Legacy_OpenFlagOverridesOldTime_UnknownRequesterStaysUnknownAndFirstCompletionWins()
    {
        await using var api = await database.OpenAsync(clock: clock);
        var old = new RequestedItem { Name = "Towel", Count = 2, CreatedDateTime = clock.Now.AddDays(-2),
            CompletedDateTime = clock.Now.AddDays(-1) };
        var missingTime = new RequestedItem { Name = "Ice", Count = 1, CreatedDateTime = clock.Now, IsRequestCompleted = true };
        await api.SeedAsync(old, missingTime);

        (await api.WithList(s => s.FindAsync(missingTime.Id, Token))).ShouldBeNull();
        var open = (await api.WithList(s => s.FindAsync(old.Id, Token))).ShouldNotBeNull();
        open.ShouldBe(new BeachListItem(old.Id, old.Name, 2, null, old.CreatedDateTime, null, null, 1));
        (await api.WithDatabase(db => db.RequestedItems.SingleAsync(i => i.Id == old.Id, Token)))
            .CompletedDateTime.ShouldBe(old.CompletedDateTime);

        var completed = await api.WithList(s => s.CompleteAsync(tablet, old.Id, 1, Token));
        var done = completed.Item.ShouldNotBeNull();
        done.ShouldBe(open with { Version = 2, CompletedAt = clock.Now,
            CompletedBy = new RosterMember(tablet.MemberId, api.Members[1].FirstName, null) });
        clock.Now = clock.Now.AddDays(1);
        (await api.WithList(s => s.CompleteAsync(phone, old.Id, 1, Token))).ShouldBe(completed);
        (await api.WithList(s => s.EditAsync(phone, old.Id, 2, "Other", null, Token))).Status.ShouldBe(Conflict);
        (await api.WithList(s => s.RemoveAsync(phone, old.Id, 2, Token))).Status.ShouldBe(Conflict);
        (await api.WithList(s => s.FindAsync(old.Id, Token))).ShouldBe(done);
        var signal = (await Events(api)).ShouldHaveSingleItem();
        signal.Type.ShouldBe("request.completed");
        signal.OccurredAt.ShouldBe(done.CompletedAt!.Value);
        signal.ActorId.ShouldBe(tablet.MemberId);
        signal.Revision.ShouldBe(1);
    }

    [Fact]
    public async Task Legacy_HttpAndSmsQueries_CannotFindOrOverwriteManagedRows()
    {
        await using var api = await database.OpenAsync(clock: clock);
        var legacy = new RequestedItem { Name = "Ice", Count = 1, CreatedDateTime = clock.Now };
        await api.SeedAsync(legacy);
        var item = (await api.WithList(s => s.CreateAsync(phone, key, "Ice", 1, Token))).Item!;
        var path = $"/api/requestedItems/{item.Id}";
        await api.Client.Send(HttpMethod.Post, path, System.Net.HttpStatusCode.NotFound,
            new { Name = "Old write", Count = 3, isRequestCompleted = true });
        await api.Client.Send(HttpMethod.Delete, path, System.Net.HttpStatusCode.NotFound);
        api.Providers.Events.ShouldBeEmpty();
        await api.WithDatabase(async db =>
        {
            var repo = new BeachBuddyRepository(db);
            (await repo.GetRequestedItems()).Single().Id.ShouldBe(legacy.Id);
            (await repo.GetNotCompletedRequestedItems()).Single().Id.ShouldBe(legacy.Id);
            (await repo.GetRequestedItems("Ice")).Single().Id.ShouldBe(legacy.Id);
            (await repo.GetRequestedItem(item.Id)).ShouldBeNull();
            (await repo.RequestedItemExists(item.Id)).ShouldBeFalse();

            var stale = await repo.GetRequestedItem(legacy.Id);
            (await api.WithList(s => s.EditAsync(tablet, legacy.Id, 1, null, 2, Token))).Status.ShouldBe(Success);
            repo.DeleteRequestedItem(stale);
            await Should.ThrowAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync(Token));
            return true;
        });
        (await api.WithList(s => s.FindAsync(legacy.Id, Token)))!.Quantity.ShouldBe(2);
        (await Events(api)).Length.ShouldBe(2);
    }

    [Fact]
    public async Task ConcurrentCreates_SameKeyPerCaller_OneReceiptAndOneEventPerIntent()
    {
        await using var api = await database.OpenAsync(clock: clock);
        var sameMember = new MemberSession { MemberId = phone.MemberId, IsShared = true };
        var pair = await Race(api, s => s.CreateAsync(phone, key, "Towels", 2, Token),
            s => s.CreateAsync(sameMember, key, " Towels ", 2, Token));
        pair[0].Status.ShouldBe(Success);
        pair[1].ShouldBe(pair[0]);
        var original = pair[0].Item!;
        var distinct = await Race(api, s => s.CreateAsync(tablet, key, "Towels", 2, Token),
            s => s.CreateAsync(phone, Guid.NewGuid(), "Towels", 2, Token));
        distinct.ShouldAllBe(r => r.Status == Success);
        distinct[0].Item!.RequestedBy!.Id.ShouldBe(tablet.MemberId);
        distinct[1].Item!.RequestedBy!.Id.ShouldBe(phone.MemberId);
        var events = await Events(api);
        events.Select(e => e.ItemId).Distinct().Count().ShouldBe(3);
        events.Select(e => e.Revision).ShouldBe([1L, 2L, 3L]);
        (await api.WithDatabase(db => db.BeachListReceipts.CountAsync(Token))).ShouldBe(3);
        (await api.WithDatabase(db => db.RequestedItems.CountAsync(Token))).ShouldBe(3);

        clock.Now = clock.Now.AddMinutes(5);
        var completed = await Race(api, s => s.CompleteAsync(phone, original.Id, 1, Token),
            s => s.CompleteAsync(tablet, original.Id, 1, Token));
        completed[0].Status.ShouldBe(Success);
        completed[1].ShouldBe(completed[0]);
        var done = completed[0].Item!;
        done.RequestedBy.ShouldBe(original.RequestedBy);
        done.CompletedAt.ShouldBe(clock.Now);
        done.Version.ShouldBe(2);
        (await api.WithList(s => s.FindAsync(original.Id, Token))).ShouldBe(done);
        var final = await Events(api);
        final.Length.ShouldBe(4);
        final.Last().ActorId.ShouldBe(done.CompletedBy!.Id);
        final.Last().ItemId.ShouldBe(original.Id);
    }

    [Fact]
    public async Task Race_EditAgainstCheckOff_OnlyOneChangeCanWin()
    {
        await using var api = await database.OpenAsync(clock: clock);
        var open = (await api.WithList(s => s.CreateAsync(phone, key, "Towels", 2, Token))).Item!;
        var results = await Race(api, s => s.EditAsync(tablet, open.Id, 1, null, 4, Token),
            s => s.CompleteAsync(phone, open.Id, 1, Token));
        var winner = results.Single(r => r.Status == Success).Item!;
        if (results[0].Status == Success)
        {
            results[1].Status.ShouldBe(Stale);
            winner.Quantity.ShouldBe(4);
            winner.CompletedAt.ShouldBeNull();
        }
        else
        {
            results[0].Status.ShouldBe(Conflict);
            winner.Quantity.ShouldBe(2);
            winner.CompletedAt.ShouldBe(clock.Now);
        }
        winner.Version.ShouldBe(2);
        (await api.WithList(s => s.FindAsync(open.Id, Token))).ShouldBe(winner);
        (await Events(api)).Select(e => e.Revision).ShouldBe([1L, 2L]);
    }

    [Fact]
    public async Task DeniedCaller_CannotReplayOrMutate()
    {
        await using var api = await database.OpenAsync(clock: clock);
        var open = (await api.WithList(s => s.CreateAsync(phone, key, "Ice", 1, Token))).Item!;
        phone.RevokedAt = clock.Now;
        var outsider = new MemberSession { MemberId = TestRoster.UnknownMemberId };
        (await api.WithList(s => s.CreateAsync(phone, key, "Ice", 1, Token))).Status.ShouldBe(Forbidden);
        (await api.WithList(s => s.CompleteAsync(outsider, open.Id, 1, Token))).Status.ShouldBe(Forbidden);
        (await api.WithList(s => s.FindAsync(open.Id, Token))).ShouldBe(open);
        (await Events(api)).Length.ShouldBe(1);
    }

    // SQLite shares one in-memory connection. SQL Server races independent scoped connections.
    private static async Task<ChangeResult[]> Race(ApiHost api, Func<BeachListStore, Task<ChangeResult>> first,
        Func<BeachListStore, Task<ChangeResult>> second)
    {
        if (await api.WithDatabase(db => Task.FromResult(db.Database.IsSqlite())))
            return [await api.WithList(first), await api.WithList(second)];

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<ChangeResult> Start(BeachListStore store, Func<BeachListStore, Task<ChangeResult>> action)
        {
            await gate.Task.WaitAsync(Token);
            return await action(store);
        }
        var one = api.WithList(s => Start(s, first));
        var two = api.WithList(s => Start(s, second));
        gate.SetResult();
        return await Task.WhenAll(one, two);
    }

    private sealed class AbortCommit : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Simulated commit failure");
    }

    [Fact]
    public async Task Create_CommitFailsAfterSave_NothingSurvivesAndSameKeyCanRetry()
    {
        var (options, memory) = await database.FreshDatabaseAsync();
        await using var connection = memory;
        await using var db = new SyntheticContext(options);
        await db.Database.EnsureCreatedAsync(Token);
        db.Users.AddRange(TestRoster.Create());
        await db.SaveChangesAsync(Token);
        var photos = new MemberPhotos(AppContext.BaseDirectory);
        var failing = new DbContextOptionsBuilder<BeachBuddyContext>(options).AddInterceptors(new AbortCommit());
        await using (var attempt = new SyntheticContext(failing.Options))
        {
            var store = new BeachListStore(attempt, clock, photos);
            var error = await Should.ThrowAsync<InvalidOperationException>(() =>
                store.CreateAsync(phone, key, "Towel", 2, Token));
            error.Message.ShouldBe("Simulated commit failure");
        }
        (await db.RequestedItems.AnyAsync(Token)).ShouldBeFalse();
        (await db.BeachListReceipts.AnyAsync(Token)).ShouldBeFalse();
        (await db.BeachListEvents.AnyAsync(Token)).ShouldBeFalse();
        var retry = await new BeachListStore(db, clock, photos).CreateAsync(phone, key, "Towel", 2, Token);
        retry.Status.ShouldBe(Success);
        (await db.BeachListEvents.SingleAsync(Token)).Revision.ShouldBe(1);
        (await db.BeachListReceipts.CountAsync(Token)).ShouldBe(1);
        (await db.RequestedItems.SingleAsync(Token)).Id.ShouldBe(retry.Item!.Id);
    }
}
