using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Testcontainers.MsSql;
using BeachBuddy.DbContexts;

namespace BeachBuddy.IntegrationTests;

[CollectionDefinition]
public sealed class ApiCollection : ICollectionFixture<TestDatabase>;

public sealed class TestDatabase : IAsyncLifetime
{
    private MsSqlContainer? server;
    private bool inMemory;

    internal static bool UseSqlite(string? mode) => mode switch
    {
        "sqlite" => true,
        "sqlserver" => false,
        _ => throw new InvalidOperationException(
            "Set BEACHBUDDY_TEST_DATABASE to sqlserver (disposable Docker) or sqlite (in-memory).")
    };

    public async ValueTask InitializeAsync()
    {
        inMemory = UseSqlite(Environment.GetEnvironmentVariable("BEACHBUDDY_TEST_DATABASE"));
        if (inMemory) return;

        try
        {
            server = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
                .WithDockerEndpoint("unix:///var/run/docker.sock")
                .WithPassword($"Aa!9{Guid.NewGuid():N}")
                .WithLogger(NullLogger.Instance)
                .Build();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
            await server.StartAsync(timeout.Token);
        }
        catch (Exception error)
        {
            await DisposeAsync();
            throw new InvalidOperationException(
                $"Disposable SQL Server unavailable ({error.GetType().Name}). Check local Docker, image access and x64 support.");
        }
    }

    internal async Task<ApiHost> OpenAsync(bool withV2Probe = false)
    {
        var options = new DbContextOptionsBuilder<BeachBuddyContext>();
        SqliteConnection? memory = null;
        if (inMemory)
        {
            memory = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = ":memory:" }.ToString());
            await memory.OpenAsync();
            options.UseSqlite(memory);
        }
        else
        {
            if (server == null) throw new InvalidOperationException("Disposable SQL Server was not started.");
            // Never accept a host, database name or connection string from the caller or app settings.
            var target = new SqlConnectionStringBuilder(server.GetConnectionString())
            {
                DataSource = $"127.0.0.1,{server.GetMappedPublicPort(1433)}",
                InitialCatalog = $"BeachBuddyTest_{Guid.NewGuid():N}",
                TrustServerCertificate = true,
                Pooling = false
            };
            options.UseSqlServer(target.ConnectionString);
        }

        try
        {
            return await ApiHost.CreateAsync(options.Options, memory, withV2Probe);
        }
        catch
        {
            if (memory != null) await memory.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (server != null) await server.DisposeAsync();
        server = null;
    }
}

// The application override only inserts personal seed rows. Keep entity conventions and omit that data.
internal sealed class SyntheticContext(DbContextOptions<BeachBuddyContext> options) : BeachBuddyContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (Database.IsSqlite())
        {
            // SQLite cannot order DateTimeOffset. All synthetic request dates are UTC.
            modelBuilder.Entity<BeachBuddy.Entities.RequestedItem>().Property(i => i.CreatedDateTime)
                .HasConversion(d => d.UtcTicks, ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
        }
    }
}
