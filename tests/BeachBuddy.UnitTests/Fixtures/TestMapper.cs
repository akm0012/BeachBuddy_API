using AutoMapper;
using BeachBuddy.Profiles;

namespace BeachBuddy.UnitTests.Fixtures;

internal static class TestMapper
{
    public static IMapper Create() => new MapperConfiguration(config =>
    {
        config.AddProfile<ScoreProfile>();
        config.AddProfile<RequestedItemProfile>();
        config.AddProfile<UserProfile>();
        config.AddProfile<UvProfile>();
    }).CreateMapper();
}
