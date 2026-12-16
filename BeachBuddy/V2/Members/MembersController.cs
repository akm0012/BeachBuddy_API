#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BeachBuddy.DbContexts;
using BeachBuddy.V2.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BeachBuddy.V2.Members;

public sealed record RosterMember(Guid Id, string DisplayName, string? PhotoUrl);
public sealed record CurrentMember(Guid MemberId, string DisplayName, string? PhotoUrl,
    SessionMode Mode, IReadOnlyList<string> Capabilities);

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MembersController(BeachBuddyContext db, IWebHostEnvironment host, IAuthorizationService authorization)
    : ApiV2Controller
{
    private readonly MemberPhotos photos = new(Path.Combine(host.ContentRootPath, "MyStaticFiles", "images"));

    private async Task<MemberSession?> CallerAsync()
    {
        var access = await authorization.AuthorizeAsync(User, HttpContext, SessionCapabilities.ReadRoster);
        return access.Succeeded ? HttpContext.Features.Get<SessionAccess>()?.Session : null;
    }

    [HttpGet("me", Name = "getCurrentMember")]
    public async Task<ActionResult<CurrentMember>> Me(CancellationToken cancellation)
    {
        var session = await CallerAsync();
        if (session == null) return StatusCode(403);

        var member = await db.Users.Where(m => m.Id == session.MemberId)
            .Select(m => new { m.Id, m.FirstName, m.PhotoUrl }).SingleOrDefaultAsync(cancellation);
        if (member == null) return StatusCode(403);
        return new CurrentMember(member.Id, member.FirstName, photos.Url(member.Id, member.PhotoUrl),
            session.Mode, SessionCapabilities.For(session.Mode));
    }

    [HttpGet("members", Name = "getMembers")]
    public async Task<ActionResult<RosterMember[]>> Members(CancellationToken cancellation)
    {
        if (await CallerAsync() == null) return StatusCode(403);

        var members = await db.Users.Select(m => new { m.Id, m.FirstName, m.PhotoUrl }).ToListAsync(cancellation);
        // Keep ties and case handling identical across SQL Server and SQLite.
        return members.OrderBy(m => m.FirstName, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Id)
            .Select(m => new RosterMember(m.Id, m.FirstName, photos.Url(m.Id, m.PhotoUrl))).ToArray();
    }

    [HttpGet("members/{id:guid}/photo", Name = "getMemberPhoto")]
    [ProducesResponseType(typeof(byte[]), 200, "image/jpeg")]
    [ProducesResponseType(404)]
    public async Task<IActionResult> Photo(Guid id, CancellationToken cancellation)
    {
        if (await CallerAsync() == null) return StatusCode(403);

        var path = await db.Users.Where(m => m.Id == id).Select(m => m.PhotoUrl).SingleOrDefaultAsync(cancellation);
        var file = photos.Find(path);
        if (file == null) return NotFound();
        try
        {
            var stream = file.OpenRead();
            Response.Headers.XContentTypeOptions = "nosniff";
            return File(stream, "image/jpeg");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A photo may disappear between the roster read and the image request.
            return NotFound();
        }
    }
}
