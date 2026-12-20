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

        var operations = document.Paths!["/api/v2/requests"].Operations!;
        DescribeCreate(document, operations[HttpMethod.Post]);
        DescribeBoard(operations[HttpMethod.Get]);
        var itemOperations = document.Paths["/api/v2/requests/{id}"].Operations!;
        DescribeCorrections(document, itemOperations[HttpMethod.Patch], itemOperations[HttpMethod.Delete]);
        DescribeCompletion(document.Paths["/api/v2/requests/{id}/completion"].Operations![HttpMethod.Put]);
    }

    // Extension data exists only to reject unexpected fields. A partial edit has no defaults.
    private static OpenApiSchema WriteFields(bool edit) => new()
    {
        Type = JsonSchemaType.Object, MinProperties = 1, AdditionalPropertiesAllowed = false,
        Required = edit ? null : new HashSet<string> { "name" },
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["name"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String, MinLength = 1, Pattern = @"\S",
                Description = "1–50 UTF-16 units after trimming outer whitespace. Interior spaces are preserved."
            },
            ["quantity"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Integer, Minimum = "1", Maximum = "99", Default = edit ? null : JsonValue.Create(1)
            }
        }
    };

    private static void DescribeCorrections(OpenApiDocument document, OpenApiOperation edit, OpenApiOperation remove)
    {
        const string policy = " A phone or shared tablet can change any member’s open request by ID. " +
            "No query parameters. Missing or removed returns 404, completed returns 409, stale open item returns 412. " +
            "Refresh and confirm again before sending a new version.";
        edit.Summary = "Edit an open Beach List request";
        edit.Description = "Requires beachList.edit. Send name, quantity or both. Omitted fields keep their values. " +
            "Nulls fail validation. The original requester and creation time stay the same." + policy;
        remove.Summary = "Remove an open Beach List request";
        remove.Description = "Requires beachList.delete. Confirm removal on the client first. Send no body." + policy;
        foreach (var operation in new[] { edit, remove })
        {
            var parameters = operation.Parameters!;
            parameters.OfType<OpenApiParameter>().Single(p => p.Name == "id").Example =
                "30000000-0000-0000-0000-000000000011";
            parameters.Add(new OpenApiParameter
            {
                Name = "If-Match", In = ParameterLocation.Header, Required = true,
                Description = "One quoted item version. Weak board tags, wildcards and lists return 400.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Pattern = "^\"[1-9][0-9]*\"$" },
                Example = operation == edit ? "\"1\"" : "\"2\""
            });
        }

        document.Components!.Schemas!["EditBeachListRequest"] = WriteFields(edit: true);
        edit.RequestBody = new OpenApiRequestBody
        {
            Required = true,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["application/json"] = new()
                {
                    Schema = new OpenApiSchemaReference("EditBeachListRequest", document),
                    Examples = new Dictionary<string, IOpenApiExample>
                    {
                        ["ice"] = Example("edit-ice", "Change only the quantity")
                    }
                }
            }
        };
        var ok = (OpenApiResponse)edit.Responses!["200"];
        ok.Description = "Current item. An unchanged edit keeps the same version and emits no event.";
        ok.Headers = new Dictionary<string, IOpenApiHeader>
        {
            ["ETag"] = new OpenApiHeader
            {
                Required = true, Description = "Strong item version after the edit.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }, Example = "\"2\""
            }
        };
        ok.Content!["application/json"].Examples = new Dictionary<string, IOpenApiExample>
        {
            ["ice"] = Example("ice-edited", "Member 6 corrected Member 5’s quantity")
        };
        edit.Responses["400"] = InvalidFields(document, "Missing or invalid If-Match, empty patch or unexpected field (invalidRequest).");
        remove.Responses!["204"] = new OpenApiResponse
        {
            Description = "Removed from the board. The record is retained. A repeat returns 404."
        };
    }

    private static void DescribeCompletion(OpenApiOperation complete)
    {
        complete.Summary = "Complete a Beach List request";
        complete.Description = "Requires beachList.complete on a phone or shared tablet. Send no body or query. " +
            "The first check-off preserves the requester and records the signed-in member and UTC time. " +
            "Retry with the same ID and observed version. A completed item returns 200 even if another device won. " +
            "For an edited open item (412), refresh and confirm the changes before trying again. " +
            "A missing or removed request returns 404. A legacy completion missing its time returns 409.";
        var parameters = complete.Parameters!;
        parameters.OfType<OpenApiParameter>().Single(p => p.Name == "id").Example =
            "30000000-0000-0000-0000-000000000010";
        parameters.Add(new OpenApiParameter
        {
            Name = "X-Beach-Item-Version", In = ParameterLocation.Header, Required = true,
            Description = "Send the item's version as one unquoted positive integer. Keep it on retries.",
            Schema = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32", Minimum = "1" },
            Example = 1
        });
        var ok = (OpenApiResponse)complete.Responses!["200"];
        ok.Description = "Completed item. Repeated check-offs preserve the first completion and cause no new event.";
        ok.Content!["application/json"].Examples = new Dictionary<string, IOpenApiExample>
        {
            ["towels"] = Example("towels-completed", "Member 5 checked off Member 6’s towels")
        };
    }

    private static void DescribeBoard(OpenApiOperation read)
    {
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
            ["refreshed"] = Example("board-refreshed", "After two missed changes"),
            ["nextDay"] = Example("board-next-day", "Next morning, same revision"),
            ["open"] = Example("board-open", "Two towels requested"),
            ["empty"] = Example("board-empty", "Empty board")
        };
        read.Responses["304"] = new OpenApiResponse
        {
            Description = "Unchanged. Keep the saved board without decoding a body.", Headers = headers
        };
    }

    private static void DescribeCreate(OpenApiDocument document, OpenApiOperation create)
    {
        create.Summary = "Create a Beach List request";
        create.Description = "Requires beachList.create on a phone or shared tablet. The session supplies the requester. " +
            "Supplying an identity returns 403. Within 24 hours of creation the same member and key replay the original " +
            "201 for the same trimmed name and effective quantity. Changed input returns 409. Refresh the board for " +
            "current state. Confirm a new submission before using a fresh key.";
        create.Parameters =
        [
            new OpenApiParameter
            {
                Name = "Idempotency-Key", In = ParameterLocation.Header, Required = true,
                Description = "Generate one nonzero lowercase UUID per submission. Save it with the body before sending.",
                Schema = new OpenApiSchema
                {
                    Type = JsonSchemaType.String, Format = "uuid",
                    Pattern = "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$"
                },
                Example = "50000000-0000-0000-0000-000000000001"
            }
        ];

        document.Components!.Schemas!["CreateBeachListRequest"] = WriteFields(edit: false);
        create.RequestBody = new OpenApiRequestBody
        {
            Required = true,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["application/json"] = new()
                {
                    Schema = new OpenApiSchemaReference("CreateBeachListRequest", document),
                    Examples = new Dictionary<string, IOpenApiExample>
                    {
                        ["towels"] = Example("create-towels", "Phone requests two towels"),
                        ["ice"] = Example("create-ice", "Tablet omits quantity")
                    }
                }
            }
        };
        var created = (OpenApiResponse)create.Responses!["201"];
        created.Description = "Original open item, including on a retry. Refresh via the board.";
        created.Headers = new Dictionary<string, IOpenApiHeader>
        {
            ["Location"] = new OpenApiHeader
            {
                Required = true, Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uri-reference" },
                Example = "/api/v2/requests/30000000-0000-0000-0000-000000000010"
            },
            ["ETag"] = new OpenApiHeader
            {
                Required = true, Description = "Strong item version. Keep separate from the weak board tag.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }, Example = "\"1\""
            }
        };
        created.Content!["application/json"].Examples = new Dictionary<string, IOpenApiExample>
        {
            ["towels"] = Example("towels-open", "Two towels from Member 6"),
            ["ice"] = Example("ice-open", "One ice request from Member 5")
        };
        create.Responses["400"] = InvalidFields(document, "Invalid key or unexpected field (invalidRequest). The key remains available.");
    }

    private static OpenApiResponse InvalidFields(OpenApiDocument document, string description) =>
        new OpenApiResponse
        {
            Description = description + " Malformed JSON or incompatible types return invalidJson. " +
                "Invalid names or quantities return validationFailed.",
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["application/problem+json"] = new()
                {
                    Schema = new OpenApiSchemaReference("V2Problem", document),
                    Example = Example("validation-failed", "Blank name and quantity 100").Value
                }
            }
        };

    private static OpenApiExample Example(string name, string summary) => new()
    {
        Summary = summary,
        Value = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "Examples", "BeachList", $"{name}.json")))
    };
}
