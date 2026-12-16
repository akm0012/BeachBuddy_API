#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace BeachBuddy.V2.Sessions;

public enum SessionMode { Personal, Shared }

public sealed record SessionGrant(Guid SessionId, Guid MemberId, DateTimeOffset StartedAt, string SessionProof,
    SessionMode Mode, IReadOnlyList<string> Capabilities);
public sealed record CurrentSession(Guid SessionId, Guid MemberId, DateTimeOffset StartedAt,
    SessionMode Mode, IReadOnlyList<string> Capabilities);

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SessionsController : ApiV2Controller
{
    private RosterSessions Sessions => HttpContext.RequestServices.GetRequiredService<RosterSessions>();
    private SessionAccess Access => HttpContext.Features.Get<SessionAccess>()
        ?? throw new InvalidOperationException("Missing session access.");

    [HttpPost("sessions", Name = "startPersonalSession")]
    [ProducesResponseType<SessionGrant>(200)]
    [ProducesResponseType(400)]
    public async Task<IActionResult> Start([FromQuery] string? mode, CancellationToken cancellation)
    {
        // Keep the original empty phone request. Never treat a malformed mode as personal.
        if (HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
            return BadRequest();
        var explicitMode = Request.Query.Count == 1 && Request.Query["mode"].Count == 1 &&
            mode is "shared" or "personal";
        if (Request.Query.Count != 0 && !explicitMode) return BadRequest();

        var grant = await Sessions.StartAsync(Access, mode == "shared", cancellation);
        return grant == null ? Unauthorized() : Ok(grant);
    }

    [HttpGet("sessions/current", Name = "getPersonalSession")]
    [ProducesResponseType<CurrentSession>(200)]
    public ActionResult<CurrentSession> Current()
    {
        var session = Access.Session;
        return new CurrentSession(session.Id, session.MemberId, session.StartedAt,
            session.Mode, SessionCapabilities.For(session.Mode));
    }

    [HttpDelete("sessions/current", Name = "endPersonalSession")]
    [ProducesResponseType(204)]
    public async Task<IActionResult> End(CancellationToken cancellation)
    {
        await Sessions.EndAsync(Access.Session.Id, cancellation);
        return NoContent();
    }
}
