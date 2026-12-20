using System.Net.Http.Json;
using System.Text.Json.Nodes;
using BeachBuddy.Entities;
using BeachBuddy.V2.BeachList;
using Microsoft.EntityFrameworkCore;
using static System.Net.HttpStatusCode;

namespace BeachBuddy.IntegrationTests.V2;

internal static class BeachListClient
{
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

    internal static async Task<Guid> CreateTowels(HttpClient client)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v2/requests")
        {
            Content = JsonContent.Create(new { name = "Towels", quantity = 2 })
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var response = await client.SendAsync(request, Token);
        response.StatusCode.ShouldBe(Created);
        return (await response.Content.ReadFromJsonAsync<JsonObject>(Token))!["id"]!.GetValue<Guid>();
    }

    internal static async Task<HttpResponseMessage> Put(HttpClient client, Guid id, string? version = "1",
        string? body = null, string query = "")
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v2/requests/{id:D}/completion{query}");
        if (version != null) request.Headers.TryAddWithoutValidation("X-Beach-Item-Version", version);
        if (body != null) request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        return await client.SendAsync(request, Token);
    }

    internal static Task<BeachListEvent[]> Events(ApiHost api) => api.WithDatabase(db =>
        db.BeachListEvents.OrderBy(e => e.Revision).ToArrayAsync(Token));

    internal static Task<RequestedItem> Row(ApiHost api, Guid id) =>
        api.WithDatabase(db => db.RequestedItems.SingleAsync(i => i.Id == id, Token));
}
