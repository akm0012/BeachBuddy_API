# 0010 · V2 member names and photos

**Accepted · 16 December 2026 · Andrew, project owner**

[Decision register](../decisions.md) · [Personal and shared sessions](../personal-sessions.md) · [Postman walkthrough](../local-api.md#try-the-roster-and-photos)

## Decision

For [#61 · Current caller and roster](https://github.com/akm0012/BeachBuddy_API/issues/61), Andrew chose first names and authenticated access to the existing photos. Use the first initial of the display name as a fallback. We considered initials alone, moving images to cloud storage, adding a last initial and supporting nicknames. Reusing the current files keeps the Android Beach List familiar without a new storage service. Uploads and profile editing are outside this change.

The [Beach List](0008-v2-beach-list.md#who-acted-and-who-requested-the-item) still credits the signed-in member on both devices. No requester picker. First names can repeat. Use stable member IDs for attribution and joins, including when a member changes devices.

## Mobile contract

All three GETs require a current bearer token and the matching `X-Beach-Session` proof. The server checks `ReadRoster` for both personal and shared sessions. This baseline read leaves their feature permissions unchanged. The [controller](../../../BeachBuddy/V2/Members/MembersController.cs) projects only the fields below. Contact details, last names, skin types, device data, provider identifiers, scores and storage paths stay out of the responses.

| Path | Success |
|---|---|
| `/api/v2/me` | 200 JSON with `memberId`, `displayName`, nullable `photoUrl`, `mode` and `capabilities`. The session supplies the caller. |
| `/api/v2/members` | 200 JSON array of `id`, `displayName` and nullable `photoUrl`. Both devices get the same six members, sorted by first name using ordinal case-insensitive comparison, then by ID. The count comes from the roster. |
| `/api/v2/members/{id}/photo` | 200 `image/jpeg` with the photo bytes. A missing member or photo yields the same 404 `notFound`. |

Use the relative photo path only on the configured API origin. Supply both credentials as headers. Skip the request when the path is null. Show the initial while loading and on a missing or unreadable image. For 401, 403 and 503 responses, follow [session recovery](../personal-sessions.md#handle-failures). A revoked session loses photo access too. Member responses use `Cache-Control: no-store`.

## Startup and Room

Android V3 currently populates Room with users and scores from one dashboard response. Keep startup focused on the screen being displayed.

- After sign-in, the app already has `memberId`, mode and permissions. When it needs the roster, fetch it once and match the session’s `memberId` to the row’s `id`. Skip a separate `/me` call. When only the caller is needed, use `/me` directly.
- On resume, a successful authenticated read verifies the session. Use `/sessions/current` when the app needs session metadata. Avoid chaining all three reads. Fetch visible photos as needed without delaying the list. Clear member and photo state on sign-out or revocation.
- **Dashboard recommendation** — Keep the future V2 dashboard able to populate Room from one response with the display fields and score summary it needs. Join by member ID and preserve the existing UV calculation. Measure cold-start calls before splitting that screen across more endpoints. The roster API leaves the dashboard, Room schema and mobile clients unchanged.

## Verification and rollout

[Member tests](../../../tests/BeachBuddy.IntegrationTests/V2/MemberTests.cs) cover both modes for all six members, ordering, denied sessions and missing photos. [Loopback tests](../../../tests/BeachBuddy.IntegrationTests/LocalApiTests.cs) compare the JSON examples and JPEG bytes with synthetic fixtures. Review the two caller examples and photo response in [Scalar](../openapi.md).

No new migration is required. Follow the [session rollout](../personal-sessions.md#rollout-prerequisites). Before mobile rollout, verify privately that the deployed API content root has the existing readable JPEG files in `MyStaticFiles/images`. The [photo resolver](../../../BeachBuddy/V2/Members/MemberPhotos.cs) accepts only simple JPEG names under the existing static image prefix. The isolated host uses a synthetic sun and waves. The legacy static route and client remain unchanged.
