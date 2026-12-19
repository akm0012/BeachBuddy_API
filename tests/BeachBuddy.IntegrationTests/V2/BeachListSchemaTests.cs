using BeachBuddy.DbContexts;
using BeachBuddy.Entities;
using BeachBuddy.Local;
using BeachBuddy.Migrations;
using BeachBuddy.UnitTests.Fixtures;
using BeachBuddy.V2.BeachList;
using BeachBuddy.V2.Members;
using BeachBuddy.V2.Sessions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace BeachBuddy.IntegrationTests.V2;

// Build only the older schema and synthetic data. Do not call the application's seed override.
internal class BeforeBeachList(DbContextOptions<BeachBuddyContext> options) : BeachBuddyContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<BeachListEvent>();
        modelBuilder.Ignore<BeachListReceipt>();
        var requests = modelBuilder.Entity<RequestedItem>();
        requests.Ignore(i => i.BeachListVersion);
        requests.Ignore(i => i.CompletedByMemberId);
        requests.Ignore(i => i.RemovedAt);
        if (Database.IsSqlite())
            requests.Property(i => i.CreatedDateTime)
                .HasConversion(d => d.UtcTicks, ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
    }
}

[Collection<ApiCollection>]
public class BeachListSchemaTests(TestDatabase database)
{
    [Fact]
    public async Task Migration_PreviousSchema_PreservesOldRowsAndGuardsRollbackAfterFirstChange()
    {
        var token = TestContext.Current.CancellationToken;
        var (options, memory) = await database.FreshDatabaseAsync();
        await using var connection = memory;
        var clock = new ManualClock();
        var roster = TestRoster.Create();
        var old = new RequestedItem
        {
            Name = "Mat", Count = 2, RequestedByUserId = roster[0].Id,
            CreatedDateTime = clock.Now.AddDays(-2), CompletedDateTime = clock.Now.AddDays(-1)
        };
        await using (var previous = new BeforeBeachList(options))
        {
            (await previous.Database.EnsureCreatedAsync(token)).ShouldBeTrue();
            previous.Users.AddRange(roster);
            previous.RequestedItems.Add(old);
            await previous.SaveChangesAsync(token);
        }

        await using var db = new SyntheticContext(options);
        var migration = new AddBeachListPersistence { ActiveProvider = db.Database.ProviderName! };
        var sql = db.GetService<IMigrationsSqlGenerator>();
        async Task Apply(IReadOnlyList<MigrationOperation> operations)
        {
            foreach (var command in sql.Generate(operations))
                await db.Database.ExecuteSqlRawAsync(command.CommandText, token);
        }

        await Apply(migration.UpOperations);
        if (db.Database.IsSqlServer())
        {
            await Apply(migration.DownOperations);
            await Apply(migration.UpOperations);
        }

        (await db.Users.CountAsync(token)).ShouldBe(6);
        var saved = await db.RequestedItems.AsNoTracking().SingleAsync(token);
        saved.Id.ShouldBe(old.Id);
        saved.CreatedDateTime.ShouldBe(old.CreatedDateTime);
        saved.CompletedDateTime.ShouldBe(old.CompletedDateTime);
        saved.IsRequestCompleted.ShouldBeFalse();
        saved.BeachListVersion.ShouldBeNull();
        (await db.BeachListEvents.AnyAsync(token)).ShouldBeFalse();
        var store = new BeachListStore(db, clock, new MemberPhotos(AppContext.BaseDirectory));
        var open = (await store.FindAsync(old.Id, token)).ShouldNotBeNull();
        open.RequestedBy!.Id.ShouldBe(roster[0].Id);
        open.CompletedAt.ShouldBeNull();
        var caller = new MemberSession { MemberId = roster[1].Id, IsShared = true };
        var done = await store.CompleteAsync(caller, old.Id, 1, token);
        done.Item!.CompletedBy!.Id.ShouldBe(caller.MemberId);
        var created = await store.CreateAsync(caller, Guid.NewGuid(), "Ice", 1, token);
        created.Status.ShouldBe(ChangeStatus.Success);

        if (db.Database.IsSqlServer())
        {
            var error = await Should.ThrowAsync<SqlException>(() => Apply(migration.DownOperations));
            error.Number.ShouldBe(51000);
        }
        (await db.BeachListEvents.CountAsync(token)).ShouldBe(2);
        (await db.BeachListReceipts.SingleAsync(token)).MemberId.ShouldBe(caller.MemberId);
        (await store.FindAsync(old.Id, token)).ShouldBe(done.Item);
    }
}
