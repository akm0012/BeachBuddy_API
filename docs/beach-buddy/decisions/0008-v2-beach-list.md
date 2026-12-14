# 0008 · Shared Beach List edits and the beach day

**Owner feedback · 13 December 2026 · Andrew**

[Decision register](../decisions.md) · [API V2](0007-api-v2.md) · [First release](0001-v1-scope.md)

## Completed Today and retention

[Andrew’s answer on #54](https://github.com/akm0012/BeachBuddy_API/issues/54#issuecomment-7686776275) sets the daily cutoff at Eastern midnight. Keep the list records for now, including older completions that might be useful for analysis later. There is no automatic purge. A history screen, history endpoint and analytics work are outside this decision.

Use the beach’s local calendar in `America/New_York`, including daylight saving time. The day starts at local midnight, inclusive, and ends at the next local midnight, exclusive. Compare the original UTC completion instant against those bounds. A day can span 23 or 25 hours.

Following the scope of #54, “clear” applies to **Completed Today**. Unfinished requests carry over. Both clients should update the visible section at the boundary and reconcile with the current board on refresh or resume. The server keeps the underlying rows.

| Example in beach time | Expected board |
|---|---|
| Towels requested yesterday, still open | Towels remain open after midnight. |
| A mat completed at 11:59 p.m. | It appears in that day’s completions and leaves the board at midnight. |
| Ice completed at exactly midnight | It belongs only to the new day. |
| A phone was offline across midnight | On reconnect it replaces the old board, keeps open requests and shows only the new day’s completions, regardless of its own time zone. |

Verify both daylight saving transitions, a refresh across midnight with no intervening writes and a device outside the beach zone. A cached response for yesterday cannot stand in for today’s board.

## Communal edits

[Andrew’s answer on #55](https://github.com/akm0012/BeachBuddy_API/issues/55#issuecomment-7686627375) replaces the proposed requester-only withdrawal and resubmission flow for corrections. Sometimes only one person has a phone. Any member can add items and correct the name or quantity on another member’s request. For example, B can change A’s four towels to two. After refresh everyone sees two towels on the same request.

[Permanent completion](0006-api-review.md#beach-list) still applies. An edit cannot reopen an item or change its original completion time. If someone needs more towels after check-off, create a separate request. A stale edit must never undo a check-off.

**Still open in [#55](https://github.com/akm0012/BeachBuddy_API/issues/55#issuecomment-7686973657)** — Confirm whether completed items remain editable and whether anyone can withdraw a mistaken request. The proposed conflict response is to refresh and review a stale edit before retrying. No removal, bulk clear or data deletion is approved here.

## Who acted and who requested the item

[Andrew’s answer on #53](https://github.com/akm0012/BeachBuddy_API/issues/53#issuecomment-7686858855) asks us to distinguish communal and personal actions where possible. A check-off need not display a person’s name. Preserve the distinction between the authenticated caller and the person requesting the item.

| Example | Attribution to aim for |
|---|---|
| A adds towels on a phone and someone checks them off on the shared tablet | A remains the requester. Attribute completion to the tablet without guessing which person tapped it. |
| The tablet submits ice for B and C checks it off on a phone | B is the requester, the tablet submitted it and C’s personal session completed it. |

These examples illustrate the proposed interaction. [Tablet pairing, write permissions and requester selection](https://github.com/akm0012/BeachBuddy_API/issues/53#issuecomment-7686972727) still need confirmation. Assigning tablet activity to the owner was raised as a fallback only.

## Personal sign-in remains open

[Andrew’s preference in #52](https://github.com/akm0012/BeachBuddy_API/issues/52#issuecomment-7686936491) is a simple phone-number sign-in without a required password or Twilio verification. Keep the six existing roster identities. A phone number can identify a candidate record. How a person proves access to it remains undecided.

[Owner approval and Firebase verification](https://github.com/akm0012/BeachBuddy_API/issues/52#issuecomment-7686972062) are alternatives under discussion. Recovery, revocation, possible verification costs and provider choice remain open. This record authorizes no provider setup, messages, migration or changes to the legacy API.
