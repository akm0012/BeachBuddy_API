using BeachBuddy.DbContexts;
using BeachBuddy.Local;
using BeachBuddy.Migrations;
using BeachBuddy.UnitTests.Fixtures;
using BeachBuddy.V2.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BeachBuddy.IntegrationTests.V2;

[Collection<ApiCollection>]
public class SessionSchemaTests(TestDatabase database)
{
    // Build only the prior schema by convention. Never read production seed data or run the legacy migrations.
    private sealed class BeforeSessions(DbContextOptions<BeachBuddyContext> options) : BeforeBeachList(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Ignore<MemberIdentity>();
            modelBuilder.Ignore<MemberSession>();
        }
    }

    [Fact]
    public async Task SessionMigrations_PreservePersonalAccessAndEnforceUniqueSignIns()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var (options, memory) = await database.FreshDatabaseAsync();
        await using var connection = memory;
        var members = TestRoster.Create();
        await using (var previous = new BeforeSessions(options))
        {
            (await previous.Database.EnsureCreatedAsync(cancellation)).ShouldBeTrue();
            previous.Users.AddRange(members);
            await previous.SaveChangesAsync(cancellation);
        }
        await using var db = new SyntheticContext(options);
        var migration = new AddPersonalSessions { ActiveProvider = db.Database.ProviderName! };
        var commands = db.GetService<IMigrationsSqlGenerator>().Generate(migration.UpOperations);
        foreach (var command in commands)
            await db.Database.ExecuteSqlRawAsync(command.CommandText, cancellation);

        var member = members[0].Id;
        // Insert a pre-upgrade phone session using the original columns.
        var id = Guid.NewGuid();
        var now = new ManualClock().Now;
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO MemberIdentities (MemberId, SubjectHash) VALUES ({member}, 'synthetic')", cancellation);
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO MemberSessions (Id, MemberId, AuthenticatedAt, ProofHash, StartedAt) VALUES ({id}, {member}, 1, 'synthetic', {now})",
            cancellation);

        var mode = new AddSharedSessionMode { ActiveProvider = db.Database.ProviderName! };
        var sql = db.GetService<IMigrationsSqlGenerator>();
        foreach (var command in sql.Generate(mode.UpOperations))
            await db.Database.ExecuteSqlRawAsync(command.CommandText, cancellation);
        var phone = await db.MemberSessions.SingleAsync(cancellation);
        phone.Mode.ShouldBe(SessionMode.Personal);
        phone.Id.ShouldBe(id);
        phone.RevokedAt.ShouldBeNull();
        (await db.Users.CountAsync(cancellation)).ShouldBe(6);
        phone.MemberId.ShouldBe(member);
        db.MemberSessions.Add(new MemberSession { MemberId = member, ProofHash = "different", AuthenticatedAt = 1 });
        await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(cancellation));
        db.ChangeTracker.Clear();
        db.MemberIdentities.Add(new MemberIdentity { MemberId = members[1].Id, SubjectHash = "synthetic" });
        await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(cancellation));
        db.ChangeTracker.Clear();

        var tablet = new MemberSession { MemberId = member, IsShared = true, ProofHash = "tablet", AuthenticatedAt = 2, StartedAt = now };
        db.MemberSessions.Add(tablet);
        await db.SaveChangesAsync(cancellation);
        db.ChangeTracker.Clear();
        (await db.MemberSessions.SingleAsync(s => s.Id == tablet.Id, cancellation)).Mode.ShouldBe(SessionMode.Shared);

        // SQL Server is the deployment target. Older binaries must never accept tablet proofs as personal.
        if (!db.Database.IsSqlServer()) return;
        foreach (var command in sql.Generate(mode.DownOperations))
            await db.Database.ExecuteSqlRawAsync(command.CommandText, cancellation);
        (await db.MemberSessions.Where(s => s.RevokedAt == null).Select(s => s.Id).SingleAsync(cancellation)).ShouldBe(id);
    }
}
