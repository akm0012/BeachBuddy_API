using BeachBuddy.Entities;
using BeachBuddy.Enums;

namespace BeachBuddy.UnitTests.Builders;

internal static class UserBuilder
{
    public static User Build(int number, SkinType skinType) => new()
    {
        Id = Guid.Parse($"10000000-0000-0000-0000-{number:D12}"),
        FirstName = "Member",
        LastName = $"Test{number}",
        SkinType = skinType
    };
}
