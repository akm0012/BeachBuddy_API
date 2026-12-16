using System.Text.Json;
using System.Text.Json.Nodes;
using BeachBuddy.V2.Sessions;
using Microsoft.OpenApi;

namespace BeachBuddy.Local.OpenApi;

internal static class MemberContract
{
    internal static void AddTo(OpenApiDocument document)
    {
        var me = Get(document, "/api/v2/me");
        me.Summary = "Show the signed-in member";
        me.Description = "The session determines the caller and permissions. Use this for a single profile. " +
            "If the roster is already loaded, match the session’s memberId there instead.";
        JsonContent(me).Examples = new Dictionary<string, IOpenApiExample>
        {
            ["personal"] = Caller(SessionMode.Personal),
            ["shared"] = Caller(SessionMode.Shared)
        };

        var members = Get(document, "/api/v2/members");
        members.Summary = "Load the roster";
        members.Description = "First names in case-insensitive alphabetical order, then stable ID. " +
            "Use the first initial when photoUrl is null or an image is missing.";
        var rows = new JsonArray();
        for (var number = 6; number > 0; number--)
            rows.Add(new JsonObject
            {
                ["id"] = Id(number), ["displayName"] = $"Member {7 - number}", ["photoUrl"] = PhotoUrl(number)
            });
        JsonContent(members).Example = rows;

        var photo = Get(document, "/api/v2/members/{id}/photo");
        photo.Summary = "Load a member photo";
        photo.Description = "Use the relative photoUrl on this API with the same credentials. " +
            "Returns JPEG bytes. A missing photo or member returns 404. Show the member’s initial in that case.";
        photo.Parameters!.OfType<OpenApiParameter>().Single(p => p.Name == "id").Example = Id(1);
        photo.Responses!["200"] = new OpenApiResponse
        {
            Description = "Member photo",
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["image/jpeg"] = new() { Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" } }
            }
        };
    }

    private static OpenApiOperation Get(OpenApiDocument document, string path) =>
        document.Paths![path].Operations![HttpMethod.Get];

    private static OpenApiMediaType JsonContent(OpenApiOperation operation)
    {
        var content = operation.Responses!["200"].Content!;
        var media = content["application/json"];
        content.Clear();
        content.Add("application/json", media);
        return media;
    }

    private static string Id(int number) => $"10000000-0000-0000-0000-{number:D12}";
    private static string? PhotoUrl(int number) => number == 1 ? $"/api/v2/members/{Id(number)}/photo" : null;

    private static OpenApiExample Caller(SessionMode mode) => new()
    {
        Summary = mode == SessionMode.Personal ? "Personal phone" : "Shared tablet",
        Value = new JsonObject
        {
            ["memberId"] = Id(1), ["displayName"] = "Member 6", ["photoUrl"] = PhotoUrl(1),
            ["mode"] = mode == SessionMode.Personal ? "personal" : "shared",
            ["capabilities"] = JsonSerializer.SerializeToNode(SessionCapabilities.For(mode))
        }
    };
}
