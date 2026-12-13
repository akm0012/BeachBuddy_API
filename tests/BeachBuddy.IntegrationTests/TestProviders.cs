using BeachBuddy.Entities;
using BeachBuddy.Enums;
using BeachBuddy.Models;
using BeachBuddy.Models.Dtos;
using BeachBuddy.Repositories;
using BeachBuddy.Services.Notification;
using BeachBuddy.Services.Weather;

namespace BeachBuddy.IntegrationTests;

internal sealed class TestProviders : IWeatherService, INotificationService, IStatusRepository
{
    public int UnexpectedCalls { get; private set; }
    public List<(NotificationType Type, Guid? ItemId, bool DataOnly)> Events { get; } = [];

    public InvalidOperationException Unexpected()
    {
        UnexpectedCalls++;
        return new InvalidOperationException("Unexpected external dependency in a test.");
    }

    public Task<SystemStatus> GetSystemStatus() => throw Unexpected();
    public bool AllowForecast { get; set; }

    public Task<OpenWeatherDto> GetWeather(LatLonParameters location)
    {
        if (!AllowForecast || location.Lat != "10" || location.Lon != "-20") throw Unexpected();
        return Task.FromResult(new OpenWeatherDto
        {
            lat = 10, lon = -20,
            current = new Current
            {
                dt = 1700000000, sunrise = 1699980000, sunset = 1700020000, temp = 77, feels_like = 78,
                wind_speed = 6, weather = [new Weather { main = "Clear", description = "Clear", icon = "01d" }]
            },
            hourly = [new HourlyWeatherForecast { dt = 1700003600, feels_like = 79 }],
            daily = [new DailyForecast
            {
                dt = 1700086400, temp = new DailyTempForecast { max = 80 },
                feels_like = new FeelsLikeTempForecast { day = 82 }
            }]
        });
    }

    public Task<OpenUVDto> GetCurrentUVIndex(LatLonParameters location)
    {
        if (!AllowForecast || location.Lat != "10" || location.Lon != "-20") throw Unexpected();
        return Task.FromResult(new OpenUVDto
        {
            result = new Result
            {
                uv = 3.25, uv_max = 6.5, uv_time = "2025-06-01T10:00:00Z", uv_max_time = "2025-06-01T13:00:00Z",
                safe_exposure_time = new SafeExposureTimeDto { st1 = 11, st2 = 12, st3 = 13, st4 = 14, st5 = 15, st6 = 16 }
            }
        });
    }

    public Task<BeachConditionsDto> GetBeachConditions()
    {
        if (!AllowForecast) throw Unexpected();
        return Task.FromResult(new BeachConditionsDto
        {
            UpdatedTime = "10:00", FlagColor = "Green", RespiratoryIrritation = "None",
            SurfHeight = "Low", SurfCondition = "Calm", JellyFishPresent = "No"
        });
    }

    public Task sendNotification(RequestedItem? item, NotificationType type,
        string? title, string? message, bool dataOnly)
    {
        Events.Add((type, item?.Id, dataOnly));
        return Task.CompletedTask;
    }
}
