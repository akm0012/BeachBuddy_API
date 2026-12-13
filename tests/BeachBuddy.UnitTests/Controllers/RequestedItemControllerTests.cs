using BeachBuddy.Controllers;
using BeachBuddy.Entities;
using BeachBuddy.Enums;
using BeachBuddy.Models.Dtos.RequestedItem;
using BeachBuddy.Repositories;
using BeachBuddy.UnitTests.Builders;
using BeachBuddy.UnitTests.Fakes;
using BeachBuddy.UnitTests.Fixtures;
using Microsoft.AspNetCore.Mvc;

namespace BeachBuddy.UnitTests.Controllers;

public class RequestedItemControllerTests
{
    private static readonly Guid MissingId = Guid.Parse("30000000-0000-0000-0000-000000000099");
    private static readonly DateTimeOffset PriorCompletion = new(2025, 6, 1, 13, 0, 0, TimeSpan.Zero);
    private readonly IBeachBuddyRepository repository = Substitute.For<IBeachBuddyRepository>();
    private readonly User requester = TestRoster.Create()[1];
    private readonly RecordingNotificationService notifications = new(NotificationType.RequestedItemCompleted);
    private readonly RequestedItemController controller;

    public RequestedItemControllerTests()
    {
        controller = new RequestedItemController(repository, TestMapper.Create(), notifications);
    }

    [Fact]
    public async Task CreateRequestedItem_KnownRequester_SavesAndReturnsOpenItemWithoutNotifying()
    {
        var request = RequestedItemBuilder.Build(requester.Id, "Umbrella", 3);
        repository.UserExists(requester.Id).Returns(true);
        RequestedItem? added = null;
        repository.AddRequestedItem(Arg.Do<RequestedItem>(item => added = item)).Returns(Task.CompletedTask);
        repository.Save().Returns(_ =>
        {
            // Simulate the store assigning an ID before the controller maps its response.
            added.ShouldNotBeNull().Id = Guid.Parse("30000000-0000-0000-0000-000000000002");
            return true;
        });

        var before = DateTimeOffset.UtcNow;
        var result = await controller.CreateRequestedItem(request);
        var after = DateTimeOffset.UtcNow;

        await repository.Received(1).UserExists(requester.Id);
        await repository.Received(1).AddRequestedItem(Arg.Any<RequestedItem>());
        await repository.Received(1).Save();
        var saved = added.ShouldNotBeNull();
        saved.RequestedByUserId.ShouldBe(requester.Id);
        saved.Name.ShouldBe("Umbrella");
        saved.Count.ShouldBe(3);
        saved.CreatedDateTime.Offset.ShouldBe(TimeSpan.Zero);
        saved.CreatedDateTime.ShouldBeInRange(before, after);
        saved.IsRequestCompleted.ShouldBeFalse();
        saved.CompletedDateTime.ShouldBeNull();
        AssertResponseMatches(result, saved);
        notifications.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task CreateRequestedItem_UnknownRequester_ReturnsNotFoundWithoutWritingOrNotifying()
    {
        var request = RequestedItemBuilder.Build(TestRoster.UnknownMemberId);
        repository.UserExists(request.RequestedByUserId).Returns(false);

        var result = await controller.CreateRequestedItem(request);

        result.ShouldBeOfType<NotFoundObjectResult>();
        await repository.Received(1).UserExists(request.RequestedByUserId);
        await AssertNoSideEffects();
    }

    [Theory]
    [InlineData("Chair", 0, "Chair", 2)]
    [InlineData(null, 5, "Towel", 5)]
    [InlineData("Chair", 5, "Chair", 5)]
    [InlineData(null, 0, "Towel", 2)]
    public async Task UpdateRequestedItem_OpenItem_AppliesEditsAndKeepsValuesForNullNameOrZeroCount(
        string? name, int count, string expectedName, int expectedCount)
    {
        var item = RequestedItemBuilder.Existing(requester);
        var changes = new UpdateRequestedItemDto { Name = name, Count = count };

        await UpdateAndVerifyWrite(item, changes);

        item.Name.ShouldBe(expectedName);
        item.Count.ShouldBe(expectedCount);
        item.IsRequestCompleted.ShouldBeFalse();
        item.CompletedDateTime.ShouldBeNull();
    }

    [Fact]
    public async Task UpdateRequestedItem_FirstCompletion_SetsUtcTimestampAndNotifies()
    {
        var item = RequestedItemBuilder.Existing(requester);
        var changes = new UpdateRequestedItemDto { IsRequestCompleted = true };

        var before = DateTimeOffset.UtcNow;
        await UpdateAndVerifyWrite(item, changes);
        var after = DateTimeOffset.UtcNow;

        item.IsRequestCompleted.ShouldBeTrue();
        var completedAt = item.CompletedDateTime.ShouldNotBeNull();
        completedAt.Offset.ShouldBe(TimeSpan.Zero);
        completedAt.ShouldBeInRange(before, after);
        item.Name.ShouldBe("Towel");
        item.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(null, "Towel")]
    [InlineData("Chair", "Chair")]
    public async Task UpdateRequestedItem_RepeatCompletion_PreservesTimestampAndNotifiesAgain(
        string? name, string expectedName)
    {
        var item = RequestedItemBuilder.Existing(requester, PriorCompletion);
        var changes = new UpdateRequestedItemDto { Name = name, IsRequestCompleted = true };

        await UpdateAndVerifyWrite(item, changes);

        item.Name.ShouldBe(expectedName);
        item.IsRequestCompleted.ShouldBeTrue();
        item.CompletedDateTime.ShouldBe(PriorCompletion);
    }

    // Legacy observation pending the reopening decision in #23.
    [Fact]
    public async Task UpdateRequestedItem_ReopenedItem_CurrentlyRetainsPriorCompletionTimestamp()
    {
        var item = RequestedItemBuilder.Existing(requester, PriorCompletion);

        await UpdateAndVerifyWrite(item, new UpdateRequestedItemDto { IsRequestCompleted = false });

        item.IsRequestCompleted.ShouldBeFalse();
        item.CompletedDateTime.ShouldBe(PriorCompletion);
    }

    [Fact]
    public async Task UpdateRequestedItem_UnknownId_ReturnsNotFoundWithoutWritingOrNotifying()
    {
        repository.GetRequestedItem(MissingId).Returns((RequestedItem?)null);
        var changes = new UpdateRequestedItemDto { IsRequestCompleted = true };

        var result = await controller.UpdateRequestedItem(MissingId, changes);

        result.ShouldBeOfType<NotFoundResult>();
        await repository.Received(1).GetRequestedItem(MissingId);
        await AssertNoSideEffects();
    }

    [Fact]
    public async Task DeleteItem_ExistingItem_DeletesAndReturnsNoContentWithoutNotifying()
    {
        var item = RequestedItemBuilder.Existing(requester);
        repository.GetRequestedItem(item.Id).Returns(item);

        var result = await controller.DeleteItem(item.Id);

        result.ShouldBeOfType<NoContentResult>();
        Received.InOrder(() =>
        {
            repository.DeleteRequestedItem(item);
            _ = repository.Save();
        });
        notifications.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task DeleteItem_UnknownId_ReturnsNotFoundWithoutWritingOrNotifying()
    {
        repository.GetRequestedItem(MissingId).Returns((RequestedItem?)null);

        var result = await controller.DeleteItem(MissingId);

        result.ShouldBeOfType<NotFoundResult>();
        await repository.Received(1).GetRequestedItem(MissingId);
        await AssertNoSideEffects();
    }

    private async Task UpdateAndVerifyWrite(RequestedItem item, UpdateRequestedItemDto changes)
    {
        var id = item.Id;
        var createdAt = item.CreatedDateTime;
        repository.GetRequestedItem(id).Returns(item);

        // Copy the values at save time so later mutations cannot mask a premature save.
        (string Name, int Count, bool Completed, DateTimeOffset? CompletedAt) saved = default;
        repository.Save().Returns(_ =>
        {
            notifications.Requests.ShouldBeEmpty();
            saved = (item.Name, item.Count, item.IsRequestCompleted, item.CompletedDateTime);
            return true;
        });

        var result = await controller.UpdateRequestedItem(id, changes);

        Received.InOrder(() =>
        {
            repository.UpdateRequestedItem(item);
            _ = repository.Save();
        });
        saved.ShouldBe((item.Name, item.Count, item.IsRequestCompleted, item.CompletedDateTime));
        item.Id.ShouldBe(id);
        item.RequestedByUserId.ShouldBe(requester.Id);
        item.CreatedDateTime.ShouldBe(createdAt);
        AssertResponseMatches(result, item);

        // Legacy observation pending #24. Edits, repeat completions and reopens also emit this event.
        var notification = notifications.Requests.ShouldHaveSingleItem();
        notification.Type.ShouldBe(NotificationType.RequestedItemCompleted);
        notification.DataOnly.ShouldBeTrue();
        notification.ItemId.ShouldBe(id);
    }

    private static void AssertResponseMatches(IActionResult result, RequestedItem item)
    {
        var response = result.ShouldBeOfType<OkObjectResult>().Value.ShouldBeOfType<RequestedItemDto>();
        response.Id.ShouldBe(item.Id);
        response.RequestedByUserId.ShouldBe(item.RequestedByUserId);
        if (item.RequestedByUser != null)
        {
            response.RequestedByUser.ShouldNotBeNull().Id.ShouldBe(item.RequestedByUser.Id);
        }
        response.Name.ShouldBe(item.Name);
        response.Count.ShouldBe(item.Count);
        response.CreatedDateTime.ShouldBe(item.CreatedDateTime);
        response.IsRequestCompleted.ShouldBe(item.IsRequestCompleted);
        response.CompletedDateTime.ShouldBe(item.CompletedDateTime);
    }

    private async Task AssertNoSideEffects()
    {
        await repository.DidNotReceive().AddRequestedItem(Arg.Any<RequestedItem>());
        repository.DidNotReceive().UpdateRequestedItem(Arg.Any<RequestedItem>());
        repository.DidNotReceive().DeleteRequestedItem(Arg.Any<RequestedItem>());
        await repository.DidNotReceive().Save();
        notifications.Requests.ShouldBeEmpty();
    }
}
