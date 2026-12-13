using BeachBuddy.Entities;
using BeachBuddy.Models.Dtos.RequestedItem;

namespace BeachBuddy.UnitTests.Builders;

internal static class RequestedItemBuilder
{
    public static AddRequestedItemDto Build(Guid requesterId, string name = "Towel", int count = 2) => new()
    {
        RequestedByUserId = requesterId,
        Name = name,
        Count = count
    };

    public static RequestedItem Existing(User requester, DateTimeOffset? completedAt = null) => new()
    {
        Id = Guid.Parse("30000000-0000-0000-0000-000000000001"),
        Name = "Towel",
        Count = 2,
        RequestedByUser = requester,
        RequestedByUserId = requester.Id,
        CreatedDateTime = new DateTimeOffset(2025, 6, 1, 12, 0, 0, TimeSpan.Zero),
        IsRequestCompleted = completedAt.HasValue,
        CompletedDateTime = completedAt
    };
}
