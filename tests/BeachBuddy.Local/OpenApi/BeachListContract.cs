using System.Text.Json.Nodes;
using Microsoft.OpenApi;

namespace BeachBuddy.Local.OpenApi;

internal static class BeachListContract
{
    internal static void AddTo(OpenApiDocument document)
    {
        // MVC also infers string input for numeric values. These fields are response-only integers.
        var board = document.Components!.Schemas!["BeachListBoard"].Properties!;
        board["revision"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int64", Minimum = "0" };
        board["timeZone"] = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create("America/New_York")] };
        var item = document.Components.Schemas["BeachListItem"].Properties!;
        item["version"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32", Minimum = "1" };
        item["quantity"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" };

        var read = document.Paths!["/api/v2/requests"].Operations![HttpMethod.Get];
        read.Summary = "Read the Beach List board";
        read.Description = "Requires beachList.read on a phone or shared tablet. Replace both sections together. " +
            "Open requests carry over. Completed items appear from New York midnight up to the next midnight, " +
            "exclusive. Each section is newest first, with ascending ID for ties. Missing members are null.";
        read.Parameters =
        [
            new OpenApiParameter
            {
                Name = "view", In = ParameterLocation.Query, Required = true,
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create("board")] },
                Example = "board"
            },
            new OpenApiParameter
            {
                Name = "If-None-Match", In = ParameterLocation.Header,
                Description = "Send the ETag from the last complete board for this session. Omit on first load.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }, Example = "W/\"board-a\""
            }
        ];
        var ok = (OpenApiResponse)read.Responses!["200"];
        var headers = new Dictionary<string, IOpenApiHeader>
        {
            ["ETag"] = new OpenApiHeader
            {
                Required = true, Description = "Opaque tag covering day, revision and all displayed fields.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }, Example = "W/\"board-b\""
            },
            ["Cache-Control"] = new OpenApiHeader
            {
                Required = true, Schema = new OpenApiSchema { Type = JsonSchemaType.String }, Example = "private, no-cache"
            }
        };
        ok.Headers = headers;
        ok.Content!["application/json"].Examples = new Dictionary<string, IOpenApiExample>
        {
            ["refreshed"] = Example("refreshed", "After two missed changes"),
            ["nextDay"] = Example("next-day", "Next morning, same revision"),
            ["open"] = Example("open", "Two towels requested"),
            ["empty"] = Example("empty", "Empty board")
        };
        read.Responses["304"] = new OpenApiResponse
        {
            Description = "Unchanged. Keep the saved board without decoding a body.", Headers = headers
        };
    }

    private static OpenApiExample Example(string name, string summary) => new()
    {
        Summary = summary,
        Value = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "Examples", "BeachList", $"board-{name}.json")))
    };
}
