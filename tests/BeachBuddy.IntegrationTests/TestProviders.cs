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
    public Task<OpenWeatherDto> GetWeather(LatLonParameters location) => throw Unexpected();
    public Task<OpenUVDto> GetCurrentUVIndex(LatLonParameters location) => throw Unexpected();
    public Task<BeachConditionsDto> GetBeachConditions() => throw Unexpected();

    public Task sendNotification(RequestedItem? item, NotificationType type,
        string? title, string? message, bool dataOnly)
    {
        Events.Add((type, item?.Id, dataOnly));
        return Task.CompletedTask;
    }
}
