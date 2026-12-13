using System.Net.Http.Json;
using System.Text.Json;
using BeachBuddy.Entities;
using Microsoft.EntityFrameworkCore;
using static System.Net.Http.HttpMethod;
using static System.Net.HttpStatusCode;

namespace BeachBuddy.IntegrationTests;

[Collection<ApiCollection>]
public class DataRouteTests(TestDatabase database)
{
    private static readonly Guid Missing = Guid.Parse("50000000-0000-0000-0000-000000000099");

    [Fact]
    public async Task Users_ListAndDetail_ReturnSortedMembersAndDifferentScoreLoading()
    {
        await using var api = await database.OpenAsync();
        var member = api.Members[1];
        var score = new Score { UserId = member.Id, Name = "Catch", WinCount = 4 };
        await api.SeedAsync(score);

        var users = await api.Client.Send(Get, "/api/users", OK);
        var detail = await api.Client.Send(Get, $"/api/users/{member.Id}", OK);

        users.EnumerateArray().Select(u => u.GetProperty("firstName").GetString())
            .ShouldBe(api.Members.Select(m => m.FirstName).Order());
        var listed = users.EnumerateArray().Single(u => u.GetProperty("id").GetGuid() == member.Id);
        var nested = listed.GetProperty("scores").EnumerateArray().Single();
        nested.GetProperty("userId").GetGuid().ShouldBe(member.Id);
        nested.GetProperty("id").GetGuid().ShouldBe(score.Id);
        nested.GetProperty("winCount").GetInt32().ShouldBe(4);
        detail.GetProperty("id").GetGuid().ShouldBe(member.Id);
        detail.GetProperty("fullName").GetString().ShouldBe($"{member.FirstName} {member.LastName}");
        // The single-user repository query does not include scores.
        detail.GetProperty("scores").GetArrayLength().ShouldBe(0);
        await api.Client.Send(Get, $"/api/users/{Missing}", NotFound);
    }

    [Fact]
    public async Task UpdateUser_ValidThenRejectedWrites_PreservesLastSavedValuesAndOtherMembers()
    {
        await using var api = await database.OpenAsync();
        var member = api.Members[2];
        var path = $"/api/users/{member.Id}";
        var update = new { firstName = "Edited", lastName = "Member", skinType = 4 };
        await api.Client.Send(Post, path, NoContent, update);
        await api.Client.Send(Post, path, BadRequest, new { lastName = "Missing first name", skinType = 1 });
        await api.Client.Send(Post, path, BadRequest, new { firstName = "Other", lastName = new string('x', 51) });
        await api.Client.Send(Post, $"/api/users/{Missing}", NotFound, update);

        var rows = await api.WithDatabase(db => db.Users.ToListAsync());
        rows.Count.ShouldBe(6);
        var edited = rows.Single(m => m.Id == member.Id);
        edited.FirstName.ShouldBe("Edited");
        edited.LastName.ShouldBe("Member");
        ((int)edited.SkinType).ShouldBe(4);
        foreach (var original in api.Members.Where(m => m.Id != member.Id))
        {
            var other = rows.Single(m => m.Id == original.Id);
            other.FirstName.ShouldBe(original.FirstName);
            other.LastName.ShouldBe(original.LastName);
            other.SkinType.ShouldBe(original.SkinType);
        }
        using var reader = api.NewClient();
        var detail = await reader.Send(Get, path, OK);
        detail.GetProperty("fullName").GetString().ShouldBe("Edited Member");
        detail.GetProperty("skinType").GetInt32().ShouldBe(4);
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Inventory_CreateReadUpdateDelete_ReturnsLocationAndKeepsRequestsSeparate()
    {
        await using var api = await database.OpenAsync();
        var request = new RequestedItem
        {
            Name = "Chair", Count = 7, RequestedByUserId = api.Members[0].Id,
            CreatedDateTime = DateTimeOffset.UnixEpoch
        };
        await api.SeedAsync(request, new Item { Name = "Towel", Count = 3 });
        var cancellation = TestContext.Current.CancellationToken;

        using var created = await api.Client.PostAsJsonAsync("/api/items",
            new { name = "Chair", count = 2, description = "Folding", imageUrl = "/synthetic/chair.png" }, cancellation);

        created.StatusCode.ShouldBe(Created);
        var json = await created.Content.ReadFromJsonAsync<JsonElement>(cancellation);
        var id = json.GetProperty("id").GetGuid();
        id.ShouldNotBe(Guid.Empty);
        var path = $"/api/items/{id}";
        created.Headers.Location.ShouldNotBeNull().AbsolutePath.ShouldBe(path);
        json.GetProperty("name").GetString().ShouldBe("Chair");
        json.GetProperty("count").GetInt32().ShouldBe(2);
        var detail = await api.Client.Send(Get, path, OK);
        detail.GetProperty("description").GetString().ShouldBe("Folding");
        detail.GetProperty("imageUrl").GetString().ShouldBe("/synthetic/chair.png");
        var list = await api.Client.Send(Get, "/api/items", OK);
        list.EnumerateArray().Select(row => row.GetProperty("name").GetString()).ShouldBe(new[] { "Chair", "Towel" });

        await api.Client.Send(Post, path, NoContent, new { name = "Seat", count = 5 });
        var saved = await api.WithDatabase(db => db.Items.SingleAsync(i => i.Id == id));
        saved.Name.ShouldBe("Seat");
        saved.Count.ShouldBe(5);
        await api.Client.Send(Delete, path, NoContent);
        await api.Client.Send(Get, path, NotFound);
        (await api.WithDatabase(db => db.Items.SingleAsync())).Name.ShouldBe("Towel");

        var untouched = await api.WithDatabase(db => db.RequestedItems.SingleAsync());
        untouched.Id.ShouldBe(request.Id);
        untouched.Name.ShouldBe("Chair");
        untouched.Count.ShouldBe(7);
        untouched.RequestedByUserId.ShouldBe(request.RequestedByUserId);
        untouched.IsRequestCompleted.ShouldBeFalse();
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Inventory_InvalidInputAndUnknownIds_LeaveStoredInventoryUnchanged()
    {
        await using var api = await database.OpenAsync();
        var item = new Item { Name = "Mat", Count = 1 };
        await api.SeedAsync(item);
        var path = $"/api/items/{Missing}";

        await api.Client.Send(Post, "/api/items", BadRequest, new { count = 2 });
        await api.Client.Send(Post, "/api/items", BadRequest, new { name = new string('x', 51) });
        await api.Client.Send(Post, $"/api/items/{item.Id}", BadRequest,
            new { name = "Changed", count = 3, description = new string('x', 1501) });
        await api.Client.Send(Get, path, NotFound);
        await api.Client.Send(Post, path, NotFound, new { name = "Changed", count = 3 });
        await api.Client.Send(Delete, path, NotFound);

        var row = await api.WithDatabase(db => db.Items.SingleAsync());
        row.Id.ShouldBe(item.Id);
        row.Name.ShouldBe("Mat");
        row.Count.ShouldBe(1);
        (await api.WithDatabase(db => db.RequestedItems.AnyAsync())).ShouldBeFalse();
        api.Providers.Events.ShouldBeEmpty();
    }
}
