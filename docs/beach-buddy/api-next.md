# Proposed REST and event contract

[Handbook](index.md) · [Existing HTTP behavior](api-current.md) · [Architecture](architecture.md) · [Open decisions](decisions.md)

**Accepted direction** — [API V2](decisions/0007-api-v2.md) is the new contract for Android V3 and SwiftUI. The prefix is `/api/v2`. The [first release scope](decisions/0001-v1-scope.md) is unchanged. Resource names, authentication and delivery details below remain proposals unless covered by a specific decision.

Use the existing six roster IDs. [Firebase phone verification](decisions/0008-v2-beach-list.md#sign-in-and-recovery) establishes the caller’s identity. Require an active session linked to an authorized roster member and enforce the tablet’s limited permissions. Validate every target against the roster. A member ID identifies who the action affects. It never authenticates the caller. No group picker or group identifier is required from V1 clients.

## Common behavior

The [V2 response contract](api-v2-foundation.md#v2-response-contract) implements the JSON and error conventions. Apply these to the proposed operations as they land.

- Use HTTPS, short-lived bearer access tokens and server-side membership and role checks. Validate issuer, audience, expiry and scopes. Deny by default. All six members may change scores and set reminders for all six, including themselves. Keep authorization for unrelated actions separate. Keep management outside member routes. See [OWASP REST guidance](https://cheatsheetseries.owasp.org/cheatsheets/REST_Security_Cheat_Sheet.html).
- Publish OpenAPI and sanitized fixtures alongside the implementation. Use camelCase JSON, offset-aware UTC timestamps, a named beach zone, explicit units, stable string enums and documented nullability. Unknown event versions should trigger a safe refresh. Preserve backwards compatibility for additive fields.
- Require a client-generated `Idempotency-Key` for non-idempotent creates and adjustments. Scope it to actor and operation. Store the payload fingerprint and original result in the write transaction for a defined retry window. Same key and body return the original outcome. Conflicting reuse returns 409. Use entity versions and `If-Match` for edits and deletes, with 412 prompting a refresh.
- Return precise errors using Problem Details and a non-personal correlation ID. Use 400 for invalid input, 401 for invalid sessions, 403 for denied actions, 404 for unknown or hidden resources, 409 for state conflicts, 412 for stale edits, 429 with retry guidance for limits and 503 for temporary unavailability. Exclude provider details and credentials.
- Initially prefer small, authoritative snapshots with an ETag and conditional GET. Each successful shared mutation advances a collection revision. Replace the matching local scope in a transaction, including removals. Defer delta sync, tombstones and cursors until the data warrants them.

## Candidate resources

Paths below are relative to `/api/v2`. The existing inventory has no known native workflow. Keep it outside the first contract pending a usage decision.

| Resource | Access and semantics |
|---|---|
| `GET /me` | Implemented. [Current member](decisions/0010-v2-roster.md) with first name, photo link, mode and capabilities. |
| `GET /members` and `GET /members/{id}/photo` | Implemented. [Roster and protected photos](decisions/0010-v2-roster.md#mobile-contract). Plan score summaries and personalized UV inputs with the [dashboard](decisions/0010-v2-roster.md#startup-and-room). |
| `GET /dashboard?beachId=…` | Configured beach, zone, conditions, UV, current weather, forecasts, real neighboring sun events and score summary. [Decision 0005](decisions/0005-partial-dashboard.md) specifies 200 with explicit nulls for missing or timed-out provider values. Track observation time and freshness per section. Weather units explicit. No arbitrary location paired with fixed beach flags. |
| `POST /dashboard/refresh-requests` | If retained, authorized users ask paired displays to refresh. Coalesce and rate-limit. 202 queued. Local pull always works independently. |
| `GET /requests?view=board` | Available [board snapshot](beach-list-v2.md#refresh-and-local-storage) with open items, Completed Today, Eastern day bounds and a conditional read. |
| `POST /requests` | Implemented. [Create](beach-list-v2.md#write-fields) with a name and optional quantity of 1–99. The session supplies the requester. Retry the same submission with its original key. |
| `PATCH /requests/{id}` | Implemented. Any member can [edit an open request](beach-list-v2.md#edit-and-remove-an-open-request) with `If-Match`. Preserve the requester. |
| `PUT /requests/{id}/completion` | Implemented. [Permanent completion](beach-list-v2.md#complete-a-request) preserves the requester, first completion time and completing member on retries. |
| `DELETE /requests/{id}` | Implemented. Confirm on the client, then remove one open item by ID with `If-Match`. Retain history. |
| `GET /games` and `POST /games` | Game ID, trimmed unique name per group and roster scores. Start with max 15 for compatibility pending review. 201 on create, 409 on duplicate. Backfill missing pairs at zero when members join. |
| `GET /leaderboard` | Consistent total, best game, per-game breakdown and deterministic tie-break using the same projection as the dashboard. |
| `POST /games/{gameId}/members/{memberId}/adjustments` | Any member or authorized shared tablet may adjust the target member’s score. Use a signed nonzero integer, idempotency key and atomic update with a zero floor and upper bound. 200 revised score and revision. 409 if invalid for current total. |
| `PUT /me/installations/{installationId}` | Upsert current provider address, address type, platform, app/environment, consent, event preferences and last seen. Bind to authenticated principal. Replace old address on rotation. 200 or 201. |
| `DELETE /me/installations/{installationId}` | Revoke binding on logout or device removal, 204. Never list raw addresses to other members. A paired tablet gets its own limited write permissions and shared update subscription. Future TV clients can use a separate read-only scope. |
| `PUT /members/{memberId}/sunscreen-reminder` | Any of the six members or an authorized shared tablet can set a cycle for the selected member, including self. Store the initiator separately. Use a unique application ID. A retry returns the original confirmation and a new application replaces only that target’s active cycle. |
| `GET /me/sunscreen-reminder` and `DELETE /me/sunscreen-reminder` | Proposed recipient controls for inspecting or canceling their own active cycle. Keep cancellation rights separate from setting rights. No group-wide device data is returned. |

### Setting someone else’s reminder

If member A sets B’s reminder, the request path identifies B and the session identifies A. A receives confirmation naming B. Only B’s eligible personal installations are targeted under the proposed delivery policy. A’s own schedule is unchanged. A paired tablet can issue the same command and receives no private alert. Reject unrecognized targets and unpaired devices. A retry must never restore an older superseded cycle.

### Synthetic request example

Follow the [two-device walkthrough](beach-list-v2.md#walk-through-two-devices) from [two towels](examples/v2/beach-list/create-towels.json) to [the new item](examples/v2/beach-list/towels-open.json) and [the refreshed board](examples/v2/beach-list/board-refreshed.json). Board reads, creation, completion, edits and removal are available locally. See [OpenAPI](openapi.md) for the available operations.

## Delivery contract

Store a domain event and the mutation in one database transaction. A background dispatcher projects a minimal envelope to authorized installations. Example FCM data payload, with string values.

~~~json
{
  "schemaVersion":"1",
  "eventId":"event_example",
  "type":"request.created",
  "resourceId":"req_example",
  "revision":"42"
}
~~~

| Proposed event | Audience and display | Recovery |
|---|---|---|
| `request.created` | Authorized group installations. Optional visible alert and V2-style grouped dashboard notice. Suppress the author’s duplicate alert by policy. | GET board on receipt, tap or resume. Resolve current status before showing old additions. |
| Request edits, removals and `request.completed` | Same group, refresh hint only on actual changes. | Replace the board, including corrected items and today’s completions. Drop removed items and older revisions. |
| `game.created`, `score.changed` | Same group. Refresh score projections. | GET leaderboard or dashboard. Do not reapply deltas on the client. |
| `dashboard.refreshRequested` | Paired displays under agreed scope. | Fetch dashboard once, throttle bursts. No echo broadcast. |
| `reminder.dryDue`, `reminder.reapplyDue` | Only eligible personal installations of the selected recipient. Generic lock-screen text. | Check active cycle, stage and expiry before sending. Deep link to authenticated status. Suppress obsolete cycles. |

Do not include a bearer token, full member record, phone number, skin type or request text in the push payload. Use distinct events for shared and private content. Legacy event names are reference material for client behavior. Never send private events to the legacy flat token table.

**Failure contract** — A successful write remains successful when a notification provider is unavailable. Retry transient deliveries with backoff, bounded attempts and expiry. Retire permanently invalid addresses. Record one logical delivery per event and installation. Physical delivery may repeat or fail. Deduplicate event IDs and reconcile on launch, resume, reconnect and pull. A user who denies notifications must still be able to use the app.
