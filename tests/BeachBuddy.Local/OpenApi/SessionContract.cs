using System.Text.Json.Nodes;
using BeachBuddy.V2.Sessions;
using Microsoft.OpenApi;

namespace BeachBuddy.Local.OpenApi;

internal static class SessionContract
{
    internal static void AddTo(OpenApiDocument document)
    {
        var schemes = document.Components!.SecuritySchemes!;
        schemes["sessionProof"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey, In = ParameterLocation.Header, Name = PersonalSessions.Header,
            Description = "The private sessionProof issued at sign-in. Keep it on this installation."
        };
        foreach (var path in document.Paths!.Values)
        foreach (var operation in path.Operations!.Values)
        {
            if (operation.OperationId != "startPersonalSession")
            {
                operation.Security = [new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("bearer", document)] = [],
                    [new OpenApiSecuritySchemeReference("sessionProof", document)] = []
                }];
            }
            switch (operation.OperationId)
            {
                case "startPersonalSession":
                    operation.Summary = "Sign in on this device";
                    operation.Description = "Supply a Firebase ID token from phone verification within five minutes. " +
                        "Use each sign-in once. Save the returned sessionProof securely. No member ID or request body.";
                    SetExample(operation, true);
                    break;
                case "getPersonalSession":
                    operation.Summary = "Check the current session";
                    operation.Description = "Send the current Firebase ID token and this installation’s proof. " +
                        "Silent token renewal preserves the session.";
                    SetExample(operation, false);
                    break;
                case "endPersonalSession":
                    operation.Summary = "Sign out on this device";
                    operation.Description = "Revokes this installation only. Clear local credentials. A new sign-in requires fresh phone verification.";
                    break;
            }
        }
    }

    private static void SetExample(OpenApiOperation operation, bool grant)
    {
        var response = operation.Responses!["200"];
        var media = response.Content!["application/json"];
        var example = new JsonObject
        {
            ["sessionId"] = "20000000-0000-0000-0000-000000000001",
            ["memberId"] = "10000000-0000-0000-0000-000000000001",
            ["startedAt"] = "2026-06-01T12:00:00Z"
        };
        if (grant) example["sessionProof"] = "synthetic-example-only";
        media.Example = example;
        // MVC also advertises text/json and text/plain. V2 only writes JSON.
        foreach (var type in response.Content.Keys.Where(t => t != "application/json").ToArray())
            response.Content.Remove(type);
    }
}
