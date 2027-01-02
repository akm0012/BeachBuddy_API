# Beach Buddy decision register

[Handbook](index.md) · [Roadmap](roadmap.md)

**Confirmed direction from the owner** — Develop Android V3 and native SwiftUI against [API V2](decisions/0007-api-v2.md). Android V2 stays read-only as a reference for product behavior. Replace legacy Twilio commands and reminders, support push on both platforms and consider cloud hosting if free. Firebase verification texts are a separate sign-in choice.

## Accepted product decisions

[0001 · First release for six friends and family](decisions/0001-v1-scope.md) records the owner’s initial answers. Later decisions link to their own records. Design details remain open where indicated.

| ID | Confirmed scope | Remaining design work |
|---|---|---|
| 01 | One initial roster of six. A [future owner panel](https://github.com/akm0012/BeachBuddy_API/issues/82) can extend it. [Sign-in and recovery](decisions/0008-v2-beach-list.md#sign-in-and-recovery) preserve the same membership across devices. | Verify that replacing a phone retains the existing roster entry. |
| 02 | Any member can update any member’s score or set a reminder for them, including self. [#53](https://github.com/akm0012/BeachBuddy_API/issues/53#issuecomment-7687248455) credits Beach List creation and completion to the signed-in member on either device. No requester picker. | Set reminder cancellation and notification preferences separately. |
| 03 | Android tablet dashboard first, Beach List second. Android TV, Apple TV and iPad are deferred. | Confirm tablet model, OS, push availability and iPhone deployment range. |
| 04 | All six will use iPhones for submissions. Support adding on Android as well. | Verify any external scripts or operator-only SMS commands before retirement. Decide which additional iPhone controls are in V1. |
| 05 | [0008 · Sign-in and the shared Beach List](decisions/0008-v2-beach-list.md) records [shared edits and deletion of open items](https://github.com/akm0012/BeachBuddy_API/issues/55#issuecomment-7687132230). Completed items are locked. [Completed Today](https://github.com/akm0012/BeachBuddy_API/issues/54#issuecomment-7686776275) clears at Eastern midnight. The [board tag](beach-list-v2.md#refresh-and-local-storage) changes even when the revision stays the same. Retain records for now. | Verify confirmation and [conflict recovery](beach-list-v2.md#retries-and-conflicts) on both devices. |
| 05a | [Beach List entry](decisions/0011-beach-list-entry.md) accepts 1–99 units, defaults new requests to one and keeps offline drafts for explicit retry. | Repeat the [simulated recovery cases](testing.md#beach-list-workflows) on the iPhone and tablet with delivery disabled. |
| 07a | Keep personalized estimates with the existing fixed skin types and Android calculation. | Verify compatible UV inputs and handle [offline forecasts](https://github.com/akm0012/BeachBuddy_API/issues/109) separately from current readings. |
| 09a | [Andrew chose Firebase phone sign-in in #52](https://github.com/akm0012/BeachBuddy_API/issues/52#issuecomment-7687510244) and accepts occasional SMS charges. Keep members signed in until sign-out or administrative revocation. | Verify [multiple sessions, owner revocation and manual number changes](personal-sessions.md) on real devices. Schedule billing and provider setup separately. |
| 09c | Any roster member can set up a [shared tablet session](decisions/0008-v2-beach-list.md#shared-tablet-sessions). The Android dashboard automatically requests limited shared access and the iPhone requests personal access. Each session can be revoked independently. | [Switching modes in Settings](https://github.com/akm0012/BeachBuddy_API/issues/87) is deferred until after launch. |
| 09d | [Member names and photos](decisions/0010-v2-roster.md) use first names, protected photos and a first-initial fallback on both clients. | Verify photo availability before rollout. Measure dashboard startup calls when migrating Room. |
| 15 | [0005 · Partial dashboard responses](decisions/0005-partial-dashboard.md) keeps available data and returns HTTP 200 with explicit nulls for missing or timed-out provider values. | Define the compatible schema, rollout and bounded client retry policy. |

## Accepted documentation decision

**12 · Handbook location** — [0002 · Shared handbook](decisions/0002-shared-handbook.md) records the API repository as the home of the shared documentation, with local instructions in all three active project folders.

## Accepted development workflow

**13 · Code review** — [0003 · GitHub pull requests](decisions/0003-pull-request-workflow.md) records Andrew’s preference to review and merge new code himself unless he explicitly delegates the merge for a task.

**14 · Work tracking** — [0004 · GitHub Issues](decisions/0004-github-issues.md) puts tasks, defects, acceptance criteria and progress in the owning repository. The handbook retains shared decisions and release direction.

## API review decisions

[0007 · Build API V2 first](decisions/0007-api-v2.md) sets `/api/v2` as the target for new work. There are no reported active clients to migrate. Use unversioned routes for reference and debugging. Legacy-only repairs can wait.

[0009 · .NET 10 and local API review](decisions/0009-upgrade-and-local-review.md) sets the order after the V2 route boundary. Each API PR includes [ready-to-send Postman checks before merge](decisions/0009-upgrade-and-local-review.md#reviewing-future-endpoints), both in the repository and in Andrew’s collection. This upgrade can use a fresh database with the [original seed data](decisions/0009-upgrade-and-local-review.md#starting-data). [Initialization tests](testing.md#fresh-database-initialization) verify the model and repeat migrations without a live database.

[0006 · API input and update decisions](decisions/0006-api-review.md) confirms that completion is permanent. Create a new Beach List request if the item is needed again. The exposure endpoint must return HTTP 400 for nonpositive UV. The record also covers name validation, refresh rules, legacy SMS handling, GUID lookups and coordinate validation.

[0012 · Beach List storage](decisions/0012-beach-list-storage.md) records the database design, legacy boundaries and rollback safeguards for review.

### Verified mobile contract

The [Android V3 and SwiftUI guide](mobile-api-v2.md) maps the accepted [session rules](decisions/0008-v2-beach-list.md), [member fields](decisions/0010-v2-roster.md) and [entry rules](decisions/0011-beach-list-entry.md) to 11 implemented operations. [Simulated phone and tablet tests](mobile-api-v2.md#schema-and-test-evidence) verify the API with delivery disabled. [Real-device and rollout checks](mobile-api-v2.md#before-release) remain open. [Candidate resources](api-next.md#candidate-resources) are outside this verified contract.

## Remaining decisions and proposed defaults

The [Dashboard API plan](dashboard-api-plan.md) proposes one environmental read for both layouts. It revisits the [Room startup recommendation](decisions/0010-v2-roster.md#startup-and-room) by loading scores separately. The verified roster contract stays unchanged. Items 07b–07d await Andrew’s feedback.

| ID | Decision needed | Proposed starting point and tradeoff | Needed by |
|---|---|---|---|
| 06 | Which ranking, tie-break and name rules should both apps use? | Sum wins, descending, then name and stable ID. Separate best-game subtitle. Start with 15 trimmed characters, unique within group, support ±1. Decide on larger deltas and duplicate historic names. | Phase 5 |
| 07b | [#108 · Which beaches at launch?](https://github.com/akm0012/BeachBuddy_API/issues/108) | Configure Siesta Beach first. Each additional beach needs verified sites and a share of the free quota. | Dashboard sources and contract |
| 07c | [#109 · What stays visible offline?](https://github.com/akm0012/BeachBuddy_API/issues/109) | Label still-valid cached forecasts with their age while disconnected. A successful partial read still clears unavailable fields under decision 0005. | Dashboard contract and client recovery |
| 07d | [#110 · Is a link enough when the posted flag is unavailable?](https://github.com/akm0012/BeachBuddy_API/issues/110) | Offer a local report link if free reuse cannot be verified. Requiring an inline report could delay release. | Local reports and rollout |
| 08 | Are the old 20/120-minute intervals and replacement behavior desired? What lateness and duplication are acceptable? | Preserve offsets as legacy settings pending review. Replace the target’s prior cycle. Deliver to the target’s opted-in devices. Decide who can cancel, how many devices alert and how to indicate denied permission. | Phase 5 |
| 09b | Which push provider should the clients use? | Consider Firebase Admin and FCM via APNs on iOS, or direct APNs. Confirm account ownership and real-device development access. | Phases 2–4 |
| 10 | Are there scripts or operator integrations to account for before removing legacy routes? | Check remaining dependencies before removal. Leave unused inventory outside V2 and separate operator access from mobile access. | Before retirement |
| 11 | Does free mean zero charges under all loads? What outages are acceptable? | Assume a hard zero cloud bill and preserve the Mac option. Agree on delivery delay, uptime, backup loss and recovery targets. Include domain and provider fees explicitly. | Phase 7 |

## Decision record convention

Add future records under `decisions/NNNN-short-name.md`. Record the owner, status, alternatives, affected features, consequences and verification. Link superseded records to their replacements. Keep proposals distinct from confirmed product choices.
