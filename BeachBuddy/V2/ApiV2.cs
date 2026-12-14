using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace BeachBuddy.V2;

internal static class ApiV2
{
    internal const string Prefix = "/api/v2";
    private const string Policy = "ApiV2";

    // No production handler until verified roster sessions are available.
    internal sealed class Access : IAuthorizationRequirement { }

    internal static void AddApiV2(this IServiceCollection services)
    {
        services.AddAuthorization(options => options.AddPolicy(Policy, policy =>
            policy.RequireAuthenticatedUser().AddRequirements(new Access())));
    }

    internal static async Task AuthorizeAsync(HttpContext context, Func<Task> next)
    {
        var authorization = context.RequestServices.GetRequiredService<IAuthorizationService>();
        var result = await authorization.AuthorizeAsync(context.User, context, Policy);
        if (result.Succeeded)
        {
            await next();
            return;
        }

        if (context.User.Identity?.IsAuthenticated == true)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.Headers.WWWAuthenticate = "Bearer";
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync("no seagulls allowed in v2", context.RequestAborted);
    }
}
