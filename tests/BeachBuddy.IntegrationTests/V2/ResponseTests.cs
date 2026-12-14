using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using static System.Net.HttpStatusCode;

namespace BeachBuddy.IntegrationTests.V2;

internal static class ProblemChecks
{
    internal static async Task<JsonElement> CheckProblem(this HttpResponseMessage response,
        HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("status").GetInt32().ShouldBe((int)status);
        body.GetProperty("type").GetString().ShouldBe("about:blank");
        body.GetProperty("title").GetString().ShouldNotBeNullOrWhiteSpace();
        body.GetProperty("code").GetString().ShouldBe(code);
        Guid.TryParseExact(body.GetProperty("correlationId").GetString(), "N", out _).ShouldBeTrue();
        var fields = new List<string> { "type", "title", "status", "code", "correlationId" };
        if (status == Unauthorized) fields.Add("detail");
        if (code == "validationFailed") fields.Add("errors");
        body.EnumerateObject().Select(p => p.Name).ShouldBe(fields, ignoreOrder: true);
        return body;
    }
}

[Collection<ApiCollection>]
public class ResponseTests(TestDatabase database)
{
    private const string Response = "/api/v2/smoke/response";
    private const string Validate = "/api/v2/smoke/validate";
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;
    private static HttpClient Member(ApiHost api) =>
        api.NewClient(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Probe")], "Test")));

    [Fact]
    public async Task Response_UsesCamelCaseUtcExplicitNullStringEnumAndGuid()
    {
        await using var api = await database.OpenAsync(withV2Probe: true);
        using var client = Member(api);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        using var response = await client.GetAsync(Response, Cancellation);

        response.StatusCode.ShouldBe(OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);
        json.GetProperty("id").GetString().ShouldBe("40000000-0000-0000-0000-000000000001");
        json.GetProperty("createdAt").GetString().ShouldBe("2026-06-01T12:00:00Z");
        json.GetProperty("completedAt").ValueKind.ShouldBe(JsonValueKind.Null);
        json.GetProperty("state").GetString().ShouldBe("inProgress");
    }

    [Fact]
    public async Task Response_NoContentAndNotModified_StayBodyless()
    {
        await using var api = await database.OpenAsync(withV2Probe: true);
        using var client = Member(api);
        using var valid = await client.PostAsJsonAsync(Validate, new { itemName = "Towels", quantity = 2 }, Cancellation);
        using var unchanged = await client.GetAsync(Response + "?scenario=unchanged", Cancellation);
        valid.StatusCode.ShouldBe(NoContent);
        unchanged.StatusCode.ShouldBe(NotModified);
        foreach (var response in new[] { valid, unchanged })
        {
            response.Content.Headers.ContentType.ShouldBeNull();
            (await response.Content.ReadAsByteArrayAsync(Cancellation)).ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task Validate_InvalidFields_ReturnsSafeFieldNamesAndNoSubmittedValues()
    {
        await using var api = await database.OpenAsync(withV2Probe: true);
        using var client = Member(api);
        using var response = await client.PostAsJsonAsync(Validate, new { itemName = " ", quantity = -123456 }, Cancellation);
        var body = await response.CheckProblem(BadRequest, "validationFailed");
        var errors = body.GetProperty("errors");
        errors.EnumerateObject().Select(p => p.Name).ShouldBe(["itemName", "quantity"], ignoreOrder: true);
        foreach (var field in errors.EnumerateObject())
            field.Value[0].GetString().ShouldBe("Invalid value.");
        body.GetRawText().ShouldNotContain("-123456");
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Validate_EmptyBody_ReturnsBodyErrorWithoutParameterNames()
    {
        await using var api = await database.OpenAsync(withV2Probe: true);
        using var client = Member(api);
        using var content = new StringContent("", Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(Validate, content, Cancellation);
        var body = await response.CheckProblem(BadRequest, "validationFailed");
        body.GetProperty("errors").EnumerateObject().Single().Name.ShouldBe("body");
    }

    [Theory]
    [InlineData("{\"untrusted-field\":\"untrusted-input\",")]
    [InlineData("{\"quantity\":\"untrusted-input\"}")]
    public async Task Validate_MalformedOrIncompatibleJson_HidesParserDetails(string input)
    {
        await using var api = await database.OpenAsync(withV2Probe: true);
        using var client = Member(api);
        using var content = new StringContent(input, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(Validate, content, Cancellation);
        var problem = await response.CheckProblem(BadRequest, "invalidJson");
        problem.GetRawText().ShouldNotContain("untrusted");
    }

    [Theory]
    [InlineData("missing", NotFound, "notFound")]
    [InlineData("conflict", Conflict, "conflict")]
    [InlineData("stale", PreconditionFailed, "preconditionFailed")]
    [InlineData("limited", TooManyRequests, "rateLimited")]
    [InlineData("busy", ServiceUnavailable, "serviceUnavailable")]
    [InlineData("exception", InternalServerError, "internalError")]
    [InlineData("untrusted-input", BadRequest, "invalidRequest")]
    public async Task Response_ApplicationFailure_ReturnsOnlySafeProblemFields(
        string scenario, HttpStatusCode status, string code)
    {
        await using var api = await database.OpenAsync(withV2Probe: true);
        using var client = Member(api);
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html");
        client.DefaultRequestHeaders.Add("X-Correlation-ID", "untrusted-input");
        using var first = await client.GetAsync(Response + "?scenario=" + scenario, Cancellation);
        using var second = await client.GetAsync(Response + "?scenario=" + scenario, Cancellation);
        var problem = await first.CheckProblem(status, code);
        var repeated = await second.CheckProblem(status, code);
        if (status is TooManyRequests or ServiceUnavailable)
            first.Headers.RetryAfter?.Delta.ShouldBe(TimeSpan.FromSeconds(30));
        problem.GetProperty("correlationId").GetString().ShouldNotBe(repeated.GetProperty("correlationId").GetString());
        problem.GetRawText().ShouldNotContain("synthetic");
        problem.GetRawText().ShouldNotContain("untrusted");
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Routing_UnknownPathMethodAndMediaType_ReturnProblemsAfterAccessCheck()
    {
        await using var api = await database.OpenAsync(withV2Probe: true);
        using var member = Member(api);
        using var anonymous = api.NewClient(authorized: false);
        const string path = "/api/v2/untrusted-input";
        using var unauthenticated = await anonymous.GetAsync(path, Cancellation);
        await unauthenticated.CheckProblem(Unauthorized, "authenticationRequired");
        using var missing = await member.GetAsync(path, Cancellation);
        var problem = await missing.CheckProblem(NotFound, "notFound");
        problem.GetRawText().ShouldNotContain("untrusted");
        using var wrongMethod = await member.GetAsync(Validate, Cancellation);
        await wrongMethod.CheckProblem(MethodNotAllowed, "methodNotAllowed");
        wrongMethod.Content.Headers.Allow.ShouldContain("POST");
        using var content = new StringContent("untrusted-input");
        using var unsupported = await member.PostAsync(Validate, content, Cancellation);
        await unsupported.CheckProblem(UnsupportedMediaType, "unsupportedMediaType");
    }

    [Fact]
    public async Task Legacy_UnauthorizedAndInvalidRequests_KeepExistingFormats()
    {
        await using var api = await database.OpenAsync(withV2Probe: true);
        using var anonymous = api.NewClient(authorized: false);
        using var missing = await anonymous.GetAsync("/api/scores", Cancellation);
        missing.StatusCode.ShouldBe(Unauthorized);
        (await missing.Content.ReadAsStringAsync(Cancellation)).ShouldBe("No seagulls allowed. We don't know who you are.");
        using var invalid = await api.Client.PostAsJsonAsync("/api/requestedItems", new { }, Cancellation);
        invalid.StatusCode.ShouldBe(BadRequest);
        var body = await invalid.Content.ReadFromJsonAsync<JsonElement>(Cancellation);
        body.TryGetProperty("errors", out _).ShouldBeTrue();
        body.TryGetProperty("correlationId", out _).ShouldBeFalse();
        body.TryGetProperty("code", out _).ShouldBeFalse();
    }
}
