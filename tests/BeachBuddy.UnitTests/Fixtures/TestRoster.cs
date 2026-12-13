using BeachBuddy.Entities;
using BeachBuddy.Enums;
using BeachBuddy.UnitTests.Builders;

namespace BeachBuddy.UnitTests.Fixtures;

internal static class TestRoster
{
    public static readonly Guid UnknownMemberId = Guid.Parse("10000000-0000-0000-0000-000000000099");

    // Never share mutable users, scores or requests across tests.
    public static User[] Create() =>
    [
        UserBuilder.Build(1, SkinType.One),
        UserBuilder.Build(2, SkinType.Two),
        UserBuilder.Build(3, SkinType.Three),
        UserBuilder.Build(4, SkinType.Four),
        UserBuilder.Build(5, SkinType.Five),
        UserBuilder.Build(6, SkinType.Six)
    ];
}
