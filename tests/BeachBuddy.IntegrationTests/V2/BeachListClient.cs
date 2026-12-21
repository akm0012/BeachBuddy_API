using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using BeachBuddy.Entities;
using BeachBuddy.V2.BeachList;
using Microsoft.EntityFrameworkCore;
using static System.Net.HttpStatusCode;

namespace BeachBuddy.IntegrationTests.V2;

internal static class BeachListClient
{
    private const string Path = "/api/v2/requests";
    internal const string Key = "50000000-0000-0000-0000-000000000001";
    internal const string Towels = """{"name":"Towels","quantity":2}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static async Task SignIn(HttpClient client, string mode = "personal", string? bearer = null)
    {
        // Silent token renewal keeps the original sign-in time as the clock crosses midnight.
        client.DefaultRequestHeaders.Authorization = new("Bearer", bearer ?? (mode == "shared" ? "renewed-2" : "renewed-1"));
        using var response = await client.PostAsync("/api/v2/sessions?mode=" + mode, null, Token);
        response.StatusCode.ShouldBe(OK);
        var grant = (await response.Content.ReadFromJsonAsync<JsonObject>(Token))!;
        client.DefaultRequestHeaders.Add("X-Beach-Session", grant["sessionProof"]!.ToString());
    }

    internal static async Task<(JsonNode Body, string Tag)> Read(HttpClient client, string? tag = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Path + "?view=board");
        if (tag != null) request.Headers.IfNoneMatch.ParseAdd(tag);
        using var response = await client.SendAsync(request, Token);
        response.StatusCode.ShouldBe(OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        response.Headers.CacheControl!.Private.ShouldBeTrue();
        response.Headers.CacheControl.NoCache.ShouldBeTrue();
        response.Headers.ETag!.IsWeak.ShouldBeTrue();
        var next = response.Headers.ETag.ToString();
        next.ShouldNotBe(tag);
        return ((await response.Content.ReadFromJsonAsync<JsonNode>(Token))!, next);
    }

    internal static async Task<HttpResponseMessage> Post(HttpClient client, string body = Towels,
        string? key = Key, string type = "application/json", string query = "")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Path + query);
        if (key != null) request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        request.Content = new StringContent(body, Encoding.UTF8, type);
        return await client.SendAsync(request, Token);
    }

    internal static async Task<JsonObject> CreatedItem(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(Created);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        var item = (await response.Content.ReadFromJsonAsync<JsonObject>(Token))!;
        var id = Guid.ParseExact(item["id"]!.ToString(), "D");
        id.ShouldNotBe(Guid.Empty);
        response.Headers.Location!.OriginalString.ShouldBe($"{Path}/{id:D}");
        response.Headers.ETag!.ToString().ShouldBe("\"1\"");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        return item;
    }

    internal static async Task<Guid> CreateTowels(HttpClient client)
    {
        using var response = await Post(client, key: Guid.NewGuid().ToString());
        return (await CreatedItem(response))["id"]!.GetValue<Guid>();
    }

    internal static async Task<HttpResponseMessage> Put(HttpClient client, Guid id, string? version = "1",
        string? body = null, string query = "")
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{Path}/{id:D}/completion{query}");
        if (version != null) request.Headers.TryAddWithoutValidation("X-Beach-Item-Version", version);
        if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return await client.SendAsync(request, Token);
    }

    internal static async Task<JsonObject> Complete(HttpClient client, Guid id, string version = "1")
    {
        using var response = await Put(client, id, version);
        response.StatusCode.ShouldBe(OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        return (await response.Content.ReadFromJsonAsync<JsonObject>(Token))!;
    }

    internal static async Task<HttpResponseMessage> Change(HttpClient client, Guid id, bool remove = false,
        string? tag = "\"1\"", string? body = null, string query = "", string type = "application/json")
    {
        using var request = new HttpRequestMessage(remove ? HttpMethod.Delete : HttpMethod.Patch, $"{Path}/{id:D}{query}");
        if (tag != null) request.Headers.TryAddWithoutValidation("If-Match", tag);
        if (!remove || body != null) request.Content = new StringContent(body ?? """{"quantity":3}""", Encoding.UTF8, type);
        return await client.SendAsync(request, Token);
    }

    internal static async Task<JsonObject> Edited(HttpResponseMessage response, string tag)
    {
        response.StatusCode.ShouldBe(OK);
        response.Headers.ETag!.ToString().ShouldBe(tag);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        return (await response.Content.ReadFromJsonAsync<JsonObject>(Token))!;
    }

    internal static Task<BeachListEvent[]> Events(ApiHost api) => api.WithDatabase(db =>
        db.BeachListEvents.OrderBy(e => e.Revision).ToArrayAsync(Token));

    internal static Task<RequestedItem> Row(ApiHost api, Guid id) =>
        api.WithDatabase(db => db.RequestedItems.SingleAsync(i => i.Id == id, Token));
}
