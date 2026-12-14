# 0008 · Sign-in and the shared Beach List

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

The separate tablet session is a design choice to make replacement simple. Account-wide revocation affects all devices using that account. Scores and reminders still distinguish the caller from the selected target.

## Sign-in and recovery

[Andrew selected Firebase phone authentication in #52](https://github.com/akm0012/BeachBuddy_API/issues/52#issuecomment-7687510244) and accepted the possibility of occasional verification charges. This replaces the [earlier conditional choice](https://github.com/akm0012/BeachBuddy_API/issues/52#issuecomment-7687301091) between Firebase and owner approval. The same sign-in experience applies to phones and the shared tablet.

| Situation | Expected experience |
|---|---|
| First sign-in | Enter a phone number and the one-time code Firebase sends by SMS. No app password, Twilio verification or routine owner approval. Only a verified identity linked to one of the six existing roster entries can use the API. |
| Return to the app | Stay signed in across app launches, restarts and long gaps. Renew the session silently. No periodic code prompts. |
| Sign out | End access on that device. Signing in again requires verification. |
| Lost or replaced phone | Andrew can revoke one installation with the [owner command](../personal-sessions.md#owner-recovery). On a replacement, verify the same number to return to the same roster entry and history. A new installation never creates a seventh member. |
| Owner revocation | Andrew can disable the account in the Firebase console. Deny access across its devices while disabled. After access is restored, require fresh verification. |

**Session design** — The goal is uninterrupted use while the session is valid. [Firebase renews short-lived ID tokens](https://firebase.google.com/docs/auth/admin/manage-sessions). A device that has lost its credentials must verify again. The API must enforce revocation. Ending only the tablet’s access requires a separate installation check because Firebase account revocation applies to the user. Andrew approved multiple personal devices per member, independent revocation by owner command and manual recovery for a changed number. Keep the existing roster entry and history. An [owner panel to add members after the initial release](https://github.com/akm0012/BeachBuddy_API/issues/82) comes later. See the [session contract](../personal-sessions.md).

**Cost and rollout** — [Firebase requires the pay-as-you-go Blaze plan](https://firebase.google.com/docs/auth/limits) for verification texts. On 13 December 2026, [Google listed ten free texts per day and $0.01 per additional US text](https://cloud.google.com/identity-platform/pricing). Recheck rates before rollout. Billing, provider configuration, [phone-number consent](https://firebase.google.com/docs/auth/ios/phone-auth) and live verification require separate work. This decision covers sign-in only. Push delivery and retirement of legacy Twilio commands and reminders remain separate.
