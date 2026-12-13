using BeachBuddy.Controllers;
using BeachBuddy.Entities;
using BeachBuddy.Enums;
using BeachBuddy.Models.Dtos.Score;
using BeachBuddy.Repositories;
using BeachBuddy.UnitTests.Builders;
using BeachBuddy.UnitTests.Fakes;
using BeachBuddy.UnitTests.Fixtures;
using Microsoft.AspNetCore.Mvc;

namespace BeachBuddy.UnitTests.Controllers;

public class ScoresControllerTests
{
    private readonly IBeachBuddyRepository repository = Substitute.For<IBeachBuddyRepository>();

    [Fact]
    public async Task CreateScore_SixMembers_SavesOneZeroWinRowPerMemberThenNotifiesOnce()
    {
        var members = TestRoster.Create();
        repository.GetUsers().Returns(members);
        var notifications = new RecordingNotificationService(NotificationType.ScoreUpdated);
        var controller = new ScoresController(repository, notifications, TestMapper.Create());
        var added = new List<Score>();
        repository.AddScore(Arg.Do<Score>(added.Add)).Returns(Task.CompletedTask);
        repository.Save().Returns(_ =>
        {
            added.Count.ShouldBe(6);
            notifications.Requests.ShouldBeEmpty();
            return true;
        });

        var result = await controller.CreateScore(new AddScoreDto { Name = "Paddleball" });

        result.ShouldBeOfType<OkResult>();
        await repository.Received(1).Save();
        added.Select(s => s.Id).Distinct().Count().ShouldBe(6);
        foreach (var member in members)
        {
            var score = added.Single(s => s.UserId == member.Id);
            score.Id.ShouldNotBe(Guid.Empty);
            score.Name.ShouldBe("Paddleball");
            score.WinCount.ShouldBe(0);
            score.User.ShouldBeSameAs(member);
            member.Scores.ShouldHaveSingleItem().ShouldBeSameAs(score);
        }
        notifications.Requests.ShouldHaveSingleItem().DataOnly.ShouldBeTrue();
    }

    [Fact]
    public async Task UpdateScore_SameTotalSubmittedTwice_SavesFiveBothTimesAndNotifiesTwice()
    {
        var member = TestRoster.Create()[2];
        var storedWins = 3;
        var id = ScoreBuilder.Build(member, storedWins).Id;
        // Each request reads a fresh copy of the last saved total.
        repository.GetScore(id).Returns(_ => ScoreBuilder.Build(member, storedWins));
        Score? pending = null;
        repository.When(r => r.UpdateScore(Arg.Any<Score>())).Do(call => pending = call.Arg<Score>());
        repository.Save().Returns(_ =>
        {
            storedWins = pending.ShouldNotBeNull().WinCount;
            pending = null;
            return true;
        });
        var notifications = new RecordingNotificationService(NotificationType.ScoreUpdated);
        var controller = new ScoresController(repository, notifications, TestMapper.Create());

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var result = await controller.UpdateScore(id, new UpdateScoreDto { WinCount = 5 });

            result.ShouldBeOfType<NoContentResult>();
            storedWins.ShouldBe(5);
            notifications.Requests.Count.ShouldBe(attempt);
        }
        await repository.Received(2).Save();
        notifications.Requests.ShouldAllBe(request => request.DataOnly);
    }

    [Fact]
    public async Task UpdateScore_NotificationFails_PropagatesFailureAfterSavingNewTotal()
    {
        var score = ScoreBuilder.Build(TestRoster.Create()[0], wins: 3);
        repository.GetScore(score.Id).Returns(score);
        var storedWins = score.WinCount;
        repository.Save().Returns(_ =>
        {
            storedWins = score.WinCount;
            return true;
        });
        var failure = new InvalidOperationException("Synthetic push failure");
        var notifications = new RecordingNotificationService(NotificationType.ScoreUpdated, failure);
        var controller = new ScoresController(repository, notifications, TestMapper.Create());

        var error = await Should.ThrowAsync<InvalidOperationException>(
            () => controller.UpdateScore(score.Id, new UpdateScoreDto { WinCount = 5 }));

        error.ShouldBeSameAs(failure);
        storedWins.ShouldBe(5);
        await repository.Received(1).Save();
        notifications.Requests.ShouldHaveSingleItem().DataOnly.ShouldBeTrue();
    }

    [Fact]
    public async Task UpdateScore_UnknownScore_ReturnsNotFoundWithoutWritingOrNotifying()
    {
        var missingId = Guid.Parse("20000000-0000-0000-0000-000000000099");
        repository.GetScore(missingId).Returns((Score?)null);
        var notifications = new RecordingNotificationService();
        var controller = new ScoresController(repository, notifications, TestMapper.Create());

        var result = await controller.UpdateScore(missingId, new UpdateScoreDto { WinCount = 5 });

        result.ShouldBeOfType<NotFoundResult>();
        await repository.Received(1).GetScore(missingId);
        repository.DidNotReceive().UpdateScore(Arg.Any<Score>());
        await repository.DidNotReceive().Save();
        notifications.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task UpdateScore_NegativeWins_ReturnsBadRequestWithoutWritingOrNotifying()
    {
        var score = ScoreBuilder.Build(TestRoster.Create()[0], wins: 3);
        repository.GetScore(score.Id).Returns(score);
        var notifications = new RecordingNotificationService();
        var controller = new ScoresController(repository, notifications, TestMapper.Create());

        var result = await controller.UpdateScore(score.Id, new UpdateScoreDto { WinCount = -1 });

        result.ShouldBeOfType<BadRequestObjectResult>();
        score.WinCount.ShouldBe(3);
        repository.DidNotReceive().UpdateScore(Arg.Any<Score>());
        await repository.DidNotReceive().Save();
        notifications.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task UpdateScore_ValidWins_SavesAbsoluteCountBeforeNotifyingAndReturnsNoContent(int wins)
    {
        var member = TestRoster.Create()[1];
        var score = ScoreBuilder.Build(member, wins: 3);
        repository.GetScore(score.Id).Returns(score);
        var notifications = new RecordingNotificationService(NotificationType.ScoreUpdated);
        int? savedWins = null;
        repository.Save().Returns(_ =>
        {
            notifications.Requests.ShouldBeEmpty();
            savedWins = score.WinCount;
            return true;
        });
        var controller = new ScoresController(repository, notifications, TestMapper.Create());

        var result = await controller.UpdateScore(score.Id, new UpdateScoreDto { WinCount = wins });

        result.ShouldBeOfType<NoContentResult>();
        score.UserId.ShouldBe(member.Id);
        repository.Received(1).UpdateScore(score);
        await repository.Received(1).Save();
        savedWins.ShouldBe(wins);
        var notification = notifications.Requests.ShouldHaveSingleItem();
        notification.Type.ShouldBe(NotificationType.ScoreUpdated);
        notification.DataOnly.ShouldBeTrue();
        notification.ItemId.ShouldBeNull();
    }
}
