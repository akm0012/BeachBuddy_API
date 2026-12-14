using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Scalar.AspNetCore;

namespace BeachBuddy.Local.OpenApi;

internal static class LocalDocumentation
{
    internal static void Map(IApplicationBuilder app, string json)
    {
        app.MapWhen(context => HttpMethods.IsGet(context.Request.Method) &&
            context.Request.Path.Value is V2Contract.DocumentPath or "/docs" or "/docs/" or
                "/docs/scalar.js" or "/docs/scalar.aspnetcore.js" or "/docs/favicon.svg",
            docs =>
            {
                docs.Use(async (context, next) =>
                {
                    context.Response.Headers.ContentSecurityPolicy =
                        "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
                        "img-src 'self' data:; font-src 'self' data:; worker-src 'self' blob:; frame-ancestors 'none'";
                    await next();
                });
                docs.UseRouting();
                docs.UseEndpoints(routes =>
                {
                    routes.MapGet(V2Contract.DocumentPath, () => Results.Text(json, "application/json"));
                    routes.MapScalarApiReference("/docs", options => options
                        .WithTitle(V2Contract.Title)
                        .AddDocument("v2", V2Contract.Title, V2Contract.DocumentPath)
                        .DisableDefaultFonts()
                        .DisableTelemetry()
                        .DisableAgent()
                        .DisableMcp()
                        .HideDeveloperTools()
                        .HideClientButton());
                });
            });
    }
}
