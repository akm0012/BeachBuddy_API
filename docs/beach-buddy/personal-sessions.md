# Personal V2 sessions

[Handbook](index.md) · [Sign-in decision](decisions/0008-v2-beach-list.md#sign-in-and-recovery) · [Try two phones locally](local-api.md#try-two-phones) · [OpenAPI](openapi.md)

## Sign in and return

Use Firebase phone verification on the client. The API accepts a Firebase **ID token** in `Authorization: Bearer <id-token>`. Never send the SMS code, refresh token, phone number or a selected member ID to the API. All three operations have an empty request body. Use HTTPS outside the isolated loopback host.

| Request | Credentials | Success |
|---|---|---|
| `POST /api/v2/sessions` | Bearer only, within five minutes of phone verification | 200 `SessionGrant`. Save the proof now. |
| `GET /api/v2/sessions/current` | Bearer and `X-Beach-Session: <sessionProof>` | 200 `CurrentSession`. Same public fields, no proof. |
| `DELETE /api/v2/sessions/current` | Bearer and the same installation proof | 204 with no body. Clear the proof and sign out of Firebase on this device. |

A synthetic sign-in response looks like this.

```json
{
  "sessionId": "20000000-0000-0000-0000-000000000001",
  "memberId": "10000000-0000-0000-0000-000000000001",
  "startedAt": "2026-06-01T12:00:00Z",
  "sessionProof": "synthetic-example-only"
}
```

Keep the opaque proof in device-only storage protected by Keychain or Android Keystore. Never log, sync or back it up. The session ID is a reference for revocation and cannot substitute for the proof. The server stores only a digest of the random 32-byte proof. Each phone has an independent session.

On launch let the Firebase SDK [renew the short-lived ID token](https://firebase.google.com/docs/auth/admin/manage-sessions) and send it with the saved proof. The original `auth_time` must match. There is no routine Beach Buddy timeout or periodic code prompt. A refreshed token cannot mint another session. The server retains used sign-ins after logout and accepts only one per member per verification second. If two phones verify in the same second, verify again on the second phone. Loss of the proof, including a lost sign-in response, requires fresh verification.

## Resolve the caller

The [verifier](../../BeachBuddy/V2/Sessions/PhoneSignIn.cs) checks the signed ID token, project, phone sign-in claims and expiry. On every request it reads the current provider account to check the phone, disabled state and token revocation time. This adds a provider lookup per authenticated request. A provider outage blocks access without ending a session.

[Membership lookup](../../BeachBuddy/V2/Sessions/PersonalSessions.cs) requires exactly one existing roster entry matching the verified international number. It trims surrounding whitespace and removes two legacy directional marks (U+202D and U+202C). The first successful exchange binds the provider subject digest to that member. Missing, ambiguous and conflicting links fail closed. Membership never comes from a request parameter or the legacy header. Use the authenticated name identifier as the caller and validate any selected target separately. There is no public registration.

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
| 401 `authenticationRequired` | Check the Bearer challenge. Refresh an expired ID token once. If the session still fails, clear stale credentials and verify again. Never replay a used sign-in. |
| 403 `forbidden` | Stop and contact the owner about roster access. Do not create a new member. |
| 503 `serviceUnavailable` | Keep credentials. Respect `Retry-After` (30 seconds for verification outages). Do not report a successful remote sign-out while offline. |

## Owner recovery

For a lost phone, identify its session by the UTC start time and session ID. Revoke it before signing in on the replacement. The replacement verifies the same number and retains the same member ID and history. Other phones stay signed in. If the lost device cannot be identified reliably, revoke all affected sessions.

From the deployed API directory, an authorized operator supplies `BEACHBUDDY_SESSION_DATABASE` securely through the process environment with limited SQL Server access to read sessions and update revocation. Never put a connection string on the command line. The [command](../../BeachBuddy/V2/Sessions/SessionCommand.cs) bypasses web startup, migrations, workers and provider initialization. It has no default connection.

```sh
dotnet BeachBuddy.dll sessions list <member-id>
dotnet BeachBuddy.dll sessions revoke <session-id>
```

Replace the placeholders with hyphenated GUIDs. List prints only unrevoked session IDs and start times, including sessions that the provider may already block. List again to confirm removal. Exit 0 means success, 1 means no active match or a database error, and 2 means invalid arguments or missing configuration.

For account-wide recovery, disable the account in Firebase, revoke its refresh tokens and revoke outstanding Beach Buddy sessions before restoring access. Require fresh phone verification. For a changed number, the owner verifies the change manually, retires old access and updates the provider and roster together while retaining the original member ID. Resolve any changed provider identity under owner control. Never automatically reassign an existing link.

## Rollout prerequisites

- Review and apply [the additive session migration](../../BeachBuddy/Migrations/20261214000000_AddPersonalSessions.cs) through the approved deployment process. Check roster numbers privately for uniqueness and correct international format. [#74 · database initialization](https://github.com/akm0012/BeachBuddy_API/issues/74) remains separate. The isolated tests never start the legacy migration path.
- Separately authorize provider setup, billing, consent and live verification. Configure the default Firebase Admin app with permission to read users and set `V2Auth__FirebaseProjectId` to that same project. Missing opt-in or an auth emulator setting makes verification unavailable. Keep credentials out of source, collections and logs.
- Ship secure credential handling in each client before rollout. [#60 · shared tablet access](https://github.com/akm0012/BeachBuddy_API/issues/60) needs its own limited permissions. [#82 · owner admin panel](https://github.com/akm0012/BeachBuddy_API/issues/82) is future work.
