using BeachBuddy.Controllers;
using BeachBuddy.Entities;
using BeachBuddy.Enums;
using BeachBuddy.Repositories;
using BeachBuddy.Services.Notification;
using BeachBuddy.Services.Weather;
using BeachBuddy.UnitTests.Builders;
using BeachBuddy.UnitTests.Fakes;
using BeachBuddy.UnitTests.Fixtures;
using FirebaseAdmin.Messaging;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace BeachBuddy.UnitTests.Services;

public class NotificationServiceTests
{
    private readonly IBeachBuddyRepository repository = Substitute.For<IBeachBuddyRepository>();

    private sealed class TestTransport(IBeachBuddyRepository repository, params MessagingErrorCode?[] errors)
        : NotificationService(NullLogger<NotificationService>.Instance, repository)
    {
        public List<MulticastMessage> Batches { get; } = [];

        protected override Task<IReadOnlyList<DeliveryResult>> SendMulticastAsync(MulticastMessage message)
        {
            Batches.Add(message);
            message.Tokens.Count.ShouldBe(errors.Length);
            return Task.FromResult<IReadOnlyList<DeliveryResult>>(
                errors.Select(error => new DeliveryResult(!error.HasValue, error, null)).ToArray());
        }
    }

    private Device[] RegisterDevices(int count)
    {
        var devices = Enumerable.Range(1, count)
            .Select(i => new Device { DeviceToken = $"synthetic-installation-{i}" }).ToArray();
        repository.GetDevices().Returns(devices);
        return devices;
    }

    [Fact]
    public async Task SendNotification_NewRequest_IncludesRequesterAndVisibleContentForEveryDevice()
    {
        var members = TestRoster.Create();
        var item = RequestedItemBuilder.Existing(members[2]);
        // Device rows have no owner in the current schema.
        var devices = RegisterDevices(members.Length + 1);
        var service = new TestTransport(repository, new MessagingErrorCode?[devices.Length]);

        await service.sendNotification(item, NotificationType.RequestedItemAdded, "New request", "Two towels", false);

        var batch = service.Batches.ShouldHaveSingleItem();
        batch.Tokens.ShouldBe(devices.Select(d => d.DeviceToken));
        batch.Data["notificationType"].ShouldBe("RequestedItemAdded");
        batch.Data["updateOnly"].ShouldBe("false");
        batch.Data["itemId"].ShouldBe(item.Id.ToString());
        batch.Data["name"].ShouldBe(item.Name);
        batch.Data["count"].ShouldBe("2");
        batch.Data["sentByUserId"].ShouldBe(members[2].Id.ToString());
        batch.Data["messageText"].ShouldBe("Two towels");
        batch.Notification.Title.ShouldBe("New request");
        batch.Notification.Body.ShouldBe("Two towels");
        batch.Android.TimeToLive.ShouldBe(TimeSpan.FromHours(12));
        batch.Android.Notification.ChannelId.ShouldBe("RequestedItemsChannel");
        batch.Android.Notification.Sound.ShouldBe("seagulls");
        batch.Apns.Aps.Sound.ShouldBe("seagulls");
        repository.DidNotReceive().DeleteDevice(Arg.Any<Device>());
        await repository.DidNotReceive().Save();
    }

    [Theory]
    [InlineData(NotificationType.RequestedItemRemoved)]
    [InlineData(NotificationType.RequestedItemCompleted)]
    [InlineData(NotificationType.ScoreUpdated)]
    [InlineData(NotificationType.DashboardPulledToRefresh)]
    public async Task SendNotification_SilentEvent_UsesSharedRefreshPayload(NotificationType type)
    {
        var devices = RegisterDevices(2);
        var service = new TestTransport(repository, null, null);
        var item = type == NotificationType.RequestedItemCompleted ? RequestedItemBuilder.Existing(TestRoster.Create()[0]) : null;

        await service.sendNotification(item, type, null, null, true);

        var batch = service.Batches.ShouldHaveSingleItem();
        batch.Tokens.ShouldBe(devices.Select(d => d.DeviceToken));
        batch.Data["notificationType"].ShouldBe(type.ToString());
        batch.Data["updateOnly"].ShouldBe("true");
        batch.Data.ContainsKey("itemId").ShouldBeFalse();
        batch.Notification.ShouldBeNull();
        batch.Android.ShouldBeNull();
        batch.Apns.ShouldBeNull();
    }

    [Fact]
    public async Task SendNotification_EmptyRegistry_SkipsTransport()
    {
        RegisterDevices(0);
        var service = new TestTransport(repository);

        await service.sendNotification(null, NotificationType.ScoreUpdated, null, null, true);

        service.Batches.ShouldBeEmpty();
        await repository.DidNotReceive().Save();
    }

    [Fact]
    public async Task SendNotification_MixedResults_RemovesOnlyUnregisteredDeviceAndReturnsNormally()
    {
        var devices = RegisterDevices(3);
        var service = new TestTransport(repository, null, MessagingErrorCode.Unregistered, MessagingErrorCode.Unavailable);

        await service.sendNotification(null, NotificationType.ScoreUpdated, null, null, true);

        service.Batches.ShouldHaveSingleItem().Tokens.ShouldBe(devices.Select(d => d.DeviceToken));
        repository.Received(1).DeleteDevice(Arg.Any<Device>());
        repository.Received().DeleteDevice(devices[1]);
        await repository.Received(1).Save();
    }

    [Fact]
    public async Task NotifySystemWideRefresh_HttpRequest_RequestsOneSilentDashboardEvent()
    {
        var notifications = new RecordingNotificationService(NotificationType.DashboardPulledToRefresh);
        var controller = new DashboardController(null, repository, Substitute.For<IStatusRepository>(),
            TestMapper.Create(), Substitute.For<IWeatherService>(), notifications,
            Substitute.For<IHostApplicationLifetime>(), NullLogger<DashboardController>.Instance);

        (await controller.NotifySystemWideRefresh()).ShouldBeOfType<OkResult>();

        notifications.Requests.ShouldHaveSingleItem().DataOnly.ShouldBeTrue();
        await repository.DidNotReceive().Save();
    }
}
