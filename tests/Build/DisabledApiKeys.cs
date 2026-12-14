using System;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("BeachBuddy.IntegrationTests")]
[assembly: InternalsVisibleTo("BeachBuddy.Local")]
[assembly: InternalsVisibleTo("BeachBuddy.UnitTests")]

namespace BeachBuddy;

// The application normally supplies this type in an untracked local file.
internal static class APIKeys
{
    private static string Disabled => throw new InvalidOperationException(
        "Unit tests must use a fake instead of reading application credentials.");

    // Both sides of the in-process HTTP test use a fresh, test-only value.
    public static string AppSecretHeader { get; } = Guid.NewGuid().ToString("N");
    public static string OpenWeatherApiKey => Disabled;
    public static string OpenUVIndexApiKey => Disabled;
    public static string TwilioAccoutSid => Disabled;
    public static string TwilioAuthToken => Disabled;
    public static string TwilioFromNumber => Disabled;
}
