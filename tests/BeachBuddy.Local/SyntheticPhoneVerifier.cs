using BeachBuddy.V2.Sessions;

namespace BeachBuddy.Local;

// Only the isolated hosts register this verifier. The fixed alias is convenient in Scalar.
// A distinct timestamp stands for a new SMS verification, never for an installation ID.
internal sealed class SyntheticPhoneVerifier(TimeProvider clock) : IPhoneVerifier
{
    private readonly Lazy<long> first = new(() => clock.GetUtcNow().ToUnixTimeSeconds());
    internal bool Disabled { get; set; }
    internal long ValidAfter { get; set; }
    internal static string Number(int member) => $"+120255501{member:D2}";

    public Task<PhoneSignIn?> VerifyAsync(string bearer, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (bearer == "local-unavailable") throw new VerificationUnavailableException();

        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var parts = bearer.Split('-');
        if (parts.Length is < 2 or > 3 || parts[0] is not ("local" or "renewed" or "different") ||
            !int.TryParse(parts[1], out var member) || member is < 1 or > 99) return Task.FromResult<PhoneSignIn?>(null);

        var signedIn = parts.Length == 2 ? first.Value : 0;
        if (parts.Length == 3 && !long.TryParse(parts[2], out signedIn)) return Task.FromResult<PhoneSignIn?>(null);
        var subject = parts[0] == "different" ? $"different-{member}" : $"synthetic-{member}";
        var expires = parts[0] == "renewed" ? now + 3600 : signedIn + 3600;
        return Task.FromResult(FirebasePhoneVerifier.Validate(new PhoneSignIn(subject, Number(member), signedIn), expires, now,
            Number(member), Disabled, ValidAfter));
    }
}
