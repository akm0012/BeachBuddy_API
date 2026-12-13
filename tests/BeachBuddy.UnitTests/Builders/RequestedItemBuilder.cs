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
}
