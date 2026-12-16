#nullable enable
using System;
using System.IO;
using System.Text.RegularExpressions;

namespace BeachBuddy.V2.Members;

// Only the server's existing roster can select a file. Never follow a URL or expose the stored name.
internal sealed class MemberPhotos(string directory)
{
    private static readonly Regex StoredPath = new(
        @"\A/?StaticFiles/images/([a-zA-Z0-9_-]+\.jpe?g)\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    internal FileInfo? Find(string? storedPath)
    {
        if (storedPath == null) return null;
        var match = StoredPath.Match(storedPath);
        if (!match.Success) return null;

        var file = new FileInfo(Path.Combine(directory, match.Groups[1].Value));
        return file.Exists && !file.Attributes.HasFlag(FileAttributes.ReparsePoint) && file.Length > 0
            ? file : null;
    }

    internal string? Url(Guid id, string? storedPath) =>
        Find(storedPath) == null ? null : $"{ApiV2.Prefix}/members/{id:D}/photo";
}
