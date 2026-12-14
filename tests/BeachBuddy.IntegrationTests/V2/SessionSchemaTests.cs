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
    private sealed class BeforeSessions(DbContextOptions<BeachBuddyContext> options) : BeachBuddyContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Ignore<MemberIdentity>();
            modelBuilder.Ignore<MemberSession>();
        }
    }

    [Fact]
    public async Task AddPersonalSessions_OnPriorSchema_PreservesMembersAndEnforcesUniqueSignIns()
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
        var link = new MemberIdentity { MemberId = member, SubjectHash = "synthetic" };
        db.MemberIdentities.Add(link);
        db.MemberSessions.Add(new MemberSession { MemberId = member, ProofHash = "synthetic", AuthenticatedAt = 1 });
        await db.SaveChangesAsync(cancellation);
        db.ChangeTracker.Clear();
        (await db.Users.CountAsync(cancellation)).ShouldBe(6);
        (await db.MemberSessions.SingleAsync(cancellation)).MemberId.ShouldBe(member);
        db.MemberSessions.Add(new MemberSession { MemberId = member, ProofHash = "different", AuthenticatedAt = 1 });
        await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(cancellation));
        db.ChangeTracker.Clear();
        db.MemberIdentities.Add(new MemberIdentity { MemberId = members[1].Id, SubjectHash = link.SubjectHash });
        await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(cancellation));
    }
}
