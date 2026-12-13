using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace BeachBuddy.IntegrationTests;

internal static class HttpChecks
{
    // Use the spelling supplied by the client, including Android's Name, Count and WinCount.
    private static readonly JsonSerializerOptions WireNames = new() { PropertyNamingPolicy = null };

    internal static async Task<JsonElement> Send(this HttpClient client, HttpMethod method,
        string path, HttpStatusCode expected, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body != null) request.Content = JsonContent.Create(body, options: WireNames);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(expected, $"{method} {path}");
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        if (expected == HttpStatusCode.NoContent) bytes.ShouldBeEmpty();
        if (expected == HttpStatusCode.Unauthorized)
        {
            // The header middleware writes text directly without declaring a JSON content type.
            bytes.ShouldNotBeEmpty();
            response.Content.Headers.ContentType?.MediaType.ShouldNotBe("application/json");
            return default;
        }
        if (bytes.Length == 0 || response.Content.Headers.ContentType?.MediaType == "text/plain") return default;
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBeOneOf("application/json", "application/problem+json");
        return JsonSerializer.Deserialize<JsonElement>(bytes);
    }
}
