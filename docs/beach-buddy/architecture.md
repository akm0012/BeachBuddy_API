# Proposed architecture for Android, iOS and .NET

[Handbook](index.md) · [Candidate contract](api-next.md) · [Decisions](decisions.md) · [Hosting](hosting.md)

**Recommendation, pending review** — Keep one deployable .NET application with clearly separated features and a persistent database. Maintain native UI and caches in each app. Share rules through server behavior, contract fixtures and cross-platform acceptance tests. A separate microservice, shared mobile runtime and permanent socket connection add little to the current scope.

~~~text
Kotlin / Compose / Room          SwiftUI / Swift concurrency / local store
             ↕                                ↕
                 HTTPS REST + user session
                            ↕
             .NET API and authorization policies
         ↙                ↓                    ↘
 Beach providers     SQL and outbox       Protected photos
                          ↓
             Due jobs and event dispatcher
                   ↙                 ↘
            FCM → Android       FCM → APNs → iOS
~~~

## First-release surfaces

[Decision 0001](decisions/0001-v1-scope.md) fixes a single six-member roster. The Android tablet is the interactive dashboard. The iPhone is the primary route for adding requests. The design below keeps TV and iPad possible without adding either target to V1.

Keep dashboard data, actions and timing separate from layout and input. Compose and SwiftUI can each present the same snapshot with different layouts. Keep controls optional by capability so a future living-room display can consume the dashboard read-only. Avoid hard-coding tab indexes, touch gestures or screen dimensions into the API.

## Backend responsibilities

- Build [API V2](decisions/0007-api-v2.md) around membership, dashboard, requests, games, installations and reminders. Controllers bind and authorize, services enforce rules, EF persists and adapters isolate providers. Reuse existing operations where the rules agree. Keep V2 independent of legacy controllers, SMS and Twilio types.
- Prefer a supported .NET LTS and a compatible EF provider. Keep SQL Server initially. Use the existing roster. Add installation bindings, game constraints, versions, reminder cycles and delivery records in small backward-compatible steps as needed. Defer multi-group schema work. Preserve stable user IDs and reconcile same-name games and duplicates before adding constraints. Retain a reversible mapping. Keep private fields out of public DTOs.
- Map each iPhone to a known roster record through verified enrollment. [Sign-in and recovery](decisions/0008-v2-beach-list.md#personal-sign-in-remains-open) are under discussion. Avoid a public sign-up flow. If using OpenID Connect, use authorization code, PKCE and the system browser following [RFC 8252](https://www.rfc-editor.org/rfc/rfc8252). Keep a short-lived access token in memory and protect renewal credentials using native secure storage. No embedded shared secret in new clients. Revoke sessions and device bindings on member removal or sign-out.
- Use the [same sign-in experience on the tablet](decisions/0008-v2-beach-list.md#who-acted-and-who-requested-the-item) with a separately revocable session. Credit the signed-in member for creation and completion. Permit shared list actions on open requests, score updates and reminder setting for the six. Keep personal delivery, device management and operator privileges separate.
- Move weather, UV and beach reports behind typed adapters. Use cancellation, bounded timeouts, quota-aware caching, stale timestamps and last-known-good results. Validate named report categories and API shape against fixtures. Serve independent dashboard sections even when one source is unavailable. Keep the [Android UV calculation](current.md) with fixed profile skin types. Compare against identical UV and cloud inputs across all profiles. Do not substitute the separate SPF endpoint or raw upstream exposure durations.
- Write each change and an outbox entry atomically. A worker claims pending deliveries using a lease, checks current permissions, retries transient errors, expires stale events and records the outcome. Run in-process while always on. If the web host sleeps, use an independently scheduled worker against the same durable store or keep that workload on the Mac.

### Shared reminder controls and private delivery

1. Any member may select any roster member, including themselves. An enrolled tablet may initiate the same action. Confirm the recipient before sending. Keep the authenticated caller separate from the target. Start a cycle with two deadlines for the target. Repeating the same application ID is a no-op. A new application invalidates unsent stages of the prior cycle for that member.
2. Store due instants, stage, cycle version, attempts and status. A transaction claims due work and creates deduplicated delivery records. Immediately before dispatch check that the cycle is active, the stage has not expired and the installation still belongs to the selected recipient. Exclude shared devices and unrelated initiators.
3. Use a visible alert where allowed and show schedule state in-app. Define a lateness cutoff. Skip obsolete stages after downtime. Device delivery is best effort. Distinguish scheduled, sent to provider and actual user interaction.
4. Start with one authoritative scheduler. If a device-local notification fallback is later approved, define per-installation ownership, cancellation on updates and duplicate suppression before enabling it. Do not run local and remote alarms independently.

## Android V3

Keep a single app module initially. Preserve Compose screen boundaries, Hilt, Room, Flow and Retrofit. Move time, network and messaging behind injectable interfaces. Keep screen-scoped work in structured coroutines, longer synchronization in unique WorkManager work and observation in lifecycle-aware state. Replace coupled `zip` chains with independent latest-value state where partial data is valid. Use transactional snapshots, explicit pending actions and error recovery. Export versioned Room schemas and test upgrades.

1. Keep Dashboard first and Beach List second. Add a native composer alongside the existing completion action. Restore live UV and sun inputs, neutral unavailable states, pre-dawn logic, responsive layouts and total-based ranking. Provide an intentional display mode and theme controls.
2. Use route state for tab selection. Lift the open-count badge and new-item events to the shell, with accessible dialog dismissal, optional sound and deduplication. Make failures retryable and restore the checkbox when a completion fails.
3. Declare the custom Firebase service, create channels before use, request permission contextually on Android 13+, handle token or registration changes, and resync on startup and sign-in. The SDK may add a permission declaration during manifest merging. Inspect the merged release manifest separately. Follow [FCM Android setup](https://firebase.google.com/docs/cloud-messaging/android/get-started) and [message handling](https://firebase.google.com/docs/cloud-messaging/android/receive-messages).
4. On the tablet, receive shared updates and show confirmations for requested actions. Route scheduled reminders only to the selected person’s opted-in personal installations. Confirm the tablet’s OS and push support during hardware planning. Reconcile through REST on startup, resume, manual refresh and while the dashboard is active.

## Native iOS proposal

No iOS project exists yet. Prioritize iPhone list entry and personal notifications. Choose a deployment target from the actual device list. For iOS 17+ a practical starting point is SwiftUI Observation and SwiftData. For older targets retain the same boundaries with ObservableObject and Core Data. Start with one app target and test targets, splitting packages only as reuse or build times warrant.

| Boundary | Proposed ownership |
|---|---|
| `App` | SwiftUI app, dependency assembly, sign-in gate, scene lifecycle, session isolation, notification delegate bridge and typed deep links. |
| `Features` | Open directly into Beach List with request entry, quantity, completion and refresh. Include permission and reminder status flows. Keep score editing and reminder-setting actions reusable if included on iPhone. Add a full phone dashboard and iPad layout later. |
| `Domain` | Immutable Sendable models, capabilities, use cases, injectable clock and calendar, repository protocols. Keep transport casing and storage objects out of view code. |
| `Data` | URLSession with async/await, Codable DTOs, HTTP status and Problem Details mapping, bounded retries for safe operations, actor-isolated refresh, conditional reads and Keychain-backed credentials. Authenticated image loading limited to trusted origins. |
| `Persistence` | Per-account store for roster summaries, board, scores, timestamped weather and reminder status. Versioned migrations and transactional refresh. Clear personal data on logout. Keep a narrow store protocol for tests. |
| `Notifications` | UserNotifications authorization, foreground handling, tap routing and APNs registration. Send current FCM registration through the authenticated installation resource. Reconcile on foreground entry even after silent push. |
| `Tests` | Synthetic fixtures and URLProtocol stubs, in-memory cache, fixed clocks, decoding and migration tests, XCUITest for essential journeys, accessibility, dynamic text, locale and compact iPhone widths. Add iPad coverage when that surface is scheduled. |

Use a `@MainActor` observable model per feature to map repository state into loading, content, stale, empty and failure states. SwiftUI tasks start and cancel observation with the screen. On an action, render a pending state, persist the server response and recover from conflicts by reloading. Example flow for a list tap runs from `BeachListView` to its model, through a request repository and HTTP client, then through the updated local snapshot back to SwiftUI.

**Push choice** — Reuse Firebase Admin and FCM for both platforms, with APNs delivering to Apple devices. Configure the iOS bundle, signing, capabilities, provider credentials and development/production separation during a later authorized phase. Bridge the SwiftUI app delegate, map the APNs token and handle registration refresh explicitly as described in [Firebase’s Apple setup](https://firebase.google.com/docs/cloud-messaging/ios/get-started). Direct APNs is a reasonable alternative if avoiding a Firebase dependency on iOS outweighs operating two server senders.

The baseline uses registration tokens. Check the chosen SDKs and server target support when adopting newer Firebase installation-based registration. Store a typed address and last-seen timestamp, independently of the application’s own installation ID. See [FCM registration management](https://firebase.google.com/docs/cloud-messaging/manage-tokens). Background notification delivery on Apple devices is [not guaranteed](https://firebase.google.com/docs/cloud-messaging/ios/receive-messages). No workflow should depend on it.

## First proof across platforms

Use a synthetic six-person roster, two iPhones and a shared tablet. Create a request on iPhone and complete it on the tablet. Resume the other phone after intentionally missing both events. Confirm the same board and completion time. Repeat in reverse with notifications denied. Verify A can set B’s reminder, B receives the alert and A’s phone and the tablet receive no private alert. Check logout and account changes.
