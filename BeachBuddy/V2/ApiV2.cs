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

    // Covers policy failures and routing errors that never reach MVC.
    internal static async Task InvokeAsync(HttpContext context, Func<Task> next)
    {
        var response = context.Response;
        try
        {
            var authorization = context.RequestServices.GetRequiredService<IAuthorizationService>();
            var result = await authorization.AuthorizeAsync(context.User, context, Policy);
            if (result.Succeeded)
                await next();
            else
                response.StatusCode = context.User.Identity?.IsAuthenticated == true
                    ? StatusCodes.Status403Forbidden : StatusCodes.Status401Unauthorized;
        }
        catch (Exception error) when (!response.HasStarted && !context.RequestAborted.IsCancellationRequested)
        {
            response.Clear();
            response.StatusCode = error is BadHttpRequestException badRequest
                ? badRequest.StatusCode : StatusCodes.Status500InternalServerError;
        }

        if (!response.HasStarted && response.StatusCode >= 400)
            await V2Problems.WriteAsync(context, response.StatusCode);
    }
}
