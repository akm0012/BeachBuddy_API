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
