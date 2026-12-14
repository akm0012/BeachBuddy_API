# 0008 · Beach List access, corrections and the beach day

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

[Andrew’s initial answer on #55](https://github.com/akm0012/BeachBuddy_API/issues/55#issuecomment-7686627375) makes the list communal because sometimes only one person has a phone. [His follow-up](https://github.com/akm0012/BeachBuddy_API/issues/55#issuecomment-7687132230) limits corrections to **open** items and allows any member to delete one.

| State | Phone or signed-in shared tablet | What others see after refresh |
|---|---|---|
| Open | Any member can change the name or quantity, delete the item or check it off, regardless of who added it. | An edit updates the same request and preserves its creator. A deletion removes that request alone. |
| Completed | Read only. Nobody can rename, change quantity, delete or reopen it. | The original details, completion time and person credited stay fixed. The row appears under Completed Today until midnight. |
| Removed | No further edits or completion. | The request stays off the board. A different item with the same name is unaffected. |

Andrew suggested a swipe followed by confirmation. Target a single request by ID. In keeping with [retention](#completed-today-and-retention), treat delete as removing it from the shared list while retaining the record. There is no bulk clear or deletion by name.

**Conflict example** — B tries to change A’s four towels to two just as C checks them off. If completion wins, reject the edit and refresh. The same rule protects a completed row from a late delete. If deletion wins, a stale check-off cannot restore the row. If an edit wins, show the revised quantity before retrying a stale change. These are proposed conflict checks for the API contract. [Repeating completion](0006-api-review.md#beach-list) preserves the original result without a second event. Request more towels with a new entry.

## Who acted and who requested the item

[Andrew’s follow-up on #53](https://github.com/akm0012/BeachBuddy_API/issues/53#issuecomment-7687248455) settles attribution. Use the signed-in member on both devices. On creation that member is the requester. On check-off that member gets completion credit and the requester stays the same. Neither action asks for a name. This replaces the [requester picker proposal](0001-v1-scope.md#proposed-delivery-and-attribution-rules). The [earlier preference](https://github.com/akm0012/BeachBuddy_API/issues/53#issuecomment-7686858855) to distinguish tablet and phone can be met by recording the device type separately. No new attribution display is required.

| Example | Expected attribution |
|---|---|
| A adds towels on a phone. Someone checks them off on the tablet signed in as B. | A requested them. B gets completion credit, whoever tapped the screen. |
| Someone adds ice on the tablet signed in as B. C checks it off on a phone. | B requested it. C gets completion credit. |

**Tablet setup** — Andrew will set up the tablet. Use the same phone-number sign-in experience as on a phone. For the simplest setup, treat pairing as signing in on that tablet. To replace it, Andrew ends the old tablet’s access and signs in on the new one. Revoking the tablet leaves the phone signed in. Until signed in, or after revocation, the tablet cannot read or write the list. Keep its permissions limited to shared actions. Signing in as the owner grants no device administration or personal notification access through the shared screen.

The separate session is a design choice to make replacement simple. The verification step follows the [sign-in decision](#personal-sign-in-remains-open). Scores and reminders still distinguish the caller from the selected target.

## Personal sign-in remains open

[Andrew prefers phone-number sign-in](https://github.com/akm0012/BeachBuddy_API/issues/52#issuecomment-7686936491) without a required password or Twilio. [His cost rule](https://github.com/akm0012/BeachBuddy_API/issues/52#issuecomment-7687301091) is to use a Firebase one-time code if free, otherwise owner approval for each new device. Keep the six existing roster identities. Entering a number alone never grants access.

**Pricing checked 13 December 2026** — [Google lists the first ten verification texts each day at no charge](https://cloud.google.com/identity-platform/pricing). Additional texts to US numbers cost $0.01 each. [Firebase requires the pay-as-you-go Blaze plan](https://firebase.google.com/docs/auth/limits) to send them. Six one-code sign-ins fit the allowance, but resends can incur charges.

**Pending [#52](https://github.com/akm0012/BeachBuddy_API/issues/52#issuecomment-7687322003)** — Confirm whether the risk of overage charges is acceptable or billing must be avoided entirely. The proposed recovery flow keeps a member signed in between visits and lets Andrew revoke a lost phone and approve a number change on the same roster entry. Provider setup and billing require separate authorization. This decision changes no service or data.
