# 0009 · Upgrade to .NET 10, then review API changes in Postman

**Direction accepted · 14 December 2026 · Andrew, project owner**

The [upgrade plan](../dotnet-10-plan.md) and local setup below are proposals for review. The repository still targets .NET 8.

[Decision register](../decisions.md) · [Roadmap](../roadmap.md) · [Current test commands](../testing.md)

## Order of work

1. Build on [PR #72 · V2 route boundary](https://github.com/akm0012/BeachBuddy_API/pull/72). [Andrew chose the upgrade first](https://github.com/akm0012/BeachBuddy_API/issues/71#issuecomment-7701953237). Move the API, tests and CI together in [#73 · .NET 10 LTS](https://github.com/akm0012/BeachBuddy_API/issues/73). Verify [#74 · fresh database and seed data](https://github.com/akm0012/BeachBuddy_API/issues/74) separately before rollout.
2. Deliver [#75 · isolated local API](https://github.com/akm0012/BeachBuddy_API/issues/75) and [#76 · Postman collection and environment](https://github.com/akm0012/BeachBuddy_API/issues/76) so a reviewer can send a real request and inspect the result on a development machine.
3. Use that workflow for [#57 · JSON and errors](https://github.com/akm0012/BeachBuddy_API/issues/57), then [#58 · offline OpenAPI](https://github.com/akm0012/BeachBuddy_API/issues/58) and subsequent V2 features. Evaluate ASP.NET Core 10’s generator in the [isolated export process](../api-v2-foundation.md#recommendations-for-later-issues). Keep test-only operations out of the mobile contract.

The existing automated tests give us a before-and-after comparison for the upgrade. Building the local host first would add another project to migrate. Postman provides interactive inspection without maintaining a custom client. Its requests complement the automated regression suites.

## Starting data

Andrew confirmed that this upgrade can start with an empty database. Preserve the six original member IDs and profiles, including their fixed skin types. Recreate the four starter inventory items with their original names, descriptions, counts and image references. **Inventory IDs may differ between fresh databases.** Once an item exists, restarting the app must keep its ID and any edits.

Existing activity does not need to carry over. This is a one-time decision for the upgrade. Normal startup must never reset a database.

The [initialization checks](../dotnet-10-plan.md#4-separate-verification-before-rollout) use synthetic equivalents. Games, scores and Beach List requests in the local review session are examples for testing. Keep them separate from the application seeds.

## Proposed local session

Today the [HTTP suite](../testing.md#http-integration-suite) sends requests inside the test process. Postman cannot connect to it. **Do not start the normal application for this workflow.** It attempts migrations and starts background work.

1. **Start** a separate, non-publishable development host with one documented command. Use Kestrel on loopback only and share the test setup for routing, mapping, repositories and fakes. Start with an empty in-memory SQLite database and seed the same six synthetic members, a game, scores and Beach List items. Keep changes for the session.
2. **Import** the repository collection and local environment template. Set `{{baseUrl}}` to the loopback URL and choose a synthetic caller. Keep separate variables for the caller, target member and score. Supply any temporary authentication values [locally in Postman](https://learning.postman.com/docs/use/send-requests/variables/share-variables/). Exports contain only placeholders and synthetic examples.
3. **Send** a saved request from the Legacy or V2 folder. Compare the actual status, headers and body with the saved example and assertions. Inspect simulated events in the local host output.
4. **Reset** by restarting the host. Verify that data and event history return to their starting state and the collection passes twice from a clean start.

| First review | What to check |
|---|---|
| Legacy scores | Use `GET /api/scores` to pick a nonzero score. Send `POST /api/updateScore/{{scoreId}}` with `{"winCount":0}`. Check 204 with an empty body, read back zero and expect one simulated update. A negative count returns 400 and an unknown score returns 404. Neither changes the stored score or adds an event. |
| Legacy Beach List | Send `GET /api/requestedItems/notCompleted` and verify that only open requests appear, oldest first. |
| V2 probe | Send `GET /api/v2/smoke`. An allowed synthetic caller gets 200 and `{"version":2}`. Missing identity or the legacy header alone gets 401, a Bearer challenge and `no seagulls allowed in v2`. An authenticated caller without access gets 403. |

Allow only the selected local routes. Reject external targets, redirects and database overrides. Keep synthetic caller selection and the probe confined to the development and test hosts. Use fixed provider responses and in-memory events. Exclude normal startup, timers, migrations, management actions, webhooks, real delivery and outbound requests. Avoid a reset endpoint.

## Reviewing future endpoints

Include a runnable request, synthetic success and relevant failure examples, response assertions and matching automated tests in the same PR as each new or changed endpoint. Describe the expected state change, how to reset it and any Android V3 or SwiftUI impact. Update the OpenAPI contract once available. Preserve historical examples for deliberate legacy differences under [decision 0007](0007-api-v2.md).
