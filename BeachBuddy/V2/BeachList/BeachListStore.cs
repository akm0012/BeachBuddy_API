#nullable enable
using System;
using System.Data;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using BeachBuddy.DbContexts;
using BeachBuddy.Entities;
using BeachBuddy.V2.Members;
using BeachBuddy.V2.Sessions;
using Microsoft.EntityFrameworkCore;

namespace BeachBuddy.V2.BeachList;

public sealed record BeachListItem(Guid Id, string Name, int Quantity, RosterMember? RequestedBy,
    DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt, RosterMember? CompletedBy, int Version);

public sealed record BeachListBoard(long Revision, string TimeZone, DateTimeOffset DayStart,
    DateTimeOffset DayEnd, BeachListItem[] Open, BeachListItem[] CompletedToday);

internal enum ChangeStatus { Success, Invalid, Forbidden, NotFound, Conflict, Stale }
internal sealed record ChangeResult(ChangeStatus Status, BeachListItem? Item = null);

// Called with the authenticated session after capability checks. Each operation owns its transaction.
internal sealed class BeachListStore(BeachBuddyContext db, TimeProvider clock, MemberPhotos photos)
{
    private const string Completed = "request.completed";
    private const string BeachZone = "America/New_York";

    public async Task<BeachListBoard> ReadBoardAsync(CancellationToken cancellation)
    {
        // Take the same revision-first lock order as writes. Include the display fields in this snapshot.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellation);
        var revision = await db.BeachListEvents.OrderByDescending(e => e.Revision)
            .Select(e => e.Revision).FirstOrDefaultAsync(cancellation);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(BeachZone);
        var date = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).Date;
        DateTimeOffset start = TimeZoneInfo.ConvertTimeToUtc(date, zone);
        DateTimeOffset end = TimeZoneInfo.ConvertTimeToUtc(date.AddDays(1), zone);

        var members = await db.Users.Select(m => new { m.Id, m.FirstName, m.PhotoUrl }).ToListAsync(cancellation);
        var rows = await db.RequestedItems.AsNoTracking().Where(i => i.RemovedAt == null &&
            (!i.IsRequestCompleted || (i.CompletedDateTime >= start && i.CompletedDateTime < end)))
            .ToListAsync(cancellation);
        await transaction.CommitAsync(cancellation);

        var roster = members.ToDictionary(m => m.Id, m => new RosterMember(m.Id, m.FirstName,
            photos.Url(m.Id, m.PhotoUrl)));
        RosterMember? Member(Guid? id) => id.HasValue && roster.TryGetValue(id.Value, out var member) ? member : null;
        BeachListItem Item(RequestedItem row) => Project(row, Member(row.RequestedByUserId),
            row.IsRequestCompleted ? Member(row.CompletedByMemberId) : null);

        // Sort in memory so SQL Server's uniqueidentifier ordering never decides a tie.
        return new(revision, BeachZone, start, end,
            rows.Where(r => !r.IsRequestCompleted).OrderByDescending(r => r.CreatedDateTime)
                .ThenBy(r => r.Id).Select(Item).ToArray(),
            rows.Where(r => r.IsRequestCompleted).OrderByDescending(r => r.CompletedDateTime)
                .ThenBy(r => r.Id).Select(Item).ToArray());
    }

    internal static bool ValidName(string? name) => name?.Trim().Length is >= 1 and <= 50;
    internal static bool ValidQuantity(int? quantity) => quantity is >= 1 and <= 99;

    public Task<ChangeResult> CreateAsync(MemberSession caller, Guid key, string? name, int quantity,
        CancellationToken cancellation) =>
        WriteAsync(caller, "request.created", async (now, requester) =>
        {
            if (key == Guid.Empty || !ValidName(name) || !ValidQuantity(quantity))
                return new(ChangeStatus.Invalid);
            name = name!.Trim();

            var receipt = await db.BeachListReceipts.SingleOrDefaultAsync(
                r => r.MemberId == caller.MemberId && r.Key == key, cancellation);
            if (receipt != null && now < receipt.CreatedAt.AddHours(24))
            {
                var original = JsonSerializer.Deserialize<BeachListItem>(receipt.OriginalItem)!;
                return original.Name == name && original.Quantity == quantity
                    ? new(ChangeStatus.Success, original)
                    : new(ChangeStatus.Conflict);
            }

            var row = new RequestedItem
            {
                Id = Guid.NewGuid(), Name = name, Count = quantity, RequestedByUserId = caller.MemberId,
                CreatedDateTime = now, BeachListVersion = 1
            };
            db.RequestedItems.Add(row);
            var item = Project(row, requester, null);
            var snapshot = JsonSerializer.Serialize(item);
            if (receipt == null)
                db.BeachListReceipts.Add(new BeachListReceipt
                {
                    MemberId = caller.MemberId, Key = key, CreatedAt = now, OriginalItem = snapshot
                });
            else
            {
                receipt.CreatedAt = now;
                receipt.OriginalItem = snapshot;
            }
            return new(ChangeStatus.Success, item);
        }, cancellation);

    public Task<ChangeResult> EditAsync(MemberSession caller, Guid id, int version, string? name,
        int? quantity, CancellationToken cancellation) =>
        ChangeAsync(caller, id, version, "request.edited", (row, _) =>
        {
            name = name?.Trim();
            if ((name == null && quantity == null) || name?.Length is 0 or > 50 || quantity is < 1 or > 99)
                return ChangeStatus.Invalid;
            row.Name = name ?? row.Name;
            row.Count = quantity ?? row.Count;
            return ChangeStatus.Success;
        }, cancellation);

    public Task<ChangeResult> CompleteAsync(MemberSession caller, Guid id, int version,
        CancellationToken cancellation) =>
        ChangeAsync(caller, id, version, Completed, (row, now) =>
        {
            row.IsRequestCompleted = true;
            row.CompletedDateTime = now;
            row.CompletedByMemberId = caller.MemberId;
            return ChangeStatus.Success;
        }, cancellation);

    public Task<ChangeResult> RemoveAsync(MemberSession caller, Guid id, int version,
        CancellationToken cancellation) =>
        ChangeAsync(caller, id, version, "request.removed", (row, now) =>
        {
            row.RemovedAt = now;
            return ChangeStatus.Success;
        }, cancellation);

    private Task<ChangeResult> ChangeAsync(MemberSession caller, Guid id, int version, string type,
        Func<RequestedItem, DateTimeOffset, ChangeStatus> change, CancellationToken cancellation) =>
        WriteAsync(caller, type, async (now, _) =>
        {
            if (version < 1) return new(ChangeStatus.Invalid);
            var row = await db.RequestedItems.SingleOrDefaultAsync(i => i.Id == id && i.RemovedAt == null, cancellation);
            if (row == null) return new(ChangeStatus.NotFound);
            if (row.IsRequestCompleted)
            {
                if (type != Completed || row.CompletedDateTime == null) return new(ChangeStatus.Conflict);
                return new(ChangeStatus.Success, await ProjectAsync(row, cancellation));
            }
            if ((row.BeachListVersion ?? 1) != version) return new(ChangeStatus.Stale);
            var status = change(row, now);
            if (status != ChangeStatus.Success) return new(status);
            if (db.Entry(row).State == EntityState.Modified) row.BeachListVersion = checked(version + 1);
            return new(ChangeStatus.Success, await ProjectAsync(row, cancellation));
        }, cancellation);

    private async Task<ChangeResult> WriteAsync(MemberSession caller, string type,
        Func<DateTimeOffset, RosterMember, Task<ChangeResult>> change, CancellationToken cancellation)
    {
        if (caller.RevokedAt != null) return new(ChangeStatus.Forbidden);
        if (db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("A Beach List command requires its own unit of work.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellation);

        // One small shared board. Lock the last revision and the gap above it (including an empty table)
        // before reading a retry key or item. SQLite already takes a writer lock at transaction start.
        var events = db.Database.IsSqlServer()
            ? db.BeachListEvents.FromSqlRaw("SELECT * FROM [BeachListEvents] WITH (UPDLOCK, HOLDLOCK)")
            : db.BeachListEvents.AsQueryable();
        var revision = await events.OrderByDescending(e => e.Revision).Select(e => e.Revision)
            .FirstOrDefaultAsync(cancellation);
        var actor = await MemberAsync(caller.MemberId, cancellation);
        if (actor == null) return new(ChangeStatus.Forbidden);

        var now = clock.GetUtcNow();
        var result = await change(now, actor);
        if (result.Status != ChangeStatus.Success || !db.ChangeTracker.HasChanges()) return result;

        var item = result.Item!;
        db.BeachListEvents.Add(new BeachListEvent
        {
            Revision = checked(revision + 1), Id = Guid.NewGuid(), Type = type, ItemId = item.Id,
            ItemVersion = item.Version, ActorId = caller.MemberId, IsShared = caller.IsShared, OccurredAt = now
        });
        await db.SaveChangesAsync(acceptAllChangesOnSuccess: false, cancellation);
        await transaction.CommitAsync(cancellation);
        db.ChangeTracker.AcceptAllChanges();
        return result;
    }

    public async Task<BeachListItem?> FindAsync(Guid id, CancellationToken cancellation)
    {
        var row = await db.RequestedItems.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id &&
            i.RemovedAt == null && (!i.IsRequestCompleted || i.CompletedDateTime != null), cancellation);
        return row == null ? null : await ProjectAsync(row, cancellation);
    }

    private async Task<RosterMember?> MemberAsync(Guid? id, CancellationToken cancellation)
    {
        if (id == null) return null;
        var member = await db.Users.Where(m => m.Id == id)
            .Select(m => new { m.Id, m.FirstName, m.PhotoUrl }).SingleOrDefaultAsync(cancellation);
        return member == null ? null : new(member.Id, member.FirstName, photos.Url(member.Id, member.PhotoUrl));
    }

    private async Task<BeachListItem> ProjectAsync(RequestedItem row, CancellationToken cancellation) =>
        Project(row, await MemberAsync(row.RequestedByUserId, cancellation),
            row.IsRequestCompleted ? await MemberAsync(row.CompletedByMemberId, cancellation) : null);

    private static BeachListItem Project(RequestedItem row, RosterMember? requester, RosterMember? completer) =>
        new(row.Id, row.Name, row.Count, requester, row.CreatedDateTime.ToUniversalTime(),
            row.IsRequestCompleted ? row.CompletedDateTime?.ToUniversalTime() : null, completer,
            row.BeachListVersion ?? 1);
}
