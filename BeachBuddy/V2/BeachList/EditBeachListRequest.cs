#nullable enable
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BeachBuddy.V2.BeachList;

public sealed class EditBeachListRequest
{
    // A missing property keeps the stored value. A supplied null must fail validation.
    internal bool HasName { get; private set; }
    internal bool HasQuantity { get; private set; }

    public string? Name
    {
        get;
        init { HasName = true; field = value; }
    }

    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public int? Quantity
    {
        get;
        init { HasQuantity = true; field = value; }
    }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; init; }
}
