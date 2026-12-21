# Beach List HTTP contract for Android V3 and SwiftUI

**API V2 · [#62 · Beach List contract and examples](https://github.com/akm0012/BeachBuddy_API/issues/62)**

**Available for local review** — Personal and shared sessions can [read the board](local-api.md#read-the-beach-list-board), [create requests](local-api.md#create-a-beach-list-request), [check them off](local-api.md#complete-a-beach-list-request) and [edit or remove open items in Postman](local-api.md#edit-and-remove-a-beach-list-request). The [published OpenAPI document](openapi.md) lists the working routes. The linked files below are synthetic JSON bodies that both clients can decode offline. Copy them unchanged into client tests. No account, API server or push delivery is needed.

[Handbook](index.md) · [Product decisions](decisions/0008-v2-beach-list.md) · [Quantity and offline decisions](decisions/0011-beach-list-entry.md) · [Example checks](testing.md#beach-list-examples)

[Persistence and rollback](decisions/0012-beach-list-storage.md) cover the internal store. The walkthrough includes examples of all five operations.

## Walk through two devices

The phone is signed in as **Member 6** and the shared tablet as **Member 5** from the [synthetic roster](decisions/0010-v2-roster.md). Each has its own session. Read down the table to simulate one trip. The revision counts real changes, including ones the phone missed.

| Step | What the app sends | What to display or save |
|---|---|---|
| 1. Open the list | GET the board | 200 [Empty board](examples/v2/beach-list/board-empty.json), revision 0. Show the empty prompt. |
| 2. Phone requests two towels | POST [two towels](examples/v2/beach-list/create-towels.json) with a new key | 201 [Open towels](examples/v2/beach-list/towels-open.json), item version 1. If the response is lost, retry with the original key and body. Show one row. |
| 3. Both refresh | GET the board | 200 [One open request](examples/v2/beach-list/board-open.json), revision 1. Save `ETag: W/"board-a"`. Display **Towels × 2** and Member 6. |
| 4. Tablet checks it off | PUT completion for towels, observed version 1, empty body | 200 [Completed towels](examples/v2/beach-list/towels-completed.json), item version 2. Member 6 remains the requester. Member 5 gets completion credit. A retry returns the same completion. |
| 5. Tablet requests ice | POST [ice without a quantity](examples/v2/beach-list/create-ice.json) with a different key | 201 [Open ice](examples/v2/beach-list/ice-open.json). Display **Ice**, quantity 1, requested by Member 5. |
| 6. Phone missed both changes | GET with `If-None-Match: W/"board-a"` | 200 [Reconciled board](examples/v2/beach-list/board-refreshed.json), revision 3, tag `W/"board-b"`. Ice is open, towels are in **Completed Today**. The next unchanged refresh gives 304. |
| 7. Eastern midnight passes | GET with `If-None-Match: W/"board-b"` | 200 [Next morning](examples/v2/beach-list/board-next-day.json). Still revision 3, new day and tag `W/"board-c"`. Keep ice and drop towels from the visible list. |
| 8. Phone corrects the quantity | PATCH ice with [the correction](examples/v2/beach-list/edit-ice.json) and `If-Match: "1"` | 200 [Edited ice](examples/v2/beach-list/ice-edited.json), item version 2, board revision 4. The requester stays Member 5. |
| 9. Tablet deletes ice | DELETE with its old `If-Match: "1"` | 412 [Stale version](examples/v2/beach-list/precondition-failed.json). Refresh and show **Ice × 2**. Only after fresh confirmation, DELETE with `If-Match: "2"`. Expect 204, revision 5. Remove that ID. |

To test the reverse flow, branch after step 7. Let the phone complete ice instead of editing it. The result credits Member 6 for completion and keeps Member 5 as requester. Either device can act for the group. The signed-in member always supplies the identity. Nobody selects a name.

## HTTP operations

Use both [session headers](personal-sessions.md#sign-in-and-return) on **every** call, including retries and conditional reads. Send the Firebase ID token as `Authorization: Bearer <id-token>` and the installation proof as `X-Beach-Session: <sessionProof>`. The server verifies current membership and the named capability before returning any data, cached success or resource error.

| Method and path | Required capability | Input | Success |
|---|---|---|---|
| `GET /api/v2/requests?view=board` | `beachList.read` | No body. Optional `If-None-Match`. | 200 board and `ETag`, or 304 with the matching tag and no body. |
| `POST /api/v2/requests` | `beachList.create` | `Idempotency-Key` and JSON containing `name` and optional `quantity`. | 201 item, item `ETag` and `Location: /api/v2/requests/{id}`. |
| `PATCH /api/v2/requests/{id}` | `beachList.edit` | `If-Match` and JSON containing `name`, `quantity` or both. | 200 current item and item `ETag`, including for an unchanged edit. |
| `PUT /api/v2/requests/{id}/completion` | `beachList.complete` | `X-Beach-Item-Version` with the observed positive integer. No body. | 200 completed item. The first successful check-off fixes the time and completing member. |
| `DELETE /api/v2/requests/{id}` | `beachList.delete` | `If-Match`. No body. Confirm removal on the client. | 204 with no body. Retain the record and omit it from the board. |

All six members can perform these actions on a personal phone or a signed-in shared tablet, including changes to **anyone’s open item**. Use the item’s stable ID in place of `{id}`. Refresh via the board. There is no separate single-item GET, history view, bulk clear, deletion by name or reopen action.

Use `Content-Type: application/json` for JSON writes and successful JSON responses. Follow the [V2 response rules](api-v2-foundation.md#v2-response-contract) for explicit nulls, UTC timestamps, errors and empty bodies. Treat IDs as opaque lowercase hyphenated GUIDs. Ignore additive response fields.

### Two towels over HTTP

The phone sends the following request at step 2. The credential values are placeholders.

```http
POST /api/v2/requests HTTP/1.1
Host: api.example.invalid
Authorization: Bearer <id-token>
X-Beach-Session: <sessionProof>
Idempotency-Key: 50000000-0000-0000-0000-000000000001
Content-Type: application/json
Content-Length: 30

{"name":"Towels","quantity":2}
```

Expect 201 with [the item body](examples/v2/beach-list/towels-open.json), `Location: /api/v2/requests/30000000-0000-0000-0000-000000000010` and `ETag: "1"`.

### Complete a request

At step 4 the tablet uses its own credentials and the version it saw on the towels row. Send the item ID in the path and a single unquoted positive integer in `X-Beach-Item-Version`. Omit the query, body and creation key.

```http
PUT /api/v2/requests/30000000-0000-0000-0000-000000000010/completion HTTP/1.1
Host: api.example.invalid
Authorization: Bearer <id-token>
X-Beach-Session: <sessionProof>
X-Beach-Item-Version: 1
Content-Length: 0
```

The [200 response](examples/v2/beach-list/towels-completed.json) preserves Member 6 as requester. It records Member 5 as completer, sets the UTC time and advances the item to version 2. Save the returned row and refresh the board. A second check-off with the same observed version returns 200 with the first completion, even from the phone. Retrying after Eastern midnight keeps the original timestamp and leaves yesterday’s row off today’s board.

After a lost response, repeat the same PUT with the original version. If an edit won while the item was open, 412 means the user should review the latest name and quantity before checking it off. Only a new request can represent another trip for towels.

### Edit and remove an open request

At step 8 the phone changes only the quantity. Send one strong item tag using the version the member reviewed. The quotes are part of the header value. Supply both session headers on each request.

```http
PATCH /api/v2/requests/30000000-0000-0000-0000-000000000011 HTTP/1.1
Host: api.example.invalid
Authorization: Bearer <id-token>
X-Beach-Session: <sessionProof>
If-Match: "1"
Content-Type: application/json

{"quantity":2}
```

The [200 response](examples/v2/beach-list/ice-edited.json) has `ETag: "2"`. Member 5 remains the requester. The name and creation time stay unchanged. A repeated edit with the old tag returns 412. Sending the existing values with the current tag returns 200 with the same version and leaves the board revision unchanged.

At step 9 the tablet still has version 1. Its first removal returns 412. Refresh the board, show **Ice × 2** and ask the member to confirm removal again. Only then send the new tag with an empty body.

```http
DELETE /api/v2/requests/30000000-0000-0000-0000-000000000011 HTTP/1.1
Host: api.example.invalid
Authorization: Bearer <id-token>
X-Beach-Session: <sessionProof>
If-Match: "2"
Content-Length: 0
```

On 204 drop only that ID and refresh. The server retains the row. If the response is lost, [reconcile with the board](#retries-and-conflicts). A completed item returns 409 even when the supplied version is stale.

Both operations reject query parameters. Missing, repeated, unquoted, weak, wildcard or malformed tags return 400 `invalidRequest`. Use a quoted positive decimal integer without leading zeros. Keep the board’s weak tag for conditional reads.

### Write fields

- `name` is a string. Trim leading and trailing whitespace using .NET `String.Trim()`, preserve interior spacing and allow 1–50 UTF-16 code units after trimming. Use Kotlin `String.length` or Swift `String.utf16.count` for the length check. Always honor server validation.
- `quantity` is a JSON integer from **1 through 99**. Omission on create means 1. Omission on edit preserves the saved value. Neither field accepts explicit null. Reject blank names, out-of-range quantities and an empty patch. Duplicate names are allowed.
- Accept only these input fields. Reject any supplied requester or completing identity with 403, including a self ID, null, an empty ID, an unknown ID or a legacy `requestedByUserId`. Reject other extra fields, including state, time and version, with 400. The server records the acting member separately from the original requester. The session mode can be recorded internally without exposing installation data.

### Item representation

All eight properties are present on a returned item. Board entries and individual write results use the same representation.

| Field | Meaning |
|---|---|
| `id`, `name`, `quantity` | Stable server ID, saved name and integer quantity. Use ID for joins. Hide the multiplier when quantity is 1. |
| `requestedBy` | Original signed-in member. Edits and completion preserve the requester. |
| `createdAt` | Server UTC instant, unchanged by later actions. |
| `completedAt`, `completedBy` | Both null while open. The first completion sets the server UTC instant and signed-in member. Displaying the completing member is optional. |
| `version` | Positive integer starting at 1. Each real edit or first completion advances this item’s version once. |

Both member fields use only [roster display fields](decisions/0010-v2-roster.md#mobile-contract) `id`, `displayName` and nullable `photoUrl`. Use the first initial if the image is unavailable. Fetch protected images as needed. A single board response can populate the list without separate profile or roster reads.

For legacy rows only, a missing or unresolved member becomes null. Show “Unknown member” for a missing requester and omit an unknown completer. Never assign the current viewer. An older open flag wins over a leftover completion timestamp. Project both completion fields as null in that case. A completed legacy row without a trustworthy completion time cannot be placed in today’s window. Keep it out of both sections pending data review. Preserve stored history.

## Refresh and local storage

The [read handler](../../BeachBuddy/V2/BeachList/BeachListController.cs) checks `beachList.read` before it considers the view or a saved tag. Send exactly one `view=board` and no body. Missing, repeated or unsupported views return 400 `invalidRequest`. Missing or revoked credentials return 401. An unapproved member receives 403. A matching tag never bypasses access checks.

The [store](../../BeachBuddy/V2/BeachList/BeachListStore.cs) reads the revision, roster and visible rows in a serializable transaction. It reads legacy items without changing ownership or recording events. The weak ETag covers the serialized response, including visible names and photo links. Use it verbatim. A revision alone cannot validate the snapshot.

A board is one consistent snapshot. All six fields are required. Both arrays can be empty. An item appears at most once.

| Field | Rule |
|---|---|
| `revision` | Nonnegative integer for the shared list. It advances once per committed change. It can jump between reads and stay the same across midnight. |
| `timeZone`, `dayStart`, `dayEnd` | `America/New_York` and two UTC instants. Include local midnight and exclude the following midnight. Compute both from the local calendar. Daylight saving transitions can produce 23- or 25-hour days. |
| `open` | All unfinished, unremoved items across all dates. Sort `createdAt` descending. |
| `completedToday` | Unremoved completions with `dayStart <= completedAt < dayEnd`. Sort `completedAt` descending. A completion exactly at the boundary belongs to the new day. |

Break ties in each section by ascending ordinal comparison of the lowercase ID string. An edit leaves the original creation order intact.

1. **Read.** On launch, resume, pull to refresh, reconnect or a change notification, request the board. Use the saved board tag verbatim, for example `If-None-Match: W/"board-a"`, only when a complete snapshot for the same caller and session is available. The board response uses `Cache-Control: private, no-cache`. Do not reuse a snapshot after a session change.
2. **Replace.** On 200 replace both sections, day bounds, revision and tag together in one Room transaction or equivalent Swift repository update. Remove absent rows from the visible list. Keep drafts separate. Serialize refreshes or discard late responses from earlier reads or sessions. An item write response can update its row immediately. Invalidate the old snapshot tag and refresh to reconcile other changes.
3. **Reuse.** On 304 keep the saved board. Never decode a body. If the snapshot was evicted, repeat the read without a tag. A board tag is opaque and covers the whole representation, including the day, revision and projected member fields. A changed day or representation requires a new tag and 200 even with no new writes.
4. **Roll over.** At `dayEnd` hide expired completions, keep open items and refresh. On resume check the boundary again, including when the device is in another time zone. If offline, mark the list stale until refreshed. No midnight purge, revision bump or notification is required.

## Retries and conflicts

**A lost create response.** Generate one fresh, nonzero, lowercase hyphenated UUID for `Idempotency-Key` per intentional submission, as in the [phone example](#two-towels-over-http). Send exactly one key header and no query parameters. Save it with the submitted body before sending. The server scopes the key to the member and create operation across sessions. It checks both credentials and `beachList.create` again on every retry. Within **24 hours of first commit**, identical retries return the original 201, body, location and tag even if the row has since changed. Refresh to obtain current state. The window never slides.

Compare the validated, trimmed name and effective quantity. JSON field order and an omitted default quantity have no effect. The same key with different effective input gives 409. A fresh key can create another request with the same name. Serialize simultaneous uses of a key so only one create wins. A rejected or rolled-back attempt consumes no key. After the window, the server may forget the key. The client must refresh and ask before starting a new submission when the original outcome is uncertain.

**Two devices act together.** Use the observed item version for each change. The item tag for version 1 is `"1"`. Supply a single strong quoted version in `If-Match` on edits and removals. Never send a board tag or wildcard. A completion targets a separate resource, so send the parent item’s version as `X-Beach-Item-Version: 1`. This lets a second check-off recover the winner after a race.

| What committed first | Next action and result |
|---|---|
| Another edit | A stale edit, delete or check-off gets 412. Show the latest quantity and name before asking again. An unchanged edit with the current version returns 200 without a change. |
| Completion | Another check-off with a valid version header returns 200 with the original time and both attributions, even if a different member won. A completed row is locked. Editing or removing it gives 409. |
| Removal | A later edit, check-off or removal gets 404. Refresh to drop the missing ID. A second item with the same name stays untouched. |

For a lost edit or delete response, refresh and compare the ID, version and desired result. A repeated old edit can return 412 and a repeated delete can return 404. Never silently replace the version and resend. Retry an uncertain check-off with the same observed version. Restore the checkbox on failure and let the user retry.

Each real create, edit, completion or removal commits the change, one board revision, any retry record and one pending refresh event together. A no-op, replay, refusal or rollback causes no additional change or event. A provider outage cannot undo the commit. Treat notifications as hints. The complete workflow must work with delivery disabled.

### Offline behavior

Keep the last successful list visible with a stale indicator. Preserve the unsent name and quantity with the current member’s draft. Show a pending state during submission. Confirm success only after a server response or reconciliation. For a brief interruption allow one immediate bounded retry of a safe read or the same keyed create or check-off. If still uncertain, show **Retry** and preserve the attempt. Reconnect refreshes reads only. Never send queued writes later in the background. Keep an uncertain submission distinct from an unsent draft. Refresh before changing it or generating another key. Clear session-specific state on sign-out or revocation.

## Failure examples

Every failure uses `application/problem+json` and the [shared error contract](api-v2-foundation.md#errors-and-client-actions). The correlation IDs below are synthetic. Access checks precede resource lookup. Reject invalid input before mutating anything.

| Example | Result and mobile action |
|---|---|
| POST [blank name and quantity 100](examples/v2/beach-list/create-invalid.json) with a new key | 400 [validationFailed](examples/v2/beach-list/validation-failed.json). Keep the draft and show both field errors. |
| POST [requester override](examples/v2/beach-list/create-for-another.json) from the phone | 403 [forbidden](examples/v2/beach-list/forbidden.json). Remove the override. A denied capability also gives 403. |
| PUT completion for `30000000-0000-0000-0000-000000000099` with version 1 | 404 [notFound](examples/v2/beach-list/not-found.json). Refresh and remove stale UI. |
| Check off an old row already marked complete without a recorded time | 409 [conflict](examples/v2/beach-list/conflict.json). Refresh and leave the historical row unchanged. |
| Reuse the towels key for ice, or try to edit a completed item | 409 [conflict](examples/v2/beach-list/conflict.json). Refresh. Only a new intent should get a new key. |
| Use version 1 after the ice edit | 412 [preconditionFailed](examples/v2/beach-list/precondition-failed.json). Show the new row before asking for confirmation. |
| Missing or malformed key or required version, unexpected fields or an unexpected body | 400 `invalidRequest`. Correct the request. Malformed JSON or incompatible types give 400 `invalidJson`. A non-JSON write payload gives 415 `unsupportedMediaType`. |
| Missing, expired or revoked session | 401 `authenticationRequired` with the Bearer challenge. Follow [session recovery](personal-sessions.md#handle-failures). Never replay a previous member’s submission under a new identity. |

## Migration and verification

The original [controller tests · #7](../../tests/BeachBuddy.UnitTests/Controllers/RequestedItemControllerTests.cs) and [Android HTTP tests · #14](../../tests/BeachBuddy.IntegrationTests/AndroidContractTests.cs) remain the comparison. The Android V3 tablet and SwiftUI should adopt this contract together.

| Legacy behavior | V2 target |
|---|---|
| The Android open-list GET returns oldest first and omits remote completions. Room reconstructs today locally. | One newest-first board handles [L1–L5](parity.md), including an empty state, pull to refresh and a missed check-off. |
| HTTP creation takes a requester ID and `count`, returns 200 and can omit the populated member. SMS can also create items. | Native entry (X1) sends `quantity` and a name. The session supplies attribution. A keyed create returns 201 with the display fields. |
| One POST updates fields and completion. Zero and null can mean unchanged. Reopening can leave a timestamp. Repeated updates request another refresh. | PATCH uses omission. Completion is permanent. Each real change produces one event. Only single-ID removal with client confirmation is supported from X2. |

Keep [#44 · legacy requester validation](https://github.com/akm0012/BeachBuddy_API/issues/44), [#45 · legacy refresh behavior](https://github.com/akm0012/BeachBuddy_API/issues/45) and [#46 · legacy blank names](https://github.com/akm0012/BeachBuddy_API/issues/46) separate. This contract changes no legacy route, SMS handler or delivery provider.

For each [board read · #64](https://github.com/akm0012/BeachBuddy_API/issues/64), [creation · #65](https://github.com/akm0012/BeachBuddy_API/issues/65), [completion · #66](https://github.com/akm0012/BeachBuddy_API/issues/66) and [correction · #67](https://github.com/akm0012/BeachBuddy_API/issues/67) PR, follow these steps.

1. Add the implemented operation to [OpenAPI and Scalar](openapi.md). Validate the corresponding JSON files against the generated request and response schemas.
2. Exercise the isolated HTTP route with a controlled clock. Verify status, headers, nulls, authorization and stored effects. Compare actual bodies with the examples allowing for generated values. Check bodyless 204 and 304 separately.
3. Update both [Postman collections](local-api.md) and run the ready requests before merge.

The [workflow tests · #68](testing.md#beach-list-workflows) use independent sessions for two phones and a shared tablet. They verify both directions, recovery after a missed update and the Eastern day boundary with delivery disabled. [Run the three-client sequence in Postman](local-api.md#beach-list-end-to-end) to see how a stale check-off becomes a confirmed completion after refresh.
