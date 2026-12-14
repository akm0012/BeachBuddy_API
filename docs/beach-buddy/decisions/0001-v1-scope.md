# 0001 · First release for six friends and family

**Accepted product scope · 13 December 2026 · Project owner**

[Handbook](../index.md) · [Decision register](../decisions.md) · [Roadmap](../roadmap.md)

## Confirmed decisions

- **Roster** — One group of six people for the first release. Keep membership data-driven for the [future owner panel](https://github.com/akm0012/BeachBuddy_API/issues/82). Fixed roster data and hard-coded skin types are acceptable. Defer public enrollment, independent groups and group switching. The server should remain the source of the same six identities across devices.
- **Android V3** — The primary dashboard is a shared Android tablet. Dashboard stays first and Beach List second. Preserve check-off and add native item entry. The existing list already supports completion in both Android versions.
- **iPhone** — All six people will use iPhones for incoming Beach List requests. Prioritize this workflow for the first SwiftUI release. No SMS-only participant was identified.
- **Scores and reminders** — Any of the six can update anyone’s score and set a sunscreen reminder for anyone, including themselves. This supersedes the initial self-only reminder proposal. Setting a reminder does not by itself grant access to another member’s device settings or notification history.
- **Personalized UV** — Preserve the current Android skin-type and cloud-adjusted exposure calculation, including the existing fixed skin-type assignments. Use live inputs. The sample UV value and sample date in V3 are presentation defects. [Calculation reference](../current.md).
- **Future screens** — iPad, Android TV and Apple TV are later opportunities. Preserve reusable data and actions. Dedicated layouts, TV remote interaction and tvOS projects are outside V1.

## Planning interpretation

The owner mentioned an iOS-only list and then explicitly requested adding items on Android too. Plan one shared list with entry on both platforms. iPhone is the main submission device. The tablet remains interactive. A full iPhone dashboard is deferred in the plan. The precise iPhone controls for games and setting reminders remain open.

## Proposed delivery and attribution rules

**Attribution proposal superseded by [decision 0008](0008-v2-beach-list.md#who-acted-and-who-requested-the-item)** — The original proposal included a six-person picker on the tablet. Credit Beach List creation and completion to the signed-in member on both devices. Keep the caller and target distinct for scores and reminders.

When one member sets a reminder for another, show the sender a confirmation and deliver the scheduled alerts only to the selected member’s eligible devices. Do not default to the initiating phone or broadcast to the tablet. Recipient preferences, cancellations and replacement behavior remain design details for review.

## Proposed acceptance examples

| Scenario | Expected result |
|---|---|
| Member A submits two towels from an iPhone. Member B checks them off on the tablet. | The same request and quantity appear on both. Refresh after a missed event shows it completed once. |
| The tablet is signed in as B when someone adds an item. | Every phone sees B as the requester on refresh. No member selection is needed. |
| Member A adds a win for B and sets B’s reminder. | Only B’s score changes. A gets confirmation. Under the proposed delivery rule, only B’s opted-in devices receive scheduled alerts. |
| Exercise every member as initiator and target, including self. | All 36 pairings work for scores and reminder creation. Unknown targets and unauthenticated callers fail. |
| Replay identical UV and cloud inputs across all six profiles. | Results match the existing Android calculation for each configured skin type. Missing observations never show a preview as current data. |
| Build the first release with no TV or iPad target. | V1 acceptance can pass. No shared contract depends on tablet coordinates, tab positions or TV input. |

This decision changes the release plan. It authorizes no implementation, service change or SMS shutdown.
