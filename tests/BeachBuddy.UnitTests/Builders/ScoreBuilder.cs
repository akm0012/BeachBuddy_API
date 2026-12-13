using BeachBuddy.Entities;

namespace BeachBuddy.UnitTests.Builders;

internal static class ScoreBuilder
{
    public static Score Build(User member, int wins, string game = "Paddleball") => new()
    {
        Id = Guid.Parse("20000000-0000-0000-0000-000000000001"),
        User = member,
        UserId = member.Id,
        Name = game,
        WinCount = wins
    };
}
