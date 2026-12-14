using BeachBuddy.V2;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BeachBuddy.Local;

// Available only when the isolated host explicitly enables the probe.
public sealed class SmokeController : ApiV2Controller
{
    [HttpGet("smoke")]
    public IActionResult Get() => Ok(new { version = 2 });
}

internal sealed class ProbeAccessHandler : AuthorizationHandler<ApiV2.Access>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ApiV2.Access requirement)
    {
        if (context.User.IsInRole("Probe"))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}
