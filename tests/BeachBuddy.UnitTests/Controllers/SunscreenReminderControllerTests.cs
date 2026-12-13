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
    public async Task AddSunscreenReminder_KnownMember_QueuesBothOffsetsFromApplicationTime()
    {
        var member = TestRoster.Create()[3];
        var repository = Substitute.For<IBeachBuddyRepository>();
        repository.UserExists(member.Id).Returns(true);
        var clock = new ManualClock();
        var queue = new BackgroundTaskQueue(clock);
        var controller = new SunscreenReminderController(
            repository, queue, NullLogger<SunscreenReminderController>.Instance);

        var result = await controller.AddSunscreenReminder(member.Id);

        result.ShouldBeOfType<OkResult>();
        var cycle = queue.DequeueSunscreenReminders().ShouldHaveSingleItem();
        cycle.UserId.ShouldBe(member.Id);
        cycle.IsDryReminderTimeSeconds.ShouldBe(clock.Now.AddMinutes(20).ToUnixTimeSeconds());
        cycle.ReapplyReminderTimeSeconds.ShouldBe(clock.Now.AddMinutes(120).ToUnixTimeSeconds());
        cycle.HasIsDryReminderBeenSent.ShouldBeFalse();
        cycle.HasReapplyReminderBeenSent.ShouldBeFalse();
        queue.DequeueSunscreenReminders().ShouldBeEmpty();
    }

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
