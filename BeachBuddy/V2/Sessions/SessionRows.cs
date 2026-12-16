using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using BeachBuddy.Entities;
using Microsoft.EntityFrameworkCore;

namespace BeachBuddy.V2.Sessions;

[Index(nameof(SubjectHash), IsUnique = true)]
internal sealed class MemberIdentity
{
    [Key, ForeignKey(nameof(Member))]
    public Guid MemberId { get; set; }
    public User Member { get; set; }

    [Required, MaxLength(64)]
    public string SubjectHash { get; set; }
}

// Keep the unique sign-in even after revocation. A refreshed token for that verification
// cannot be exchanged for another session. Two devices sign in independently.
[Index(nameof(MemberId), nameof(AuthenticatedAt), IsUnique = true)]
internal sealed class MemberSession
{
    public Guid Id { get; set; }
    [ForeignKey(nameof(Identity))]
    public Guid MemberId { get; set; }
    public MemberIdentity Identity { get; set; }
    public bool IsShared { get; init; }
    [NotMapped] public SessionMode Mode => IsShared ? SessionMode.Shared : SessionMode.Personal;
    public long AuthenticatedAt { get; set; }
    [Required, MaxLength(64)]
    public string ProofHash { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}
