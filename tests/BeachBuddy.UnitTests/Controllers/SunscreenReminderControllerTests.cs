using BeachBuddy.Controllers;
using BeachBuddy.Repositories;
using BeachBuddy.Services;
using BeachBuddy.UnitTests.Fixtures;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace BeachBuddy.UnitTests.Controllers;

public class SunscreenReminderControllerTests
{
    [Fact]
    public async Task AddSunscreenReminder_UnknownMember_ReturnsNotFoundWithoutQueuing()
    {
        var repository = Substitute.For<IBeachBuddyRepository>();
        repository.UserExists(TestRoster.UnknownMemberId).Returns(false);
        var queue = new BackgroundTaskQueue();
        var controller = new SunscreenReminderController(
            repository, queue, NullLogger<SunscreenReminderController>.Instance);

        var result = await controller.AddSunscreenReminder(TestRoster.UnknownMemberId);

        result.ShouldBeOfType<NotFoundResult>();
        await repository.Received(1).UserExists(TestRoster.UnknownMemberId);
        queue.DequeueSunscreenReminders().ShouldBeEmpty();
    }
}
