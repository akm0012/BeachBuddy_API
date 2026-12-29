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
using BeachBuddy.V2;
using BeachBuddy.V2.BeachList;
using BeachBuddy.V2.Members;
using BeachBuddy.V2.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace BeachBuddy.Local;

// Both hosts use the real HTTP pipeline but never call Program or Startup.ConfigureServices.
internal sealed class IsolatedApi(TimeProvider? clock = null)
{
    internal SyntheticPhoneVerifier Phones { get; } = new(clock ?? TimeProvider.System);
    public User[] Members { get; } = TestRoster.Create();
    public TestProviders Providers { get; } = new();
    public BackgroundTaskQueue Reminders { get; } = new();

    public IHost Build(DbContextOptions<BeachBuddyContext> options, bool withV2Probe,
        Action<IWebHostBuilder> configureServer, Action<IApplicationBuilder>? beforeStartup = null,
        TimeProvider? boardClock = null)
    {
        // Startup.Configure uses this static file root. Only the synthetic JPEG is copied into the test output.
        Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "MyStaticFiles"));
        // Set up the web environment before AddControllers discovers the API assembly.
        return new HostBuilder()
            .UseEnvironment("Testing")
            .UseContentRoot(AppContext.BaseDirectory)
            .ConfigureWebHost(web =>
            {
                configureServer(web);
                web
                    .Configure(app =>
                    {
                        beforeStartup?.Invoke(app);
                        var env = app.ApplicationServices.GetRequiredService<IWebHostEnvironment>();
                        var startup = new Startup(new ConfigurationBuilder().Build(), env);
                        startup.Configure(app, env, NullLogger<Startup>.Instance);
                    })
                    // Use the API as the MVC discovery root even when called from a test.
                    .UseSetting(WebHostDefaults.ApplicationKey, typeof(Startup).Assembly.GetName().Name);
            }, webOptions => webOptions.SuppressEnvironmentConfiguration = true)
            .ConfigureServices((_, services) =>
            {
                var mvc = services.AddControllers();
                services.AddApiV2();
                if (clock != null) services.AddSingleton(clock);
                // Moving the Beach List across midnight must not expire the mobile client's sign-in.
                if (boardClock != null)
                    services.AddScoped(sp => new BeachListStore(sp.GetRequiredService<BeachBuddyContext>(),
                        boardClock, sp.GetRequiredService<MemberPhotos>()));
                services.AddSingleton<IPhoneVerifier>(Phones);
                if (withV2Probe)
                {
                    mvc.AddApplicationPart(typeof(SmokeController).Assembly);
                    services.AddSingleton<IAuthorizationHandler, ProbeAccessHandler>();
                }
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
            .Build();
    }

    public async Task InitializeAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BeachBuddyContext>();
        if (!await db.Database.EnsureCreatedAsync())
            throw new InvalidOperationException("The test database must be fresh.");
        for (var index = 0; index < Members.Length; index++)
        {
            var member = Members[index];
            member.FirstName = $"Member {7 - (int)member.SkinType}";
            member.PhoneNumber = SyntheticPhoneVerifier.Number(index + 1);
            member.PhotoUrl = index == 0 ? "StaticFiles/images/test-avatar.jpeg" : "/synthetic/avatar.png";
        }
        db.Users.AddRange(Members);
        await db.SaveChangesAsync();
    }
}
