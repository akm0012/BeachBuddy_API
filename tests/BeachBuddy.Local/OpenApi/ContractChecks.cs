using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Microsoft.OpenApi;

namespace BeachBuddy.Local.OpenApi;

// Check the serialized artifact that clients receive, independently of the generator.
internal static class ContractChecks
{
    internal static void Validate(string json, IEnumerable<string> routes)
    {
        var parsed = OpenApiDocument.Parse(json, "json");
        if (parsed.Document == null || parsed.Diagnostic?.Errors.Count > 0)
            throw new InvalidDataException("Invalid OpenAPI document. " + string.Join("\n", parsed.Diagnostic!.Errors));

        var root = JsonNode.Parse(json)!.AsObject();
        var components = root["components"] ?? throw new InvalidDataException("Missing V2 components.");
        if (root["openapi"]?.ToString().StartsWith("3.1.") != true || root["info"]?["version"]?.ToString() != "v2")
            throw new InvalidDataException("Expected an OpenAPI 3.1 contract for v2.");
        var bearer = components["securitySchemes"]?["bearer"];
        if (bearer?["type"]?.ToString() != "http" || bearer["scheme"]?.ToString() != "bearer")
            throw new InvalidDataException("Expected an HTTP bearer security scheme.");
        var proof = components["securitySchemes"]?["sessionProof"];
        if (proof?["type"]?.ToString() != "apiKey" || proof["in"]?.ToString() != "header" ||
            proof["name"]?.ToString() != "X-Beach-Session")
            throw new InvalidDataException("Missing installation proof header.");
        CheckSecurity(root["security"], false);

        var definitions = components["schemas"]?.ToJsonString() ?? throw new InvalidDataException("Missing schemas.");
        var responses = components["responses"] ?? throw new InvalidDataException("Missing shared responses.");
        CheckResponse("401", responses["Unauthorized"], definitions);
        CheckResponse("403", responses["Forbidden"], definitions);
        CheckResponse("503", responses["Unavailable"], definitions);

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var documented = new List<string>();
        foreach (var (path, item) in root["paths"]!.AsObject())
        {
            if (!path.StartsWith("/api/v2/", StringComparison.Ordinal))
                throw new InvalidDataException($"Unexpected path {path}.");
            foreach (var (method, operation) in item!.AsObject())
            {
                if (method is "parameters" or "summary" or "description" or "servers") continue;
                var route = $"{method.ToUpperInvariant()} {path}";
                documented.Add(route);
                var id = operation!["operationId"]?.ToString();
                if (string.IsNullOrWhiteSpace(id) || !ids.Add(id))
                    throw new InvalidDataException($"Missing or duplicate operationId for {route}.");
                CheckSecurity(operation.AsObject().ContainsKey("security") ? operation["security"] : root["security"],
                    route != "POST /api/v2/sessions");
                if (operation["requestBody"] is { } body)
                    CheckMedia(Resolve(body, components, "requestBodies")?["content"], "application/json", definitions);
                var statuses = operation["responses"]!.AsObject();
                if (!statuses.Any(s => s.Key.StartsWith('2')) || !statuses.ContainsKey("401") || !statuses.ContainsKey("403") || !statuses.ContainsKey("503"))
                    throw new InvalidDataException($"{route} needs success and access responses.");
                foreach (var (status, response) in statuses)
                {
                    var resolved = Resolve(response, components, "responses");
                    if (route == "GET /api/v2/members/{id}/photo" && status == "200")
                    {
                        var content = resolved?["content"]?.AsObject();
                        if (content?.Count != 1 || content["image/jpeg"]?["schema"]?["format"]?.ToString() != "binary")
                            throw new InvalidDataException("A member photo must be a binary JPEG.");
                        continue;
                    }
                    CheckResponse(status, resolved, definitions);
                }
            }
        }
        if (!documented.Order(StringComparer.Ordinal).SequenceEqual(routes.Order(StringComparer.Ordinal)))
            throw new InvalidDataException("OpenAPI methods and paths differ from the mapped V2 routes.");
    }

    private static JsonNode? Resolve(JsonNode? node, JsonNode components, string section)
    {
        if (node?["$ref"] is not { } reference) return node;
        var prefix = $"#/components/{section}/";
        var key = reference.ToString();
        if (!key.StartsWith(prefix, StringComparison.Ordinal))
            throw new InvalidDataException($"Expected a local {section} reference.");
        return components[section]?[key[prefix.Length..]];
    }

    private static void CheckSecurity(JsonNode? security, bool requireProof)
    {
        if (security is not JsonArray { Count: 1 } || security[0] is not JsonObject requirements ||
            requirements.Count != (requireProof ? 2 : 1) || requirements["bearer"] is not JsonArray { Count: 0 } ||
            (requireProof && requirements["sessionProof"] is not JsonArray { Count: 0 }))
            throw new InvalidDataException("V2 operations require bearer access.");
    }

    private static void CheckResponse(string status, JsonNode? response, string definitions)
    {
        if (response == null) throw new InvalidDataException($"Missing response for {status}.");
        if (status.Length != 3 || !int.TryParse(status, out var number) || number is < 200 or > 599)
            throw new InvalidDataException($"Unexpected response status {status}.");
        var header = status switch
        {
            "201" => "Location",
            "304" => "ETag",
            "401" => "WWW-Authenticate",
            "405" => "Allow",
            "429" or "503" => "Retry-After",
            _ => null
        };
        if (header != null)
        {
            var value = response["headers"]?[header] ?? throw new InvalidDataException($"{status} needs {header}.");
            CheckExample(value["schema"], value["example"], definitions);
            if (status == "401" && value["example"]?.ToString() != "Bearer")
                throw new InvalidDataException("Missing Bearer challenge.");
        }

        if (status is "204" or "304")
        {
            if (response["content"] != null) throw new InvalidDataException($"{status} must be bodyless.");
            return;
        }
        var media = number >= 400 ? "application/problem+json" : "application/json";
        var example = CheckMedia(response["content"], media, definitions);
        if (number >= 400 && (response["content"]![media]!["schema"]?["$ref"]?.ToString() != "#/components/schemas/V2Problem" ||
            example["status"]?.GetValue<int>() != number ||
            string.IsNullOrWhiteSpace(example["code"]?.ToString()) || example["correlationId"] == null))
            throw new InvalidDataException($"Expected a matching Problem Details example for {status}.");
    }

    private static JsonNode CheckMedia(JsonNode? content, string type, string definitions)
    {
        var media = content?[type] ?? throw new InvalidDataException($"Expected {type} content.");
        if (media["examples"] is JsonObject { Count: > 0 } examples)
        {
            foreach (var (_, example) in examples)
                CheckExample(media["schema"], example?["value"], definitions);
            return examples.First().Value!["value"]!;
        }
        return CheckExample(media["schema"], media["example"], definitions);
    }

    internal static JsonNode CheckExample(JsonNode? schema, JsonNode? example, string definitions)
    {
        if (schema is not JsonObject { Count: > 0 } || example == null)
            throw new InvalidDataException("Expected a schema and a synthetic example.");
        // Evaluate OpenAPI 3.1 schemas with their local component references in a single JSON Schema document.
        var source = $$"""{"$defs":{{definitions}},"allOf":[{{schema.ToJsonString()}}]}""";
        var validator = JsonSchema.FromText(source.Replace("#/components/schemas/", "#/$defs/"));
        var result = validator.Evaluate(JsonSerializer.SerializeToElement(example),
            new EvaluationOptions { RequireFormatValidation = true });
        if (!result.IsValid)
            throw new InvalidDataException("The synthetic example does not match its schema.");
        return example;
    }
}
