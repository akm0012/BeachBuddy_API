using System.Text.Json.Nodes;
using BeachBuddy.Local.OpenApi;

namespace BeachBuddy.IntegrationTests.V2;

public class ContractTests
{
    [Fact]
    public async Task Export_IsDeterministicAndExcludesLocalAndLegacyRoutes()
    {
        var json = await V2Contract.GenerateAsync();
        (await V2Contract.GenerateAsync()).ShouldBe(json);
        var document = JsonNode.Parse(json)!;
        document["info"]!["version"]!.ToString().ShouldBe("v2");
        document["openapi"]!.ToString().ShouldStartWith("3.1.");
        foreach (var path in document["paths"]!.AsObject())
        {
            path.Key.ShouldStartWith("/api/v2/");
            path.Key.ShouldNotStartWith("/api/v2/smoke");
        }
        json.ShouldNotContain("X-Local-Caller");
        json.ShouldNotContain("AppToken");
    }

    [Fact]
    public async Task Export_RejectsAnUndocumentedMethod()
    {
        var json = await V2Contract.GenerateAsync();
        // Supply a different inventory, without registering a test operation.
        Should.Throw<InvalidDataException>(() => ContractChecks.Validate(json, ["GET /api/v2/smoke"]))
            .Message.ShouldContain("mapped V2 routes");
    }

    [Theory]
    [InlineData("jpeg", "binary JPEG")]
    [InlineData("caller", "does not match its schema")]
    [InlineData("proof", "require bearer access")]
    [InlineData("schema", "Expected a schema")]
    [InlineData("example", "does not match its schema")]
    [InlineData("status", "matching Problem Details")]
    [InlineData("security", "require bearer access")]
    [InlineData("challenge", "needs WWW-Authenticate")]
    public async Task Export_RejectsInvalidContractMetadata(string change, string reason)
    {
        var document = JsonNode.Parse(await V2Contract.GenerateAsync())!;
        var response = document["components"]!["responses"]!["Unauthorized"]!;
        var media = response["content"]!["application/problem+json"]!;
        switch (change)
        {
            case "jpeg":
                document["paths"]!["/api/v2/members/{id}/photo"]!["get"]!["responses"]!["200"]!["content"]!
                    ["image/jpeg"]!["schema"]!["format"] = "text";
                break;
            case "caller":
                document["paths"]!["/api/v2/me"]!["get"]!["responses"]!["200"]!["content"]!["application/json"]!
                    ["examples"]!["shared"]!["value"]!["mode"] = "invalid";
                break;
            case "proof": document["paths"]!["/api/v2/sessions/current"]!["delete"]!.AsObject().Remove("security"); break;
            case "schema": media.AsObject().Remove("schema"); break;
            case "example": media["example"]!["correlationId"] = "invalid"; break;
            case "status": media["example"]!["status"] = 403; break;
            case "security": document["security"] = new JsonArray(); break;
            case "challenge": response.AsObject().Remove("headers"); break;
        }
        Should.Throw<InvalidDataException>(() => ContractChecks.Validate(document.ToJsonString(), []))
            .Message.ShouldContain(reason);
    }

    [Fact]
    public void Example_NullValue_MustBeAllowedBySchema()
    {
        var schema = JsonNode.Parse("""{"type":"object","properties":{"completedAt":{"type":["string","null"]}}}""");
        var example = JsonNode.Parse("""{"completedAt":null}""");
        ContractChecks.CheckExample(schema, example, "{}");
        schema!["properties"]!["completedAt"]!["type"] = "string";
        Should.Throw<InvalidDataException>(() => ContractChecks.CheckExample(schema, example, "{}"));
    }
}
