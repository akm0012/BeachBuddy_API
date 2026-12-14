using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BeachBuddy.Local;
using BeachBuddy.UnitTests.Fixtures;
using BeachBuddy.V2.Sessions;
using Microsoft.EntityFrameworkCore;
using static System.Net.HttpStatusCode;

namespace BeachBuddy.IntegrationTests.V2;

[Collection<ApiCollection>]
public class SessionTests(TestDatabase database)
{
    private const string Start = "/api/v2/sessions";
    private const string Current = Start + "/current";
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static HttpClient Device(ApiHost api, string token)
    {
        var client = api.NewClient(authorized: false);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<SessionGrant> SignIn(HttpClient client)
    {
        using var response = await client.PostAsync(Start, null, Cancellation);
        response.StatusCode.ShouldBe(OK);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);
        body.EnumerateObject().Select(x => x.Name).ShouldBe(["sessionId", "memberId", "startedAt", "sessionProof"]);
        var grant = body.Deserialize<SessionGrant>(JsonSerializerOptions.Web)!;
        grant.SessionProof.Length.ShouldBe(43);
        client.DefaultRequestHeaders.Add(PersonalSessions.Header, grant.SessionProof);
        return grant;
    }

    private static async Task CheckCurrent(HttpClient client, SessionGrant grant)
    {
        using var response = await client.GetAsync(Current, Cancellation);
        response.StatusCode.ShouldBe(OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);
        body.EnumerateObject().Select(x => x.Name).ShouldBe(["sessionId", "memberId", "startedAt"]);
        body.Deserialize<CurrentSession>(JsonSerializerOptions.Web).ShouldBe(
            new CurrentSession(grant.SessionId, grant.MemberId, grant.StartedAt));
    }

    private static async Task Denied(HttpClient client, HttpMethod method, string path, HttpStatusCode status = Unauthorized)
    {
        using var request = new HttpRequestMessage(method, path);
        using var response = await client.SendAsync(request, Cancellation);
        var code = status switch
        {
            Forbidden => "forbidden",
            ServiceUnavailable => "serviceUnavailable",
            _ => "authenticationRequired"
        };
        await response.CheckProblem(status, code);
        if (status == Unauthorized) response.Headers.WwwAuthenticate.Single().Scheme.ShouldBe("Bearer");
        if (status == ServiceUnavailable) response.Headers.RetryAfter!.Delta.ShouldBe(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task ApprovedRoster_SixSeparateSignIns_BindStableMembersAndRequireTheirOwnProof()
    {
        var clock = new ManualClock();
        await using var api = await database.OpenAsync(clock: clock);
        await api.WithDatabase(async db =>
        {
            var member = await db.Users.FindAsync([api.Members[2].Id], Cancellation);
            member!.PhoneNumber = member.PhoneNumber.Insert(2, "\u202d") + "\u202c";
            return await db.SaveChangesAsync(Cancellation);
        });
        for (int i = 1; i <= api.Members.Length; i++)
        {
            using var phone = Device(api, $"local-{i}");
            await Denied(phone, HttpMethod.Get, Current);
            var grant = await SignIn(phone);
            grant.MemberId.ShouldBe(api.Members[i - 1].Id);
            grant.StartedAt.ShouldBe(clock.Now);
            await CheckCurrent(phone, grant);
            using var other = Device(api, $"local-{i % api.Members.Length + 1}");
            other.DefaultRequestHeaders.Add(PersonalSessions.Header, grant.SessionProof);
            await Denied(other, HttpMethod.Delete, Current);
            await CheckCurrent(phone, grant);
        }
        (await api.WithDatabase(db => db.MemberIdentities.CountAsync(Cancellation))).ShouldBe(6);
        (await api.WithDatabase(db => db.MemberSessions.CountAsync(Cancellation))).ShouldBe(6);
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task TwoDevices_SignOutThenOwnerRevocation_PreserveOtherSessionsAndRejectReplay()
    {
        var clock = new ManualClock();
        await using var api = await database.OpenAsync(clock: clock);
        using var a = Device(api, "local-1");
        var first = await SignIn(a);
        clock.Now = clock.Now.AddMinutes(1);
        using var b = Device(api, $"local-1-{clock.Now.ToUnixTimeSeconds()}");
        var second = await SignIn(b);
        second.SessionId.ShouldNotBe(first.SessionId);
        second.MemberId.ShouldBe(first.MemberId);
        using var signOut = await a.DeleteAsync(Current, Cancellation);
        signOut.StatusCode.ShouldBe(NoContent);
        (await signOut.Content.ReadAsByteArrayAsync(Cancellation)).ShouldBeEmpty();
        await Denied(a, HttpMethod.Get, Current);
        a.DefaultRequestHeaders.Remove(PersonalSessions.Header);
        await Denied(a, HttpMethod.Post, Start);
        await CheckCurrent(b, second);

        clock.Now = clock.Now.AddMinutes(1);
        using var replacement = Device(api, $"local-1-{clock.Now.ToUnixTimeSeconds()}");
        var third = await SignIn(replacement);
        third.MemberId.ShouldBe(first.MemberId);

        using var output = new StringWriter();
        Task<int> Command(string verb, string value) => api.WithDatabase(db =>
            SessionCommand.RunAsync(["sessions", verb, value], output, db, clock));
        (await Command("list", first.MemberId.ToString())).ShouldBe(0);
        var listing = output.ToString();
        listing.ShouldContain(second.SessionId.ToString());
        listing.ShouldContain(third.SessionId.ToString());
        listing.ShouldNotContain(first.SessionId.ToString());
        listing.Contains(second.SessionProof).ShouldBeFalse();
        (await Command("revoke", "invalid")).ShouldBe(2);
        (await Command("revoke", second.SessionId.ToString())).ShouldBe(0);
        (await Command("revoke", second.SessionId.ToString())).ShouldBe(1);
        await Denied(b, HttpMethod.Get, Current);
        b.DefaultRequestHeaders.Remove(PersonalSessions.Header);
        await Denied(b, HttpMethod.Post, Start);
        await CheckCurrent(replacement, third);
        (await api.WithDatabase(db => db.MemberIdentities.CountAsync(Cancellation))).ShouldBe(1);
        (await api.WithDatabase(db => db.Users.CountAsync(Cancellation))).ShouldBe(6);
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Expiry_SilentRenewalAndAccountRevocation_RespectOriginalAuthenticationTime()
    {
        var clock = new ManualClock();
        await using var api = await database.OpenAsync(clock: clock);
        using var phone = Device(api, "local-2");
        var first = await SignIn(phone);
        clock.Now = clock.Now.AddMonths(6);
        await Denied(phone, HttpMethod.Get, Current);
        phone.DefaultRequestHeaders.Authorization = new("Bearer", "renewed-2");
        await CheckCurrent(phone, first);
        using var recent = Device(api, $"local-2-{clock.Now.ToUnixTimeSeconds()}");
        var second = await SignIn(recent);
        api.Phones.Disabled = true;
        await Denied(phone, HttpMethod.Get, Current);
        await Denied(recent, HttpMethod.Get, Current);
        api.Phones.ValidAfter = clock.Now.ToUnixTimeSeconds() + 1;
        api.Phones.Disabled = false;
        clock.Now = clock.Now.AddMinutes(1);
        await Denied(phone, HttpMethod.Get, Current);
        await Denied(recent, HttpMethod.Get, Current);
        using var newPhone = Device(api, $"local-2-{clock.Now.ToUnixTimeSeconds()}");
        (await SignIn(newPhone)).MemberId.ShouldBe(second.MemberId);
    }

    [Fact]
    public async Task UntrustedCredentialsAndUnapprovedLinks_DenyWithoutWritesOrEvents()
    {
        var clock = new ManualClock();
        await using var api = await database.OpenAsync(withV2Probe: true, clock: clock);
        api.Client.DefaultRequestHeaders.Add("X-Local-Caller", "member");
        await Denied(api.Client, HttpMethod.Post, Start + "?memberId=" + api.Members[0].Id);
        using var invalid = Device(api, "invalid");
        using var unknown = Device(api, "local-99");
        using var unavailable = Device(api, "local-unavailable");
        using var stale = Device(api, $"local-3-{clock.Now.ToUnixTimeSeconds() - 301}");
        await Denied(invalid, HttpMethod.Post, Start);
        await Denied(unknown, HttpMethod.Post, Start, Forbidden);
        await Denied(unavailable, HttpMethod.Post, Start, ServiceUnavailable);
        await Denied(stale, HttpMethod.Post, Start);
        (await api.WithDatabase(db => db.MemberIdentities.CountAsync(Cancellation))).ShouldBe(0);
        using var phone = Device(api, "local-1");
        var first = await SignIn(phone);
        using var conflict = Device(api, "different-1");
        await Denied(conflict, HttpMethod.Post, Start, Forbidden);
        using var wrong = Device(api, "local-1");
        wrong.DefaultRequestHeaders.Add(PersonalSessions.Header, new string('x', 43));
        await Denied(wrong, HttpMethod.Get, Current);
        await api.WithDatabase(async db =>
        {
            var row = await db.Users.FindAsync([api.Members[1].Id], Cancellation);
            row!.PhoneNumber = SyntheticPhoneVerifier.Number(1);
            return await db.SaveChangesAsync(Cancellation);
        });
        await Denied(phone, HttpMethod.Get, Current, Forbidden);
        (await api.WithDatabase(db => db.MemberSessions.CountAsync(Cancellation))).ShouldBe(1);
        (await api.WithDatabase(db => db.MemberSessions.AnyAsync(s =>
            s.ProofHash == first.SessionProof || s.RevokedAt != null, Cancellation))).ShouldBeFalse();
        (await api.WithDatabase(db => db.RequestedItems.CountAsync(Cancellation))).ShouldBe(0);
        api.Providers.Events.ShouldBeEmpty();
        api.Reminders.DequeueSunscreenReminders().ShouldBeEmpty();
    }
}
