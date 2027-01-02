using BeachBuddy.V2.Sessions;

namespace BeachBuddy.Local;

// Only the isolated hosts register this verifier. The fixed alias is convenient in Scalar.
// A distinct timestamp stands for a new SMS verification, never for an installation ID.
internal sealed class SyntheticPhoneVerifier(TimeProvider clock) : IPhoneVerifier
{
    private const int FreshSeconds = 300;
    private readonly Lazy<long> scalar = new(() => clock.GetUtcNow().ToUnixTimeSeconds());
    private readonly Dictionary<(int Member, Guid Verification), long> verifications = [];
    private readonly HashSet<(int Member, long Second)> reserved = [];
    internal bool Disabled { get; set; }
    internal long ValidAfter { get; set; }
    internal static string Number(int member) => $"+120255501{member:D2}";

    public Task<PhoneSignIn?> VerifyAsync(string bearer, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (bearer == "local-unavailable") throw new VerificationUnavailableException();

        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var parts = bearer.Split('-', 3);
        if (parts.Length < 2 || parts[0] is not ("local" or "renewed" or "different") ||
            !int.TryParse(parts[1], out var member) || member is < 1 or > 99) return Task.FromResult<PhoneSignIn?>(null);

        var time = VerificationTime(parts, member, now);
        if (time is not long signedIn) return Task.FromResult<PhoneSignIn?>(null);
        var subject = parts[0] == "different" ? $"different-{member}" : $"synthetic-{member}";
        var expires = parts[0] == "renewed" ? now + 3600 : signedIn + 3600;
        return Task.FromResult(FirebasePhoneVerifier.Validate(new PhoneSignIn(subject, Number(member), signedIn), expires, now,
            Number(member), Disabled, ValidAfter));
    }

    private long? VerificationTime(string[] parts, int member, long now)
    {
        if (parts.Length == 2) return scalar.Value; // Fixed Scalar alias.
        lock (verifications)
        {
            // Preserve explicit verification times for clock and expiry tests.
            if (long.TryParse(parts[2], out var timestamp) && timestamp >= 0)
            {
                if (timestamp <= now && timestamp > now - FreshSeconds) reserved.Add((member, timestamp));
                return timestamp;
            }

            if (!Guid.TryParseExact(parts[2], "D", out var id) || id == Guid.Empty) return null;
            if (verifications.TryGetValue((member, id), out var original)) return original;
            if (parts[0] != "local") return null;

            // Postman runners need no shared state. Allocate a distinct recent second
            // per verification and retain it through renewal, logout and replay.
            // Leave the current second available until Scalar first uses its alias.
            var scalarSecond = scalar.IsValueCreated ? scalar.Value : now;
            for (var second = now; second > now - FreshSeconds; second--)
            {
                if (second == scalarSecond || !reserved.Add((member, second))) continue;
                verifications.Add((member, id), second);
                return second;
            }
            return null;
        }
    }
}
