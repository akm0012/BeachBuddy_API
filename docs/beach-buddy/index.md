# Beach Buddy project handbook

**Source baseline 2026-12-12 · V1 scope and handbook adopted 2026-12-13**

Start with the [first release scope](decisions/0001-v1-scope.md), [API V2 direction](decisions/0007-api-v2.md) and [roadmap](roadmap.md). Build `/api/v2` for the Android V3 tablet and SwiftUI iPhone app. Use Android V2 and the unversioned API as references. TV and iPad come later.

The group uses an always-visible beach dashboard, a shared list of requests and a game leaderboard. The intended destination is one .NET REST API with native Android and iOS clients and private push reminders. [Firebase phone sign-in](decisions/0008-v2-beach-list.md#sign-in-and-recovery) uses SMS for verification. Legacy Twilio commands and reminders will retire separately. Free hosting is conditional.

## Read only what the task needs

| Question | Document |
|---|---|
| Where can I get a short overview? | [V1 overview](README.md) |
| What should the product do? | [Product requirements](product.md) and [feature parity](parity.md) |
| What does the dashboard show and which additions are under consideration? | [Siesta Beach dashboard research and free data sources](dashboard-research.md) |
| How do I try Ray’s personality and write dashboard greetings? | [Ray’s prompts and local Ollama guide](ray/README.md) |
| How does the checked-out code work? | [Current architecture](current.md) and [existing HTTP contract](api-current.md) |
| How do I run or extend the unit and HTTP suites and check coverage? | [Testing guide](testing.md) |
| How do I run the API locally and inspect responses? | [Local API and Postman quickstart](local-api.md) |
| What can Android V3 and SwiftUI call today? | [Verified V2 routes, example payloads and recovery](mobile-api-v2.md) |
| Where can I inspect or download the schema? | [OpenAPI, Scalar and CI downloads](openapi.md) |
| What changed in .NET 10 and how do we review endpoints? | [.NET 10 upgrade record](dotnet-10-plan.md) and [Postman review workflow](decisions/0009-upgrade-and-local-review.md) |
| Where should V2 endpoints go and how are they protected? | [API V2 foundation](api-v2-foundation.md) |
| How do I sign in, renew or revoke one phone or tablet? | [Personal and shared V2 sessions](personal-sessions.md) |
| How do both clients load members and photos without extra startup calls? | [V2 roster and Room guidance](decisions/0010-v2-roster.md) |
| How can I test two phones and a shared tablet? | [Postman walkthrough](local-api.md#beach-list-end-to-end) and [automated workflows](testing.md#beach-list-workflows) |
| How should Android and iOS implement the Beach List? | [Beach List operations and mobile examples](beach-list-v2.md) |
| How are list changes saved and rolled back? | [Beach List storage and pending events](decisions/0012-beach-list-storage.md) |
| What would break if SMS were disabled? | [SMS and Firebase map](messaging.md) |
| What design is under review? | [Architecture including iOS](architecture.md) and [candidate API resources](api-next.md#candidate-resources) |
| What needs protection or further investigation? | [Risk register](risks.md) and [hosting](hosting.md) |
| What is decided and what can start? | [Decision register](decisions.md) and [roadmap](roadmap.md) |
| Where do shared updates belong? | [Handbook ownership and handoff](decisions/0002-shared-handbook.md) |
| Which branch should I target and who merges? | [GitHub pull request workflow](decisions/0003-pull-request-workflow.md) |
| Where do I find current tasks and bugs? | [Tracking decision](decisions/0004-github-issues.md) and [API issues](https://github.com/akm0012/BeachBuddy_API/issues) |

## Evidence and boundaries at discovery

| Repository | Baseline | Role and scope |
|---|---|---|
| `BeachBuddy_Android_2` | `FCM_Upgrade` at `09239d7b9741`, eight tracked modifications and two untracked drawables | Read-only product reference. Includes local changes to build files, views, a view model and layouts. HEAD has working bindings for two graphics that are commented out locally. |
| `BeachBuddy_v3` | `main` at `27ea82b2d613`, three tracked modifications | Android development target. Local differences in `CurrentUVUiState.kt`, `TimeToBurnProfileTile.kt` and `SunProgressComposable.kt` included. |
| `BeachBuddy_API` | `master` at `aa0efe26ffb7`, clean | Backend, persistence, integrations and shared handbook owner. |
| `BeachBuddy_iOS` | Empty at discovery, no Git metadata observed | Native SwiftUI target. The handbook installation added `AGENTS.md`. No Xcode project yet. |

**Confirmed** means found in this source snapshot. **Risk** means an inferred consequence that requires verification. **Proposed** means an unapproved change. **Unknown** covers runtime behavior, deployment topology, external settings and actual usage. A route declaration or code branch alone does not prove successful execution.

The owner reports a home Mac mini and “grok.” Android points to ngrok in V2’s string resources and V3’s network module. The deployed tunnel, versions, database, backup regime and account settings were not inspected. No working installation was assumed. Source checks included controller attributes, middleware, DTOs, mappings, persistence, integrations, Android resources, call sites and tests. There was no live traffic, secret validation, Git history audit, build or product test.

## Source key

- **API** paths start at `BeachBuddy_API/BeachBuddy/`. Controllers live in `Controllers/` except `Twilio/TwilioHttpController.cs`. Data, mapping and persistence start at `Entities/`, `Models/Dtos/`, `Profiles/`, `DbContexts/` and `Repositories/`.
- **V2** Kotlin paths start at `app/src/main/java/com/andrewkingmarshall/beachbuddy2/`. **V3** Kotlin paths start at `app/src/main/java/com/andrew/beachbuddy/`. Each app has a manifest and `res/` under `app/src/main/`. Class names in the matrix are searchable filenames or symbols.
- Neither Android client includes an SMS SDK or SMS permission in the inspected app code. A signal from another device can still originate in the webhook. Treat SMS workflows separately from V2 screen parity.

## Keeping the handbook useful

1. Open the owning repository’s `AGENTS.md` and this index. If the API is a sibling, use `../BeachBuddy_API/docs/beach-buddy/` from the client root. For a detached worktree or single checkout, locate the matching API checkout or attach the versioned handbook from that revision. Identify any missing context explicitly. Never treat the absence of a sibling as evidence that a feature does not exist.
2. Compare the relevant baseline and local modifications with current files. Inspect only affected modules and their consumers. Preserve local changes. Maintain a short baseline note after verified releases, including client and API revisions and unresolved failures.
3. Use the stable feature IDs in [parity](parity.md) for work items and tests. Keep original behavior visible. Add a verification date, build and test reference when a row moves from static evidence to verified. Track iPhone coverage separately once started. Deferred TV and iPad work does not block V1.
4. For a contract change update the affected version’s documentation, [V2 OpenAPI](openapi.md) where applicable and synthetic examples. Identify client changes, rollout order and any intentional differences from the legacy API. Record material decisions in `decisions/NNNN-short-name.md`, link from [decisions](decisions.md), and mark replaced decisions as superseded.
5. At handoff keep task status, verification and dependencies on the linked issues and PRs. Update the [roadmap](roadmap.md) when a phase, rollout order or migration decision changes. Link related changes across repositories. Avoid duplicating the shared handbook in each client.

The source baseline had no OpenAPI file or shared fixtures. The [decision register](decisions.md) separates accepted choices from open questions. The proposed API and architecture describe possible future work. Check the current code and contract before relying on any proposed behavior.
