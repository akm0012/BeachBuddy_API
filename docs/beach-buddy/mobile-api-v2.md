# Verified API V2 contract for Android V3 and SwiftUI

[Handbook](index.md) · [Run the example](#try-the-phone-and-tablet) · [Schema and tests](#schema-and-test-evidence) · [Remaining work](#before-release)

The shared Android tablet and personal iPhone can sign in, identify the caller, load the six members and use the Beach List. These **11 operations** have been exercised on isolated HTTP hosts. The dashboard, scores, reminders, installation registration and notification delivery are [future work](api-next.md#candidate-resources).

**First screen.** Sign in once on each installation. On return, renew the Firebase ID token as needed and go straight to `GET /api/v2/requests?view=board`. The board includes the names and photo paths needed to render the list. Fetch visible photos as they appear. Session, profile and roster reads are optional for this screen.

## Sessions

Use HTTPS outside the isolated local host. Send `Authorization: Bearer <Firebase ID token>` on every request. After sign-in, also send `X-Beach-Session: <sessionProof>` on every request, including photos. All three session requests have empty bodies.

| Operation | Send | Success |
|---|---|---|
| `POST /api/v2/sessions` | Fresh Firebase phone verification within five minutes. Android automatically adds `?mode=shared`. iPhone defaults to `personal` or sends `?mode=personal`. | 200 `SessionGrant` with `sessionId`, `memberId`, `startedAt`, `mode`, `capabilities` and `sessionProof`. Verify the expected mode and save the reusable proof now. Only this response includes it. |
| `GET /api/v2/sessions/current` | Both credentials when session details are needed. | 200 `CurrentSession` with the same fields except the proof. |
| `DELETE /api/v2/sessions/current` | Both credentials on this installation. | 204, empty body. Clear local session data and sign out of Firebase. Other devices retain access. |

Protect the proof with Android Keystore or device-only Keychain storage. Keep it out of logs, backups and sync. Renewing the token keeps the original verification time and proof. A session ID cannot replace a proof. A lost grant, lost proof or revoked session requires **fresh phone verification**. Only one sign-in per member per verification second can succeed, even across devices. See [session examples and owner recovery](personal-sessions.md).

Use `capabilities` to show controls. Both modes support the five Beach List actions below. The shared tablet acts as the member who signed it in. Show that name, with **no requester or completer picker**. Any authorized member can edit, complete or remove another member’s open request. The server checks access again on retries.

## Caller and roster

| Operation | Use it when | Success |
|---|---|---|
| `GET /api/v2/me` | Only the caller’s profile is needed. | 200 with `memberId`, `displayName`, nullable `photoUrl`, `mode` and `capabilities`. |
| `GET /api/v2/members` | The screen needs everyone. Match the session’s `memberId` to `id` and skip `/me`. | 200 array of six objects with `id`, `displayName` and nullable `photoUrl`. First name order ignores case, then ID breaks ties. |
| `GET /api/v2/members/{id}/photo` | The member has a relative photo path. Resolve it only against the API origin. | 200 `image/jpeg` bytes. Show the first initial while loading, for a null path, on 404 or if decoding fails. |

Honor `Cache-Control: no-store` on member responses. Keep credentials on the configured origin. Clear member and photo state on logout or revocation. Join by ID even when two first names match. The [roster and startup decision](decisions/0010-v2-roster.md#startup-and-room) reserves score summaries for a later dashboard design.

## Beach List

Use camelCase JSON, lowercase hyphenated GUIDs and UTC timestamps ending in `Z` with optional fractional seconds. Allow additional response fields and explicit nulls. Send `Content-Type: application/json` on create and edit. Leave all other bodies empty. Send no query parameters on writes.

| Operation | Capability and input | Success |
|---|---|---|
| `GET /api/v2/requests?view=board` | `beachList.read`. Optionally send the saved weak board tag in `If-None-Match`. | 200 [whole board](examples/v2/beach-list/board-open.json) and `ETag`, or 304 with no body. |
| `POST /api/v2/requests` | `beachList.create`. One `Idempotency-Key` and [name with optional quantity](examples/v2/beach-list/create-towels.json). | 201 [item](examples/v2/beach-list/towels-open.json), `ETag: "1"` and `Location: /api/v2/requests/{id}`. Read the board for updates. There is no individual item GET. |
| `PATCH /api/v2/requests/{id}` | `beachList.edit`. `If-Match: "1"` for version 1. Send [one or both fields](examples/v2/beach-list/edit-ice.json). | 200 [current item](examples/v2/beach-list/ice-edited.json) and strong item `ETag`. Omitted fields stay unchanged. A no-op keeps the version. |
| `PUT /api/v2/requests/{id}/completion` | `beachList.complete`. Send the observed parent version as an unquoted integer, e.g. `X-Beach-Item-Version: 1`. | 200 [completed item](examples/v2/beach-list/towels-completed.json). The first completion fixes the time and credit permanently, even if a different device retries. |
| `DELETE /api/v2/requests/{id}` | `beachList.delete`. Confirm this ID and send its current strong tag, e.g. `If-Match: "2"`. | 204, empty body. The item leaves the board. Identically named requests remain independent. |

**Input.** Trim outer whitespace from `name`, preserve interior spaces and allow 1–50 UTF-16 code units after trimming. Check Kotlin `String.length` or Swift `String.utf16.count`. Use a JSON integer from 1–99 for `quantity`. [Omitting it on create](examples/v2/beach-list/create-ice.json) means 1. Reject explicit nulls and empty edits. Send only these two fields. A supplied identity, even the caller’s own, yields [403](examples/v2/beach-list/forbidden.json).

**Item.** Keep `id`, `name`, `quantity`, `createdAt`, `requestedBy`, `completedAt`, `completedBy` and `version`. The requester stays fixed. Both completion fields are null while open. Member objects use the three roster fields. For missing legacy members, show “Unknown member” for the requester and omit missing completion credit. An item’s version starts at 1. A real edit or first completion advances it once. For edits and removal, quote exactly one observed version in `If-Match`. Never substitute a wildcard, board tag or board revision.

### Refresh and Eastern midnight

1. Refresh at launch, resume, reconnect, pull to refresh and `dayEnd`. Board responses use `Cache-Control: private, no-cache`. Send the exact saved `ETag` only with a complete board for the same member and session. Serialize reads or discard late responses. A 304 reuses that board. If the snapshot is gone, repeat without the tag.
2. On 200 replace `open`, `completedToday`, `revision`, `timeZone`, `dayStart`, `dayEnd` and the tag together. Use one Room transaction on Android or one consistent state update in the SwiftUI app. Drop absent rows. Keep drafts and uncertain submissions separate. Invalidate the old tag after a write and refresh.
3. Preserve server order. `open` spans all dates, newest creation first. `completedToday` uses `dayStart <= completedAt < dayEnd`, newest completion first. Ties use ascending ID. Keep `revision` as a 64-bit integer. It counts committed changes and can jump between reads.
4. Use the server’s UTC bounds for `America/New_York`. A day can last 23 or 25 hours. At the boundary, hide yesterday’s completions and retain open requests, even offline. Check again on resume. A new day can return 200 and a new tag **at the same revision**. Compare [before midnight](examples/v2/beach-list/board-refreshed.json) and [the next day](examples/v2/beach-list/board-next-day.json).

### Recovery and retries

Decode `application/problem+json` using `status` and `code`. Keep `correlationId` for support. `type` and `title` identify the problem, with optional `detail` and `errors`. See the [error contract](api-v2-foundation.md#errors-and-client-actions) and [failure examples](beach-list-v2.md#failure-examples).

| Situation | Client action |
|---|---|
| 400 or 415 | Keep the draft. Show [validation messages](examples/v2/beach-list/validation-failed.json) by field or `body`. Correct JSON, headers or media type before retrying. |
| 401 or 403 | For 401 refresh an expired token once with the same proof. If the renewal still yields 401, clear stale session state and verify again. For 403 at sign-in, check membership with the owner. For denied actions, keep the session and hide the action. |
| Lost create response | Before sending, save a fresh nonzero lowercase hyphenated UUID and the body per submission. Retry with the same key and effective input for the same member within **24 hours of first commit**. The server replays the original 201 even after edits or removal. Refresh for current state. After expiry, reconcile and ask before creating again. |
| Lost completion, edit or removal response | Retry completion with the same observed version to recover the winner. For edits or removal, refresh and compare the ID, version and requested change. Never silently resend with a newer version. |
| 404, 409 or 412 on a write | Refresh. Drop a missing ID on 404. On [409](examples/v2/beach-list/conflict.json), check for changed input on a reused key or a locked completion. Create a new request if more is needed. On [412](examples/v2/beach-list/precondition-failed.json), show the updated row and ask again before acting. |
| Offline, 500 or 503 | Mark stale data, retain drafts and reconcile uncertain writes. Keep credentials on a verification outage. Honor `Retry-After` when present. Allow one bounded retry for a brief interruption on a read, keyed create or check-off. Then offer **Retry**. Reconnect refreshes reads only. |

Never replay a pending submission as a different member. Never schedule background writes. The [retry guide](beach-list-v2.md#retries-and-conflicts) covers the race outcomes and unchanged edits.

## Try the phone and tablet

**Offline.** Follow [the two-device example](beach-list-v2.md#walk-through-two-devices) using the [versioned JSON files](examples/v2/beach-list/). Start at [revision 0](examples/v2/beach-list/board-empty.json). Member 6 requests two towels. Member 5 checks them off and requests ice. The phone catches up at revision 3. Step through midnight, an edit, a stale removal and confirmation. The fixture clock and IDs are fixed.

**In Postman.** From the API repository root run `./run-local.sh`. Use only the [isolated host](local-api.md#start-the-server) at `http://localhost:30092`. Open **Beach Buddy API v2** with **No environment**, or import the [repository collection](../../postman/BeachBuddy.Local.postman_collection.json) and [local environment](../../postman/BeachBuddy.Local.postman_environment.json) and select **Beach Buddy • Local only**. Keep redirects off. Run each folder once in order on a fresh host.

| Folder | What to inspect |
|---|---|
| [Beach List Complete](local-api.md#complete-a-beach-list-request) · 17 requests, 34 assertions | Steps 01–04 create towels and sign in the tablet. Steps 10–14 preserve Member 6 as requester and Member 5 as completer across retries. Steps 15–17 reverse the roles for a second ID. Compare IDs because the host also seeds older rows. |
| [Beach List End-to-End](local-api.md#beach-list-end-to-end) · 23 requests, 46 assertions | Add a second phone. Steps 05–11 recover a lost 201 and missed changes. Steps 16–19 refresh after a stale 412 and confirm the new quantity. Steps 20–23 show five new revisions and a final bodyless 304. |

Stop with Ctrl+C and restart between board walkthroughs to discard list changes. [Sign-in folders](local-api.md#repeat-sign-ins-across-folders) can run back to back. The clock-controlled tests cover midnight and concurrent writes. The Postman requests run sequentially.

## Schema and test evidence

- **Schema.** Open [Scalar](http://localhost:30092/docs) and [OpenAPI 3.1 JSON](http://localhost:30092/openapi/v2.json) on the local host. To [export without a server](openapi.md#export-without-running-the-server), run `./run-local.sh --export-openapi`. Use `artifacts/beach-buddy-v2.json` from the same revision as the client fixtures.
- **Verified baseline.** [PR #98 · simulated Beach List workflows](https://github.com/akm0012/BeachBuddy_API/pull/98) passed [API tests at `eb712cd`](https://github.com/akm0012/BeachBuddy_API/actions/runs/50654561145). Download the [OpenAPI artifact for that run](https://github.com/akm0012/BeachBuddy_API/actions/runs/50654561145/artifacts/17377154652) while retained. Sign in to GitHub to download it. If it expires, regenerate from that revision.
- **Reproduce.** [Fixture checks](../../tests/BeachBuddy.IntegrationTests/V2/BeachListExampleTests.cs) cover the synthetic bodies. [Five workflow tests](../../tests/BeachBuddy.IntegrationTests/V2/BeachListWorkflowTests.cs) simulate two phones and a shared tablet, including expired credentials, failed commits, races and rollover. [Run the tests](testing.md#beach-list-workflows) with fake integrations and delivery disabled.

## Differences from the unversioned API

[Decision 0007](decisions/0007-api-v2.md) keeps [legacy routes](api-current.md), [Android request and response examples](../../tests/BeachBuddy.IntegrationTests/AndroidContractTests.cs) and [controller cases](../../tests/BeachBuddy.UnitTests/Controllers/RequestedItemControllerTests.cs) available for comparison. Android V2 remains read-only.

| Legacy behavior | Android V3 and iPhone |
|---|---|
| Shared `AppToken`, text 401 and static photos | Use a Firebase ID token and installation proof after sign-in, Problem Details and protected photo reads. |
| `/api/requestedItems/notCompleted` returns oldest first. Room reconstructs completions locally. | Replace both sections from the newest-first board. A device that missed a check-off can recover it in one read. |
| Creation accepts a requester ID and `count` and returns 200. One update POST can also reopen an item. | Send `quantity`, derive credit from the session and handle keyed 201 responses. Use versioned edits, permanent completion and confirmed single-ID removal. |

## Before release

| Work still required | How to verify it |
|---|---|
| Mobile implementation | In Android V3, request shared mode and replace both Room sections in one transaction. In SwiftUI, use a personal session and update the list together with its tag. Test decoding, pending writes, logout and cache isolation in both apps against the same fixtures. |
| Real devices | Exercise the actual tablet and iPhone in both directions. Check cold start, token renewal, independent revocation, photo fallback, network loss, stale confirmation and Eastern rollover with notifications disabled. |
| Deployment | Separately authorize [provider setup and sign-in](personal-sessions.md), validate HTTPS, roster access, photos and [operational safeguards](risks.md). Each real list change stores one pending refresh event. Delivery, provider configuration and Twilio retirement remain separate work. |
| Database and migration | [Fresh initialization tests](testing.md#fresh-database-initialization) cover disposable SQL Server. Before any rollout, rehearse restore, stop legacy HTTP and SMS writers and verify the applied schema. After the first V2 write retain the schema and follow the [rollback safeguards](decisions/0012-beach-list-storage.md#schema-review-and-rollback). |

This evidence covers the API in isolation. No native client release, real-device verification, provider activation, live data migration or production deployment is implied.
