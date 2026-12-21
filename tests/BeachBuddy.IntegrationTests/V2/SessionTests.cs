using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using BeachBuddy.Local;
using BeachBuddy.UnitTests.Fixtures;
using BeachBuddy.V2;
using BeachBuddy.V2.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static System.Net.HttpStatusCode;

namespace BeachBuddy.IntegrationTests.V2;

[Collection<ApiCollection>]
public class SessionTests(TestDatabase database)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter<SessionMode>(JsonNamingPolicy.CamelCase, false) }
    };

    private const string Start = "/api/v2/sessions";
    private const string Current = Start + "/current";
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static HttpClient Device(ApiHost api, string token)
    {
        var client = api.NewClient(authorized: false);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<SessionGrant> SignIn(HttpClient client, string query = "")
    {
        using var response = await client.PostAsync(Start + query, null, Cancellation);
        response.StatusCode.ShouldBe(OK);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);
        body.EnumerateObject().Select(x => x.Name).ShouldBe(["sessionId", "memberId", "startedAt", "sessionProof", "mode", "capabilities"]);
        var grant = body.Deserialize<SessionGrant>(Json)!;
        grant.SessionProof.Length.ShouldBe(43);
        body.GetProperty("mode").GetString().ShouldBe(query == "?mode=shared" ? "shared" : "personal");
        client.DefaultRequestHeaders.Add(RosterSessions.Header, grant.SessionProof);
        return grant;
    }

    private static async Task CheckCurrent(HttpClient client, SessionGrant grant)
    {
        using var response = await client.GetAsync(Current, Cancellation);
        response.StatusCode.ShouldBe(OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);
        body.EnumerateObject().Select(x => x.Name).ShouldBe(["sessionId", "memberId", "startedAt", "mode", "capabilities"]);
        var current = body.Deserialize<CurrentSession>(Json)!;
        current.SessionId.ShouldBe(grant.SessionId);
        current.MemberId.ShouldBe(grant.MemberId);
        current.StartedAt.ShouldBe(grant.StartedAt);
        current.Mode.ShouldBe(grant.Mode);
        current.Capabilities.ShouldBe(grant.Capabilities.ToArray());
    }

    private static async Task Denied(HttpClient client, HttpMethod method, string path, HttpStatusCode status = Unauthorized)
    {
        using var request = new HttpRequestMessage(method, path);
        using var response = await client.SendAsync(request, Cancellation);
        var code = status switch
        {
            BadRequest => "invalidRequest",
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
            other.DefaultRequestHeaders.Add(RosterSessions.Header, grant.SessionProof);
            await Denied(other, HttpMethod.Delete, Current);
            await CheckCurrent(phone, grant);
        }
        (await api.WithDatabase(db => db.MemberIdentities.CountAsync(Cancellation))).ShouldBe(6);
        (await api.WithDatabase(db => db.MemberSessions.CountAsync(Cancellation))).ShouldBe(6);
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Postman_VerificationsAcrossFoldersAndReruns_KeepTheirOriginalSignIn()
    {
        var clock = new ManualClock();
        await using var api = await database.OpenAsync(clock: clock);
        var sequence = 0;

        async Task RunFolder(bool shared)
        {
            foreach (var mode in new[] { "", shared ? "?mode=shared" : "" })
            {
                var login = $"1-00000000-0000-4000-8000-{++sequence:D12}";
                using var device = Device(api, $"local-{login}");
                var grant = await SignIn(device, mode);
                device.DefaultRequestHeaders.Authorization = new("Bearer", $"renewed-{login}");
                await CheckCurrent(device, grant);
                using var logout = await device.DeleteAsync(Current, Cancellation);
                logout.StatusCode.ShouldBe(NoContent);
                await Denied(device, HttpMethod.Get, Current);
                using var replay = Device(api, $"local-{login}");
                await Denied(replay, HttpMethod.Post, Start);
                replay.DefaultRequestHeaders.Authorization = new("Bearer", $"renewed-{login}");
                await Denied(replay, HttpMethod.Post, Start);
            }
        }

        await RunFolder(shared: true); // Members
        clock.Now = clock.Now.AddSeconds(30);
        await RunFolder(shared: true); // Shared tablet
        await RunFolder(shared: false); // Authentication, two personal phones
        await RunFolder(shared: false); // Same clock second, fresh verifications

        var times = await api.WithDatabase(db => db.MemberSessions.Select(s => s.AuthenticatedAt).ToArrayAsync(Cancellation));
        times.Distinct().Count().ShouldBe(8);

        // Postman must not start the clock for the first use of the fixed Scalar alias.
        clock.Now = clock.Now.AddMinutes(6);
        using var scalar = Device(api, "local-1");
        await SignIn(scalar);
    }

    [Fact]
    public async Task Postman_ExhaustedWindow_RejectsNewVerificationsUntilTimeAdvances()
    {
        var clock = new ManualClock();
        var phones = new SyntheticPhoneVerifier(clock);
        const string first = "1-00000000-0000-4000-8000-000000000001";
        (await phones.VerifyAsync($"renewed-{first}", Cancellation)).ShouldBeNull();
        var original = (await phones.VerifyAsync($"local-{first}", Cancellation)).ShouldNotBeNull();
        for (var i = 2; i < 300; i++)
            (await phones.VerifyAsync($"local-1-00000000-0000-4000-8000-{i:D12}", Cancellation)).ShouldNotBeNull();

        const string next = "local-1-00000000-0000-4000-8000-000000000300";
        (await phones.VerifyAsync(next, Cancellation)).ShouldBeNull();
        (await phones.VerifyAsync("local-2-00000000-0000-4000-8000-000000000300", Cancellation)).ShouldNotBeNull();
        clock.Now = clock.Now.AddSeconds(1);
        (await phones.VerifyAsync(next, Cancellation)).ShouldNotBeNull();
        (await phones.VerifyAsync($"renewed-{first}", Cancellation)).ShouldBe(original);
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
        a.DefaultRequestHeaders.Remove(RosterSessions.Header);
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
        b.DefaultRequestHeaders.Remove(RosterSessions.Header);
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
        wrong.DefaultRequestHeaders.Add(RosterSessions.Header, new string('x', 43));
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

    private const string Probe = "/api/v2/smoke?capability=";
    private static readonly string[] Shared = ["beachList.read", "beachList.create", "beachList.edit",
        "beachList.delete", "beachList.complete"];
    private static readonly string[] Private = ["account.settings", "alerts.personal", "devices.manageOwn"];

    private static async Task Allowed(HttpClient client, string name)
    {
        using var response = await client.GetAsync(Probe + name, Cancellation);
        response.StatusCode.ShouldBe(NoContent);
    }

    [Fact]
    public async Task SharedOwner_PrivateCapabilitiesDeniedEvenWithOwnerRole()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddApiV2();
        await using var provider = services.BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var owner = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Owner")], "Synthetic"));
        var context = new DefaultHttpContext { User = owner };
        var member = TestRoster.Create()[0].Id;

        // A role or phone verification alone is insufficient for any action.
        context.Features.Set(new SessionAccess(member, "synthetic", 1, null!));
        (await authorization.AuthorizeAsync(owner, context, "beachList.read")).Succeeded.ShouldBeFalse();
        context.Features.Set(new SessionAccess(member, "synthetic", 1,
            new MemberSession { MemberId = member, IsShared = true }));
        (await authorization.AuthorizeAsync(owner, context, "beachList.read")).Succeeded.ShouldBeTrue();
        foreach (var capability in Private)
            (await authorization.AuthorizeAsync(owner, context, capability)).Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task SharedSession_AnyMemberCanSignIn_OnlySharedPoliciesSucceed()
    {
        var clock = new ManualClock();
        await using var api = await database.OpenAsync(withV2Probe: true, clock: clock);
        for (var i = 1; i <= api.Members.Length; i++)
        {
            using var tablet = Device(api, $"local-{i}");
            var grant = await SignIn(tablet, "?mode=shared");
            grant.MemberId.ShouldBe(api.Members[i - 1].Id);
            grant.Capabilities.Order().ShouldBe(Shared.Order());
            await CheckCurrent(tablet, grant);

            foreach (var name in Shared) await Allowed(tablet, name);
            foreach (var name in Private) await Denied(tablet, HttpMethod.Get, Probe + name, Forbidden);
        }

        (await api.WithDatabase(db => db.MemberSessions.CountAsync(s => s.IsShared, Cancellation))).ShouldBe(6);
        (await api.WithDatabase(db => db.RequestedItems.CountAsync(Cancellation))).ShouldBe(0);
        api.Providers.Events.ShouldBeEmpty();
        api.Reminders.DequeueSunscreenReminders().ShouldBeEmpty();
    }

    [Fact]
    public async Task Tablet_RefreshReplayAndOwnerRevocation_LeavePhoneAndReplacementIndependent()
    {
        var clock = new ManualClock();
        await using var api = await database.OpenAsync(withV2Probe: true, clock: clock);
        using var phone = Device(api, "local-1");
        var personal = await SignIn(phone);
        personal.Capabilities.Order().ShouldBe(Shared.Concat(Private).Order());
        foreach (var name in Private) await Allowed(phone, name);

        clock.Now = clock.Now.AddMinutes(1);
        var instant = clock.Now.ToUnixTimeSeconds();
        using var tablet = Device(api, $"local-1-{instant}");
        var shared = await SignIn(tablet, "?mode=shared");
        shared.MemberId.ShouldBe(personal.MemberId);
        shared.SessionId.ShouldNotBe(personal.SessionId);
        await Denied(tablet, HttpMethod.Post, Start + "?mode=personal");
        using var replay = Device(api, $"renewed-1-{instant}");
        await Denied(replay, HttpMethod.Post, Start);
        await Denied(replay, HttpMethod.Post, Start + "?mode=personal");
        replay.DefaultRequestHeaders.Add(RosterSessions.Header, personal.SessionProof);
        await Denied(replay, HttpMethod.Get, Current);

        clock.Now = clock.Now.AddHours(2);
        await Denied(tablet, HttpMethod.Get, Current);
        tablet.DefaultRequestHeaders.Authorization = new("Bearer", $"renewed-1-{instant}");
        phone.DefaultRequestHeaders.Authorization = new("Bearer", "renewed-1");
        await CheckCurrent(tablet, shared);
        await Denied(tablet, HttpMethod.Get, Probe + "account.settings&mode=personal", Forbidden);

        using var output = new StringWriter();
        Task<int> Command(string action, Guid id) => api.WithDatabase(db =>
            SessionCommand.RunAsync(["sessions", action, id.ToString()], output, db, clock));
        (await Command("list", personal.MemberId)).ShouldBe(0);
        var rows = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        rows.Single(r => r.StartsWith(shared.SessionId.ToString())).ShouldEndWith("shared");
        rows.Single(r => r.StartsWith(personal.SessionId.ToString())).ShouldEndWith("personal");
        (await Command("revoke", shared.SessionId)).ShouldBe(0);
        await Denied(tablet, HttpMethod.Get, Current);
        await Denied(tablet, HttpMethod.Get, Probe + "beachList.read");
        await Denied(tablet, HttpMethod.Get, Probe + "beachList.create");
        await Denied(tablet, HttpMethod.Delete, Current);
        await CheckCurrent(phone, personal);

        using var replacement = Device(api, $"local-2-{clock.Now.ToUnixTimeSeconds()}");
        var next = await SignIn(replacement, "?mode=shared");
        next.MemberId.ShouldBe(api.Members[1].Id);
        await Allowed(replacement, "beachList.complete");
        using var signOut = await replacement.DeleteAsync(Current, Cancellation);
        signOut.StatusCode.ShouldBe(NoContent);
        await Denied(replacement, HttpMethod.Get, Current);
        await CheckCurrent(phone, personal);
        api.Providers.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task InvalidSetup_NeverFallsBackToPersonalOrConsumesVerification()
    {
        var clock = new ManualClock();
        await using var api = await database.OpenAsync(clock: clock);
        using var unknown = Device(api, "local-99");
        using var expired = Device(api, "local-1-1");
        using var valid = Device(api, "local-1");
        await Denied(unknown, HttpMethod.Post, Start + "?mode=shared", Forbidden);
        await Denied(expired, HttpMethod.Post, Start + "?mode=shared");
        foreach (var query in new[] { "?mode=", "?mode=owner", "?mode=0", "?mode=personal&mode=shared",
                     "?mode=shared&memberId=2", "?sessionMode=shared" })
            await Denied(valid, HttpMethod.Post, Start + query, BadRequest);

        using var body = await valid.PostAsJsonAsync(Start, new { mode = "shared" }, Cancellation);
        await body.CheckProblem(BadRequest, "invalidRequest");
        (await api.WithDatabase(db => db.MemberIdentities.CountAsync(Cancellation))).ShouldBe(0);
        (await api.WithDatabase(db => db.MemberSessions.CountAsync(Cancellation))).ShouldBe(0);
        (await SignIn(valid, "?mode=personal")).Mode.ShouldBe(SessionMode.Personal);
        api.Providers.Events.ShouldBeEmpty();
    }
}
