using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Nodes;
using BeachBuddy.UnitTests.Fixtures;
using Microsoft.EntityFrameworkCore;
using static System.Net.HttpStatusCode;

namespace BeachBuddy.IntegrationTests.V2;

[Collection<ApiCollection>]
public class MemberTests(TestDatabase database)
{
    private const string Me = "/api/v2/me";
    private const string Roster = "/api/v2/members";
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;
    private static string Photo(Guid id) => $"{Roster}/{id:D}/photo";

    private static async Task<JsonNode> SignIn(HttpClient client, string token, string mode)
    {
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var response = await client.PostAsync($"/api/v2/sessions?mode={mode}", null, Cancellation);
        response.StatusCode.ShouldBe(OK);
        var grant = (await response.Content.ReadFromJsonAsync<JsonNode>(Cancellation))!;
        client.DefaultRequestHeaders.Add("X-Beach-Session", grant["sessionProof"]!.ToString());
        return grant;
    }

    private static async Task<JsonNode> Read(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Cancellation);
        response.StatusCode.ShouldBe(OK);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        return (await response.Content.ReadFromJsonAsync<JsonNode>(Cancellation))!;
    }

    [Fact]
    public async Task Roster_AllSixMembersInBothModes_SeeSameOrderedPublicFieldsAndOwnPermissions()
    {
        var clock = new ManualClock();
        await using var api = await database.OpenAsync(clock: clock);
        var expected = new JsonArray();
        foreach (var member in api.Members.Reverse())
            expected.Add(new JsonObject
            {
                ["id"] = member.Id.ToString(), ["displayName"] = member.FirstName,
                ["photoUrl"] = member == api.Members[0] ? Photo(member.Id) : null
            });

        foreach (var mode in new[] { "personal", "shared" })
        for (var index = 0; index < api.Members.Length; index++)
        {
            using var client = api.NewClient(authorized: false);
            var grant = await SignIn(client, $"local-{index + 1}-{clock.Now.ToUnixTimeSeconds()}", mode);
            clock.Now = clock.Now.AddSeconds(1);
            var roster = await Read(client, Roster);
            JsonNode.DeepEquals(roster, expected).ShouldBeTrue();
            var row = roster.AsArray().Single(m => m!["id"]!.ToString() == grant["memberId"]!.ToString())!;
            var caller = await Read(client, Me + "?memberId=" + api.Members[0].Id + "&mode=personal");
            caller.AsObject().Select(p => p.Key).ShouldBe(
                ["memberId", "displayName", "photoUrl", "mode", "capabilities"], ignoreOrder: true);
            caller["memberId"]!.ToString().ShouldBe(api.Members[index].Id.ToString());
            caller["displayName"]!.ToString().ShouldBe(row["displayName"]!.ToString());
            JsonNode.DeepEquals(caller["photoUrl"], row["photoUrl"]).ShouldBeTrue();
            caller["mode"]!.ToString().ShouldBe(mode);
            JsonNode.DeepEquals(caller["capabilities"], grant["capabilities"]).ShouldBeTrue();
            caller["capabilities"]!.AsArray().Count.ShouldBe(mode == "shared" ? 5 : 8);
        }
        api.Providers.Events.ShouldBeEmpty();
        api.Reminders.DequeueSunscreenReminders().ShouldBeEmpty();
    }

    [Fact]
    public async Task Roster_TiedFirstNames_SortByStableIdAndNeverExposeStoredPaths()
    {
        await using var api = await database.OpenAsync();
        using var client = api.NewClient(false);
        await SignIn(client, "local-1", "personal");
        var invalid = new string?[] { null, "", "StaticFiles/images/missing.jpeg",
            "https://example.invalid/test-avatar.jpeg", "StaticFiles/images/../images/test-avatar.jpeg",
            "StaticFiles/images/test-avatar.jpeg?ignored" };
        await api.WithDatabase(async db =>
        {
            var rows = await db.Users.OrderBy(m => m.Id).ToListAsync(Cancellation);
            for (var i = 0; i < rows.Count; i++)
            {
                rows[i].FirstName = i % 2 == 0 ? "Sam" : "sam";
                rows[i].PhotoUrl = invalid[i];
            }
            return await db.SaveChangesAsync(Cancellation);
        });

        var roster = (await Read(client, Roster)).AsArray();
        roster.Select(m => m!["id"]!.ToString()).ShouldBe(api.Members.Select(m => m.Id.ToString()));
        roster.All(m => m!["photoUrl"] == null).ShouldBeTrue();
        foreach (var id in api.Members.Select(m => m.Id).Append(TestRoster.UnknownMemberId))
        {
            using var response = await client.GetAsync(Photo(id), Cancellation);
            await response.CheckProblem(NotFound, "notFound");
        }
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task MemberReads_RequireActiveRosterAccess_EvenWhenPhotoDoesNotExist()
    {
        await using var api = await database.OpenAsync(withV2Probe: true);
        using var tablet = api.NewClient(false);
        await SignIn(tablet, "local-1", "shared");
        using var ended = await tablet.DeleteAsync("/api/v2/sessions/current", Cancellation);
        ended.StatusCode.ShouldBe(NoContent);
        using var missingProof = api.NewClient(false);
        missingProof.DefaultRequestHeaders.Authorization = new("Bearer", "local-1");
        using var unknown = api.NewClient(false);
        unknown.DefaultRequestHeaders.Authorization = new("Bearer", "local-99");
        // The test principal satisfies the general V2 gate but has no active roster session.
        using var probe = api.NewClient(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Probe")], "Test")));
        foreach (var path in new[] { Me, Roster, Photo(api.Members[0].Id), Photo(TestRoster.UnknownMemberId) })
        {
            foreach (var client in new[] { api.Client, missingProof, tablet })
            {
                using var response = await client.GetAsync(path, Cancellation);
                await response.CheckProblem(Unauthorized, "authenticationRequired");
                response.Headers.WwwAuthenticate.Single().Scheme.ShouldBe("Bearer");
            }
            foreach (var client in new[] { unknown, probe })
            {
                using var response = await client.GetAsync(path, Cancellation);
                await response.CheckProblem(Forbidden, "forbidden");
            }
        }
        api.Providers.Events.ShouldBeEmpty();
    }
}
