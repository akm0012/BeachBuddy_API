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

    private async Task<MemberSession?> WriteCallerAsync(string capability)
    {
        var access = await authorization.AuthorizeAsync(User, HttpContext, capability);
        if (!access.Succeeded || Request.Query.Keys.Any(IsIdentity)) return null;
        return HttpContext.Features.Get<SessionAccess>()?.Session;
    }

    // A single strong item tag. Board tags, lists and wildcards must never bypass the version check.
    private bool TryGetItemVersion(out int version)
    {
        version = 0;
        var tags = Request.Headers.IfMatch;
        return tags.Count == 1 && tags[0] is { Length: >= 3 and <= 12 } tag &&
            tag[0] == '"' && tag[^1] == '"' && tag[1] != '0' &&
            int.TryParse(tag.AsSpan(1, tag.Length - 2), NumberStyles.None, CultureInfo.InvariantCulture, out version) &&
            version > 0;
    }

    private IActionResult ChangeError(ChangeStatus status) => status switch
    {
        ChangeStatus.NotFound => NotFound(),
        ChangeStatus.Stale => StatusCode(412),
        ChangeStatus.Conflict => Conflict(),
        ChangeStatus.Forbidden => StatusCode(403),
        ChangeStatus.Invalid => BadRequest(),
        _ => throw new InvalidOperationException("Unknown Beach List change result.")
    };

    [HttpPost("requests", Name = "createBeachListRequest")]
    [ProducesResponseType<BeachListItem>(201, "application/json")]
    [ProducesResponseType(400)]
    [ProducesResponseType(409)]
    [ProducesResponseType(415)]
    public async Task<IActionResult> Create([FromBody] CreateBeachListRequest input, CancellationToken cancellation)
    {
        var caller = await WriteCallerAsync(SessionCapabilities.Create);
        if (caller == null || input.Extra?.Keys.Any(IsIdentity) == true) return StatusCode(403);

        var keys = Request.Headers["Idempotency-Key"];
        if (keys.Count != 1 || !Guid.TryParseExact(keys[0], "D", out var key) ||
            key == Guid.Empty || keys[0] != key.ToString("D") ||
            input.Extra is { Count: > 0 } || Request.Query.Count != 0)
            return BadRequest();

        if (!BeachListStore.ValidName(input.Name)) ModelState.AddModelError(nameof(input.Name), "Invalid value.");
        if (!BeachListStore.ValidQuantity(input.Quantity)) ModelState.AddModelError(nameof(input.Quantity), "Invalid value.");
        if (!ModelState.IsValid) return BadRequest();

        var result = await Store.CreateAsync(caller, key, input.Name, input.Quantity!.Value, cancellation);
        if (result.Status != ChangeStatus.Success) return ChangeError(result.Status);

        var item = result.Item!;
        Response.Headers.CacheControl = "no-store";
        Response.Headers.ETag = $"\"{item.Version}\"";
        return Created($"{ApiV2.Prefix}/requests/{item.Id:D}", item);
    }

    [HttpPatch("requests/{id:guid}", Name = "editBeachListRequest")]
    [ProducesResponseType<BeachListItem>(200, "application/json")]
    [ProducesResponseType(400)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    [ProducesResponseType(412)]
    [ProducesResponseType(415)]
    [ProducesResponseType(500)]
    public async Task<IActionResult> Edit(Guid id, [FromBody] EditBeachListRequest input, CancellationToken cancellation)
    {
        var caller = await WriteCallerAsync(SessionCapabilities.Edit);
        if (caller == null || input.Extra?.Keys.Any(IsIdentity) == true) return StatusCode(403);
        if (!TryGetItemVersion(out var version) || Request.Query.Count != 0 ||
            input.Extra is { Count: > 0 } || (!input.HasName && !input.HasQuantity))
            return BadRequest();

        if (input.HasName && !BeachListStore.ValidName(input.Name))
            ModelState.AddModelError(nameof(input.Name), "Invalid value.");
        if (input.HasQuantity && !BeachListStore.ValidQuantity(input.Quantity))
            ModelState.AddModelError(nameof(input.Quantity), "Invalid value.");
        if (!ModelState.IsValid) return BadRequest();

        var result = await Store.EditAsync(caller, id, version, input.Name, input.Quantity, cancellation);
        if (result.Status != ChangeStatus.Success) return ChangeError(result.Status);
        Response.Headers.CacheControl = "no-store";
        Response.Headers.ETag = $"\"{result.Item!.Version}\"";
        return Ok(result.Item);
    }

    [HttpDelete("requests/{id:guid}", Name = "removeBeachListRequest")]
    [ProducesResponseType(204)]
    [ProducesResponseType(400)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    [ProducesResponseType(412)]
    [ProducesResponseType(500)]
    public async Task<IActionResult> Remove(Guid id, CancellationToken cancellation)
    {
        var caller = await WriteCallerAsync(SessionCapabilities.Delete);
        if (caller == null) return StatusCode(403);
        if (!TryGetItemVersion(out var version) || Request.Query.Count != 0 ||
            HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
            return BadRequest();

        var result = await Store.RemoveAsync(caller, id, version, cancellation);
        return result.Status == ChangeStatus.Success ? NoContent() : ChangeError(result.Status);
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
        var caller = await WriteCallerAsync(SessionCapabilities.Complete);
        if (caller == null) return StatusCode(403);

        var versions = Request.Headers["X-Beach-Item-Version"];
        if (versions.Count != 1 ||
            !int.TryParse(versions[0], NumberStyles.None, CultureInfo.InvariantCulture, out var version) ||
            version < 1 || Request.Query.Count != 0 ||
            HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
            return BadRequest();

        // The store checks completion before comparing versions, under the same lock as the write.
        var result = await Store.CompleteAsync(caller, id, version, cancellation);
        Response.Headers.CacheControl = "no-store";
        return result.Status == ChangeStatus.Success ? Ok(result.Item) : ChangeError(result.Status);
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
