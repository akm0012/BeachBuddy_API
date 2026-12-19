using System;
using System.IO;
using System.Threading.Tasks;
using BeachBuddy.V2.BeachList;
using BeachBuddy.V2.Members;
using BeachBuddy.V2.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace BeachBuddy.V2;

internal static class ApiV2
{
    internal const string Prefix = "/api/v2";
    private const string Policy = "ApiV2";

    internal sealed class Access : AuthorizationHandler<Access, HttpContext>, IAuthorizationRequirement
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, Access requirement, HttpContext http)
        {
            if (http.Features.Get<SessionAccess>() != null) context.Succeed(requirement);
            return Task.CompletedTask;
        }
    }

    internal static void AddApiV2(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPhoneVerifier, FirebasePhoneVerifier>();
        services.AddScoped<RosterSessions>();
        services.AddSingleton(sp => new MemberPhotos(Path.Combine(
            sp.GetRequiredService<IWebHostEnvironment>().ContentRootPath, "MyStaticFiles", "images")));
        services.AddScoped<BeachListStore>();
        services.AddAuthorization(options =>
        {
            options.AddPolicy(Policy, policy => policy.RequireAuthenticatedUser().AddRequirements(new Access()));
            SessionCapabilities.Register(options);
        });
    }

    // Covers policy failures and routing errors that never reach MVC.
    internal static async Task InvokeAsync(HttpContext context, Func<Task> next)
    {
        var response = context.Response;
        try
        {
            if (context.Request.Headers.ContainsKey("Authorization"))
            {
                var sessions = context.RequestServices.GetRequiredService<RosterSessions>();
                var status = await sessions.AuthenticateAsync(context);
                if (status != StatusCodes.Status200OK)
                {
                    await V2Problems.WriteAsync(context, status);
                    return;
                }
            }
            var authorization = context.RequestServices.GetRequiredService<IAuthorizationService>();
            var result = await authorization.AuthorizeAsync(context.User, context, Policy);
            if (result.Succeeded)
                await next();
            else
                response.StatusCode = context.User.Identity?.IsAuthenticated == true
                    ? StatusCodes.Status403Forbidden : StatusCodes.Status401Unauthorized;
        }
        catch (VerificationUnavailableException) when (!response.HasStarted)
        {
            response.Headers.RetryAfter = "30";
            response.StatusCode = StatusCodes.Status503ServiceUnavailable;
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
