using BeachBuddy.V2.Sessions;
using BeachBuddy.UnitTests.Fixtures;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json.Linq;

namespace BeachBuddy.UnitTests.V2;

public class PhoneSignInTests
{
    private const string Number = "+12025550101";

    [Fact]
    public async Task MissingProject_RejectsBeforeAccessingFirebase()
    {
        var verifier = new FirebasePhoneVerifier(new ConfigurationBuilder().Build(), new ManualClock());
        await Should.ThrowAsync<VerificationUnavailableException>(() =>
            verifier.VerifyAsync("synthetic", TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("phone", Number, 100L, true)]
    [InlineData("password", Number, 100L, false)]
    [InlineData("custom", Number, 100L, false)]
    [InlineData("phone", null, 100L, false)]
    [InlineData("phone", "invalid", 100L, false)]
    [InlineData("phone", Number, null, false)]
    public void SignedClaims_RequirePhoneVerificationAndOriginalSignIn(string provider, string? number, long? time, bool valid)
    {
        var claims = JObject.FromObject(new
        {
            firebase = new { sign_in_provider = provider }, phone_number = number, auth_time = time
        });
        var signIn = FirebasePhoneVerifier.ReadPhoneSignIn("synthetic", claims);
        if (valid) signIn.ShouldBe(new PhoneSignIn("synthetic", Number, 100));
        else signIn.ShouldBeNull();
    }

    [Theory]
    [InlineData(100, 201, 100, false, Number, true)]
    [InlineData(100, 200, 100, false, Number, false)]
    [InlineData(100, 201, 101, false, Number, false)]
    [InlineData(100, 201, 100, true, Number, false)]
    [InlineData(100, 201, 100, false, "+12025550102", false)]
    [InlineData(201, 250, 100, false, Number, false)]
    public void VerifiedToken_RechecksAccountAndExpiry(long authTime, long expires, long cutoff,
        bool disabled, string currentNumber, bool valid)
    {
        var signIn = new PhoneSignIn("synthetic", Number, authTime);
        var result = FirebasePhoneVerifier.Validate(signIn, expires, 200, currentNumber, disabled, cutoff);
        (result != null).ShouldBe(valid);
    }
}
