using BeachBuddy.DbContexts;
using BeachBuddy.Entities;
using BeachBuddy.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace BeachBuddy.IntegrationTests;

[Collection<ApiCollection>]
public class FreshDatabaseTests(TestDatabase database)
{
    [Fact]
    public void SqlServerModel_OriginalSeeds_MatchesMigrationSnapshot()
    {
        // The SQL Server model differ checks all persisted seed fields, including IDs
        // and skin types. Only counts and the drift flag enter assertion output.
        using var db = new BeachBuddyContext(
            new DbContextOptionsBuilder<BeachBuddyContext>().UseSqlServer().Options);
        var model = db.GetService<IDesignTimeModel>().Model;
        model.FindEntityType(typeof(User))!.GetSeedData().Count().ShouldBe(6);
        model.FindEntityType(typeof(Item))!.GetSeedData().Count().ShouldBe(4);
        db.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task Migrate_TwoEmptyDatabases_PreservesSeedsAndLocalEditsOnRestart()
    {
        var first = await InitializeAndRestart();
        var second = await InitializeAndRestart();
        second.ShouldBe(first);
    }

    private sealed record Inventory(string Name, string Description, int Count, string ImageUrl);

    private async Task<Inventory[]> InitializeAndRestart()
    {
        var token = TestContext.Current.CancellationToken;
        var options = await FreshOptions();
        User[] users;
        Item[] items;
        Inventory[] inventory;
        await using (var db = new BeachBuddyContext(options))
        {
            var seeds = await Migrate(db, token);
            await VerifySchema(db, token);

            users = await db.Users.OrderBy(u => u.Id).ToArrayAsync(token);
            items = await db.Items.OrderBy(i => i.Id).ToArrayAsync(token);
            users.Length.ShouldBe(6);
            items.Length.ShouldBe(4);
            (await db.Scores.AnyAsync(token)).ShouldBeFalse();
            (await db.RequestedItems.AnyAsync(token)).ShouldBeFalse();
            VerifySeeds(db, seeds, users);
            VerifySeeds(db, seeds, items);
            inventory = items.Select(i => new Inventory(i.Name, i.Description, i.Count, i.ImageUrl))
                .OrderBy(i => i.Name, StringComparer.Ordinal).ToArray();

            users[0].FirstName = "Edited";
            items[0].Count = 42;
            (await db.SaveChangesAsync(token)).ShouldBe(2);
        }

        await using var restarted = new BeachBuddyContext(options);
        await Migrate(restarted, token);
        (await restarted.Database.GetPendingMigrationsAsync(token)).ShouldBeEmpty();
        (await restarted.Users.OrderBy(u => u.Id).ToArrayAsync(token)).ShouldBeEquivalentTo(users);
        (await restarted.Items.OrderBy(i => i.Id).ToArrayAsync(token)).ShouldBeEquivalentTo(items);
        return inventory;
    }

    private static void VerifySeeds<T>(BeachBuddyContext db, SyntheticSeedSqlGenerator seeds, T[] rows)
        where T : class
    {
        var expected = db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(T))!.GetSeedData();
        var saved = rows.ToDictionary(row => (Guid)db.Entry(row).Property("Id").CurrentValue!);
        saved.ContainsKey(Guid.Empty).ShouldBeFalse();
        foreach (var row in expected)
        {
            var id = (Guid)seeds.SyntheticValue("Id", row["Id"])!;
            saved.ContainsKey(id).ShouldBeTrue();
            foreach (var property in db.Entry(saved[id]).Properties)
            {
                var field = property.Metadata.Name;
                var actual = property.CurrentValue;
                var value = row[field];
                if (actual is SkinType skin) actual = (int)skin;
                var matches = Equals(actual, seeds.SyntheticValue(field, value));
                matches.ShouldBeTrue($"Unexpected synthetic {typeof(T).Name} field {field}.");
            }
        }
    }

    private static async Task VerifySchema(BeachBuddyContext db, CancellationToken token)
    {
        var migrations = db.Database.GetMigrations().ToArray();
        migrations.ShouldNotBeEmpty();
        (await db.Database.GetAppliedMigrationsAsync(token)).ShouldBe(migrations);
        var tables = db.Model.GetRelationalModel().Tables;
        var expected = tables.SelectMany(table => table.Columns.Select(column => $"{table.Name}.{column.Name}"));
        var columns = await db.Database.SqlQueryRaw<string>("""
            SELECT TABLE_NAME + '.' + COLUMN_NAME AS [Value]
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME <> '__EFMigrationsHistory'
            """).ToArrayAsync(token);
        columns.ShouldBe(expected, ignoreOrder: true);

        var expectedKeys = tables.SelectMany(table => table.UniqueConstraints.Select(key => key.Name)
            .Concat(table.ForeignKeyConstraints.Select(key => key.Name))
            .Concat(table.Indexes.Select(index => index.Name)));
        var keys = await db.Database.SqlQueryRaw<string>("""
            SELECT i.name AS [Value] FROM sys.indexes i JOIN sys.tables t ON i.object_id = t.object_id
            WHERE i.name IS NOT NULL AND t.name <> '__EFMigrationsHistory'
            UNION ALL SELECT name FROM sys.foreign_keys
            """).ToArrayAsync(token);
        keys.ShouldBe(expectedKeys, ignoreOrder: true);
    }

    [Fact]
    public async Task Migrate_ConflictingTable_FailsWithMigrationsStillPending()
    {
        var token = TestContext.Current.CancellationToken;
        await using var db = new BeachBuddyContext(await FreshOptions());
        await db.GetService<IRelationalDatabaseCreator>().CreateAsync(token);
        await db.Database.ExecuteSqlRawAsync("CREATE TABLE [Items] ([Blocker] int)", token);
        var error = await Should.ThrowAsync<SqlException>(() => Migrate(db, token));
        error.Number.ShouldBe(2714);
        (await db.Database.GetAppliedMigrationsAsync(token)).ShouldBeEmpty();
        (await db.Database.GetPendingMigrationsAsync(token)).ShouldNotBeEmpty();
    }

    private static async Task<SyntheticSeedSqlGenerator> Migrate(BeachBuddyContext db, CancellationToken token)
    {
        // Fail before executing any migration if synthetic substitution is missing.
        var generator = db.GetService<IMigrationsSqlGenerator>().ShouldBeOfType<SyntheticSeedSqlGenerator>();
        await db.Database.MigrateAsync(token);
        return generator;
    }

    private async Task<DbContextOptions<BeachBuddyContext>> FreshOptions()
    {
        var (options, memory) = await database.FreshDatabaseAsync();
        await using var connection = memory;
        Assert.SkipWhen(memory != null, "Fresh migrations require disposable SQL Server.");
        return new DbContextOptionsBuilder<BeachBuddyContext>(options)
            .ReplaceService<IMigrationsSqlGenerator, SyntheticSeedSqlGenerator>().Options;
    }
}
