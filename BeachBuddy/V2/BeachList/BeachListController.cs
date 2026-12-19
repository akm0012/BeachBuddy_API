#nullable enable
using System;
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

        var store = HttpContext.RequestServices.GetRequiredService<BeachListStore>();
        var board = await store.ReadBoardAsync(cancellation);
        // Hash the actual response. Midnight and roster changes can both leave the revision unchanged.
        var bytes = V2ResponseAttribute.Serialize(board);
        var tag = new EntityTagHeaderValue($"\"{Convert.ToHexString(SHA256.HashData(bytes))}\"", isWeak: true);
        Response.Headers.CacheControl = "private, no-cache";
        return File(bytes, "application/json", lastModified: null, entityTag: tag);
    }
}
