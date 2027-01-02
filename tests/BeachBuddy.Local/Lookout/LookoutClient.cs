using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BeachBuddy.V2.BeachList;
using BeachBuddy.V2.Sessions;

namespace BeachBuddy.Local;

// Drive the same HTTP actions as a mobile client. Session proofs stay in this process.
internal sealed class LookoutClient(LocalApi api, LookoutMonitor monitor) : IDisposable
{
    private sealed record Login(Guid Id, string Bearer, string Proof);
    private sealed record Submission(LookoutCommand Input, Guid Key);
    private readonly Dictionary<(int, bool), Login> logins = [];
    private readonly HashSet<Guid> owned = [];
    private readonly HttpClient http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseProxy = false, UseCookies = false
    })
    {
        BaseAddress = new Uri($"http://127.0.0.1:{api.Address.Port}/api/"),
        Timeout = TimeSpan.FromSeconds(10)
    };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private Submission? last;
    internal string? LastCreate => last?.Input.Name;
    internal Guid? LastCreatedId { get; private set; }
    internal bool Owns(Guid id) => owned.Contains(id);

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Lookout", monitor.ClientMarker);
        return request;
    }

    private async Task<(Login? Login, int Status)> SignInAsync(int member, bool shared)
    {
        if (logins.TryGetValue((member, shared), out var existing)) return (existing, 200);

        // Use an unused recent verification second, away from the current Scalar/Postman sign-in.
        // The verifier and the session exchange still perform all normal checks.
        var signedIn = await api.FreshVerificationAsync(member);
        if (signedIn == null) return (null, 429);
        var mode = shared ? "shared" : "personal";
        using var request = Request(HttpMethod.Post, $"v2/sessions?mode={mode}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", $"local-{member}-{signedIn}");
        using var response = await http.SendAsync(request);
        if (response.StatusCode != HttpStatusCode.OK) return (null, (int)response.StatusCode);
        var grant = (await response.Content.ReadFromJsonAsync<SessionGrant>(Json))!;
        var login = new Login(grant.SessionId, $"renewed-{member}-{signedIn}", grant.SessionProof);
        owned.Add(login.Id);
        logins[(member, shared)] = login;
        return (login, 200);
    }

    internal void Forget(Guid id)
    {
        foreach (var entry in logins.Where(pair => pair.Value.Id == id).ToArray()) logins.Remove(entry.Key);
    }

    internal async Task<int> SendAsync(LookoutCommand command)
    {
        if (command.Action == "score" && command.Id.HasValue && command.Quantity is >= 0 and <= 999)
        {
            using var score = Request(HttpMethod.Post, $"updateScore/{command.Id:D}");
            score.Headers.Add("AppToken", "local");
            score.Content = JsonContent.Create(new { winCount = command.Quantity });
            using var result = await http.SendAsync(score);
            return (int)result.StatusCode;
        }

        var retry = command.Action == "retry";
        if (retry && last == null) return 400;
        if (retry) command = last!.Input;
        if (command.Member is < 1 or > 6) return 400;
        using var request = BuildRequest(command, retry ? last!.Key : Guid.NewGuid());
        if (request == null) return 400;
        var (login, status) = await SignInAsync(command.Member, command.Shared);
        if (login == null) return status;
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.Bearer);
        request.Headers.Add("X-Beach-Session", login.Proof);
        using var response = await http.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.Created)
            LastCreatedId = (await response.Content.ReadFromJsonAsync<BeachListItem>())!.Id;
        if (response.StatusCode == HttpStatusCode.Unauthorized) Forget(login.Id);
        return (int)response.StatusCode;
    }

    private HttpRequestMessage? BuildRequest(LookoutCommand command, Guid key)
    {
        var path = $"v2/requests/{command.Id:D}";
        var request = command.Action switch
        {
            "connect" => Request(HttpMethod.Get, "v2/sessions/current"),
            "create" => Request(HttpMethod.Post, "v2/requests"),
            "edit" when command.Id.HasValue => Request(HttpMethod.Patch, path),
            "complete" when command.Id.HasValue => Request(HttpMethod.Put, path + "/completion"),
            "remove" when command.Id.HasValue => Request(HttpMethod.Delete, path),
            _ => null
        };
        if (request == null) return null;
        if (command.Action is "create" or "edit")
            request.Content = JsonContent.Create(new { command.Name, command.Quantity });
        if (command.Action == "create")
        {
            request.Headers.Add("Idempotency-Key", key.ToString("D"));
            last = new Submission(command, key);
        }
        if (command.Action is "remove" or "edit")
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{command.Version}\""));
        if (command.Action == "complete")
            request.Headers.Add("X-Beach-Item-Version", command.Version.ToString());
        return request;
    }

    public void Dispose() => http.Dispose();
}
