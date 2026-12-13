using BeachBuddy.Entities;
using BeachBuddy.Enums;
using BeachBuddy.Models;
using BeachBuddy.Repositories;
using BeachBuddy.Services;
using BeachBuddy.Services.Twilio;
using BeachBuddy.Twilio;
using BeachBuddy.UnitTests.Builders;
using BeachBuddy.UnitTests.Fakes;
using BeachBuddy.UnitTests.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;

namespace BeachBuddy.UnitTests.Twilio;

public class SmsCommandTests
{
    private const string Sender = "synthetic-sender";
    private readonly User[] members = TestRoster.Create();
    private readonly List<RequestedItem> items = [];
    private readonly List<string> replies = [];
    private readonly IBeachBuddyRepository repository = Substitute.For<IBeachBuddyRepository>();
    private readonly ITwilioService sms = Substitute.For<ITwilioService>();
    private readonly BackgroundTaskQueue reminders = new(new ManualClock());

    public SmsCommandTests()
    {
        members[0].FirstName = "Alpha";
        members[1].FirstName = "Bravo";
        repository.GetUsers().Returns(members);
        repository.GetUsers(Arg.Any<UserResourceParameters>()).Returns(call =>
        {
            var query = call.Arg<UserResourceParameters>();
            if (query.PhoneNumber == Sender) return members.Take(1);
            return members.Where(m => string.Equals(m.FirstName, query.Name, StringComparison.OrdinalIgnoreCase));
        });
        repository.AddRequestedItem(Arg.Do<RequestedItem>(items.Add)).Returns(Task.CompletedTask);
        repository.GetRequestedItem(Arg.Any<Guid>()).Returns(call => items.Single(i => i.Id == call.Arg<Guid>()));
        repository.GetNotCompletedRequestedItems().Returns(_ => items.Where(i => !i.IsRequestCompleted).ToList());
        repository.GetRequestedItems(Arg.Any<string>()).Returns(call => items.Where(i => i.Name == call.Arg<string>()).ToList());
        repository.When(r => r.DeleteRequestedItem(Arg.Any<RequestedItem>())).Do(c => items.Remove(c.Arg<RequestedItem>()));
        repository.Save().Returns(true);
        sms.When(s => s.SendSms(Arg.Any<string>(), Arg.Any<string>(), null)).Do(c => replies.Add(c.ArgAt<string>(1)));
    }

    private async Task Send(string body, NotificationType? expected = null, string sender = Sender)
    {
        var notifications = new RecordingNotificationService(expected);
        var status = Substitute.For<IStatusRepository>();
        status.GetSystemStatus().Returns(new SystemStatus { ErrorMessages = ["Synthetic fault"] });
        var handler = new TwilioWebhookRepository(NullLogger<TwilioWebhookRepository>.Instance,
            repository, status, sms, notifications, reminders);

        await handler.MessageReceived(sender, "synthetic-inbox", body, []);

        if (expected.HasValue)
        {
            var request = notifications.Requests.ShouldHaveSingleItem();
            request.Type.ShouldBe(expected.Value);
            request.DataOnly.ShouldBe(expected != NotificationType.RequestedItemAdded);
            if (expected == NotificationType.RequestedItemAdded) request.ItemId.ShouldBe(items.Last().Id);
        }
        else
        {
            notifications.Requests.ShouldBeEmpty();
        }
        if (body == "refresh")
        {
            replies.ShouldBeEmpty();
            return;
        }
        await sms.Received(1).SendSms(sender, Arg.Any<string>(), null);
        replies.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("Towel", "Towel", 1)]
    [InlineData("3 Beach chairs", "Beach chairs", 3)]
    [InlineData("unknown command", "unknown command", 1)]
    public async Task MessageReceived_FreeText_SavesRequestForSenderAndConfirms(string text, string name, int count)
    {
        await Send(text, NotificationType.RequestedItemAdded);

        var item = items.ShouldHaveSingleItem();
        item.Id.ShouldNotBe(Guid.Empty);
        item.Name.ShouldBe(name);
        item.Count.ShouldBe(count);
        item.RequestedByUserId.ShouldBe(members[0].Id);
        item.IsRequestCompleted.ShouldBeFalse();
        await repository.Received(1).Save();
        replies.Single().ShouldContain(name);
    }

    [Fact]
    public async Task MessageReceived_List_OnlyIncludesOpenNamesAndQuantities()
    {
        items.Add(new RequestedItem { Name = "Mat", Count = 4 });
        items.Add(new RequestedItem { Name = "Chair", Count = 2, IsRequestCompleted = true });

        await Send("list");

        replies.Single().ShouldBe("Mat (4)");
        await repository.DidNotReceive().Save();
    }

    [Theory]
    [InlineData("remove Mat", "Chair")]
    [InlineData("NukeFromOrbit", "Mat")]
    public async Task MessageReceived_Removal_SelectsMatchingNamesOrAllOpenItems(string command, string remaining)
    {
        items.Add(new RequestedItem { Name = "Mat" });
        items.Add(new RequestedItem { Name = "Mat", IsRequestCompleted = true });
        items.Add(new RequestedItem { Name = "Chair" });

        await Send(command, NotificationType.RequestedItemRemoved);

        var item = items.ShouldHaveSingleItem();
        item.Name.ShouldBe(remaining);
        item.IsRequestCompleted.ShouldBe(command == "NukeFromOrbit");
        await repository.Received(1).Save();
        replies.Single().ShouldContain("2");
    }

    [Fact]
    public async Task MessageReceived_AddGame_CreatesSixRowsAndRepliesWithoutPush()
    {
        await Send("add game Paddleball");

        foreach (var member in members)
        {
            var score = member.Scores.ShouldHaveSingleItem();
            score.UserId.ShouldBe(member.Id);
            score.Name.ShouldBe("Paddleball");
            score.WinCount.ShouldBe(0);
        }
        await repository.Received(6).AddScore(Arg.Any<Score>());
        await repository.Received(1).Save();
        replies.Single().ShouldContain("Paddleball");
    }

    [Theory]
    [InlineData("+2 Paddleball", 0, 5)]
    [InlineData("-1 Bravo Paddleball", 1, 2)]
    public async Task MessageReceived_SignedScore_AdjustsOnlySelectedMember(string command, int index, int total)
    {
        var target = members[index];
        var score = ScoreBuilder.Build(target, 3);
        repository.GetScore(target.Id, score.Name).Returns(score);

        await Send(command, NotificationType.ScoreUpdated);

        score.WinCount.ShouldBe(total);
        repository.Received(1).UpdateScore(score);
        await repository.Received(1).Save();
        replies.Single().ShouldContain(target.FirstName);
        replies.Single().ShouldContain($"{total} win");
    }

    [Fact]
    [Trait("Behavior", "Legacy")]
    public async Task MessageReceived_DecrementPastZero_CurrentlySavesNegativeTotal()
    {
        var score = ScoreBuilder.Build(members[0], 1);
        repository.GetScore(members[0].Id, score.Name).Returns(score);
        int? savedWins = null;
        repository.Save().Returns(_ =>
        {
            savedWins = score.WinCount;
            return true;
        });

        await Send("-2 Paddleball", NotificationType.ScoreUpdated);

        savedWins.ShouldBe(-1);
    }

    [Fact]
    public async Task MessageReceived_Leaderboard_ListsGamesAlphabeticallyPerMember()
    {
        members[0].Scores.Add(ScoreBuilder.Build(members[0], 3, "Volley"));
        members[0].Scores.Add(ScoreBuilder.Build(members[0], 1, "Catch"));

        await Send("leaderboard");

        replies.Single().ShouldStartWith("Alpha\nCatch (1)\nVolley (3)\n\nBravo");
        await repository.DidNotReceive().Save();
    }

    [Fact]
    public async Task MessageReceived_Done_SchedulesForSenderAndAcknowledges()
    {
        await Send("done");

        reminders.DequeueSunscreenReminders().ShouldHaveSingleItem().UserId.ShouldBe(members[0].Id);
        replies.Single().ShouldContain("reapply");
    }

    [Fact]
    public async Task MessageReceived_Refresh_OnlyRequestsSilentRefresh()
    {
        await Send("refresh", NotificationType.DashboardPulledToRefresh);

        await repository.DidNotReceive().Save();
    }

    [Theory]
    [InlineData("3", "add")]
    [InlineData("+1", "game")]
    [InlineData("add game", "empty")]
    [InlineData("add game abcdefghijklmnop", "15")]
    [InlineData("+1 Missing", "find")]
    [InlineData("list", "empty")]
    [InlineData("h", "leaderboard")]
    [InlineData("status", "Database")]
    [InlineData("errors", "Synthetic fault")]
    public async Task MessageReceived_ReadOnlyOrIncompleteCommand_RepliesWithoutMutation(string body, string fragment)
    {
        await Send(body);

        replies.Single().ShouldContain(fragment);
        await AssertNoMutation();
    }

    [Fact]
    public async Task MessageReceived_UnknownSender_RejectsRequestWithoutSaving()
    {
        await Send("Towel", sender: "unrecognized");

        replies.Single().ShouldContain("don't know");
        await AssertNoMutation();
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [Trait("Behavior", "Legacy")]
    public async Task MessageReceived_BlankInput_CurrentlyThrowsBeforeMutation(string body)
    {
        await Should.ThrowAsync<IndexOutOfRangeException>(() => Send(body));

        replies.ShouldBeEmpty();
        await AssertNoMutation();
    }

    private async Task AssertNoMutation()
    {
        items.ShouldBeEmpty();
        reminders.DequeueSunscreenReminders().ShouldBeEmpty();
        await repository.DidNotReceive().Save();
        await repository.DidNotReceive().AddScore(Arg.Any<Score>());
        repository.DidNotReceive().UpdateScore(Arg.Any<Score>());
    }
}
