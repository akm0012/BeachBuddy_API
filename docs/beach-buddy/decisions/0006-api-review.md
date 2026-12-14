# 0006 · API input and update decisions

**13 December 2026 · Andrew, project owner**

[Decision register](../decisions.md) · [Current HTTP behavior](../api-current.md) · [Legacy messaging](../messaging.md) · [Tests](../testing.md)

These decisions guide subsequent changes. The current API still has the behavior captured by the characterization tests. Under [decision 0007](0007-api-v2.md), apply the relevant product rules to API V2. The legacy implementation notes below apply if those paths are touched. They do not require a round of fixes before V2 work begins.

## Beach List

**New requests** · [#28](https://github.com/akm0012/BeachBuddy_API/issues/28#issuecomment-7684311848). Trim leading and trailing whitespace from the name before saving it. Preserve interior spacing. Missing, null, empty and whitespace-only names return HTTP 400. A padded name such as `"  Beach mat  "` becomes `"Beach mat"`. This rule covers Beach List creation. The inventory API and legacy SMS parser are separate. [Implementation and HTTP tests #46](https://github.com/akm0012/BeachBuddy_API/issues/46).

**Updates** · [#24](https://github.com/akm0012/BeachBuddy_API/issues/24#issuecomment-7684339147). Compare the effective item with the saved row. On the legacy route, a null name and a zero count retain their previous values. An unchanged request should return the current item without a write or notification.

| Effective change | Legacy refresh behavior to implement |
|---|---|
| Identical edit or repeat completion with no other change | No refresh. Preserve the completion time. |
| Name or quantity changed, including on a completed row | One silent refresh after saving. |
| First completion | Set the completed flag and UTC completion time. Send one silent refresh after saving. |
| Attempt to reopen | Keep the original completion flag and time. No write or refresh. |

**Legacy scope** — The table describes the unversioned update action. [Decision 0008](0008-v2-beach-list.md#communal-edits) locks completed requests in API V2, including their name and quantity.

For compatibility, retain the data-only `RequestedItemCompleted` signal for actual changes. Both Android handlers recognize it as a request to fetch the list. This avoids a new event that older clients would ignore. It does not establish delivery or a permanent event name for the future API. Test event counts and the resulting list after a second client reads it in [#45](https://github.com/akm0012/BeachBuddy_API/issues/45).

**Completion is permanent** · [Andrew’s decision in #23](https://github.com/akm0012/BeachBuddy_API/issues/23#issuecomment-7684809376). A completed request never returns to the open list. Keep its original completion time on retries and later permitted edits. If someone needs the same item again, create a new request with its own ID, `isRequestCompleted = false` and `completedDateTime = null`. Its first completion gets a new UTC timestamp. The original stays in “Completed Today” while its own timestamp falls within that day.

Both Android clients send a completion flag of true when checking off an item. Their Room queries use the flag to select open rows and require both the flag and a timestamp in the day window for “Completed Today”. The legacy API can still reopen a request and leave the old timestamp behind. Preserve existing rows as stored. Treat an existing open row as open even if it carries an old timestamp. Do not infer a past completion or run a data migration from this decision.

Before enforcing the rule, check consumers of the legacy update route. An omitted Boolean currently binds to false. Verify that neither an omitted flag nor an explicit false can reopen a completed request, and document the response for an unsupported transition in [#45](https://github.com/akm0012/BeachBuddy_API/issues/45). No new reopen action is planned.

## Legacy SMS

- [Blank commands #28](https://github.com/akm0012/BeachBuddy_API/issues/28#issuecomment-7684311848) are deferred to SMS retirement. Leave the parser alone. The observed exception is a legacy limitation, with no new reply or error behavior requested.
- [Score decrements #29](https://github.com/akm0012/BeachBuddy_API/issues/29#issuecomment-7684252463) stop at zero. Subtracting two from one win succeeds with zero wins and no error reply. Keep the normal success path and silent score refresh for a changed total. The HTTP endpoint still rejects a negative absolute total. [Fix and regression cases #47](https://github.com/akm0012/BeachBuddy_API/issues/47).

## Identifier handling

Andrew [delegated the GUID decision in #21](https://github.com/akm0012/BeachBuddy_API/issues/21#issuecomment-7684430263). Remove the impossible null comparisons from the four non-nullable repository existence checks and preserve their database queries. An all-zero GUID is a value. Throwing on it would turn an ordinary lookup into a new exception. [Cleanup and regression tests #43](https://github.com/akm0012/BeachBuddy_API/issues/43).

Only `UserExists` currently has application callers. Reminders check the ID directly. Request creation bypasses that check for an empty ID. In the isolated SQLite host, omitted and all-zero requester IDs produced HTTP 500 on creation, while an unknown nonempty ID produced 404. [#44](https://github.com/akm0012/BeachBuddy_API/issues/44) tracks validating the requester at the HTTP boundary. The recommendation is 400 for missing or empty IDs and 404 for unknown nonempty IDs, subject to a compatibility check.

## Coordinates and UV

[Andrew’s input rule in #32](https://github.com/akm0012/BeachBuddy_API/issues/32#issuecomment-7684234418) requires valid Earth coordinates. Accept finite latitude from −90 through 90 and longitude from −180 through 180, including zero and the boundaries. Reject missing, malformed, nonfinite or out-of-range coordinates with HTTP 400 before provider access. An invalid request differs from an unavailable provider reading on a valid request. [Validation and HTTP coverage #48](https://github.com/akm0012/BeachBuddy_API/issues/48).

**Readings and calculations** · A measured UV of zero stays zero. Represent negative readings as zero. An unavailable reading on an otherwise successful dashboard remains a separate case under [#33](https://github.com/akm0012/BeachBuddy_API/issues/33#issuecomment-7684005299).

The exposure endpoint returns a duration and divides by UV. [Andrew confirmed HTTP 400](https://github.com/akm0012/BeachBuddy_API/issues/32#issuecomment-7684737828) for zero or negative UV. Apply the [input rules discussed in #32](https://github.com/akm0012/BeachBuddy_API/issues/32#issuecomment-7684461217) to `GET /api/weather/safeExposure/{skinType}/{uvIndex}/{spf}`.

- Require skin type 1–6, finite positive UV and a positive integer SPF. Valid calculations retain HTTP 200 and the existing numeric JSON result.
- Return HTTP 400 with a JSON validation error for invalid input or a nonfinite result. Never substitute a zero duration or successful null for a failed calculation.

[Implementation and regression tests #50](https://github.com/akm0012/BeachBuddy_API/issues/50) cover the API endpoint. Preserve the [Android calculation and fixed profile inputs](0001-v1-scope.md).
