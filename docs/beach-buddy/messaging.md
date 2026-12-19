# SMS dependencies and existing push behavior

[Handbook](index.md) · [Existing API](api-current.md) · [Replacement design](api-next.md) · [Retirement gates](roadmap.md)

**Confirmed** — Twilio is both an input channel and an outbound delivery provider. Firebase is already used for shared updates. Neither is a reliable store of shared state. The table below describes source behavior and proposed dispositions. No command or external service was exercised.

**Beach List boundary** — Legacy commands can list and remove only requests that V2 has never changed. The [V2 store](decisions/0012-beach-list-storage.md) records pending refresh events independently of the delivery provider. It does not invoke Twilio or Firebase.

## Entry points and dependencies

| Surface | Confirmed link |
|---|---|
| Packages and setup | `BeachBuddy.csproj` references Twilio and Twilio.AspNet.Core. `README.md` describes local API key configuration. `Startup.ConfigureServices` registers the webhook repository, Twilio HTTP client and service. `Startup.Configure` exempts the exact SMS path from the legacy header check. |
| Inbound | `Twilio/TwilioHttpController.cs:21–38` binds `SmsRequest`, media count, URLs and content types into `Models/Files/RemoteFile.cs` objects. `ITwilioWebhookRepository` forwards them to `TwilioWebhookRepository.MessageReceived`. The handler does not use attachments. |
| Sender | `TwilioWebhookRepository.cs:47–86` logs number and body, uses `Models/UserResourceParameters.cs` and `BeachBuddyRepository.cs:38–64` substring matching, then takes the first result. Name lookup can also be ambiguous. Unknown senders normally get a reply. Status and error requests bypass this rule. Blank or missing text is fragile. |
| Outbound | `Services/Twilio/ITwilioService.cs` exposes Twilio message and balance types. `TwilioClient.cs` constructs a REST client from local account credentials. `TwilioService.cs` uses the configured sender, sends body and optional media, and fetches balance. It catches exceptions and can return null. |
| Reminders | `SunscreenReminderController` and the text handler both enqueue. `Services/BackgroundTaskQueue.cs` builds two due times. `Objects/SunscreenReminderQueue.cs` holds one pair per user using `Models/SunscreenReminder.cs`. `Services/TimedHostedService.cs:43–91` resolves users and `ITwilioService` and sends both stages by SMS. |
| Diagnostics | `DashboardController.GetSystemStatus` calls `Repositories/StatusRepository.cs`, including a balance request. `Models/SystemStatus.cs` and `Models/Dtos/SystemStatusDto.cs` include Twilio fields. SMS status renders the UV flag in the Twilio position. |
| Phone data | `Entities/User.cs`, `Models/Dtos/User/UserDto.cs`, `DbContexts/BeachBuddyContext.cs`, migrations, designers and snapshot contain phone schema or seed data. `Profiles/UserProfile.cs` maps users. Nested DTOs carry this into dashboards and requests. |
| Android | Both `network/dtos/UserDto.kt` and `database/model/User.kt` retain phone values. V3 has related preview fields. V2 README mentions Twilio. Both `ApiServiceEndpointInterface` → `ApiService` → `DashboardRepository` chains declare reminder support. Only V2 has a reachable UI call. Both understand events produced by SMS. No direct telephony send/receive code or Twilio build dependency found. |
| iOS and external setup | No iOS application code at discovery. Provider console routes, numbers, callbacks, account sharing, retained logs, actual billing and live send volume are unknown. Confirm outside this discovery before retirement. |

## Commands and migration decisions

Line numbers refer to `Twilio/TwilioWebhookRepository.cs`. The shorthand below identifies the old parser’s branches.

| Input | Existing effect | Proposed replacement |
|---|---|---|
| Free text, optional leading integer (153–201) | Default quantity one. Create with sender and UTC time, broadcast a visible addition and text confirmation. Unrecognized commands also fall through here. | Native request form with positive quantity, authenticated member, API confirmation and shared event. |
| `list` (112, 233–245) | Send open names and quantities or empty state. | Native shared list refreshed via REST. |
| `remove` plus name (106, 203–231) | Delete all exact-name matches, potentially including completed duplicates. Reply with count and signal removal. | [Any member can delete one open request by ID](decisions/0008-v2-beach-list.md#communal-edits). Confirm the choice and keep completed rows locked. |
| `NukeFromOrbit` (120, 218–219) | Clear open entries despite help text saying all. Broadcast removal. | Default to no bulk action. If retained require an authorized role, preview, confirmation and audit. |
| `add game` (138, 356–395) | Require 1–15 characters. Create a zero score for each person. Text confirmation. No score event here. | One shared game-creation operation with uniqueness, consistent validation and broadcast. |
| Signed change with optional user and game name (82, 397–475) | Target sender or first matching name. Parse signed number, update and broadcast. Negative branch checks the delta, allowing an underflow of the total. | Authorized integer adjustments by IDs, zero floor and retry protection. Decide if jumps larger than one are useful. |
| `leaderboard` (148, 332–354) | Text each member’s per-game scores in game-name order. | Summary plus per-game breakdown in the game editor or detail screen. |
| `done` (97–100) | Replace reminder pair and acknowledge by SMS. | Any member can set the cycle for a selected member. Propose private delivery to the target, with status and cancellation for the recipient. |
| `refresh` (102–104) | Broadcast dashboard refresh. | Authorized refresh action with rate limit and automatic fallback on resume. |
| `h` (116, 247–263) | Command help. | Brief in-app help and clear button labels. Retire command grammar. |
| `bal` (126, 325–330) | Fetch and text Twilio account balance. | Retire with provider. Keep billing out of the member API. |
| `status` and `errors` (130–136, 268–318) | Run dependency checks and text summary or exception details, even for unknown senders. | Private operational health and sanitized diagnostics. Retire SMS access. |

**Reminder timing** — Both offsets, +20 and +120 minutes, originate at enqueue. A five-second timer drains an unsynchronized list into a process-local dictionary. Due flags change before confirmation, the final entry is removed when due, user reads block on `.Result` and sends are not awaited. Restart loses pending entries. Overlapping ticks and multiple processes can race. The reapply text invites another `done`, with no automatic recurrence. There is no read or cancel route.

## Which changes generate FCM today?

| Mutation | Current HTTP path | SMS path | Firebase event |
|---|---|---|---|
| New request | Saves only | Saves, sends visible push and SMS reply | `RequestedItemAdded` |
| Change or complete request | Saves and broadcasts on every update | No completion branch | `RequestedItemCompleted` |
| Remove request | Deletes without notification | Name removal and clear signal even if no matching change | `RequestedItemRemoved` |
| Create game | Saves and broadcasts | Saves and replies, no broadcast | `ScoreUpdated` |
| Change score | Absolute count and broadcast | Signed delta and broadcast | `ScoreUpdated` |
| Refresh dashboard | Broadcast | Broadcast | `DashboardPulledToRefresh` |
| Start or deliver reminder | Queues an SMS pair | Queues and acknowledges by SMS | None |

**Wire format** — `Services/Notification/NotificationService.cs:24–123` fetches all device tokens and calls Firebase Admin multicast. `notificationType` and `updateOnly` are strings. Data-only refreshes use `"true"`. Visible additions use `"false"` plus `itemId`, `name`, `count`, `sentByUserId`, title and body. The sender also inserts `messageText` for both paths, including null for data-only callers. Test serialization and provider handling. Android configuration requests a 12-hour lifetime and a seagull sound on `RequestedItemsChannel`. The APNs sound setting alone establishes no iOS delivery. Unregistered tokens are deleted. Other errors are logged, including device tokens. There is no audience selection, durable retry, preference or exclusion of the originator.

**Client handling** — Both enums recognize all five values and fall back to Unknown. V2’s manifest declares the custom service, channel creation occurs in the application, and the foreground handler plays audio for visible additions. The service starts unscoped refreshes. The item dialog relies on finding that ID in the next open-list fetch. V3’s repository emits the event without a dialog collector. Custom messaging service registration, launch token sync, channel setup and callback-driven dashboard refresh are incomplete. SDK notification behavior in background, Android TV registration and release permissions remain unverified.

## Retirement checklist for a later authorized phase

Retirement covers legacy Twilio commands and reminders. [Firebase verification texts](decisions/0008-v2-beach-list.md#sign-in-and-recovery) serve sign-in only and remain separate from Twilio and the choice of push provider.

1. Validate every retained outcome on its intended V1 surface. All six plan to use iPhones for submissions. Prove native creation and completion on iPhone and the shared Android tablet, including recipient-specific reminders. Record explicit decisions for the rest. Confirm all six have enrolled and can use the replacement before retirement. Do not infer ownership from a display name or phone substring.
2. Route HTTP and temporarily retained commands through the same business operations. Roll out per-user delivery selection and ensure each reminder stage uses a single channel. Reconcile pending in-memory timers before any process restart or cutover.
3. Observe an agreed period with no required Twilio usage and test recovery with Twilio entirely unavailable. Confirm that status checks, startup and reminder processing no longer need it. Keep a time-limited rollback path until sign-off.
4. Only after separate approval, disable the webhook and outbound jobs, remove the exception, Twilio adapters, package references, configuration, provider-specific health fields, help text and obsolete handler tests. Verify no direct or indirect runtime references remain.
5. Remove phone fields from new responses, caches and sample data. Migrate current storage after compatibility and retention checks. Review existing migrations, Git history and backups separately. Do not rewrite applied migrations or repository history as incidental cleanup.
6. Review dedicated vs shared provider assets before revoking credentials, releasing a number or closing billing. Confirm zero outbound attempts and expected charges afterward. None of these changes have been performed.
