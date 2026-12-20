#nullable enable
using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using BeachBuddy.V2.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace BeachBuddy.V2.BeachList;

public sealed class BeachListController(IAuthorizationService authorization) : ApiV2Controller
{
    private BeachListStore Store => HttpContext.RequestServices.GetRequiredService<BeachListStore>();

    private static bool IsIdentity(string field) =>
        field.StartsWith("requestedBy", StringComparison.OrdinalIgnoreCase) ||
        field.StartsWith("completedBy", StringComparison.OrdinalIgnoreCase) ||
        field.Equals("requester", StringComparison.OrdinalIgnoreCase) ||
        field.Equals("requesterId", StringComparison.OrdinalIgnoreCase);

    [HttpPost("requests", Name = "createBeachListRequest")]
    [ProducesResponseType<BeachListItem>(201, "application/json")]
    [ProducesResponseType(400)]
    [ProducesResponseType(409)]
    [ProducesResponseType(415)]
    public async Task<IActionResult> Create([FromBody] CreateBeachListRequest input, CancellationToken cancellation)
    {
        var access = await authorization.AuthorizeAsync(User, HttpContext, SessionCapabilities.Create);
        var caller = HttpContext.Features.Get<SessionAccess>()?.Session;
        if (!access.Succeeded || caller == null) return StatusCode(403);
        if (input.Extra?.Keys.Any(IsIdentity) == true || Request.Query.Keys.Any(IsIdentity))
            return StatusCode(403);

        var keys = Request.Headers["Idempotency-Key"];
        if (keys.Count != 1 || !Guid.TryParseExact(keys[0], "D", out var key) ||
            key == Guid.Empty || keys[0] != key.ToString("D") ||
            input.Extra is { Count: > 0 } || Request.Query.Count != 0)
            return BadRequest();

        if (!BeachListStore.ValidName(input.Name)) ModelState.AddModelError(nameof(input.Name), "Invalid value.");
        if (!BeachListStore.ValidQuantity(input.Quantity)) ModelState.AddModelError(nameof(input.Quantity), "Invalid value.");
        if (!ModelState.IsValid) return BadRequest();

        var result = await Store.CreateAsync(caller, key, input.Name, input.Quantity!.Value, cancellation);
        if (result.Status == ChangeStatus.Conflict) return Conflict();
        if (result.Status == ChangeStatus.Forbidden) return StatusCode(403);
        if (result.Status == ChangeStatus.Invalid) return BadRequest();

        var item = result.Item!;
        Response.Headers.CacheControl = "no-store";
        Response.Headers.ETag = $"\"{item.Version}\"";
        return Created($"{ApiV2.Prefix}/requests/{item.Id:D}", item);
    }

    [HttpPut("requests/{id:guid}/completion", Name = "completeBeachListRequest")]
    [ProducesResponseType<BeachListItem>(200, "application/json")]
    [ProducesResponseType(400)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    [ProducesResponseType(412)]
    [ProducesResponseType(500)]
    public async Task<IActionResult> Complete(Guid id, CancellationToken cancellation)
    {
        var access = await authorization.AuthorizeAsync(User, HttpContext, SessionCapabilities.Complete);
        var caller = HttpContext.Features.Get<SessionAccess>()?.Session;
        if (!access.Succeeded || caller == null || Request.Query.Keys.Any(IsIdentity))
            return StatusCode(403);

        var versions = Request.Headers["X-Beach-Item-Version"];
        if (versions.Count != 1 ||
            !int.TryParse(versions[0], NumberStyles.None, CultureInfo.InvariantCulture, out var version) ||
            version < 1 || Request.Query.Count != 0 ||
            HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
            return BadRequest();

        // The store checks completion before comparing versions, under the same lock as the write.
        var result = await Store.CompleteAsync(caller, id, version, cancellation);
        Response.Headers.CacheControl = "no-store";
        return result.Status switch
        {
            ChangeStatus.Success => Ok(result.Item),
            ChangeStatus.NotFound => NotFound(),
            ChangeStatus.Stale => StatusCode(412),
            ChangeStatus.Conflict => Conflict(),
            ChangeStatus.Forbidden => StatusCode(403),
            ChangeStatus.Invalid => BadRequest(),
            _ => throw new InvalidOperationException("Unknown Beach List completion result.")
        };
    }

    [HttpGet("requests", Name = "getBeachListBoard")]
    [ProducesResponseType<BeachListBoard>(200, "application/json")]
    [ProducesResponseType(304)]
    [ProducesResponseType(400)]
    public async Task<IActionResult> Board([FromQuery] string? view, CancellationToken cancellation)
    {
        var access = await authorization.AuthorizeAsync(User, HttpContext, SessionCapabilities.Read);
        if (!access.Succeeded) return StatusCode(403);
        if (view != "board" || Request.Query["view"].Count != 1 ||
            HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
            return BadRequest();

        var board = await Store.ReadBoardAsync(cancellation);
        // Hash the actual response. Midnight and roster changes can both leave the revision unchanged.
        var bytes = V2ResponseAttribute.Serialize(board);
        var tag = new EntityTagHeaderValue($"\"{Convert.ToHexString(SHA256.HashData(bytes))}\"", isWeak: true);
        Response.Headers.CacheControl = "private, no-cache";
        return File(bytes, "application/json", lastModified: null, entityTag: tag);
    }
}
