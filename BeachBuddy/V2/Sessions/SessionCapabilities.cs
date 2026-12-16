using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace BeachBuddy.V2.Sessions;

// These names are both V2 contract values and authorization policy names.
// Feature code must still check the target and item state. Neither mode grants owner powers.
internal static class SessionCapabilities
{
    // Baseline roster access belongs to both sessions, independent of optional feature permissions.
    internal const string ReadRoster = "ReadRoster";
    internal const string Read = "beachList.read";
    internal const string Create = "beachList.create";
    internal const string Edit = "beachList.edit";
    internal const string Delete = "beachList.delete";
    internal const string Complete = "beachList.complete";
    internal const string PersonalAlerts = "alerts.personal";
    internal const string AccountSettings = "account.settings";
    internal const string ManageOwnDevices = "devices.manageOwn";

    private static readonly IReadOnlyList<string> Shared = [Read, Create, Edit, Delete, Complete];
    private static readonly IReadOnlyList<string> Personal = [.. Shared, PersonalAlerts, AccountSettings, ManageOwnDevices];

    internal static IReadOnlyList<string> For(SessionMode mode) => mode switch
    {
        SessionMode.Shared => Shared,
        SessionMode.Personal => Personal,
        _ => Array.Empty<string>()
    };

    internal static void Register(AuthorizationOptions options)
    {
        options.AddPolicy(ReadRoster, policy => policy.RequireAuthenticatedUser().RequireAssertion(context =>
            context.Resource is HttpContext http &&
            http.Features.Get<SessionAccess>()?.Session is
                { RevokedAt: null, Mode: SessionMode.Personal or SessionMode.Shared }));

        foreach (var name in Personal)
        {
            // Only a verified, active installation can authorize actions. Phone verification
            // on its own grants access to the session exchange, never to a feature.
            options.AddPolicy(name, policy => policy.RequireAuthenticatedUser().RequireAssertion(context =>
                context.Resource is HttpContext http &&
                http.Features.Get<SessionAccess>()?.Session is { RevokedAt: null } session &&
                For(session.Mode).Contains(name)));
        }
    }
}
