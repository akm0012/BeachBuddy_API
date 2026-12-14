#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using FirebaseAdmin.Auth;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json.Linq;

namespace BeachBuddy.V2.Sessions;

internal sealed record PhoneSignIn(string Subject, string Number, long AuthenticatedAt);

internal interface IPhoneVerifier
{
    // Null means invalid credentials. A provider failure must never grant access or sign the user out.
    Task<PhoneSignIn?> VerifyAsync(string bearer, CancellationToken cancellation);
}

internal sealed class VerificationUnavailableException : Exception;

internal sealed class FirebasePhoneVerifier(IConfiguration configuration, TimeProvider clock) : IPhoneVerifier
{
    public async Task<PhoneSignIn?> VerifyAsync(string bearer, CancellationToken cancellation)
    {
        // Require an explicit rollout decision even when the legacy push provider is configured.
        var project = configuration["V2Auth:FirebaseProjectId"];
        if (string.IsNullOrWhiteSpace(project) ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("FIREBASE_AUTH_EMULATOR_HOST")))
            throw new VerificationUnavailableException();
        try
        {
            var auth = FirebaseAuth.DefaultInstance;
            var token = await auth.VerifyIdTokenAsync(bearer, cancellation);
            if (token.Audience != project || token.TenantId != null) return null;

            var signIn = ReadPhoneSignIn(token.Uid, JObject.FromObject(token.Claims));
            if (signIn == null) return null;

            // Read the current account once per request. Checking the signature alone misses
            // account disablement and refresh-token revocation. Refresh preserves auth_time.
            var account = await auth.GetUserAsync(token.Uid, cancellation);
            var cutoff = new DateTimeOffset(account.TokensValidAfterTimestamp).ToUnixTimeSeconds();
            return Validate(signIn,
                token.ExpirationTimeSeconds, clock.GetUtcNow().ToUnixTimeSeconds(),
                account.PhoneNumber, account.Disabled, cutoff);
        }
        catch (FirebaseAuthException ex) when (ex.AuthErrorCode is AuthErrorCode.InvalidIdToken
            or AuthErrorCode.ExpiredIdToken or AuthErrorCode.RevokedIdToken or AuthErrorCode.UserNotFound)
        {
            return null;
        }
        catch (ArgumentException) { return null; }
        catch (Exception) when (!cancellation.IsCancellationRequested)
        {
            throw new VerificationUnavailableException();
        }
    }

    internal static PhoneSignIn? ReadPhoneSignIn(string subject, JObject claims)
    {
        if (string.IsNullOrWhiteSpace(subject) || claims["firebase"] is not JObject firebase ||
            firebase.Value<string>("sign_in_provider") != "phone" ||
            claims["auth_time"]?.Type != JTokenType.Integer ||
            claims["phone_number"]?.Type != JTokenType.String) return null;
        var number = claims.Value<string>("phone_number");
        if (string.IsNullOrWhiteSpace(number) || number[0] != '+' || number.Length is < 2 or > 16 ||
            number.AsSpan(1).ContainsAnyExceptInRange('0', '9')) return null;
        return new PhoneSignIn(subject, number, claims.Value<long>("auth_time"));
    }

    internal static PhoneSignIn? Validate(PhoneSignIn signIn, long expires, long now,
        string? currentNumber, bool disabled, long validAfter)
    {
        if (disabled || signIn.Number != currentNumber || signIn.AuthenticatedAt < validAfter ||
            signIn.AuthenticatedAt > now || expires <= now) return null;
        return signIn;
    }
}
