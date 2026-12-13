using System;

namespace BeachBuddy;

// The application normally supplies this type in an untracked local file.
internal static class APIKeys
{
    private static string Disabled => throw new InvalidOperationException(
        "Unit tests must use a fake instead of reading application credentials.");

    public static string AppSecretHeader => Disabled;
    public static string OpenWeatherApiKey => Disabled;
    public static string OpenUVIndexApiKey => Disabled;
    public static string TwilioAccoutSid => Disabled;
    public static string TwilioAuthToken => Disabled;
    public static string TwilioFromNumber => Disabled;
}
