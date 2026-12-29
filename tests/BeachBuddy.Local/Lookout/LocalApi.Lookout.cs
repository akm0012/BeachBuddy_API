using System.Text.Json;
using BeachBuddy.DbContexts;
using BeachBuddy.V2;
using BeachBuddy.V2.BeachList;
using BeachBuddy.V2.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BeachBuddy.Local;

internal sealed partial class LocalApi
{
    // Share the host's SQLite gate. Never call back into HTTP with the gate held.
    private async Task<T> ExclusiveAsync<T>(Func<BeachBuddyContext, IServiceProvider, Task<T>> action)
    {
        await requests.WaitAsync();
        try
        {
            await using var scope = host.Services.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<BeachBuddyContext>(), scope.ServiceProvider);
        }
        finally { requests.Release(); }
    }

    internal Task<long?> FreshVerificationAsync(int member) => ExclusiveAsync<long?>(async (db, _) =>
    {
        var id = fixture.Members[member - 1].Id;
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var used = await db.MemberSessions.Where(s => s.MemberId == id && s.AuthenticatedAt > now - 300)
            .Select(s => s.AuthenticatedAt).ToHashSetAsync();
        for (var second = now - 270; second < now; second++)
            if (!used.Contains(second)) return second;
        return null;
    });

    internal Task<int> RevokeAsync(Guid id) => ExclusiveAsync((db, _) =>
        RosterSessions.RevokeAsync(db, id, DateTimeOffset.UtcNow, CancellationToken.None));

    internal Task<(object State, DateTimeOffset DayEnd)> InspectAsync(LookoutMonitor monitor, LookoutClient client) =>
        ExclusiveAsync<(object, DateTimeOffset)>(async (db, services) =>
        {
            var board = await services.GetRequiredService<BeachListStore>().ReadBoardAsync(CancellationToken.None);
            var scores = await db.Scores.AsNoTracking().ToDictionaryAsync(score => score.UserId);
            var members = fixture.Members.Select((member, index) => new
            {
                member.Id, name = member.FirstName, number = index + 1,
                scoreId = scores[member.Id].Id, wins = scores[member.Id].WinCount
            });
            var sessions = await db.MemberSessions.Select(s => new
            {
                s.Id, s.MemberId, Shared = s.IsShared, s.StartedAt, s.RevokedAt
            }).ToListAsync();
            var changes = await db.BeachListEvents.OrderByDescending(e => e.Revision).Take(100)
                .Select(e => new
                {
                    e.Revision, e.Type, e.ItemId, e.ItemVersion, e.ActorId, shared = e.IsShared, e.OccurredAt
                }).ToListAsync();
            return (new
            {
                board = JsonSerializer.Deserialize<JsonElement>(V2ResponseAttribute.Serialize(board)),
                members,
                sessions = sessions.OrderByDescending(s => s.StartedAt).Select(s => new
                {
                    s.Id, s.MemberId, s.Shared, s.StartedAt, s.RevokedAt, fromApp = client.Owns(s.Id)
                }),
                changes,
                notifications = fixture.Providers.Events.Count,
                receipts = await db.BeachListReceipts.CountAsync(),
                removed = await db.RequestedItems.CountAsync(i => i.RemovedAt != null),
                traffic = monitor.Read(), monitor.Network, monitor.Shifted, monitor.Preset, client.LastCreate,
                client.LastCreatedId
            }, board.DayEnd);
        });
}
