# Phased modernization roadmap

[Handbook](index.md) · [Decisions](decisions.md) · [Risks](risks.md) · [Parity](parity.md)

**Current status** — The [first release scope](decisions/0001-v1-scope.md) and [API V2 direction](decisions/0007-api-v2.md) are confirmed. Personal and shared sessions, the roster, protected photos and all five Beach List operations are available for isolated review. [Decision 0009](decisions/0009-upgrade-and-local-review.md) covers .NET 10 and local Postman review. No active clients were reported. Keep the unversioned API for reference and debugging.

**Next API milestone** — [03 - Dashboard API](https://github.com/akm0012/BeachBuddy_API/milestone/3) is in planning. [Decision 0013](decisions/0013-dashboard.md) confirms Siesta Key Beach only, visible offline forecasts and an unknown icon for missing flags. Once authorized, verify free sources, starting with the existing VisitBeaches GraphQL report, and agree on a single read for both layouts. This prepares the data for phase 5 without bringing forward native screens, notifications or deployment.

**Testing baseline** — All 11 issues in [01 - API Test Coverage](https://github.com/akm0012/BeachBuddy_API/milestone/1) are complete. Keep the [coverage baseline](testing.md#api-coverage-baseline) for comparison and add tests with each V2 feature. Legacy-only bug fixes are outside the critical path. Review the [risk register](risks.md) before starting a host. Live service behavior remains unverified.

**Release focus** — Ship the iPhone Beach List alongside the shared Android tablet. Prove the same request works on both before building additional screens. Android V2 remains a reference. Full mobile parity is a longer-term goal. iPad, Android TV and Apple TV are deferred.

## 0 · Establish the baseline and agree on the first implementation task

- **Completed** — The API owns the handbook. The API, Android V3 and iOS folders have local `AGENTS.md` instructions. Android V2 remains untouched. The original source findings and accepted scope are recorded separately.
- **Open** — Check required operator commands, outside API consumers, tablet hardware and outstanding design details as relevant to the first task.
- **Exit when** each legacy workflow has a disposition or tracked decision and the first implementation scope is agreed.

## 1 · Establish a safe API V2 foundation

**Depends on** authorization for the relevant code or operational work.

- **Completed** — [PR #72 · V2 route boundary](https://github.com/akm0012/BeachBuddy_API/pull/72) reserves `/api/v2` and verifies access on the isolated HTTP host.
- **Build and tests** — The [API, test suites and CI now target .NET 10](dotnet-10-plan.md). [#74 · Fresh database initialization](https://github.com/akm0012/BeachBuddy_API/issues/74) checks the original seed definitions and [rehearses migrations on disposable SQL Server](testing.md#fresh-database-initialization). [Deployment checks](dotnet-10-plan.md#4-separate-verification-before-rollout) remain separate.
- **Local review** — [Run the API and Postman collection](local-api.md) on loopback with disposable data. Keep the collection and contract tests current with each endpoint change.
- **V2 responses** — [JSON and Problem Details](api-v2-foundation.md#v2-response-contract) cover access, validation, routing and application failures. Check them in Postman before merge.
- **V2 documentation** — [Local Scalar and Postman](openapi.md) read the same OpenAPI 3.1 contract that CI validates and publishes.
- **Personal sign-in** — [#59 · personal V2 sessions and revocation](https://github.com/akm0012/BeachBuddy_API/issues/59) binds independent phone sessions to the existing roster. [Review sign-in and recovery](personal-sessions.md).
- **Shared access** — [#60 · shared tablet access](https://github.com/akm0012/BeachBuddy_API/issues/60) reuses member sign-in and independent revocation. Any approved member can set up a tablet. The Android dashboard requests limited shared access automatically and the iPhone requests personal access.
- **Members** — [#61 · current caller and roster](https://github.com/akm0012/BeachBuddy_API/issues/61) provides [first names and protected photos](decisions/0010-v2-roster.md). Keep the dashboard’s [Room startup needs](decisions/0010-v2-roster.md#startup-and-room) in the dashboard design.
- **Beach List design** — [#62 · HTTP contract and examples](https://github.com/akm0012/BeachBuddy_API/issues/62) defines the [board and mobile flows](beach-list-v2.md).
- **Beach List persistence** — [#63 · Storage and refresh events](https://github.com/akm0012/BeachBuddy_API/issues/63) adds the [internal store and rollback plan](decisions/0012-beach-list-storage.md). Each real change saves one pending event. Delivery is deferred.
- **Board read** — [#64 · Read the Beach List board](https://github.com/akm0012/BeachBuddy_API/issues/64) returns open items and today’s completions in one [conditional request](beach-list-v2.md#refresh-and-local-storage).
- **Create requests** — [#65 · Create Beach List requests](https://github.com/akm0012/BeachBuddy_API/issues/65) credits the signed-in member and [replays the original result for 24 hours](beach-list-v2.md#retries-and-conflicts).
- **Completion** — [#66 · Complete a request once across clients](https://github.com/akm0012/BeachBuddy_API/issues/66) preserves the first completion and original requester. [Try both devices in Postman](local-api.md#complete-a-beach-list-request).
- **Corrections** — [#67 · Correct or remove open requests](https://github.com/akm0012/BeachBuddy_API/issues/67) uses item versions to protect open requests from stale writes and keeps completed items locked. [Try a stale removal in Postman](local-api.md#edit-and-remove-a-beach-list-request).
- **Workflow verification** — [#68 · Verify the Beach List across simulated phone and tablet sessions](https://github.com/akm0012/BeachBuddy_API/issues/68) exercises three authenticated HTTP clients with delivery disabled. [Run the tests](testing.md#beach-list-workflows) or [try the Postman walkthrough](local-api.md#beach-list-end-to-end). Real-device checks remain in phase 3.
- **Mobile contract** — [#69 · Android V3 and SwiftUI handoff](https://github.com/akm0012/BeachBuddy_API/issues/69) brings together the [11 verified operations](mobile-api-v2.md), fixtures, recovery rules and [remaining client and rollout work](mobile-api-v2.md#before-release).
- Address R1–R5 before expanding live access. Verify exposure and backups privately. Exclude destructive management paths from production, protect any retained webhook, limit diagnostics and logs, move configuration out of source and coordinate credential rotation. Keep migration and access changes independently reversible.
- In V3, isolate sample UV/sun values to previews, use neutral missing-data states and make lower-SDK geocoding safe.
- **Exit when** a V2 HTTP test verifies success and error responses in CI without live credentials, a release-route test excludes destructive actions, invalid webhook requests cause no mutation or reply, fresh initialization and repeat startup preserve the intended seeds, and missing or changed UV data cannot show the sample value as a live result.

## 2 · Establish identity and delivery foundations

**Depends on** phase 1 and the accepted roster and permissions. [Firebase phone sign-in](decisions/0008-v2-beach-list.md#sign-in-and-recovery) is decided. Push delivery still needs a provider choice.

- Build on the personal session flow for the six existing roster records. Use the same sign-in flow on the shared tablet with limited, separately revocable access. Test silent renewal across launches, explicit sign-out, owner revocation and phone replacement with synthetic identities. Keep live Firebase setup and billing separately authorized.
- Define operator-only capabilities. Add installation revocation, consent, OpenAPI examples and durable delivery records. Test V2 access independently of legacy client credentials.
- Use the [versioned synthetic fixtures](examples/v2/beach-list/) and [OpenAPI export](openapi.md) for Android and iOS scaffolding. Reconcile duplicate legacy game names, device ownership and phone data separately. Never guess an owner for an anonymous legacy token.
- **Exit when** all six synthetic members and a tablet can enroll. Every member can target each of the six for scores and reminder creation. Invalid targets, unpaired devices and cross-member device management fail. Rotation and logout revoke stale delivery addresses. Provider outages do not duplicate a committed write.

## 3 · Make the Beach List writable on both platforms

**Depends on** phase 2. Follow [decision 0008](decisions/0008-v2-beach-list.md) for L1–L5, X1 and single-item removal under X2.

- Use the [verified Beach List routes](mobile-api-v2.md#beach-list) on both devices with push disabled. Verify cross-member edits and deletion of open items, locked completions, unchanged retries and Eastern midnight rollover without purging history. Check the SMS path if it shares a changed rule.
- Prioritize a native SwiftUI iPhone list, add-item form, refresh and check-off. Apply [quantity and offline draft rules](decisions/0011-beach-list-entry.md) on both clients. Build the Android tablet add-item action alongside existing completion. Keep Dashboard first and Beach List second. On both devices, credit the signed-in member without a requester picker.
- **Exit when** an iPhone can request two towels, the tablet can check them off, and a second phone can recover the completed row on refresh. Repeat with tablet creation and iPhone completion. Retried creates produce one row. A failed completion can be retried. Day rollover and offline recovery pass with push disabled.

## 4 · Deliver shared updates and personal notifications

**Depends on** phase 2. Registration can proceed alongside phase 3. End-to-end tests require phase 3.

- Restore Android messaging wiring, channels, startup and rotation sync. Add iPhone push consent, APNs integration and secure tap routing. Implement the open-count badge, new-item notice and dashboard refresh on the tablet. Keep refresh independent of push availability.
- **Exit when** a personal iPhone and the actual Android tablet converge after normal, missed, delayed and duplicate events. Verify foreground and background behavior, notification denial, restart, logout and account changes. Shared requests reach the tablet. A synthetic private alert for a selected person reaches only their enrolled devices. Confirm fallback behavior if the tablet lacks the selected push transport.

## 5 · Complete the tablet dashboard, scores and sunscreen reminders

**Depends on** phases 2–4 and the remaining scoring, timing and delivery decisions. Source characterization can start earlier.

- The [Dashboard API plan](dashboard-api-plan.md) builds on the [Siesta research](dashboard-research.md). One environmental read covers forecasts, tides, sun and beach reports. The same data supports day and sunset planning. Link out to the beach camera. Scores and personal data refresh independently. The API milestone covers only part of this phase.
- Address D1–D13, G1–G6 and remaining tablet navigation and push rows. Restore live UV and sun data, independent fallback, real neighboring sun times, theming, dashboard refresh and consistent ranking. Keep the current cloud adjustment, fixed skin types and personalized calculation. Include new-item and completion feedback.
- Let anyone in the roster set anyone’s reminder and update anyone’s score. Show the selected member before submission. Persist the affected member and the caller separately. Test replacement and cancellation rules. Keep SMS and push mutually exclusive per scheduled stage during transition.
- **Exit when** all 36 initiator/target combinations work for both actions, including self. For A setting B’s reminder, B’s device is the proposed alert destination and A gets confirmation. Verify no alert on the tablet. Worker restart, retry and rescheduling must avoid duplicate logical alerts. Validate concurrent scoring, all six UV profiles, time boundaries and provider outages. Record V1 evidence against the matrix. N3 and the TV portion of N2 are deferred.

## 6 · Retire legacy SMS and Twilio deliberately

**Depends on** phases 3–5, all six people using the replacement workflows, an agreed transition period and explicit operational authorization. TV, iPad and full iPhone dashboard parity are not prerequisites.

- Review [every command and dependency](messaging.md). Move the last users, drain or reconcile outstanding reminders, verify remaining callers, switch off sends and webhook traffic under a reversible rollout, then remove Twilio packages, DI, handlers, health coupling and provider configuration. Close external resources only with separate approval after rollback is no longer required.
- **Exit when** the API builds, starts, passes contract tests and runs every retained workflow with no Twilio package or credential. The webhook is gone. No Twilio callers, pending SMS reminders or Twilio send attempts remain over the agreed window. Firebase verification texts remain available for sign-in. Record data retention and provider billing verification.

## 7 · Evaluate and optionally move production

**Depends on** phase 1 recovery proof, phase 5 scheduler design, phase 6 retirement for cutover and decision 11. Cost modeling can begin earlier.

- Follow the [hosting checks](hosting.md). Test cold starts, quota exhaustion, backups, alert expiry and photo persistence. Plan cutover and rollback independently of client releases.
- **Exit when** either a zero-cost candidate satisfies the agreed operational checks and a separately approved migration has verified data, delivery and restoration, or the Mac remains in service with a documented reason to defer. A free host that cannot reliably run the agreed workflow fails the evaluation.

## Later platform work

Track [#87 · Switch modes in Settings](https://github.com/akm0012/BeachBuddy_API/issues/87) after launch. The first release uses the automatic defaults.

Build the full iPhone dashboard and iPad layout when prioritized. Assess Android TV and Apple TV separately, including viewing distance, remote controls and display-specific permissions. Keep reusable snapshots, actions and event handling independent of these layouts from V1 onward.

Keep [Ray’s greetings and generated artwork](dashboard-research.md#other-ideas-for-later) optional. Loading dashboard data must work without AI.

## Handoff between chats

At each milestone, update the phase summary and link the next milestone here. Keep task status, checks and blockers on the [issues and linked PRs](decisions/0004-github-issues.md). Record revisions and pending migrations in the release plan. For the first .NET review, capture a sanitized topology, route-policy matrix, isolated test plan and credential-remediation sequence. Keep live configuration changes and provider retirement separate from the review.
