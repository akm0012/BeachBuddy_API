using System.ComponentModel.DataAnnotations;
using BeachBuddy.V2;
using BeachBuddy.V2.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BeachBuddy.Local;

// Available only when the isolated host explicitly enables the probe. No writes or provider calls.
public sealed class SmokeController : ApiV2Controller
{
    [HttpGet("smoke")]
    public async Task<IActionResult> Get(string? capability = null)
    {
        if (capability == null) return Ok(new { version = 2 });

        // Exercise a real named policy without adding business endpoints or writing any data.
        if (!SessionCapabilities.For(SessionMode.Personal).Contains(capability)) return BadRequest();
        var authorization = HttpContext.RequestServices.GetRequiredService<IAuthorizationService>();
        var result = await authorization.AuthorizeAsync(User, HttpContext, capability);
        return result.Succeeded ? NoContent() : StatusCode(403);
    }

    [HttpGet("smoke/response")]
    public IActionResult ResponseExample(string? scenario = null)
    {
        switch (scenario)
        {
            case null:
                return Ok(new SampleResponse(
                    Guid.Parse("40000000-0000-0000-0000-000000000001"),
                    new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.FromHours(-4)),
                    null, SampleState.InProgress));
            case "unchanged": return StatusCode(304);
            case "missing": return NotFound();
            case "conflict": return Conflict(new { detail = "synthetic internal conflict" });
            case "stale": return StatusCode(412);
            case "limited":
            case "busy":
                Response.Headers.RetryAfter = "30";
                return StatusCode(scenario == "limited" ? 429 : 503);
            case "exception": throw new InvalidOperationException("synthetic provider failure");
            default: return BadRequest();
        }
    }

    [HttpPost("smoke/validate")]
    public IActionResult Validate([FromBody] SampleInput input) => NoContent();

    public sealed class SampleInput
    {
        [Required] public string? ItemName { get; init; }
        [Range(1, 10)] public int Quantity { get; init; }
    }

    private enum SampleState { InProgress }
    private sealed record SampleResponse(Guid Id, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt, SampleState State);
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
