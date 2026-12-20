using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using BeachBuddy.IntegrationTests.V2;
using BeachBuddy.Local;
using BeachBuddy.Local.OpenApi;
using static System.Net.HttpStatusCode;

namespace BeachBuddy.IntegrationTests;

public class LocalApiTests
{
    private const string ScoreId = "20000000-0000-0000-0000-000000000001";
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("ASPNETCORE_URLS")]
    [InlineData("DOTNET_HTTP_PORTS")]
    [InlineData("Kestrel__Endpoints__Other__Url")]
    [InlineData("ConnectionStrings__Other")]
    [InlineData("BEACHBUDDY_TEST_DATABASE")]
    [InlineData("BEACHBUDDY_SESSION_DATABASE")]
    [InlineData("DATABASE_URL")]
    public void Launcher_RejectsExternalSettingsAndArguments(string setting)
    {
        LocalApi.Accepts([], [setting]).ShouldBeFalse();
        LocalApi.Accepts(["--urls"], []).ShouldBeFalse();
        LocalApi.Accepts([], ["PATH"]).ShouldBeTrue();
    }

    [Fact]
    public async Task Legacy_UpdatePersistsUntilRestart_ThenDataAndEventsReset()
    {
        int port;
        await using (var first = await LocalApi.StartAsync(0))
        {
            port = first.Address.Port;
            using var client = Connect(first);
            using var missing = await client.GetAsync("/api/scores", Cancellation);
            missing.StatusCode.ShouldBe(Unauthorized);
            client.DefaultRequestHeaders.Add("AppToken", "local");
            await CheckScore(client, 6, 0);

            using var write = await client.PostAsJsonAsync($"/api/updateScore/{ScoreId}", new { winCount = 0 }, Cancellation);
            write.StatusCode.ShouldBe(NoContent);
            write.Headers.GetValues("X-Local-Event").Single().ShouldBe("ScoreUpdated");
            await CheckScore(client, 0, 1);

            using var invalid = await client.PostAsJsonAsync($"/api/updateScore/{ScoreId}", new { winCount = -1 }, Cancellation);
            invalid.StatusCode.ShouldBe(BadRequest);
            await CheckScore(client, 0, 1);
            first.UnexpectedCalls.ShouldBe(0);
        }

        // Rebind the released port to verify cleanup as well as a fresh in-memory store.
        await using var second = await LocalApi.StartAsync(port);
        using var reader = Connect(second);
        reader.DefaultRequestHeaders.Add("AppToken", "local");
        await CheckScore(reader, 6, 0);
        var items = await reader.GetFromJsonAsync<JsonElement[]>("/api/requestedItems/notCompleted", Cancellation);
        items!.Select(item => item.GetProperty("name").GetString()).ShouldBe(["Towels", "Ice"]);
        var dashboard = await reader.GetFromJsonAsync<JsonElement>("/api/dashboard?lat=10&lon=-20", Cancellation);
        dashboard.GetProperty("users").GetArrayLength().ShouldBe(6);
        dashboard.GetProperty("dashboardUvDto").GetProperty("uv").GetDouble().ShouldBe(3.25);
        second.UnexpectedCalls.ShouldBe(0);
    }

    [Fact]
    public async Task LocalHost_ExposesOnlySelectedRoutesAndSyntheticCallers()
    {
        await using var api = await LocalApi.StartAsync(0);
        using var client = Connect(api);
        client.DefaultRequestHeaders.Add("AppToken", "local");
        foreach (var path in new[] { "/api/items", "/api/devices", "/StaticFiles/example", "/twilio/event/sms" })
        {
            using var denied = await client.GetAsync(path, Cancellation);
            denied.StatusCode.ShouldBe(NotFound);
        }
        using var unlisted = await client.PostAsync("/api/scores", null, Cancellation);
        unlisted.StatusCode.ShouldBe(NotFound);
        using var badQuery = await client.GetAsync("/api/dashboard", Cancellation);
        badQuery.StatusCode.ShouldBe(BadRequest);

        const string probe = "/api/v2/smoke";
        using var missing = await client.GetAsync(probe, Cancellation);
        missing.Headers.WwwAuthenticate.Single().Scheme.ShouldBe("Bearer");
        var problem = await missing.CheckProblem(Unauthorized, "authenticationRequired");
        problem.GetProperty("detail").GetString().ShouldBe("no seagulls allowed in v2");
        client.DefaultRequestHeaders.Add("X-Local-Caller", "denied");
        using var forbidden = await client.GetAsync(probe, Cancellation);
        await forbidden.CheckProblem(Forbidden, "forbidden");
        client.DefaultRequestHeaders.Remove("X-Local-Caller");
        client.DefaultRequestHeaders.Add("X-Local-Caller", "member");
        var allowed = await client.GetFromJsonAsync<JsonElement>(probe, Cancellation);
        allowed.GetProperty("version").GetInt32().ShouldBe(2);
        using var invalid = await client.PostAsJsonAsync(probe + "/validate", new { quantity = 0 }, Cancellation);
        await invalid.CheckProblem(BadRequest, "validationFailed");
        using var unavailable = await client.GetAsync(probe + "/response?scenario=busy", Cancellation);
        await unavailable.CheckProblem(ServiceUnavailable, "serviceUnavailable");
        unavailable.Headers.RetryAfter?.Delta.ShouldBe(TimeSpan.FromSeconds(30));
        client.DefaultRequestHeaders.Host = "other.invalid";
        using var wrongHost = await client.GetAsync(probe, Cancellation);
        wrongHost.StatusCode.ShouldBe(BadRequest);
        api.UnexpectedCalls.ShouldBe(0);
    }

    [Fact]
    public async Task Documentation_LoopbackOnly_ServesScalarAndTheOfflineContract()
    {
        await using var api = await LocalApi.StartAsync(0);
        using var client = Connect(api);
        using var entry = await client.GetAsync("/docs", Cancellation);
        entry.StatusCode.ShouldBe(Redirect);
        var destination = new Uri(entry.RequestMessage!.RequestUri!, entry.Headers.Location!);
        destination.ShouldBe(new Uri(api.Address, "/docs/"));
        var html = await client.GetStringAsync(destination, Cancellation);
        html.ShouldContain("Beach Buddy API V2");
        html.ShouldContain("openapi/v2.json");
        html.ShouldContain("\"showDeveloperTools\":\"never\"");
        html.ShouldNotContain("https://");
        foreach (var asset in new[] { "scalar.js", "scalar.aspnetcore.js" })
        {
            html.ShouldContain(asset);
            using var script = await client.GetAsync("/docs/" + asset, HttpCompletionOption.ResponseHeadersRead, Cancellation);
            script.StatusCode.ShouldBe(OK);
            script.Content.Headers.ContentType!.MediaType.ShouldBe("text/javascript");
        }

        using var contract = await client.GetAsync("/openapi/v2.json", Cancellation);
        contract.StatusCode.ShouldBe(OK);
        contract.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        var json = await contract.Content.ReadAsStringAsync(Cancellation);
        json.ShouldBe(await V2Contract.GenerateAsync());

        // The two reusable examples must match the real access policy, apart from its fresh error ID.
        var responses = JsonNode.Parse(json)!["components"]!["responses"]!;
        foreach (var status in new[] { "Unauthorized", "Forbidden" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v2/smoke");
            if (status == "Forbidden") request.Headers.Add("X-Local-Caller", "denied");
            using var error = await client.SendAsync(request, Cancellation);
            var actual = await error.Content.ReadFromJsonAsync<JsonObject>(Cancellation);
            var expected = responses[status]!["content"]!["application/problem+json"]!["example"]!;
            actual!["correlationId"] = expected["correlationId"]!.ToString();
            JsonNode.DeepEquals(actual, expected).ShouldBeTrue();
        }

        using var extra = await client.GetAsync("/docs/other", Cancellation);
        extra.StatusCode.ShouldBe(NotFound);
        using var post = await client.PostAsync("/openapi/v2.json", null, Cancellation);
        post.StatusCode.ShouldBe(NotFound);
        client.DefaultRequestHeaders.Host = "other.invalid";
        using var rejected = await client.GetAsync("/docs/", Cancellation);
        rejected.StatusCode.ShouldBe(BadRequest);
        api.UnexpectedCalls.ShouldBe(0);
    }

    [Fact]
    public async Task Board_LoopbackMatchesThePublishedContractAndBlocksOtherMethods()
    {
        await using var api = await LocalApi.StartAsync(0);
        using var client = Connect(api);
        const string path = "/api/v2/requests";
        var doc = (await client.GetFromJsonAsync<JsonObject>("/openapi/v2.json", Cancellation))!;
        var read = doc["paths"]![path]!["get"]!;
        read["operationId"]!.ToString().ShouldBe("getBeachListBoard");
        var parameters = read["parameters"]!.AsArray();
        parameters.Single(p => p!["name"]!.ToString() == "view")!["required"]!.GetValue<bool>().ShouldBeTrue();
        parameters.Single(p => p!["name"]!.ToString() == "If-None-Match")!["in"]!.ToString().ShouldBe("header");
        var responses = read["responses"]!;
        foreach (var code in new[] { "200", "304" })
        {
            var headers = responses[code]!["headers"]!;
            headers["ETag"]!["required"]!.GetValue<bool>().ShouldBeTrue();
            headers["Cache-Control"]!["example"]!.ToString().ShouldBe("private, no-cache");
        }
        responses["304"]!["content"].ShouldBeNull();
        responses["400"]!["$ref"]!.ToString().ShouldBe("#/components/responses/InvalidRequest");

        client.DefaultRequestHeaders.Authorization = new("Bearer", "local-1");
        using var grant = await client.PostAsync("/api/v2/sessions", null, Cancellation);
        var session = (await grant.Content.ReadFromJsonAsync<JsonObject>(Cancellation))!;
        client.DefaultRequestHeaders.Add("X-Beach-Session", session["sessionProof"]!.ToString());
        using var invalid = await client.GetAsync(path, Cancellation);
        var error = await invalid.CheckProblem(BadRequest, "invalidRequest");
        var schemas = doc["components"]!["schemas"]!;
        ContractChecks.CheckExample(schemas["V2Problem"], JsonNode.Parse(error.GetRawText()), schemas.ToJsonString());
        using var response = await client.GetAsync(path + "?view=board", Cancellation);
        var board = (await response.Content.ReadFromJsonAsync<JsonObject>(Cancellation))!;
        var media = responses["200"]!["content"]!["application/json"]!;
        ContractChecks.CheckExample(media["schema"], board, schemas.ToJsonString());
        board["open"]!.AsArray().Select(r => r!["name"]!.ToString()).ShouldBe(["Ice", "Towels"]);
        response.Headers.GetValues("X-Local-Event-Count").Single().ShouldBe("0");
        using var blocked = await client.PutAsync(path, null, Cancellation);
        blocked.StatusCode.ShouldBe(NotFound);
        api.UnexpectedCalls.ShouldBe(0);
    }

    [Fact]
    public async Task Create_LoopbackChecksThePublishedKeyExamplesAndValidationProblem()
    {
        await using var api = await LocalApi.StartAsync(0);
        using var client = Connect(api);
        const string path = "/api/v2/requests";
        var doc = (await client.GetFromJsonAsync<JsonObject>("/openapi/v2.json", Cancellation))!;
        var post = doc["paths"]![path]!["post"]!;
        post["operationId"]!.ToString().ShouldBe("createBeachListRequest");
        var key = post["parameters"]!.AsArray().Single()!;
        key["name"]!.ToString().ShouldBe("Idempotency-Key");
        key["in"]!.ToString().ShouldBe("header");
        key["required"]!.GetValue<bool>().ShouldBeTrue();
        var responses = post["responses"]!;
        responses["409"]!["$ref"]!.ToString().ShouldBe("#/components/responses/Conflict");
        responses["415"]!["$ref"]!.ToString().ShouldBe("#/components/responses/UnsupportedMediaType");
        var headers = responses["201"]!["headers"]!;
        headers["ETag"]!["required"]!.GetValue<bool>().ShouldBeTrue();
        headers["ETag"]!["example"]!.ToString().ShouldBe("\"1\"");
        headers["Location"]!["required"]!.GetValue<bool>().ShouldBeTrue();

        var input = post["requestBody"]!["content"]!["application/json"]!;
        var schemas = doc["components"]!["schemas"]!.ToJsonString();
        await BeachListClient.SignIn(client);
        client.DefaultRequestHeaders.Add("Idempotency-Key", key["example"]!.ToString());
        foreach (var example in new[] { "create-invalid", "create-for-another" })
        {
            var file = Path.Combine(AppContext.BaseDirectory, "Examples", "BeachList", example + ".json");
            var bad = JsonNode.Parse(await File.ReadAllTextAsync(file, Cancellation));
            Should.Throw<InvalidDataException>(() => ContractChecks.CheckExample(input["schema"], bad, schemas));
            using var rejected = await client.PostAsJsonAsync(path, bad, Cancellation);
            if (example == "create-for-another")
            {
                await rejected.CheckProblem(Forbidden, "forbidden");
                continue;
            }
            var problem = await rejected.CheckProblem(BadRequest, "validationFailed");
            var expected = responses["400"]!["content"]!["application/problem+json"]!["example"]!;
            expected["correlationId"] = problem.GetProperty("correlationId").GetString();
            JsonNode.DeepEquals(expected, JsonNode.Parse(problem.GetRawText())).ShouldBeTrue();
        }

        var body = input["examples"]!["towels"]!["value"];
        using var response = await client.PostAsJsonAsync(path, body, Cancellation);
        response.StatusCode.ShouldBe(Created);
        var item = await response.Content.ReadFromJsonAsync<JsonObject>(Cancellation);
        ContractChecks.CheckExample(responses["201"]!["content"]!["application/json"]!["schema"], item, schemas);
        response.Headers.GetValues("X-Local-Event-Count").Single().ShouldBe("0");
        api.UnexpectedCalls.ShouldBe(0);
    }

    [Fact]
    public async Task Complete_LoopbackMatchesPublishedHttpContractAndAllowsOnlyTheCompletionPut()
    {
        await using var api = await LocalApi.StartAsync(0);
        using var client = Connect(api);
        var doc = (await client.GetFromJsonAsync<JsonObject>("/openapi/v2.json", Cancellation))!;
        const string route = "/api/v2/requests/{id}/completion";
        var put = doc["paths"]![route]!["put"]!;
        put["operationId"]!.ToString().ShouldBe("completeBeachListRequest");
        put["requestBody"].ShouldBeNull();
        var parameters = put["parameters"]!.AsArray();
        var id = parameters.Single(p => p!["in"]!.ToString() == "path")!;
        id["schema"]!["format"]!.ToString().ShouldBe("uuid");
        var header = parameters.Single(p => p!["in"]!.ToString() == "header")!;
        header["name"]!.ToString().ShouldBe("X-Beach-Item-Version");
        header["required"]!.GetValue<bool>().ShouldBeTrue();
        header["schema"]!["minimum"]!.GetValue<int>().ShouldBe(1);
        var responses = put["responses"]!;
        var schemas = doc["components"]!["schemas"]!.ToJsonString();
        const string towels = "30000000-0000-0000-0000-000000000001";
        var path = route.Replace("{id}", towels);
        await BeachListClient.SignIn(client, "shared");
        using var wrongMethod = await client.PostAsync(path, null, Cancellation);
        wrongMethod.StatusCode.ShouldBe(NotFound);
        using var wrongPath = await client.PutAsync(path + "/other", null, Cancellation);
        wrongPath.StatusCode.ShouldBe(NotFound);

        foreach (var (target, version, status, component) in new[]
        {
            (path, "", BadRequest, "InvalidRequest"),
            (path, "2", PreconditionFailed, "PreconditionFailed"),
            (route.Replace("{id}", "30000000-0000-0000-0000-000000000099"), "1", NotFound, "NotFound"),
            (path + "?requestedBy=other", "1", Forbidden, "Forbidden")
        })
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, target);
            if (version.Length > 0) request.Headers.Add("X-Beach-Item-Version", version);
            using var response = await client.SendAsync(request, Cancellation);
            responses[((int)status).ToString()]!["$ref"]!.ToString().ShouldBe("#/components/responses/" + component);
            var error = doc["components"]!["responses"]![component]!["content"]!["application/problem+json"]!;
            var expected = error["example"]!;
            var actual = await response.CheckProblem(status, expected["code"]!.ToString());
            var body = JsonNode.Parse(actual.GetRawText());
            ContractChecks.CheckExample(error["schema"], body, schemas);
            expected["correlationId"] = actual.GetProperty("correlationId").GetString();
            JsonNode.DeepEquals(body, expected).ShouldBeTrue();
        }

        client.DefaultRequestHeaders.Add("X-Beach-Item-Version", header["example"]!.ToString());
        using var completed = await client.PutAsync(path, null, Cancellation);
        completed.StatusCode.ShouldBe(OK);
        var item = await completed.Content.ReadFromJsonAsync<JsonObject>(Cancellation);
        ContractChecks.CheckExample(responses["200"]!["content"]!["application/json"]!["schema"], item, schemas);
        item!["id"]!.ToString().ShouldBe(towels);
        item["requestedBy"]!["displayName"]!.ToString().ShouldBe("Member 6");
        item["completedBy"]!["displayName"]!.ToString().ShouldBe("Member 5");
        item["version"]!.GetValue<int>().ShouldBe(2);
        completed.Headers.GetValues("X-Local-Event-Count").Single().ShouldBe("0");
        api.UnexpectedCalls.ShouldBe(0);
    }

    [Fact]
    public async Task Corrections_LoopbackAcceptsPublishedExamplesAndBlocksUnscopedChanges()
    {
        await using var api = await LocalApi.StartAsync(0);
        using var client = Connect(api);
        await BeachListClient.SignIn(client, "shared");
        var doc = (await client.GetFromJsonAsync<JsonObject>("/openapi/v2.json", Cancellation))!;
        const string path = "/api/v2/requests";
        const string ice = path + "/30000000-0000-0000-0000-000000000003";
        var operations = doc["paths"]![path + "/{id}"]!;
        var patch = operations["patch"]!;
        var delete = operations["delete"]!;
        patch["operationId"]!.ToString().ShouldBe("editBeachListRequest");
        delete["operationId"]!.ToString().ShouldBe("removeBeachListRequest");
        delete["requestBody"].ShouldBeNull();
        delete["responses"]!["204"]!["content"].ShouldBeNull();
        var schemas = doc["components"]!["schemas"]!;
        var fields = schemas["EditBeachListRequest"]!;
        fields["minProperties"]!.GetValue<int>().ShouldBe(1);
        fields["additionalProperties"]!.GetValue<bool>().ShouldBeFalse();
        fields["properties"]!["quantity"]!["default"].ShouldBeNull();
        var input = patch["requestBody"]!["content"]!["application/json"]!["examples"]!["ice"]!["value"]!;
        foreach (var method in new[] { HttpMethod.Patch, HttpMethod.Delete })
        {
            var operation = method == HttpMethod.Patch ? patch : delete;
            var header = operation["parameters"]!.AsArray().Single(p => p!["name"]!.ToString() == "If-Match")!;
            header["in"]!.ToString().ShouldBe("header");
            header["required"]!.GetValue<bool>().ShouldBeTrue();
            operation["responses"]!["412"]!["$ref"]!.ToString().ShouldBe("#/components/responses/PreconditionFailed");
            foreach (var target in new[] { path, path + "/Ice", ice + "/completion", ice + "/other" })
            {
                using var invalid = new HttpRequestMessage(method, target);
                using var blocked = await client.SendAsync(invalid, Cancellation);
                blocked.StatusCode.ShouldBe(NotFound);
            }
            using var change = new HttpRequestMessage(method, ice);
            change.Headers.Add("If-Match", header["example"]!.ToString());
            if (method == HttpMethod.Patch) change.Content = JsonContent.Create(input);
            using var result = await client.SendAsync(change, Cancellation);
            result.Headers.GetValues("X-Local-Event-Count").Single().ShouldBe("0");
            if (method == HttpMethod.Patch)
            {
                result.StatusCode.ShouldBe(OK);
                var ok = patch["responses"]!["200"]!;
                result.Headers.ETag!.ToString().ShouldBe(ok["headers"]!["ETag"]!["example"]!.ToString());
                var edited = await result.Content.ReadFromJsonAsync<JsonObject>(Cancellation);
                ContractChecks.CheckExample(ok["content"]!["application/json"]!["schema"], edited, schemas.ToJsonString());
                edited!["quantity"]!.GetValue<int>().ShouldBe(2);
                edited["version"]!.GetValue<int>().ShouldBe(2);
            }
            else
            {
                result.StatusCode.ShouldBe(NoContent);
                (await result.Content.ReadAsByteArrayAsync(Cancellation)).ShouldBeEmpty();
            }
        }
        api.UnexpectedCalls.ShouldBe(0);
    }

    [Fact]
    public async Task SharedTablet_OpenApiExamplesMatchTheLoopbackSessionAndErrors()
    {
        await using var api = await LocalApi.StartAsync(0);
        using var client = Connect(api);
        var doc = (await client.GetFromJsonAsync<JsonObject>("/openapi/v2.json", Cancellation))!;
        var start = doc["paths"]!["/api/v2/sessions"]!["post"]!;
        var current = doc["paths"]!["/api/v2/sessions/current"]!["get"]!;
        var mode = start["parameters"]!.AsArray().Single()!;
        mode["name"]!.ToString().ShouldBe("mode");
        mode["in"]!.ToString().ShouldBe("query");
        mode["schema"]!["default"]!.ToString().ShouldBe("personal");
        mode["schema"]!["enum"]!.AsArray().Select(n => n!.ToString()).ShouldBe(["personal", "shared"]);
        mode["example"]!.ToString().ShouldBe("shared");

        client.DefaultRequestHeaders.Authorization = new("Bearer", "local-1");
        using var invalid = await client.PostAsync("/api/v2/sessions?mode=invalid", null, Cancellation);
        await invalid.CheckProblem(BadRequest, "invalidRequest");
        start["responses"]!["400"]!["$ref"]!.ToString().ShouldBe("#/components/responses/InvalidRequest");

        using var response = await client.PostAsync("/api/v2/sessions?mode=shared", null, Cancellation);
        response.StatusCode.ShouldBe(OK);
        var grant = (await response.Content.ReadFromJsonAsync<JsonObject>(Cancellation))!;
        client.DefaultRequestHeaders.Add("X-Beach-Session", grant["sessionProof"]!.ToString());
        var session = (await client.GetFromJsonAsync<JsonObject>("/api/v2/sessions/current", Cancellation))!;
        foreach (var (operation, actual) in new[] { (start, grant), (current, session) })
        {
            var media = operation["responses"]!["200"]!["content"]!["application/json"]!;
            var expected = media["example"]!;
            actual["mode"]!.ToString().ShouldBe("shared");
            JsonNode.DeepEquals(actual["mode"], expected["mode"]).ShouldBeTrue();
            JsonNode.DeepEquals(actual["capabilities"], expected["capabilities"]).ShouldBeTrue();
            ContractChecks.CheckExample(media["schema"], actual, doc["components"]!["schemas"]!.ToJsonString());
        }
        session.ContainsKey("sessionProof").ShouldBeFalse();
        using var denied = await client.GetAsync("/api/v2/smoke?capability=account.settings", Cancellation);
        await denied.CheckProblem(Forbidden, "forbidden");
        denied.Headers.GetValues("X-Local-Event-Count").Single().ShouldBe("0");
    }

    [Theory]
    [InlineData("personal")]
    [InlineData("shared")]
    public async Task MemberExamples_MatchLoopbackJsonAndAuthenticatedJpeg(string mode)
    {
        await using var api = await LocalApi.StartAsync(0);
        using var client = Connect(api);
        var doc = (await client.GetFromJsonAsync<JsonObject>("/openapi/v2.json", Cancellation))!;
        var paths = doc["paths"]!;
        var schemas = doc["components"]!["schemas"]!.ToJsonString();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "local-1");
        using var response = await client.PostAsync($"/api/v2/sessions?mode={mode}", null, Cancellation);
        var grant = (await response.Content.ReadFromJsonAsync<JsonObject>(Cancellation))!;
        client.DefaultRequestHeaders.Add("X-Beach-Session", grant["sessionProof"]!.ToString());

        foreach (var path in new[] { "/api/v2/me", "/api/v2/members" })
        {
            var json = paths[path]!["get"]!["responses"]!["200"]!["content"]!["application/json"]!;
            var actual = await client.GetFromJsonAsync<JsonNode>(path, Cancellation);
            var example = path.EndsWith("/me") ? json["examples"]![mode]!["value"] : json["example"];
            JsonNode.DeepEquals(actual, example).ShouldBeTrue();
            ContractChecks.CheckExample(json["schema"], actual, schemas);
        }

        var photo = paths["/api/v2/members/{id}/photo"]!["get"]!;
        var id = photo["parameters"]![0]!["example"]!.ToString();
        var url = $"/api/v2/members/{id}/photo";
        using var image = await client.GetAsync(url, Cancellation);
        image.StatusCode.ShouldBe(OK);
        image.Headers.CacheControl!.NoStore.ShouldBeTrue();
        image.Content.Headers.ContentType!.MediaType.ShouldBe("image/jpeg");
        image.Headers.GetValues("X-Content-Type-Options").Single().ShouldBe("nosniff");
        image.Headers.GetValues("X-Local-Event-Count").Single().ShouldBe("0");
        var bytes = await image.Content.ReadAsByteArrayAsync(Cancellation);
        bytes.ShouldBe(await File.ReadAllBytesAsync(
            Path.Combine(AppContext.BaseDirectory, "MyStaticFiles", "images", "test-avatar.jpeg"), Cancellation));
        using var missing = await client.GetAsync("/api/v2/members/10000000-0000-0000-0000-000000000002/photo", Cancellation);
        await missing.CheckProblem(NotFound, "notFound");
        using var blocked = await client.GetAsync("/api/v2/members/other/route", Cancellation);
        blocked.StatusCode.ShouldBe(NotFound);
        api.UnexpectedCalls.ShouldBe(0);
    }

    private static HttpClient Connect(LocalApi api)
    {
        api.Address.IsLoopback.ShouldBeTrue();
        return new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = api.Address
        };
    }

    private static async Task CheckScore(HttpClient client, int wins, int events)
    {
        using var response = await client.GetAsync("/api/scores", Cancellation);
        response.StatusCode.ShouldBe(OK);
        response.Headers.GetValues("X-Local-Event-Count").Single().ShouldBe(events.ToString());
        var scores = await response.Content.ReadFromJsonAsync<JsonElement[]>(Cancellation);
        scores!.Length.ShouldBe(6);
        scores.Single(score => score.GetProperty("id").GetString() == ScoreId)
            .GetProperty("winCount").GetInt32().ShouldBe(wins);
    }
}
