using System;
using System.Linq;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BeachBuddy.DbContexts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using static Microsoft.AspNetCore.Http.StatusCodes;

namespace BeachBuddy.V2.Sessions;

internal sealed record SessionAccess(Guid MemberId, string SubjectHash, long AuthenticatedAt, MemberSession Session);

internal sealed class RosterSessions(BeachBuddyContext db, IPhoneVerifier verifier, TimeProvider clock)
{
    internal const string Header = "X-Beach-Session";
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    // Some legacy seed entries contain Unicode directional formatting. Never compare suffixes.
    private static string RosterNumber(string value) => value?.Replace("\u202d", "").Replace("\u202c", "").Trim();

    public async Task<int> AuthenticateAsync(HttpContext context)
    {
        var request = context.Request;
        var cancellation = context.RequestAborted;
        if (request.Headers.Authorization.Count != 1 ||
            !AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header) ||
            !header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(header.Parameter) || header.Parameter.Contains(','))
            return Status401Unauthorized;

        var login = await verifier.VerifyAsync(header.Parameter, cancellation);
        if (login == null) return Status401Unauthorized;

        // Project just the approved roster, including the existing binding if present.
        var roster = await (from member in db.Users
            join identity in db.MemberIdentities on member.Id equals identity.MemberId into links
            from link in links.DefaultIfEmpty()
            select new { member.Id, member.PhoneNumber, link.SubjectHash }).ToListAsync(cancellation);
        var hash = Hash(login.Subject);
        var matches = roster.Where(x => RosterNumber(x.PhoneNumber) == login.Number).ToArray();
        if (matches.Length != 1) return Status403Forbidden;
        var match = matches[0];
        if ((match.SubjectHash != null && match.SubjectHash != hash) ||
            roster.Any(x => x.Id != match.Id && x.SubjectHash == hash)) return Status403Forbidden;

        MemberSession session = null;
        if (HttpMethods.IsPost(request.Method) && request.Path == ApiV2.Prefix + "/sessions")
        {
            var age = clock.GetUtcNow().ToUnixTimeSeconds() - login.AuthenticatedAt;
            if (age is < 0 or > 300 || request.Headers.ContainsKey(Header)) return Status401Unauthorized;
        }
        else
        {
            var proof = request.Headers[Header];
            if (match.SubjectHash == null || proof.Count != 1 || proof[0].Length != 43)
                return Status401Unauthorized;
            var digest = Hash(proof[0]);
            session = await db.MemberSessions.AsNoTracking().SingleOrDefaultAsync(s =>
                s.MemberId == match.Id && s.AuthenticatedAt == login.AuthenticatedAt &&
                s.ProofHash == digest && s.RevokedAt == null, cancellation);
            if (session == null) return Status401Unauthorized;
        }

        context.Features.Set(new SessionAccess(match.Id, hash, login.AuthenticatedAt, session));
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, match.Id.ToString("D"))], "Roster"));
        return Status200OK;
    }

    public async Task<SessionGrant> StartAsync(SessionAccess access, bool shared, CancellationToken cancellation)
    {
        var proof = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var session = new MemberSession
        {
            Id = Guid.NewGuid(), MemberId = access.MemberId, AuthenticatedAt = access.AuthenticatedAt,
            ProofHash = Hash(proof), StartedAt = clock.GetUtcNow(), IsShared = shared
        };

        var identity = await db.MemberIdentities.FindAsync([access.MemberId], cancellation);
        if (identity == null)
            session.Identity = new MemberIdentity { MemberId = access.MemberId, SubjectHash = access.SubjectHash };
        else if (identity.SubjectHash != access.SubjectHash) return null;

        if (await db.MemberSessions.AnyAsync(s => s.MemberId == access.MemberId &&
            s.AuthenticatedAt == access.AuthenticatedAt, cancellation)) return null;
        db.MemberSessions.Add(session);
        try
        {
            // One transaction for the first identity and its session. Unique constraints arbitrate concurrent setup.
            await db.SaveChangesAsync(cancellation);
        }
        catch (DbUpdateException)
        {
            // A concurrent first setup can win the identity link or consume this sign-in.
            if (await db.MemberSessions.AnyAsync(s => s.MemberId == access.MemberId &&
                s.AuthenticatedAt == access.AuthenticatedAt, cancellation)) return null;
            if (identity == null && await db.MemberIdentities.AnyAsync(i =>
                i.MemberId == access.MemberId || i.SubjectHash == access.SubjectHash, cancellation)) return null;
            throw;
        }
        return new SessionGrant(session.Id, session.MemberId, session.StartedAt, proof,
            session.Mode, SessionCapabilities.For(session.Mode));
    }

    public Task EndAsync(Guid id, CancellationToken cancellation) => RevokeAsync(db, id, clock.GetUtcNow(), cancellation);

    internal static Task<int> RevokeAsync(BeachBuddyContext db, Guid id, DateTimeOffset now, CancellationToken cancellation)
        => db.MemberSessions.Where(s => s.Id == id && s.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(s => s.RevokedAt, now), cancellation);
}
