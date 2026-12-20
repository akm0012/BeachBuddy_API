using System.Text.Json;
using System.Text.Json.Serialization;
using BeachBuddy.V2;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace BeachBuddy.Local.OpenApi;

internal static class V2Contract
{
    internal const string DocumentPath = "/openapi/v2.json";
    internal const string Title = "Beach Buddy API V2";

    // Discover production MVC metadata without starting a server, loading app settings or constructing controllers.
    internal static async Task<string> GenerateAsync()
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(Startup).Assembly.GetName().Name,
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = "Testing"
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddControllers();
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, false)));
        builder.Services.AddOpenApi("v2", options =>
        {
            options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
            options.ShouldInclude = description =>
                description.ActionDescriptor is ControllerActionDescriptor action && IsMobileAction(action);
        });
        await using var app = builder.Build();
        app.MapControllers();

        var provider = app.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v2");
        var document = await provider.GetOpenApiDocumentAsync(CancellationToken.None);
        document.Info = new OpenApiInfo
        {
            Title = Title,
            Version = "v2",
            Description = "HTTP contract for Android V3 and SwiftUI. Local probes and legacy routes are excluded." +
                (document.Paths is { Count: > 0 } ? "" : " No V2 operations have shipped yet.")
        };
        document.Servers = [new OpenApiServer { Url = "/" }];
        document.Paths ??= new OpenApiPaths();
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
        {
            ["bearer"] = new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", Description = "Firebase ID token from phone sign-in." }
        };
        document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("bearer", document)] = [] }];
        SessionContract.AddTo(document);
        MemberContract.AddTo(document);
        ContractProblems.AddTo(document);
        BeachListContract.AddTo(document);
        var json = (await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1)).ReplaceLineEndings("\n");
        ContractChecks.Validate(json, Routes(((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()));
        return json;
    }

    private static bool IsMobileAction(ControllerActionDescriptor action) =>
        action.ControllerTypeInfo.Assembly == typeof(Startup).Assembly &&
        typeof(ApiV2Controller).IsAssignableFrom(action.ControllerTypeInfo);

    // Use mapped endpoints independently of ApiExplorer. A hidden action must not disappear silently.
    internal static IEnumerable<string> Routes(IEnumerable<RouteEndpoint> endpoints)
    {
        foreach (var endpoint in endpoints)
        {
            var action = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>();
            if (action == null || !IsMobileAction(action)) continue;
            var path = "/" + string.Join("/", endpoint.RoutePattern.PathSegments.Select(segment =>
                string.Concat(segment.Parts.Select(part => part switch
                {
                    RoutePatternParameterPart parameter => "{" + parameter.Name + "}",
                    RoutePatternLiteralPart literal => literal.Content,
                    RoutePatternSeparatorPart separator => separator.Content,
                    _ => throw new InvalidDataException("Unknown V2 route part.")
                }))));
            var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
            if (methods is not { Count: > 0 }) throw new InvalidDataException($"Missing HTTP method for {path}.");
            foreach (var method in methods) yield return $"{method.ToUpperInvariant()} {path}";
        }
    }
}
