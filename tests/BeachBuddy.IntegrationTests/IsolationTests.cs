using System.Net;
using System.Net.Http.Json;
using BeachBuddy.Models.Dtos.Item;
using Microsoft.EntityFrameworkCore;

namespace BeachBuddy.IntegrationTests;

public class DatabaseSelectionTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("default")]
    public void SelectDatabase_UnapprovedTarget_RejectsBeforeStartup(string? mode)
    {
        Should.Throw<InvalidOperationException>(() => TestDatabase.UseSqlite(mode));
    }
}

[Collection<ApiCollection>]
public class IsolationTests(TestDatabase database)
{
    [Fact]
    public async Task CreateItem_SeparateHosts_RoundTripsOnlyInsideOriginalDatabase()
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var first = await database.OpenAsync();
        first.HasTimer.ShouldBeFalse();
        (await first.WithDatabase(db => db.Users.CountAsync())).ShouldBe(6);
        using var response = await first.Client.PostAsJsonAsync("/api/items",
            new { name = "Synthetic mat", count = 3 }, cancellation);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = (await response.Content.ReadFromJsonAsync<ItemDto>(cancellation)).ShouldNotBeNull();
        created.Id.ShouldNotBe(Guid.Empty);
        using var reader = first.NewClient();
        var item = (await reader.GetFromJsonAsync<ItemDto>($"/api/items/{created.Id}", cancellation)).ShouldNotBeNull();
        item.Name.ShouldBe("Synthetic mat");
        item.Count.ShouldBe(3);
        first.Providers.Events.ShouldBeEmpty();

        await using var second = await database.OpenAsync();
        (await second.WithDatabase(db => db.Items.CountAsync())).ShouldBe(0);
        using var missing = await second.Client.GetAsync($"/api/items/{created.Id}", cancellation);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await first.WithDatabase(db => db.Items.CountAsync())).ShouldBe(1);
    }
}
