# Beach Buddy API

Read [the handbook](docs/beach-buddy/index.md) and [roadmap](docs/beach-buddy/roadmap.md) before changing behavior. Check [current endpoints](docs/beach-buddy/api-current.md), [messaging](docs/beach-buddy/messaging.md) and [risks](docs/beach-buddy/risks.md) for affected paths. Proposed designs are pending owner review.

- Read [the accepted V1 scope](docs/beach-buddy/decisions/0001-v1-scope.md). Keep one roster of six. Any member can adjust any score and set reminders for anyone. Keep caller and target distinct. The Android tablet needs scoped writes. Preserve the existing Android UV calculation and fixed profile inputs.
- Build [API V2](docs/beach-buddy/decisions/0007-api-v2.md) under `/api/v2` for Android V3 and SwiftUI. Android V2 is a read-only reference. Use the unversioned API for comparison and debugging. Prioritize V2 over legacy-only fixes.
- Check the working tree first. Keep edits scoped. Never put keys, connection strings, private hosts, device identifiers, personal records or live responses into documentation, tests or logs.
- Starting the current host attempts database migration and starts a timer. Use isolated disposable data and fake integrations for tests. Avoid the live service, SMS, push delivery and destructive routes during development.
- Trace changes through controller, validation, mapping, repository, database and notification side effects. Check both HTTP and legacy SMS paths while they coexist. Preserve compatibility or document an explicit migration.
- Keep the handbook, fixtures and decision register current. Report tests run, limitations, client impact and rollout requirements. Infrastructure changes, external messaging and provider retirement require a separately authorized task.

## Postman review before merge

- Every API change needs a [manual Postman check](docs/beach-buddy/local-api.md) before merge, including shared responses, validation, authentication and errors. Update the [repository collection](postman/BeachBuddy.Local.postman_collection.json), environment as needed, synthetic examples, assertions and matching automated contracts in the same PR. For internal changes with no observable difference, rerun the relevant existing requests and explain why they still cover the change.
- Update Andrew's **Beach Buddy API v2** collection in Postman with the affected ready-to-send requests. Preserve his existing work and avoid duplicate imports. Use the isolated localhost server, synthetic values, disabled redirects and fake providers. Never add live, destructive or management requests. Use a safe local probe when needed.
- Keep the [OpenAPI contract](docs/beach-buddy/openapi.md) current with V2 changes. Validate the export, check local Scalar and keep probes and management operations out of the mobile contract.
- Verify the requests against the branch. In the PR's Review Guide, name the folder and requests, expected status and response, and any setup or reset. In Verification, distinguish desktop checks from collection runner results. If desktop access is blocked, supply the importable files and identify the gap before merge.

## GitHub Issues and pull requests

- Read the latest issue or PR comments and relevant review threads before responding. When authorized to post, start every AI-authored GitHub comment, review or reply, including inline review comments, with exactly `🤖: ` (robot, colon, one space). For example, `🤖: I added a regression test for this case.` Keep the prefix off Andrew’s own comments and off issue and PR titles and descriptions.
- Track actionable work in the owning repository’s GitHub Issues. Check open and closed issues first. Use `$create-issue` for authorized new tasks or bugs. Include observable acceptance criteria, dependencies, labels and the relevant milestone. Keep sensitive findings private. Follow the [tracking decision](docs/beach-buddy/decisions/0004-github-issues.md).
- For tracked work, include the issue number in the topic branch when practical. In `$open-pr`, use `--closes NUMBER` only when merging into the default branch completes the issue. Use `--refs NUMBER` for partial work or a bug a test documents but leaves unresolved. Small changes can go directly to a PR.

- Verify and target the GitHub default branch (currently `master`) unless Andrew names another branch. Start new code on a focused `codex/<topic>` branch from the up-to-date target, or reuse the branch for this task. Keep unrelated edits out of the commit.
- Run the relevant checks and push the topic branch. Use `$open-pr` and its current template to open a GitHub PR ready for review, or update the existing PR. Share its link, changes, test results and any gaps. Leave review, approval and merge to Andrew. Do not push directly to the target or enable auto-merge by default.
- If Andrew explicitly asks you to merge, merge into the requested branch for that task without asking again or requiring a new PR. Respect branch rules, verify the remote result and report it. A request to push alone does not authorize a merge. See the [shared workflow](docs/beach-buddy/decisions/0003-pull-request-workflow.md).
