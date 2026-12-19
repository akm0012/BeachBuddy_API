using System.Security.Claims;
using BeachBuddy.DbContexts;
using BeachBuddy.Entities;
using BeachBuddy.Local;
using BeachBuddy.Services;
using BeachBuddy.V2.BeachList;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace BeachBuddy.IntegrationTests;

internal sealed class ApiHost : IAsyncDisposable
{
    private readonly IsolatedApi fixture;
    private readonly IHost application;
    private TestServer Server => application.GetTestServer();
    private readonly SqliteConnection? memory;
    internal SyntheticPhoneVerifier Phones => fixture.Phones;
    public User[] Members => fixture.Members;
    public TestProviders Providers => fixture.Providers;
    public BackgroundTaskQueue Reminders => fixture.Reminders;
    public HttpClient Client { get; }

    private ApiHost(IsolatedApi fixture, IHost application, SqliteConnection? connection)
    {
        this.fixture = fixture;
        this.application = application;
        memory = connection;
        Client = NewClient();
    }

    internal static async Task<ApiHost> CreateAsync(DbContextOptions<BeachBuddyContext> options,
        SqliteConnection? connection, bool withV2Probe, TimeProvider? clock)
    {
        var fixture = new IsolatedApi(clock);
        var host = fixture.Build(options, withV2Probe, web => web.UseTestServer());
        try
        {
            await fixture.InitializeAsync(host.Services);
            await host.StartAsync();
            return new ApiHost(fixture, host, connection);
        }
        catch
        {
            host.Dispose();
            throw;
        }
    }

    public HttpClient NewClient(bool authorized = true)
    {
        var client = Server.CreateClient();
        if (authorized) client.DefaultRequestHeaders.Add("AppToken", APIKeys.AppSecretHeader);
        return client;
    }

    public HttpClient NewClient(ClaimsPrincipal principal) =>
        new(Server.CreateHandler(context => context.User = principal)) { BaseAddress = Server.BaseAddress };

    public IEnumerable<RouteEndpoint> Routes =>
        application.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();

    public async Task<T> WithDatabase<T>(Func<BeachBuddyContext, Task<T>> query)
    {
        await using var scope = application.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<BeachBuddyContext>());
    }

    internal async Task<T> WithList<T>(Func<BeachListStore, Task<T>> operation)
    {
        await using var scope = application.Services.CreateAsyncScope();
        return await operation(scope.ServiceProvider.GetRequiredService<BeachListStore>());
    }

    public Task SeedAsync(params object[] rows) => WithDatabase(async db =>
    {
        db.AddRange(rows);
        return await db.SaveChangesAsync();
    });

    public bool HasTimer => application.Services.GetServices<IHostedService>().Any(s => s is TimedHostedService);

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        application.Dispose();
        if (memory != null) await memory.DisposeAsync();
        Providers.UnexpectedCalls.ShouldBe(0);
    }
}
