using System.Text.Json.Nodes;
using BeachBuddy.Local.OpenApi;

namespace BeachBuddy.IntegrationTests.V2;

// Offline mobile examples. HTTP behavior will be tested against these same files as each route ships.
public class BeachListExampleTests
{
    private static JsonObject Read(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Examples", "BeachList", name + ".json");
        return JsonNode.Parse(File.ReadAllText(path))!.AsObject();
    }

    [Fact]
    public void Board_RefreshAfterMissedEventsAndMidnight_ReplacesBothSections()
    {
        var empty = Read("board-empty");
        var first = Read("board-open");
        var refreshed = Read("board-refreshed");
        var tomorrow = Read("board-next-day");
        var towels = Read("towels-open");
        var done = Read("towels-completed");
        var ice = Read("ice-open");

        empty["open"]!.AsArray().Count.ShouldBe(0);
        empty["completedToday"]!.AsArray().Count.ShouldBe(0);
        JsonNode.DeepEquals(first["open"]!.AsArray().Single(), towels).ShouldBeTrue();
        first["completedToday"]!.AsArray().Count.ShouldBe(0);
        JsonNode.DeepEquals(refreshed["open"]!.AsArray().Single(), ice).ShouldBeTrue();
        JsonNode.DeepEquals(refreshed["completedToday"]!.AsArray().Single(), done).ShouldBeTrue();
        JsonNode.DeepEquals(tomorrow["open"], refreshed["open"]).ShouldBeTrue();
        tomorrow["completedToday"]!.AsArray().Count.ShouldBe(0);

        var boards = new[] { empty, first, refreshed, tomorrow };
        boards.Select(b => b["revision"]!.GetValue<int>()).ShouldBe([0, 1, 3, 3]);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        foreach (var board in boards)
        {
            board.Select(p => p.Key).ShouldBe(
                ["revision", "timeZone", "dayStart", "dayEnd", "open", "completedToday"], ignoreOrder: true);
            board["timeZone"]!.ToString().ShouldBe(zone.Id);
            var start = TimeZoneInfo.ConvertTime(board["dayStart"]!.GetValue<DateTimeOffset>(), zone);
            var end = TimeZoneInfo.ConvertTime(board["dayEnd"]!.GetValue<DateTimeOffset>(), zone);
            start.TimeOfDay.ShouldBe(TimeSpan.Zero);
            end.DateTime.ShouldBe(start.Date.AddDays(1));
            foreach (var item in board["completedToday"]!.AsArray())
            {
                var completed = item!["completedAt"]!.GetValue<DateTimeOffset>();
                (completed >= start && completed < end).ShouldBeTrue();
            }
        }
        tomorrow["dayStart"]!.ToString().ShouldBe(refreshed["dayEnd"]!.ToString());
        ice["createdAt"]!.GetValue<DateTimeOffset>().ShouldBeLessThan(tomorrow["dayStart"]!.GetValue<DateTimeOffset>());
    }

    [Fact]
    public async Task Items_CreationCompletionAndEdit_PreserveIdentityAndUseOnlyRosterFields()
    {
        var spec = JsonNode.Parse(await V2Contract.GenerateAsync())!;
        var members = spec["paths"]!["/api/v2/members"]!["get"]!["responses"]!["200"]!["content"]!
            ["application/json"]!["example"]!.AsArray();
        var phone = members.Single(m => m!["id"]!.ToString() == "10000000-0000-0000-0000-000000000001");
        var tablet = members.Single(m => m!["id"]!.ToString() == "10000000-0000-0000-0000-000000000002");
        var towels = Read("towels-open");
        var ice = Read("ice-open");

        foreach (var item in new[] { towels, ice })
        {
            item.Select(p => p.Key).ShouldBe(
                ["id", "name", "quantity", "requestedBy", "createdAt", "completedAt", "completedBy", "version"],
                ignoreOrder: true);
            Guid.TryParseExact(item["id"]!.ToString(), "D", out _).ShouldBeTrue();
            item["completedAt"].ShouldBeNull();
            item["completedBy"].ShouldBeNull();
            item["version"]!.GetValue<int>().ShouldBe(1);
            item["createdAt"]!.ToString().ShouldEndWith("Z");
        }
        JsonNode.DeepEquals(towels["requestedBy"], phone).ShouldBeTrue();
        JsonNode.DeepEquals(ice["requestedBy"], tablet).ShouldBeTrue();
        towels["id"]!.ToString().ShouldNotBe(ice["id"]!.ToString());
        var create = Read("create-towels");
        create["name"]!.ToString().ShouldBe(towels["name"]!.ToString());
        create["quantity"]!.GetValue<int>().ShouldBe(2);
        towels["quantity"]!.GetValue<int>().ShouldBe(2);
        var done = Read("towels-completed");
        done["completedAt"]!.GetValue<DateTimeOffset>().ShouldBeGreaterThan(towels["createdAt"]!.GetValue<DateTimeOffset>());
        towels["completedAt"] = done["completedAt"]!.DeepClone();
        towels["completedBy"] = tablet!.DeepClone();
        towels["version"] = 2;
        JsonNode.DeepEquals(done, towels).ShouldBeTrue();

        var addIce = Read("create-ice");
        addIce.ContainsKey("quantity").ShouldBeFalse();
        ice["name"]!.ToString().ShouldBe(addIce["name"]!.ToString().Trim());
        ice["quantity"]!.GetValue<int>().ShouldBe(1);
        ice["quantity"] = Read("edit-ice")["quantity"]!.GetValue<int>();
        ice["version"] = 2;
        JsonNode.DeepEquals(ice, Read("ice-edited")).ShouldBeTrue();
    }

    [Fact]
    public async Task Failures_MatchPublishedProblemDetailsAndIdentifyInvalidFields()
    {
        var spec = JsonNode.Parse(await V2Contract.GenerateAsync())!;
        var schemas = spec["components"]!["schemas"]!;
        foreach (var (file, status, code) in new[]
        {
            ("validation-failed", 400, "validationFailed"), ("forbidden", 403, "forbidden"),
            ("not-found", 404, "notFound"), ("conflict", 409, "conflict"),
            ("precondition-failed", 412, "preconditionFailed")
        })
        {
            var problem = Read(file);
            ContractChecks.CheckExample(schemas["V2Problem"], problem, schemas.ToJsonString());
            problem["status"]!.GetValue<int>().ShouldBe(status);
            problem["code"]!.ToString().ShouldBe(code);
        }
        var invalid = Read("create-invalid");
        invalid["name"]!.ToString().Trim().ShouldBeEmpty();
        invalid["quantity"]!.GetValue<int>().ShouldBe(100);
        Read("validation-failed")["errors"]!.AsObject().Select(e => e.Key).ShouldBe(["name", "quantity"], ignoreOrder: true);
        var spoof = Read("create-for-another");
        spoof.Remove("requestedBy").ShouldBeTrue();
        JsonNode.DeepEquals(spoof, Read("create-towels")).ShouldBeTrue();
    }
}
