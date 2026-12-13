using BeachBuddy.Entities;
using BeachBuddy.Enums;
using BeachBuddy.Services.Notification;

namespace BeachBuddy.UnitTests.Fakes;

internal sealed class RecordingNotificationService(NotificationType? expected = null, Exception? failure = null)
    : INotificationService
{
    public List<(NotificationType Type, bool DataOnly, Guid? ItemId)> Requests { get; } = [];

    public Task sendNotification(RequestedItem? requestedItem, NotificationType notificationType,
        string? notificationTitle, string? notificationMessage, bool dataOnly)
    {
        Requests.Add((notificationType, dataOnly, requestedItem?.Id));
        if (notificationType != expected)
        {
            throw new InvalidOperationException($"Unexpected notification: {notificationType}");
        }

        return failure == null ? Task.CompletedTask : Task.FromException(failure);
    }
}
