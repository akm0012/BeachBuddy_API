#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace BeachBuddy.V2.Sessions;

public sealed record SessionGrant(Guid SessionId, Guid MemberId, DateTimeOffset StartedAt, string SessionProof);
public sealed record CurrentSession(Guid SessionId, Guid MemberId, DateTimeOffset StartedAt);

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SessionsController : ApiV2Controller
{
    private PersonalSessions Sessions => HttpContext.RequestServices.GetRequiredService<PersonalSessions>();
    private PersonalAccess Access => HttpContext.Features.Get<PersonalAccess>()
        ?? throw new InvalidOperationException("Missing personal access.");

    [HttpPost("sessions", Name = "startPersonalSession")]
    [ProducesResponseType<SessionGrant>(200)]
    public async Task<IActionResult> Start(CancellationToken cancellation)
    {
        var grant = await Sessions.StartAsync(Access, cancellation);
        return grant == null ? Unauthorized() : Ok(grant);
    }

    [HttpGet("sessions/current", Name = "getPersonalSession")]
    [ProducesResponseType<CurrentSession>(200)]
    public ActionResult<CurrentSession> Current()
    {
        var session = Access.Session;
        return new CurrentSession(session.Id, session.MemberId, session.StartedAt);
    }

    [HttpDelete("sessions/current", Name = "endPersonalSession")]
    [ProducesResponseType(204)]
    public async Task<IActionResult> End(CancellationToken cancellation)
    {
        await Sessions.EndAsync(Access.Session.Id, cancellation);
        return NoContent();
    }
}
