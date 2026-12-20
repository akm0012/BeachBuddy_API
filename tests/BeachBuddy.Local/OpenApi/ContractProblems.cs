using System.Text.Json.Nodes;
using Microsoft.OpenApi;

namespace BeachBuddy.Local.OpenApi;

internal static class ContractProblems
{
    internal static void AddTo(OpenApiDocument document)
    {
        var components = document.Components!;
        components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        components.Schemas.Add("V2Problem", new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            AdditionalPropertiesAllowed = false,
            Required = new HashSet<string> { "type", "title", "status", "code", "correlationId" },
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["type"] = new OpenApiSchema { Type = JsonSchemaType.String, Pattern = "^about:blank$" },
                ["title"] = new OpenApiSchema { Type = JsonSchemaType.String, MinLength = 1 },
                ["status"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Minimum = "400", Maximum = "599" },
                ["code"] = new OpenApiSchema { Type = JsonSchemaType.String, MinLength = 1 },
                ["correlationId"] = new OpenApiSchema { Type = JsonSchemaType.String, Pattern = "^[0-9a-f]{32}$" },
                ["detail"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["errors"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    AdditionalProperties = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Array, Items = new OpenApiSchema { Type = JsonSchemaType.String }
                    }
                }
            }
        });
        components.Responses ??= new Dictionary<string, IOpenApiResponse>();
        foreach (var (name, status, title, code) in new[]
        {
            ("InvalidRequest", 400, "Bad Request", "invalidRequest"),
            ("Unauthorized", 401, "Unauthorized", "authenticationRequired"),
            ("Forbidden", 403, "Forbidden", "forbidden"),
            ("NotFound", 404, "Not Found", "notFound"),
            ("Conflict", 409, "Conflict", "conflict"),
            ("PreconditionFailed", 412, "Precondition Failed", "preconditionFailed"),
            ("UnsupportedMediaType", 415, "Unsupported Media Type", "unsupportedMediaType"),
            ("InternalError", 500, "Internal Server Error", "internalError"),
            ("Unavailable", 503, "Service Unavailable", "serviceUnavailable")
        })
        {
            var example = new JsonObject
            {
                ["type"] = "about:blank", ["title"] = title, ["status"] = status,
                ["code"] = code, ["correlationId"] = "0123456789abcdef0123456789abcdef"
            };
            var response = new OpenApiResponse
            {
                Description = title,
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    ["application/problem+json"] = new()
                    {
                        Schema = new OpenApiSchemaReference("V2Problem", document),
                        Example = example
                    }
                }
            };
            if (status == 401)
            {
                example["detail"] = "no seagulls allowed in v2";
                response.Headers = new Dictionary<string, IOpenApiHeader>
                {
                    ["WWW-Authenticate"] = new OpenApiHeader
                    {
                        Required = true,
                        Schema = new OpenApiSchema { Type = JsonSchemaType.String, Pattern = "^Bearer$" },
                        Example = "Bearer"
                    }
                };
            }
            if (status == 503)
            {
                response.Headers = new Dictionary<string, IOpenApiHeader>
                {
                    ["Retry-After"] = new OpenApiHeader
                    {
                        Required = true, Schema = new OpenApiSchema { Type = JsonSchemaType.Integer }, Example = 30
                    }
                };
            }
            components.Responses.Add(name, response);
            foreach (var path in document.Paths!.Values)
                foreach (var operation in path.Operations!.Values)
                {
                    if (status is not (401 or 403 or 503))
                    {
                        if (operation.Responses!.ContainsKey(status.ToString()))
                            operation.Responses[status.ToString()] = new OpenApiResponseReference(name, document);
                        continue;
                    }
                    operation.Responses!.TryAdd(status.ToString(), new OpenApiResponseReference(name, document));
                }
        }
    }
}
