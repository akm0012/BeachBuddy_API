# Beach Buddy V1 overview

**13 December 2026 · Owner decisions added to the 12 December source review**

Beach Buddy serves one permanent group of six friends and family. All six will use iPhones to request supplies. A shared Android tablet is the primary dashboard. [V1 scope and acceptance examples](decisions/0001-v1-scope.md) record what the owner confirmed and which details are still proposals.

| Surface | First release | Later |
|---|---|---|
| Android V3 tablet | Dashboard first, Beach List second. Keep check-off and add item entry. Retain scores, reminders and personalized UV estimates. | Further layout and device adaptations. |
| iPhone | Make the Beach List the primary workflow. Enable direct item submission without SMS. Plan for recipient-specific push reminders. | Full dashboard parity remains a longer-term goal. |
| iPad, Android TV, Apple TV | Keep data and actions independent of the screen layout. | Design dedicated experiences separately. |

**Shared controls** — Any member can update any member’s score or set a sunscreen reminder for any member, including themselves. The proposed delivery rule routes alerts to the selected person’s opted-in devices. The initiator gets confirmation.

**Source check** — Both Android versions already load and complete requests. Both lack an add-item screen. The existing API accepts new requests, but creation through REST still lacks the notification sent by the SMS path. See [the messaging map](messaging.md).

**First proposed test** — One member requests two towels on an iPhone. Another checks them off on the Android tablet. The iPhone sees the completion even after missing a notification. Reverse the direction to verify tablet entry. No TV or iPad build is needed for this test.

## What changes the plan

1. **The first risk is control of the running service.** Resetting the database and stopping the process share the mobile token check. The SMS webhook bypasses it and no signature validation was found in application code. Tracked settings contain password-like values. Their validity, external protections and public reachability are unknown. Prioritize containment and credential review before expanding access.
2. **The apps already speak HTTP.** Both Android interfaces declare the same eight calls. Neither has a native add or remove flow for the Beach List. The API can do both, but only the SMS implementations currently send the corresponding added and removed events. Both clients fetch open requests only, so a second device cannot reconstruct today’s completions.
3. **Push exists but has no concept of a personal recipient.** Firebase Admin broadcasts to a flat table of device tokens. V2 registers and handles messages. V3 has code but lacks the custom service declaration, startup registration and a working dashboard push callback. The REST reminder still ends in SMS. A user-to-installation relationship is needed before private reminders can move to push.
4. **A screen can look complete while showing the wrong information.** V3’s headline UV and sun graphic use fixed samples, although its personal tiles use live inputs. Its leaderboard sorts by best single game but shows total wins. A missing report can look green. Treat these as early correctness work.
5. **Hosting is a separate decision.** The present five-second, in-memory reminder loop loses its state on restart. A sleeping web host cannot sustain it. Keep the Mac mini as the baseline until a complete, recoverable zero-cost setup passes the [hosting checks](hosting.md).

## Review guide

| To review | Start here |
|---|---|
| Workflows, original behavior and proposed requirements | [Product](product.md) · [V2 to V3 parity](parity.md) |
| Code ownership, versions, baseline commits and source paths | [Project index](index.md) · [Current architecture](current.md) |
| All 29 HTTP actions, payloads and client usage | [Current contract](api-current.md) |
| Every SMS command, call path, delivery gap and retirement check | [Messaging dependency map](messaging.md) |
| New endpoints, authentication, events, native Android and SwiftUI | [Proposed contract](api-next.md) · [Target architecture](architecture.md) |
| Security concerns and notes for the deeper .NET review | [Risks and verification](risks.md) |
| Decisions to make and what must pass at each step | [Decision register](decisions.md) · [Roadmap](roadmap.md) |

## Working across repositories

Start with the [API instructions](../../AGENTS.md) or the `AGENTS.md` in `BeachBuddy_v3` or `BeachBuddy_iOS`. All three point to the same [handbook index](index.md). Keep shared decisions here and Android V2 read-only. See [decision 0002](decisions/0002-shared-handbook.md) for how to use the handbook from another checkout.

[Beach List decisions](decisions/0008-v2-beach-list.md) cover signed-in attribution, edits and deletion of open items, locked completions and the Eastern midnight rollover. Both clients will use [Firebase phone verification](decisions/0008-v2-beach-list.md#sign-in-and-recovery) and stay signed in across visits. The [roadmap](roadmap.md) prioritizes the iPhone and Android tablet together.

**Discovery scope** — The 12 December source review covered the working copies, local edits, selected committed files and tracked configuration patterns. It involved no builds, application tests, live calls, database access, deployment, credential validation, provider changes or Twilio removal. Public vendor guidance is linked where it affects recommendations. No private endpoint, personal contact information or credential values are included.
