# 0006 · API input and update decisions

**13 December 2026 · Andrew, project owner**

[Decision register](../decisions.md) · [Current HTTP behavior](../api-current.md) · [Legacy messaging](../messaging.md) · [Tests](../testing.md)

These decisions guide subsequent changes. The current API still has the behavior captured by the characterization tests. Keep changes to the legacy routes and their regression tests together in the relevant implementation PR.

## Beach List

**New requests** · [#28](https://github.com/akm0012/BeachBuddy_API/issues/28#issuecomment-7684311848). Trim leading and trailing whitespace from the name before saving it. Preserve interior spacing. Missing, null, empty and whitespace-only names return HTTP 400. A padded name such as `"  Beach mat  "` becomes `"Beach mat"`. This rule covers Beach List creation. The inventory API and legacy SMS parser are separate. [Implementation and HTTP tests #46](https://github.com/akm0012/BeachBuddy_API/issues/46).

**Updates** · [#24](https://github.com/akm0012/BeachBuddy_API/issues/24#issuecomment-7684339147). Compare the effective item with the saved row. On the legacy route, a null name and a zero count retain their previous values. An unchanged request should return the current item without a write or notification.

| Effective change | Legacy refresh behavior to implement |
|---|---|
| Identical edit or repeat completion with no other change | No refresh. Preserve the completion time. |
| Name or quantity changed, including on a completed row | One silent refresh after saving. |
| Open to completed | One silent refresh after saving. |
| Completed to open on the existing route | One silent refresh after saving. Reopening policy is still under review. |

For compatibility, retain the data-only `RequestedItemCompleted` signal for actual changes. Both Android handlers recognize it as a request to fetch the list. This avoids a new event that older clients would ignore. It does not establish delivery or a permanent event name for the future API. Test event counts and the resulting list after a second client reads it in [#45](https://github.com/akm0012/BeachBuddy_API/issues/45).

**Reopening remains open** · [#23](https://github.com/akm0012/BeachBuddy_API/issues/23). The API initializes the completion time to null and currently retains it on reopening. In both Android versions, `UserDao.kt` filters open rows by the flag alone. “Completed Today” requires both a completed flag and a time in the day window. The timestamp also controls ordering and cleanup. Both `RequestedItemDto.kt` models accept a null timestamp. No migration or new reopen action is approved here.

## Legacy SMS

- [Blank commands #28](https://github.com/akm0012/BeachBuddy_API/issues/28#issuecomment-7684311848) are deferred to SMS retirement. Leave the parser alone. The observed exception is a legacy limitation, with no new reply or error behavior requested.
- [Score decrements #29](https://github.com/akm0012/BeachBuddy_API/issues/29#issuecomment-7684252463) stop at zero. Subtracting two from one win succeeds with zero wins and no error reply. Keep the normal success path and silent score refresh for a changed total. The HTTP endpoint still rejects a negative absolute total. [Fix and regression cases #47](https://github.com/akm0012/BeachBuddy_API/issues/47).

## Identifier handling

Andrew [delegated the GUID decision in #21](https://github.com/akm0012/BeachBuddy_API/issues/21#issuecomment-7684430263). Remove the impossible null comparisons from the four non-nullable repository existence checks and preserve their database queries. An all-zero GUID is a value. Throwing on it would turn an ordinary lookup into a new exception. [Cleanup and regression tests #43](https://github.com/akm0012/BeachBuddy_API/issues/43).

Only `UserExists` currently has application callers. Reminders check the ID directly. Request creation bypasses that check for an empty ID. In the isolated SQLite host, omitted and all-zero requester IDs produced HTTP 500 on creation, while an unknown nonempty ID produced 404. [#44](https://github.com/akm0012/BeachBuddy_API/issues/44) tracks validating the requester at the HTTP boundary. The recommendation is 400 for missing or empty IDs and 404 for unknown nonempty IDs, subject to a compatibility check.

## Coordinates and UV

[Andrew’s input rule in #32](https://github.com/akm0012/BeachBuddy_API/issues/32#issuecomment-7684234418) requires valid Earth coordinates. Accept finite latitude from −90 through 90 and longitude from −180 through 180, including zero and the boundaries. Reject missing, malformed, nonfinite or out-of-range coordinates with HTTP 400 before provider access. An invalid request differs from an unavailable provider reading on a valid request. [Validation and HTTP coverage #48](https://github.com/akm0012/BeachBuddy_API/issues/48).

Andrew wants zero and negative UV readings represented as zero. The separate exposure action returns a duration and divides by UV. Its response for nonpositive UV and the remaining calculation input rules [await clarification](https://github.com/akm0012/BeachBuddy_API/issues/32#issuecomment-7684461217). Preserve the [Android calculation and fixed profile inputs](0001-v1-scope.md).
