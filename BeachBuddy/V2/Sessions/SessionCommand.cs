using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BeachBuddy.DbContexts;
using Microsoft.EntityFrameworkCore;

namespace BeachBuddy.V2.Sessions;

// Only an operator with database access can run this command. Never start the web host here.
internal static class SessionCommand
{
    internal static async Task<int> RunAsync(string[] args, TextWriter output, BeachBuddyContext db, TimeProvider clock)
    {
        if (args is not ["sessions", "list" or "revoke", var value] ||
            !Guid.TryParseExact(value, "D", out var id) || id == Guid.Empty) return 2;

        if (args[1] == "list")
        {
            var active = await db.MemberSessions.AsNoTracking().Where(s => s.MemberId == id && s.RevokedAt == null)
                .Select(s => new { s.Id, s.StartedAt, s.IsShared }).ToListAsync();
            foreach (var session in active.OrderBy(s => s.StartedAt))
                await output.WriteLineAsync($"{session.Id:D}  {session.StartedAt.UtcDateTime:O}  {(session.IsShared ? "shared" : "personal")}");
            return 0;
        }
        return await RosterSessions.RevokeAsync(db, id, clock.GetUtcNow(), CancellationToken.None) == 1 ? 0 : 1;
    }

    internal static int Execute(string[] args)
    {
        const string setting = "BEACHBUDDY_SESSION_DATABASE";
        var connection = Environment.GetEnvironmentVariable(setting);
        if (string.IsNullOrWhiteSpace(connection))
        {
            Console.Error.WriteLine($"Supply {setting} through the operator environment.");
            return 2;
        }
        try
        {
            using var db = new BeachBuddyContext(new DbContextOptionsBuilder<BeachBuddyContext>()
                .UseSqlServer(connection).Options);
            var result = RunAsync(args, Console.Out, db, TimeProvider.System).GetAwaiter().GetResult();
            if (result == 2) Console.Error.WriteLine("Use sessions list <member-id> or sessions revoke <session-id>.");
            if (result == 1) Console.Error.WriteLine("No active session matched.");
            return result;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("Session command failed. Check database access and schema.");
            return 1;
        }
    }
}
