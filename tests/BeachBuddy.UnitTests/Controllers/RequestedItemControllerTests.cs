using BeachBuddy.Controllers;
using BeachBuddy.Entities;
using BeachBuddy.Repositories;
using BeachBuddy.UnitTests.Builders;
using BeachBuddy.UnitTests.Fakes;
using BeachBuddy.UnitTests.Fixtures;
using Microsoft.AspNetCore.Mvc;

namespace BeachBuddy.UnitTests.Controllers;

public class RequestedItemControllerTests
{
    [Fact]
    public async Task CreateRequestedItem_UnknownRequester_ReturnsNotFoundWithoutWritingOrNotifying()
    {
        var request = RequestedItemBuilder.Build(TestRoster.UnknownMemberId);
        var repository = Substitute.For<IBeachBuddyRepository>();
        repository.UserExists(request.RequestedByUserId).Returns(false);
        var notifications = new RecordingNotificationService();
        var controller = new RequestedItemController(repository, TestMapper.Create(), notifications);

        var result = await controller.CreateRequestedItem(request);

        result.ShouldBeOfType<NotFoundObjectResult>();
        await repository.Received(1).UserExists(request.RequestedByUserId);
        await repository.DidNotReceive().AddRequestedItem(Arg.Any<RequestedItem>());
        await repository.DidNotReceive().Save();
        notifications.Requests.ShouldBeEmpty();
    }
}
