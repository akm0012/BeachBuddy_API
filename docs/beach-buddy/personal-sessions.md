# Personal and shared V2 sessions

[Handbook](index.md) · [Sign-in decision](decisions/0008-v2-beach-list.md#sign-in-and-recovery) · [Try two phones locally](local-api.md#try-two-phones) · [Try a shared tablet](local-api.md#try-a-shared-tablet) · [OpenAPI](openapi.md)

## Sign in and return

Use Firebase phone verification on the client. The API accepts a Firebase **ID token** in `Authorization: Bearer <id-token>`. Never send the SMS code, refresh token, phone number or a selected member ID to the API. All three operations have an empty request body. Use HTTPS outside the isolated loopback host.

| Request | Credentials | Success |
|---|---|---|
| `POST /api/v2/sessions` or `POST /api/v2/sessions?mode=shared` | Bearer only, within five minutes of phone verification | 200 `SessionGrant`. Save the proof now. |
| `GET /api/v2/sessions/current` | Bearer and `X-Beach-Session: <sessionProof>` | 200 `CurrentSession`. Same public fields, no proof. |
| `DELETE /api/v2/sessions/current` | Bearer and the same installation proof | 204 with no body. Clear the proof and sign out of Firebase on this device. |

The Android dashboard sends `?mode=shared` automatically. The iPhone can omit the parameter or send `?mode=personal`. Any of the six approved members can set up a tablet with their own verified number. There is no mode picker, pairing code or separate tablet account.

Both 200 responses add `mode` and `capabilities`. Clients with strict decoders need to accept the new fields. A dashboard should confirm `shared` before saving credentials or showing data. If the response lacks the expected mode, stop setup and clear the credentials. The original phone request and operation IDs still work.

A synthetic tablet sign-in returns the following fields.

```json
{
  "sessionId": "20000000-0000-0000-0000-000000000001",
  "memberId": "10000000-0000-0000-0000-000000000001",
  "startedAt": "2026-06-01T12:00:00Z",
  "sessionProof": "synthetic-example-only",
  "mode": "shared",
  "capabilities": [
    "beachList.read",
    "beachList.create",
    "beachList.edit",
    "beachList.delete",
    "beachList.complete"
  ]
}
```

Keep the opaque proof in device-only storage protected by Keychain or Android Keystore. Never log, sync or back it up. The session ID is a reference for revocation and cannot substitute for the proof. The server stores only a digest of the random 32-byte proof. Each installation has an independent session.

On launch let the Firebase SDK [renew the short-lived ID token](https://firebase.google.com/docs/auth/admin/manage-sessions) and send it with the saved proof. The original `auth_time` must match. There is no routine Beach Buddy timeout or periodic code prompt. A refreshed token cannot mint another session. The server retains used sign-ins after logout and accepts only one per member per verification second. If two devices verify in the same second, verify again on the second device. Loss of the proof, including a lost sign-in response, requires fresh verification.

## Check permissions

The server stores the mode when it exchanges a fresh verification for a session. A client can use the capability names to decide which controls to show. Each request still needs server authorization. Token renewal keeps the stored mode. A query parameter, role claim or replayed verification cannot upgrade the session. A new mode requires a new sign-in.

| Named policies | Shared tablet | Personal phone |
|---|---|---|
| `beachList.read`, `beachList.create` | Allowed | Allowed |
| `beachList.edit`, `beachList.delete`, `beachList.complete` | Open items only | Open items only |
| `alerts.personal`, `account.settings`, `devices.manageOwn` | Denied | Own only |

These [policies](../../BeachBuddy/V2/Sessions/SessionCapabilities.cs) govern current and future operations. Both active modes can [read the board](beach-list-v2.md#refresh-and-local-storage), [create requests](beach-list-v2.md#two-towels-over-http), [complete open requests](beach-list-v2.md#complete-a-request), [edit or remove any open request](beach-list-v2.md#edit-and-remove-an-open-request) and [read the roster and member photos](decisions/0010-v2-roster.md). Neither mode grants owner tools or control of another member’s devices. Even an owner using a shared session gets just the five Beach List permissions.

The [Beach List controller](../../BeachBuddy/V2/BeachList/BeachListController.cs) checks the capability for each operation before looking up the item, including on retries. A denied capability returns 403. Check the target and open item state separately before saving or sending events. Attribute creation and completion to the signed-in member. Completing an item keeps the original requester. Never accept a requester override.

## Resolve the caller

The [verifier](../../BeachBuddy/V2/Sessions/PhoneSignIn.cs) checks the signed ID token, project, phone sign-in claims and expiry. On every request it reads the current provider account to check the phone, disabled state and token revocation time. This adds a provider lookup per authenticated request. A provider outage blocks access without ending a session.

[Membership lookup](../../BeachBuddy/V2/Sessions/RosterSessions.cs) requires exactly one existing roster entry matching the verified international number. It trims surrounding whitespace and removes two legacy directional marks (U+202D and U+202C). The first successful exchange binds the provider subject digest to that member. Missing, ambiguous and conflicting links fail closed. Membership never comes from a request parameter or the legacy header. Use the authenticated name identifier as the caller and validate any selected target separately. There is no public registration.

## Handle failures

Use the [V2 Problem Details contract](api-v2-foundation.md#v2-response-contract). For example, a verified identity without a unique approved match receives HTTP 403 and `application/problem+json`.

```json
{
  "type": "about:blank",
  "title": "Forbidden",
  "status": 403,
  "code": "forbidden",
  "correlationId": "00000000000000000000000000000001"
}
```

| Status and code | Client action |
|---|---|
| 400 `invalidRequest` | Correct the sign-in request. Use an empty body and at most one `mode` parameter with a lowercase value. Omit all other parameters. |
| 401 `authenticationRequired` | Check the Bearer challenge. Refresh an expired ID token once. If the session still fails, clear stale credentials and verify again. Never replay a used sign-in. |
| 403 `forbidden` | At sign-in, contact the owner about roster access. For a denied action, keep the session and hide the unavailable action. |
| 503 `serviceUnavailable` | Keep credentials. Respect `Retry-After` (30 seconds for verification outages). Do not report a successful remote sign-out while offline. |

## Owner recovery

For a lost phone or tablet, identify its session by mode, UTC start time and session ID. Revoke it before signing in on the replacement. A replacement phone verifies the same number and retains the same member ID and history. Any approved member may set up a replacement tablet. Future actions use that member’s identity. The old proof now returns 401, even with a renewed token. Other devices stay signed in. If the lost device cannot be identified reliably, revoke all affected sessions.

From the deployed API directory, an authorized operator supplies `BEACHBUDDY_SESSION_DATABASE` securely through the process environment with limited SQL Server access to read sessions and update revocation. Never put a connection string on the command line. The [command](../../BeachBuddy/V2/Sessions/SessionCommand.cs) bypasses web startup, migrations, workers and provider initialization. It has no default connection.

```sh
dotnet BeachBuddy.dll sessions list <member-id>
dotnet BeachBuddy.dll sessions revoke <session-id>
```

Replace the placeholders with hyphenated GUIDs. List prints only unrevoked session IDs, UTC start times and modes, including sessions that the provider may already block. List again to confirm removal. Exit 0 means success, 1 means no active match or a database error, and 2 means invalid arguments or missing configuration.

For account-wide recovery, disable the account in Firebase, revoke its refresh tokens and revoke outstanding Beach Buddy sessions before restoring access. Require fresh phone verification. For a changed number, the owner verifies the change manually, retires old access and updates the provider and roster together while retaining the original member ID. Resolve any changed provider identity under owner control. Never automatically reassign an existing link.

## Rollout prerequisites

- Apply [the session tables](../../BeachBuddy/Migrations/20261214000000_AddPersonalSessions.cs) followed by [the mode column](../../BeachBuddy/Migrations/20261216000000_AddSharedSessionMode.cs) through the approved deployment process. Existing sessions default to personal. Check roster numbers privately for uniqueness and correct international format. [Fresh initialization tests](testing.md#fresh-database-initialization) exercise the migrations with synthetic data. The HTTP tests skip the startup migration path.
- Drain older API instances before enabling tablet sign-in. They ignore the mode. For rollback, stop traffic and run the mode migration’s `Down` before starting older binaries. It revokes active shared sessions before dropping the column and preserves personal sessions.
- Separately authorize provider setup, billing, consent and live verification. Configure the default Firebase Admin app with permission to read users and set `V2Auth__FirebaseProjectId` to that same project. Missing opt-in or an auth emulator setting makes verification unavailable. Keep credentials out of source, collections and logs.
- Ship secure credential handling in each client before rollout. Check the [roster and photo rollout](decisions/0010-v2-roster.md#verification-and-rollout). [#87 · switching modes in Settings](https://github.com/akm0012/BeachBuddy_API/issues/87) and [#82 · owner admin panel](https://github.com/akm0012/BeachBuddy_API/issues/82) are future work.
