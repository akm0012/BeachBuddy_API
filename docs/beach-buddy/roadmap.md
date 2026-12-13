# Phased modernization roadmap

[Handbook](index.md) · [Decisions](decisions.md) · [Risks](risks.md) · [Parity](parity.md)

**Current status · 13 December 2026** — Discovery and [handbook installation](decisions/0002-shared-handbook.md) are complete. The [V1 product scope](decisions/0001-v1-scope.md) is confirmed. The API has [unit and HTTP regression suites](testing.md) with a [coverage baseline](testing.md#api-coverage-baseline). The broader technical design and implementation sequence remain proposals.

**First milestone** — [01 - API Test Coverage](https://github.com/akm0012/BeachBuddy_API/milestone/1) covers characterization before refactoring. PRs run unit tests and [isolated HTTP tests](testing.md#http-integration-suite) with disposable SQL Server. [Open decisions](https://github.com/akm0012/BeachBuddy_API/issues?q=is%3Aissue%20is%3Aopen%20label%3A%22needs%20Andrew%20review%22) stay separate from the observed behavior. Review the [risk register](risks.md) before starting a host. Live service behavior remains unverified.

**Release focus** — Ship the iPhone Beach List alongside the shared Android tablet. Prove the same request works on both before building additional screens. Android V2 remains a reference. Full mobile parity is a longer-term goal. iPad, Android TV and Apple TV are deferred.

## 0 · Establish the baseline and agree on the first implementation task

- **Completed** — The API owns the handbook. The API, Android V3 and iOS folders have local `AGENTS.md` instructions. V2 remains untouched. The original source findings and accepted scope are recorded separately.
- **Open** — Check required operator commands, outside API consumers, tablet hardware and outstanding design details as relevant to the first task.
- **Exit when** each legacy workflow has a disposition or tracked decision and the first implementation scope is agreed.

## 1 · Contain risk and make tests safe

**Depends on** authorization for the relevant code or operational work.

- Address R1–R5. Verify production exposure and backups privately. Disable destructive management paths in production, protect the temporary webhook, limit diagnostics and logs, move configuration out of source and coordinate credential rotation. Do not strand necessary legacy users.
- Extend the disposable SQL test host and legacy contract cases as behavior changes. Align supported runtime, EF and image versions, static files and migration strategy. Keep migration and access changes independently reversible.
- In V3, isolate sample UV/sun values to previews, use neutral missing-data states and make lower-SDK geocoding safe.
- **Exit when** a release-route test excludes destructive actions, invalid webhook requests cause no mutation or reply, sanitized CI builds without live credentials, every retained legacy client call has a success and error fixture, restore on an isolated copy succeeds, and missing or changed UV data cannot show the sample value as a live result.

## 2 · Establish identity, API versioning and delivery foundations

**Depends on** phase 1, the accepted roster and permissions, and a choice of enrollment and push mechanisms.

- Bind verified personal devices to the six existing roster records. Pair the shared tablet separately with access to interactive features. Define operator-only capabilities. Add installation revocation, consent, a versioned HTTP namespace, OpenAPI examples and durable delivery records. Preserve the legacy adapter during migration.
- Use synthetic fixtures for Android and iOS scaffolding once the initial schema is available. Reconcile duplicate legacy game names, device ownership and phone data separately. Never guess an owner for an anonymous legacy token.
- **Exit when** all six synthetic members and a tablet can enroll. Every member can target each of the six for scores and reminder creation. Invalid targets, unpaired devices and cross-member device management fail. Rotation and logout revoke stale delivery addresses. Provider outages do not duplicate a committed write.

## 3 · Make the Beach List writable on both platforms

**Depends on** phase 2 and decision 05 for history and removal. Covers L1–L5, X1 and the agreed subset of X2.

- First support REST creation with requester, quantity, reliable change events and an authoritative board including today’s completions. Use the same business rules for retained SMS requests.
- Prioritize a native SwiftUI iPhone list, add-item form, refresh and check-off. Build the Android tablet add-item action alongside existing completion. Keep Dashboard first and Beach List second. Include attribution for requests entered on a shared device.
- **Exit when** an iPhone can request two towels, the tablet can check them off, and a second phone can recover the completed row on refresh. Repeat with tablet creation and iPhone completion. Retried creates produce one row. A failed completion can be retried. Day rollover and offline recovery pass with push disabled.

## 4 · Deliver shared updates and personal notifications

**Depends on** phase 2. Registration can proceed alongside phase 3. End-to-end tests require phase 3.

- Restore Android messaging wiring, channels, startup and rotation sync. Add iPhone push consent, APNs integration and secure tap routing. Implement the open-count badge, new-item notice and dashboard refresh on the tablet. Keep refresh independent of push availability.
- **Exit when** a personal iPhone and the actual Android tablet converge after normal, missed, delayed and duplicate events. Verify foreground and background behavior, notification denial, restart, logout and account changes. Shared requests reach the tablet. A synthetic private alert for a selected person reaches only their enrolled devices. Confirm fallback behavior if the tablet lacks the selected push transport.

## 5 · Complete the tablet dashboard, scores and sunscreen reminders

**Depends on** phases 2–4 and the remaining scoring, timing and delivery decisions. Source characterization can start earlier.

- Address D1–D13, G1–G6 and remaining tablet navigation and push rows. Restore live UV and sun data, independent fallback, real neighboring sun times, theming, dashboard refresh and consistent ranking. Keep the current cloud adjustment, fixed skin types and personalized calculation. Include new-item and completion feedback.
- Let anyone in the roster set anyone’s reminder and update anyone’s score. Show the selected member before submission. Persist the affected member and the caller separately. Test replacement and cancellation rules. Keep SMS and push mutually exclusive per scheduled stage during transition.
- **Exit when** all 36 initiator/target combinations work for both actions, including self. For A setting B’s reminder, B’s device is the proposed alert destination and A gets confirmation. Verify no alert on the tablet. Worker restart, retry and rescheduling must avoid duplicate logical alerts. Validate concurrent scoring, all six UV profiles, time boundaries and provider outages. Record V1 evidence against the matrix. N3 and the TV portion of N2 are deferred.

## 6 · Retire SMS and Twilio deliberately

**Depends on** phases 3–5, all six people using the replacement workflows, an agreed transition period and explicit operational authorization. TV, iPad and full iPhone dashboard parity are not prerequisites.

- Review [every command and dependency](messaging.md). Move the last users, drain or reconcile outstanding reminders, verify remaining callers, switch off sends and webhook traffic under a reversible rollout, then remove packages, DI, handlers, health coupling, phone dependence and provider configuration. Close external resources only with separate approval after rollback is no longer required.
- **Exit when** the API builds, starts, passes contract tests and runs every retained workflow with no Twilio package or credential. The webhook is gone. No runtime callers, pending SMS timers or outgoing attempts remain over the agreed window. Both clients function on a non-SMS identity. Record data retention and provider billing verification.

## 7 · Evaluate and optionally move production

**Depends on** phase 1 recovery proof, phase 5 scheduler design, phase 6 retirement for cutover and decision 11. Cost modeling can begin earlier.

- Follow the [hosting checks](hosting.md). Test cold starts, quota exhaustion, backups, alert expiry and photo persistence. Plan cutover and rollback independently of client releases.
- **Exit when** either a zero-cost candidate satisfies the agreed operational checks and a separately approved migration has verified data, delivery and restoration, or the Mac remains in service with a documented reason to defer. A free host that cannot reliably run the agreed workflow fails the evaluation.

## Later platform work

Build the full iPhone dashboard and iPad layout when prioritized. Assess Android TV and Apple TV separately, including viewing distance, remote controls and display-specific permissions. Keep reusable snapshots, actions and event handling independent of these layouts from V1 onward.

## Handoff between chats

At each milestone, update the phase summary and link the next milestone here. Keep task status, checks and blockers on the [issues and linked PRs](decisions/0004-github-issues.md). Record revisions and pending migrations in the release plan. For the first .NET review, capture a sanitized topology, route-policy matrix, isolated test plan and credential-remediation sequence. Keep live configuration changes and provider retirement separate from the review.
