# 0012 · Store Beach List changes and refresh events together

**API implementation for review · 18 December 2026 · [#63 · Beach List persistence](https://github.com/akm0012/BeachBuddy_API/issues/63)**

[Handbook](../index.md) · [Shared list rules](0008-v2-beach-list.md) · [Mobile contract](../beach-list-v2.md) · [Verification](../testing.md#beach-list-persistence)

## What commits together

A phone asks for two towels. The database saves the request, the original response for retries and one pending creation event at revision 1. If the connection drops after commit, the same submission returns the original item. A tablet checking it off advances the board to revision 2. A second check-off returns the first completion. Refreshing the board will work even if nobody ever delivers either event.

The [store](../../../BeachBuddy/V2/BeachList/BeachListStore.cs) is internal. Each command runs in a fresh request scope with the authenticated session and a server clock. The [create handler](../../../BeachBuddy/V2/BeachList/BeachListController.cs) checks the session and capability, validates the key and body and translates the result into the [documented responses](../beach-list-v2.md#http-operations). The store returns a display projection, never an EF entity. The [board read](../beach-list-v2.md#refresh-and-local-storage) takes a consistent snapshot without appending events or claiming legacy rows. No worker, SMS action or push send runs on refresh.

| Storage | How it works |
|---|---|
| Existing `Users` | Keep the same roster IDs. Resolve only first names and protected photo links. On creation the session member is the requester. The event separately records the actor and shared mode for each change. |
| Existing `RequestedItems` | Keep the ID, name, count, requester, completion flag and timestamps. Add nullable `BeachListVersion`, `CompletedByMemberId` and `RemovedAt`. Version starts at 1. A real edit, completion or removal increments it. Removal hides the row and retains its history. |
| `BeachListReceipts` | One key per member and create submission, shared across that member's sessions. Keep the original display response and UTC creation time. Compare trimmed name and effective quantity. A mismatch conflicts. After 24 hours the next use replaces that receipt. Expiry does not trigger a scheduled purge. |
| `BeachListEvents` | Each event has a unique ID, request ID, item version, type, caller, mode, UTC time and nullable dispatch time. Types are `request.created`, `request.edited`, `request.completed` and `request.removed`. Null dispatch time means pending. Keep the rows after delivery. The greatest committed revision is the board revision, starting at zero for an empty event table. |

A separate revision counter would duplicate the event sequence. For this one small group, SQL Server serializes writers by locking the latest revision and the gap above it before looking up a key or request. SQLite serializes writes at transaction start. The first writer sees revision zero even on a board with imported history. Store the next number explicitly in the same transaction. A failure rolls everything back. Replays, unchanged edits and rejected operations never append an event. A later dispatcher must keep the sequence intact and deduplicate using the event ID. It must never send the entire stored row to a device.

## Coexistence with the old server

Reusing the request table preserves IDs and avoids a second copy of the list. The [migration](../../../BeachBuddy/Migrations/20261219000000_AddBeachListPersistence.cs) leaves every old row untouched. A null version identifies a legacy row. V2 treats it as version 1. Its first real V2 change persists version 2. Reads and unchanged edits leave it alone.

- The stored completion flag wins. Ignore leftover completion times on open rows. A completed row with no trustworthy time stays off the board. Never invent an unknown requester or completer. A missing member projects as null.
- Keep historical names and counts unchanged. The 1–99 limit applies to new quantities. Check out-of-range counts and missing names separately before reusing historical data. [The approved fresh start](0009-upgrade-and-local-review.md#starting-data) requires only the original seeds.
- The [legacy repository](../../../BeachBuddy/Repositories/BeachBuddyRepository.cs) limits HTTP and SMS queries to null-version rows. Once V2 manages a row, old clients cannot list it, reopen it or remove it by ID, name or bulk clear. A stale legacy update or delete fails the EF version check. Existing legacy-only writes keep their original behavior and produce no V2 revision.
- Do not operate both sets of writers on unclaimed rows during rollout. An older binary has no version guard. Disable legacy writers before switching clients. No dual-write or history import is assumed.

## Schema review and rollback

1. Rehearse with the [synthetic prior-schema test](../../../tests/BeachBuddy.IntegrationTests/V2/BeachListSchemaTests.cs). It builds only the preceding shape, adds synthetic members and an older request and exercises the new migration. It skips all historical seeds and the normal application host.
2. Before a separately authorized deployment, review the additive SQL, verify backups and restore capability, drain old writers and check the pending migration list. Normal startup calls `Database.Migrate()` and can continue after a logged error. Verify the applied migration, three columns, two tables, keys and indexes before admitting traffic. The separate [fresh initialization check](https://github.com/akm0012/BeachBuddy_API/issues/74) still applies.
3. Before any V2 changes, SQL Server can run the down migration and restore the previous application. The test exercises down and up and verifies the same legacy row. SQLite is disposable and is recreated.
4. After the first V2 write, SQL Server refuses the down migration. Removing the columns could expose deleted items, lose attribution and permit duplicate retries. Stop writes, retain the schema and use a compatible build or forward fix. A backup restore requires a separate review of any intervening writes. Never start the old unguarded application against V2 history.
