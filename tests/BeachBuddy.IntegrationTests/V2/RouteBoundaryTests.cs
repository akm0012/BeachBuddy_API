using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using BeachBuddy.Local.OpenApi;
using static System.Net.Http.HttpMethod;
using static System.Net.HttpStatusCode;

namespace BeachBuddy.IntegrationTests.V2;

[Collection<ApiCollection>]
public class RouteBoundaryTests(TestDatabase database)
{
    private const string Probe = "/api/v2/smoke";

    [Fact]
    public async Task Smoke_AuthorizedPrincipalWithoutLegacyHeader_ReturnsJson()
    {
        await using var api = await database.OpenAsync(withV2Probe: true);
        using var client = api.NewClient(Principal("Probe"));

        var cancellation = TestContext.Current.CancellationToken;
        using var response = await client.GetAsync(Probe, cancellation);

        response.StatusCode.ShouldBe(OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancellation);
        json.GetProperty("version").GetInt32().ShouldBe(2);
        api.Providers.Events.ShouldBeEmpty();
        api.Reminders.DequeueSunscreenReminders().ShouldBeEmpty();
        api.HasTimer.ShouldBeFalse();
    }

    [Fact]
    public async Task Smoke_MissingIdentityOrLegacyHeaderAlone_DeniesAccess()
    {
        await using var api = await database.OpenAsync(withV2Probe: true);
        using var anonymous = api.NewClient(authorized: false);
        var cancellation = TestContext.Current.CancellationToken;
        using var missing = await anonymous.GetAsync(Probe, cancellation);
        using var legacy = await api.Client.GetAsync(Probe, cancellation);
        using var mixedCase = await api.Client.GetAsync("/API/V2/smoke", cancellation);

        foreach (var response in new[] { missing, legacy, mixedCase })
        {
            response.Headers.WwwAuthenticate.Single().Scheme.ShouldBe("Bearer");
            var problem = await response.CheckProblem(Unauthorized, "authenticationRequired");
            problem.GetProperty("detail").GetString().ShouldBe("no seagulls allowed in v2");
        }
    }

    [Fact]
    public async Task Smoke_AuthenticatedWithoutV2Access_ReturnsForbidden()
    {
        await using var api = await database.OpenAsync(withV2Probe: true);
        using var client = api.NewClient(Principal("Other"));

        using var response = await client.GetAsync(Probe, TestContext.Current.CancellationToken);

        await response.CheckProblem(Forbidden, "forbidden");
    }

    [Fact]
    public async Task DefaultHost_NoTestParts_OmitsProbeAndDeniesAuthenticatedCaller()
    {
        await using var api = await database.OpenAsync();
        using var client = api.NewClient(Principal("Probe"));

        var paths = api.Routes.Select(route => "/" + route.RoutePattern.RawText?.TrimStart('/')).ToArray();
        paths.ShouldContain("/api/items");
        ContractChecks.Validate(await V2Contract.GenerateAsync(), V2Contract.Routes(api.Routes));
        await api.Client.Send(Get, "/docs", NotFound);
        await api.Client.Send(Get, "/openapi/v2.json", NotFound);
        paths.ShouldNotContain(path => path.StartsWith(Probe, StringComparison.OrdinalIgnoreCase));
        using var anonymous = api.NewClient(authorized: false);
        anonymous.DefaultRequestHeaders.Add("AppToken", "local");
        anonymous.DefaultRequestHeaders.Add("X-Local-Caller", "member");
        using var rejected = await anonymous.GetAsync(Probe, TestContext.Current.CancellationToken);
        await rejected.CheckProblem(Unauthorized, "authenticationRequired");
        await anonymous.Send(Get, "/api/scores", Unauthorized);
        using var response = await client.GetAsync(Probe, TestContext.Current.CancellationToken);
        await response.CheckProblem(Forbidden, "forbidden");
    }

    [Fact]
    public async Task V2Access_OutOfScopePaths_PreservesLegacyAccessRules()
    {
        await using var api = await database.OpenAsync(withV2Probe: true);
        using var client = api.NewClient(Principal("Probe"));

        await client.Send(Get, "/api/items", Unauthorized);
        await client.Send(Get, "/StaticFiles/synthetic.png", Unauthorized);
        await client.Send(Get, "/api/v20/smoke", Unauthorized);
        await api.Client.Send(Get, "/api/smoke", NotFound);

        // A GET checks the exact webhook exception without ever executing the POST action.
        using var webhook = await client.GetAsync("/twilio/event/sms", TestContext.Current.CancellationToken);
        webhook.StatusCode.ShouldBe(MethodNotAllowed);
        await client.Send(Get, "/twilio/event/sms/extra", Unauthorized);
    }

    private static ClaimsPrincipal Principal(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "InProcess"));
}
