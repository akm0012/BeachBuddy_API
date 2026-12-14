# 0009 · Upgrade to .NET 10, then review API changes in Postman

**Direction accepted · 14 December 2026 · Andrew, project owner**

The [upgrade record](../dotnet-10-plan.md) covers the .NET 10 build and tests. The [local API guide](../local-api.md) covers startup, import, example requests and reset.

[Decision register](../decisions.md) · [Roadmap](../roadmap.md) · [Current test commands](../testing.md)

## Order of work

1. Build on [PR #72 · V2 route boundary](https://github.com/akm0012/BeachBuddy_API/pull/72). [Andrew chose the upgrade first](https://github.com/akm0012/BeachBuddy_API/issues/71#issuecomment-7701953237). Move the API, tests and CI together in [#73 · .NET 10 LTS](https://github.com/akm0012/BeachBuddy_API/issues/73). Verify [#74 · fresh database and seed data](https://github.com/akm0012/BeachBuddy_API/issues/74) separately before rollout.
2. Deliver [#75 · isolated local API](https://github.com/akm0012/BeachBuddy_API/issues/75) and [#76 · Postman collection and environment](https://github.com/akm0012/BeachBuddy_API/issues/76) so a reviewer can send a real request and inspect the result on a development machine.
3. Use that workflow for [#57 · JSON and errors](https://github.com/akm0012/BeachBuddy_API/issues/57), then [#58 · offline OpenAPI](https://github.com/akm0012/BeachBuddy_API/issues/58) and subsequent V2 features. Use ASP.NET Core 10’s generator in the [isolated export process](../openapi.md). Keep test-only operations out of the mobile contract.

The existing automated tests give us a before-and-after comparison for the upgrade. Building the local host first would add another project to migrate. Postman provides interactive inspection without maintaining a custom client. Its requests complement the automated regression suites.

## Starting data

Andrew confirmed that this upgrade can start with an empty database. Preserve the six original member IDs and profiles, including their fixed skin types. Recreate the four starter inventory items with their original names, descriptions, counts and image references. **Inventory IDs may differ between fresh databases.** Once an item exists, restarting the app must keep its ID and any edits.

Existing activity does not need to carry over. This is a one-time decision for the upgrade. Normal startup must never reset a database.

The [initialization checks](../dotnet-10-plan.md#4-separate-verification-before-rollout) use synthetic equivalents. Games, scores and Beach List requests in the local review session are examples for testing. Keep them separate from the application seeds.

## Local session

[Run the local API and import the collection](../local-api.md). Kestrel exposes a small set of routes on loopback and shares the [HTTP suite’s](../testing.md#http-integration-suite) isolated services. Restart to reset scores, Beach List items and simulated notifications. The defaults make a full collection run repeatable without account setup or credentials.

Allow only the selected local routes. Reject external targets, redirects and database overrides. Keep synthetic caller selection and the probe confined to the development and test hosts. Use fixed provider responses and in-memory events. Exclude normal startup, timers, migrations, management actions, webhooks, real delivery and outbound requests. Avoid a reset endpoint.

## Reviewing future endpoints

Andrew reviews API changes manually in **Beach Buddy API v2** before merge. Update affected requests there and in the [versioned collection](../../../postman/BeachBuddy.Local.postman_collection.json). Include synthetic success and relevant failure examples, response assertions and matching automated tests in the same PR. Shared response and authentication changes count too. Keep existing personal requests intact. For internal changes that leave the contract unchanged, run the relevant saved requests and explain what they verify.

Give the reviewer the [startup command](../local-api.md), request names, expected status and body, any state change or reset, and Android V3 or SwiftUI impact. Record the manual and automated results separately. Keep [V2 OpenAPI and local Scalar](../openapi.md) current with each contract change. Preserve historical examples for deliberate legacy differences under [decision 0007](0007-api-v2.md).
