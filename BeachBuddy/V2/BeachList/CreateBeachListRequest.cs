#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BeachBuddy.V2.BeachList;

public sealed class CreateBeachListRequest
{
    public string? Name { get; init; }

    // MVC's web defaults accept quoted numbers. Only omission means one.
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public int? Quantity { get; init; } = 1;

    // Never bind an identity to the command, even when a client explicitly sends null.
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; init; }

    internal static bool IsIdentity(string field) =>
        field.StartsWith("requestedBy", StringComparison.OrdinalIgnoreCase) ||
        field.StartsWith("completedBy", StringComparison.OrdinalIgnoreCase) ||
        field.Equals("requester", StringComparison.OrdinalIgnoreCase) ||
        field.Equals("requesterId", StringComparison.OrdinalIgnoreCase);
}
