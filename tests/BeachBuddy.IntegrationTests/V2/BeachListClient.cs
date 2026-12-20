using System.Net.Http.Json;
using System.Text.Json.Nodes;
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
}
