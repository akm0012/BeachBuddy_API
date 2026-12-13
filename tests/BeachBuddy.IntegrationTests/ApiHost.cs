using AutoMapper;
using BeachBuddy.DbContexts;
using BeachBuddy.Entities;
using BeachBuddy.Profiles;
using BeachBuddy.Repositories;
using BeachBuddy.Services;
using BeachBuddy.Services.Notification;
using BeachBuddy.Services.Twilio;
using BeachBuddy.Services.Weather;
using BeachBuddy.UnitTests.Fixtures;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace BeachBuddy.IntegrationTests;

internal sealed class ApiHost : IAsyncDisposable
{
    private readonly TestServer server;
    private readonly SqliteConnection? memory;
    public User[] Members { get; } = TestRoster.Create();
    public TestProviders Providers { get; } = new();
    public BackgroundTaskQueue Reminders { get; } = new();
    public HttpClient Client { get; }

    private ApiHost(DbContextOptions<BeachBuddyContext> options, SqliteConnection? connection)
    {
        memory = connection;
        // Startup.Configure uses this static file root. Keep it empty in the test output.
        Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "MyStaticFiles"));
        var builder = new WebHostBuilder()
            .UseEnvironment("Testing")
            .UseContentRoot(AppContext.BaseDirectory)
            .ConfigureAppConfiguration((_, config) => config.Sources.Clear())
            .ConfigureServices(services =>
            {
                services.AddControllers().AddApplicationPart(typeof(Startup).Assembly);
                services.AddSingleton<IMapper>(new MapperConfiguration(config =>
                {
                    config.AddProfile<UserProfile>();
                    config.AddProfile<ScoreProfile>();
                    config.AddProfile<RequestedItemProfile>();
                    config.AddProfile<ItemProfile>();
                    config.AddProfile<DeviceProfile>();
                    config.AddProfile<UvProfile>();
                }).CreateMapper());
                services.AddScoped<BeachBuddyContext>(_ => new SyntheticContext(options));
                services.AddScoped<IBeachBuddyRepository, BeachBuddyRepository>();
                services.AddSingleton(Reminders);
                services.AddSingleton<INotificationService>(Providers);
                services.AddSingleton<IWeatherService>(Providers);
                services.AddSingleton<IStatusRepository>(Providers);
                services.AddSingleton<ITwilioService>(_ => throw Providers.Unexpected());
                services.AddSingleton<IHttpClientFactory>(_ => throw Providers.Unexpected());
            })
            .Configure(app =>
            {
                var env = app.ApplicationServices.GetRequiredService<IWebHostEnvironment>();
                var startup = new Startup(new ConfigurationBuilder().Build(), env);
                startup.Configure(app, env, NullLogger<Startup>.Instance);
            });
        server = new TestServer(builder);
        Client = NewClient();
    }

    internal static async Task<ApiHost> CreateAsync(DbContextOptions<BeachBuddyContext> options,
        SqliteConnection? connection)
    {
        var host = new ApiHost(options, connection);
        try
        {
            await host.WithDatabase(async db =>
            {
                if (!await db.Database.EnsureCreatedAsync())
                    throw new InvalidOperationException("The test database must be fresh.");
                foreach (var member in host.Members)
                {
                    member.FirstName = $"Member {7 - (int)member.SkinType}";
                    member.PhoneNumber = "synthetic";
                    member.PhotoUrl = "/synthetic/avatar.png";
                }
                db.Users.AddRange(host.Members);
                return await db.SaveChangesAsync();
            });
            return host;
        }
        catch
        {
            host.Client.Dispose();
            host.server.Dispose();
            throw;
        }
    }

    public HttpClient NewClient(bool authorized = true)
    {
        var client = server.CreateClient();
        if (authorized) client.DefaultRequestHeaders.Add("AppToken", APIKeys.AppSecretHeader);
        return client;
    }

    public async Task<T> WithDatabase<T>(Func<BeachBuddyContext, Task<T>> query)
    {
        await using var scope = server.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<BeachBuddyContext>());
    }

    public Task SeedAsync(params object[] rows) => WithDatabase(async db =>
    {
        db.AddRange(rows);
        return await db.SaveChangesAsync();
    });

    public bool HasTimer => server.Services.GetServices<IHostedService>().Any(s => s is TimedHostedService);

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        server.Dispose();
        if (memory != null) await memory.DisposeAsync();
        Providers.UnexpectedCalls.ShouldBe(0);
    }
}
