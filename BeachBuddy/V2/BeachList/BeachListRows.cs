#nullable enable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using BeachBuddy.Entities;
using Microsoft.EntityFrameworkCore;

namespace BeachBuddy.V2.BeachList;

// One retained event per real change. Its revision also serves as the board's high-water mark.
[Index(nameof(Id), IsUnique = true)]
internal sealed class BeachListEvent
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
    public long Revision { get; init; }
    public Guid Id { get; init; }
    [MaxLength(32)] public required string Type { get; init; }
    [ForeignKey(nameof(Item))] public Guid ItemId { get; init; }
    [DeleteBehavior(DeleteBehavior.Restrict)]
    public RequestedItem? Item { get; init; }
    public int ItemVersion { get; init; }
    public Guid ActorId { get; init; }
    public bool IsShared { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public DateTimeOffset? DispatchedAt { get; set; }
}

// Create is the only operation with a retry key. Replay the original safe projection,
// even after a correction, removal or change to the member's display fields.
[PrimaryKey(nameof(MemberId), nameof(Key))]
internal sealed class BeachListReceipt
{
    public Guid MemberId { get; init; }
    public Guid Key { get; init; }
    public DateTimeOffset CreatedAt { get; set; }
    public required string OriginalItem { get; set; }
}
