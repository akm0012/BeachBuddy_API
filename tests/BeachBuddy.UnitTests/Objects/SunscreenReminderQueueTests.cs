using BeachBuddy.Models;
using BeachBuddy.Objects;
using BeachBuddy.Services;
using BeachBuddy.UnitTests.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;

namespace BeachBuddy.UnitTests.Objects;

public class SunscreenReminderQueueTests
{
    private readonly ManualClock clock = new();
    private readonly SunscreenReminderQueue queue;

    public SunscreenReminderQueueTests()
    {
        queue = new SunscreenReminderQueue(NullLogger.Instance, clock);
    }

    private SunscreenReminder Schedule(Guid id)
    {
        var incoming = new BackgroundTaskQueue(clock);
        incoming.QueueSunscreenReminderForUser(id);
        var cycle = incoming.DequeueSunscreenReminders().ShouldHaveSingleItem();
        queue.AddReminder(cycle);
        return cycle;
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public void Poll_AtEachBoundary_OnlyReturnsDueStagesOnce(int secondsFromDue, bool due)
    {
        var start = clock.Now;
        var cycle = Schedule(TestRoster.Create()[0].Id);
        clock.Now = start.AddMinutes(20).AddSeconds(secondsFromDue);

        var dry = queue.GetSunscreenIsDryRemindersThatAreDue();

        dry.Count.ShouldBe(due ? 1 : 0);
        if (due) dry.Single().ShouldBeSameAs(cycle);
        cycle.HasIsDryReminderBeenSent.ShouldBe(due);
        cycle.HasReapplyReminderBeenSent.ShouldBeFalse();
        queue.GetSunscreenIsDryRemindersThatAreDue().ShouldBeEmpty();
        queue.GetSunscreenReapplyRemindersThatAreDue().ShouldBeEmpty();

        clock.Now = start.AddMinutes(120).AddSeconds(secondsFromDue);
        var reapply = queue.GetSunscreenReapplyRemindersThatAreDue();

        reapply.Count.ShouldBe(due ? 1 : 0);
        if (due) reapply.Single().ShouldBeSameAs(cycle);
        cycle.HasReapplyReminderBeenSent.ShouldBe(due);
        queue.GetSunscreenReapplyRemindersThatAreDue().ShouldBeEmpty();
    }

    [Fact]
    public void Poll_ReapplyBeforeDry_RemovesTheEntireCycle()
    {
        var cycle = Schedule(TestRoster.Create()[0].Id);
        clock.Now = clock.Now.AddMinutes(120);

        queue.GetSunscreenReapplyRemindersThatAreDue().ShouldHaveSingleItem().ShouldBeSameAs(cycle);

        cycle.HasIsDryReminderBeenSent.ShouldBeFalse();
        queue.GetSunscreenIsDryRemindersThatAreDue().ShouldBeEmpty();
    }

    [Fact]
    public void AddReminder_RescheduledMember_ReplacesBothStagesWithoutMovingAnotherMember()
    {
        var members = TestRoster.Create();
        var start = clock.Now;
        var original = Schedule(members[0].Id);
        var other = Schedule(members[1].Id);
        clock.Now = start.AddMinutes(5);
        var replacement = Schedule(members[0].Id);

        clock.Now = start.AddMinutes(20);
        queue.GetSunscreenIsDryRemindersThatAreDue().ShouldHaveSingleItem().ShouldBeSameAs(other);
        clock.Now = start.AddMinutes(25);
        queue.GetSunscreenIsDryRemindersThatAreDue().ShouldHaveSingleItem().ShouldBeSameAs(replacement);
        clock.Now = start.AddMinutes(120);
        queue.GetSunscreenReapplyRemindersThatAreDue().ShouldHaveSingleItem().ShouldBeSameAs(other);
        clock.Now = start.AddMinutes(125);
        queue.GetSunscreenReapplyRemindersThatAreDue().ShouldHaveSingleItem().ShouldBeSameAs(replacement);
        original.HasIsDryReminderBeenSent.ShouldBeFalse();
        original.HasReapplyReminderBeenSent.ShouldBeFalse();
    }
}
