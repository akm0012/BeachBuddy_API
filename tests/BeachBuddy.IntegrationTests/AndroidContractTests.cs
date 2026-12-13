using System.Text.Json;
using BeachBuddy.Entities;
using BeachBuddy.Enums;
using Microsoft.EntityFrameworkCore;
using static System.Net.Http.HttpMethod;
using static System.Net.HttpStatusCode;

namespace BeachBuddy.IntegrationTests;

[Collection<ApiCollection>]
public class AndroidContractTests(TestDatabase database)
{
    private const string Dashboard = "/api/dashboard?lat=10&lon=-20";
    private const string OpenItems = "/api/requestedItems/notCompleted";
    private const string Reminder = "/api/sunscreenReminder/sunscreenApplied/";
    private static readonly Guid Unknown = Guid.Parse("40000000-0000-0000-0000-000000000099");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AndroidRoutes_AbsentOrInvalidHeader_RejectAllEightWithoutSideEffects(bool invalid)
    {
        await using var api = await database.OpenAsync();
        using var client = api.NewClient(authorized: false);
        if (invalid) client.DefaultRequestHeaders.Add("AppToken", Guid.NewGuid().ToString("N"));
        var member = api.Members[0];
        var item = Request(member.Id, "Towel", 0);
        var score = new Score { Name = "Volley", WinCount = 2, UserId = member.Id };
        await api.SeedAsync(item, score);

        await client.Send(Get, Dashboard, Unauthorized);
        await client.Send(Post, "/api/dashboard/refresh", Unauthorized);
        await client.Send(Get, OpenItems, Unauthorized);
        await client.Send(Post, $"/api/requestedItems/{item.Id}", Unauthorized, new { isRequestCompleted = true });
        await client.Send(Post, "/api/addScore", Unauthorized, new { name = "Catch" });
        await client.Send(Post, $"/api/updateScore/{score.Id}", Unauthorized, new { WinCount = 5 });
        await client.Send(Post, "/api/devices", Unauthorized, new { deviceToken = "synthetic-installation" });
        await client.Send(Post, Reminder + member.Id, Unauthorized);

        (await api.WithDatabase(db => db.Scores.SingleAsync())).WinCount.ShouldBe(2);
        (await api.WithDatabase(db => db.RequestedItems.SingleAsync())).IsRequestCompleted.ShouldBeFalse();
        (await api.WithDatabase(db => db.Devices.AnyAsync())).ShouldBeFalse();
        api.Providers.Events.ShouldBeEmpty();
        api.Reminders.DequeueSunscreenReminders().ShouldBeEmpty();
    }

    [Fact]
    public async Task Dashboard_ValidCoordinates_ExposesAndroidNamesNestedObjectsAndEpochSeconds()
    {
        await using var api = await database.OpenAsync();
        api.Providers.AllowForecast = true;
        var member = api.Members[1];
        var score = new Score { Name = "Volley", UserId = member.Id, WinCount = 3 };
        await api.SeedAsync(score);

        var json = await api.Client.Send(Get, Dashboard, OK);

        var users = json.GetProperty("users");
        users.GetArrayLength().ShouldBe(6);
        var user = users.EnumerateArray().Single(u => u.GetProperty("id").GetGuid() == member.Id);
        AssertUser(user, member);
        var row = user.GetProperty("scores").EnumerateArray().Single();
        row.GetProperty("id").GetGuid().ShouldBe(score.Id);
        row.GetProperty("userId").GetGuid().ShouldBe(member.Id);
        row.GetProperty("name").GetString().ShouldBe("Volley");
        row.GetProperty("winCount").GetInt32().ShouldBe(3);

        var beach = json.GetProperty("beachConditions");
        foreach (var key in new[] { "updatedTime", "flagColor", "surfHeight", "surfCondition", "jellyFishPresent", "respiratoryIrritation" })
            beach.GetProperty(key).ValueKind.ShouldBe(JsonValueKind.String);
        var uv = json.GetProperty("dashboardUvDto");
        uv.GetProperty("uv").GetDouble().ShouldBe(3.25);
        uv.GetProperty("uv_max").GetDouble().ShouldBe(6.5);
        uv.GetProperty("uv_time").GetDateTimeOffset().Offset.ShouldBe(TimeSpan.Zero);
        uv.GetProperty("uv_max_time").GetDateTimeOffset().Offset.ShouldBe(TimeSpan.Zero);
        for (var i = 1; i <= 6; i++)
            uv.GetProperty("safe_exposure_time").GetProperty($"st{i}").GetInt32().ShouldBe(10 + i);

        var forecast = json.GetProperty("weatherInfo");
        var current = forecast.GetProperty("current");
        current.GetProperty("dt").GetInt64().ShouldBe(1700000000L);
        current.GetProperty("feels_like").GetDouble().ShouldBe(78);
        current.GetProperty("wind_speed").GetDouble().ShouldBe(6);
        current.GetProperty("weather")[0].GetProperty("icon").GetString().ShouldBe("01d");
        forecast.GetProperty("hourly")[0].GetProperty("dt").GetInt64().ShouldBe(1700003600L);
        var daily = forecast.GetProperty("daily")[0];
        daily.GetProperty("temp").GetProperty("max").GetDouble().ShouldBe(80);
        daily.GetProperty("feels_like").GetProperty("day").GetDouble().ShouldBe(82);
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Dashboard_InvalidCoordinates_ReturnsValidationErrorBeforeProviderAccess()
    {
        await using var api = await database.OpenAsync();
        var problem = await api.Client.Send(Get, "/api/dashboard?lat=91&lon=10", BadRequest);
        problem.GetProperty("errors").ValueKind.ShouldBe(JsonValueKind.Object);
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task DashboardRefresh_Authorized_RequestsOneSilentRefresh()
    {
        await using var api = await database.OpenAsync();
        await api.Client.Send(Post, "/api/dashboard/refresh", OK);

        var signal = api.Providers.Events.ShouldHaveSingleItem();
        signal.Type.ShouldBe(NotificationType.DashboardPulledToRefresh);
        signal.DataOnly.ShouldBeTrue();
    }

    [Fact]
    public async Task BeachList_Completion_PreservesOrderRequesterAndStateAcrossClients()
    {
        await using var api = await database.OpenAsync();
        var member = api.Members[2];
        var first = Request(member.Id, "Towel", 1);
        var last = Request(api.Members[3].Id, "Mat", 3);
        var done = Request(member.Id, "Chair", 2);
        done.IsRequestCompleted = true;
        done.CompletedDateTime = done.CreatedDateTime.AddMinutes(1);
        await api.SeedAsync(last, done, first);

        var open = await api.Client.Send(Get, OpenItems, OK);

        open.EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ShouldBe(new[] { first.Id, last.Id });
        var row = open[0];
        row.GetProperty("name").GetString().ShouldBe(first.Name);
        row.GetProperty("count").GetInt32().ShouldBe(2);
        row.GetProperty("requestedByUserId").GetGuid().ShouldBe(member.Id);
        AssertUser(row.GetProperty("requestedByUser"), member);
        row.GetProperty("createdDateTime").GetDateTimeOffset().ShouldBe(first.CreatedDateTime);
        row.GetProperty("completedDateTime").ValueKind.ShouldBe(JsonValueKind.Null);
        row.GetProperty("isRequestCompleted").GetBoolean().ShouldBeFalse();

        var body = new { Name = first.Name, Count = 2, isRequestCompleted = true };
        await api.Client.Send(Post, $"/api/requestedItems/{Unknown}", NotFound, body);
        api.Providers.Events.ShouldBeEmpty();
        var completed = await api.Client.Send(Post, $"/api/requestedItems/{first.Id}", OK, body);
        completed.GetProperty("isRequestCompleted").GetBoolean().ShouldBeTrue();
        var time = completed.GetProperty("completedDateTime").GetDateTimeOffset();
        time.Offset.ShouldBe(TimeSpan.Zero);
        AssertUser(completed.GetProperty("requestedByUser"), member);
        var saved = await api.WithDatabase(db => db.RequestedItems.SingleAsync(i => i.Id == first.Id));
        saved.IsRequestCompleted.ShouldBeTrue();
        saved.CompletedDateTime.ShouldBe(time);
        using var reader = api.NewClient();
        var remaining = await reader.Send(Get, OpenItems, OK);
        remaining.EnumerateArray().Single().GetProperty("id").GetGuid().ShouldBe(last.Id);
        var signal = api.Providers.Events.ShouldHaveSingleItem();
        signal.Type.ShouldBe(NotificationType.RequestedItemCompleted);
        signal.ItemId.ShouldBe(first.Id);
        signal.DataOnly.ShouldBeTrue();
    }

    [Fact]
    public async Task Games_CreateAndUpdate_StoresOneAbsoluteTotalAndRejectsInvalidWrites()
    {
        await using var api = await database.OpenAsync();
        await api.Client.Send(Post, "/api/addScore", BadRequest, new { name = "" });
        (await api.WithDatabase(db => db.Scores.AnyAsync())).ShouldBeFalse();
        await api.Client.Send(Post, "/api/addScore", OK, new { name = "Volley" });

        var scores = await api.WithDatabase(db => db.Scores.ToListAsync());
        scores.Select(s => s.UserId).Order().ShouldBe(api.Members.Select(m => m.Id).Order());
        scores.ShouldAllBe(s => s.WinCount == 0 && s.Name == "Volley");
        var target = scores.Single(s => s.UserId == api.Members[4].Id);
        var path = $"/api/updateScore/{target.Id}";
        await api.Client.Send(Post, path, NoContent, new { WinCount = 5 });
        await api.Client.Send(Post, path, BadRequest, new { WinCount = -1 });
        await api.Client.Send(Post, $"/api/updateScore/{Unknown}", NotFound, new { WinCount = 3 });

        var saved = await api.WithDatabase(db => db.Scores.ToListAsync());
        saved.Single(s => s.Id == target.Id).WinCount.ShouldBe(5);
        saved.Where(s => s.Id != target.Id).ShouldAllBe(s => s.WinCount == 0);
        api.Providers.Events.Count.ShouldBe(2);
        api.Providers.Events.ShouldAllBe(e => e.Type == NotificationType.ScoreUpdated && e.DataOnly);
    }

    [Fact]
    public async Task RegisterDevice_AndroidBody_StoresOnceAndRejectsMissingValue()
    {
        await using var api = await database.OpenAsync();
        await api.Client.Send(Post, "/api/devices", BadRequest, new { });
        (await api.WithDatabase(db => db.Devices.AnyAsync())).ShouldBeFalse();
        var body = new { deviceToken = "synthetic-installation" };
        await api.Client.Send(Post, "/api/devices", NoContent, body);
        await api.Client.Send(Post, "/api/devices", NoContent, body);
        await api.Client.Send(Post, "/api/devices", BadRequest, new { deviceToken = " " });
        (await api.WithDatabase(db => db.Devices.SingleAsync())).DeviceToken.ShouldBe(body.deviceToken);
        using var reader = api.NewClient();
        var devices = await reader.Send(Get, "/api/devices", OK);
        var listed = devices.EnumerateArray().Single();
        listed.GetProperty("deviceToken").GetString().ShouldBe(body.deviceToken);
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task SunscreenApplied_SelectedMember_QueuesOnlyExistingTarget()
    {
        await using var api = await database.OpenAsync();
        var id = api.Members[4].Id;
        await api.Client.Send(Post, Reminder + Unknown, NotFound);
        await api.Client.Send(Post, Reminder + id, OK);

        api.Reminders.DequeueSunscreenReminders().ShouldHaveSingleItem().UserId.ShouldBe(id);
        api.Providers.Events.ShouldBeEmpty();
    }

    private static RequestedItem Request(Guid requester, string name, int minute) => new()
    {
        Name = name, Count = 2, RequestedByUserId = requester,
        CreatedDateTime = new DateTimeOffset(2025, 6, 1, 12, minute, 0, TimeSpan.Zero)
    };

    private static void AssertUser(JsonElement value, User member)
    {
        value.GetProperty("id").GetGuid().ShouldBe(member.Id);
        value.GetProperty("firstName").GetString().ShouldBe(member.FirstName);
        value.GetProperty("lastName").GetString().ShouldBe(member.LastName);
        value.GetProperty("fullName").GetString().ShouldBe($"{member.FirstName} {member.LastName}");
        value.GetProperty("skinType").GetInt32().ShouldBe((int)member.SkinType);
        value.GetProperty("phoneNumber").ValueKind.ShouldBe(JsonValueKind.String);
        value.GetProperty("photoUrl").ValueKind.ShouldBe(JsonValueKind.String);
        value.GetProperty("scores").ValueKind.ShouldBe(JsonValueKind.Array);
    }
}
