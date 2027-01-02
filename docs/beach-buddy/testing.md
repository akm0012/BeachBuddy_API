# Testing the existing API

[Handbook](index.md) · [Current HTTP contract](api-current.md) · [Messaging](messaging.md) · [Testing milestone](https://github.com/akm0012/BeachBuddy_API/milestone/1)

**Local HTTP testing** — To send requests from Postman, follow the [local API quickstart](local-api.md). The automated tests start and stop their own hosts.

## Run the unit suite

Install [SDK 10.0.405](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) with the .NET and ASP.NET Core 10 runtimes. The CLI and GitHub Actions both read [global.json](../../global.json). Run from the repository root and check that `dotnet --version` reports the exact pin. Package restore requires NuGet access. Unit tests need no application configuration, credentials, running host, Docker or database.

```sh
dotnet test tests/BeachBuddy.UnitTests -c Test
```

Run a single case with a name filter.

```sh
dotnet test tests/BeachBuddy.UnitTests -c Test --filter 'FullyQualifiedName~UpdateScore_UnknownScore'
```

If the SDK is missing, use `dotnet --list-sdks` and `dotnet --list-runtimes` to check the active installation. On macOS or Linux, if you installed the SDK separately, select it for the current shell before testing. Adjust the example directory to match your installation. Setting both variables keeps the CLI and xUnit child process on the same runtime.

```sh
export DOTNET_ROOT="$HOME/.dotnet/beachbuddy-10"
export PATH="$DOTNET_ROOT:$PATH"
dotnet --version
```

If you see a missing application configuration class, check that you selected `-c Test`. Debug and Release still use the application setup described in the README. If discovery fails, restore the solution and retry without `--no-build` or a filter. Both test projects use the VSTest adapter and `xunit.v3.mtp-off` to keep the [Coverlet collector](../../tests/coverage.runsettings) and TRX reporting on the same runner.

## HTTP integration suite

The [integration project](../../tests/BeachBuddy.IntegrationTests) requires an explicit database mode. From the repository root, choose one of these commands. No application settings are required.

```sh
# Same engine as the SQL Server check in GitHub Actions
BEACHBUDDY_TEST_DATABASE=sqlserver dotnet test tests/BeachBuddy.IntegrationTests -c Test

# In-memory option for local work without a container engine
BEACHBUDDY_TEST_DATABASE=sqlite dotnet test tests/BeachBuddy.IntegrationTests -c Test
```

To run just the inventory workflow locally, use the same filter syntax as for a unit test.

```sh
BEACHBUDDY_TEST_DATABASE=sqlite dotnet test tests/BeachBuddy.IntegrationTests -c Test \
  --filter 'FullyQualifiedName~Inventory_CreateReadUpdateDelete'
```

SQL Server mode needs a local Linux container engine with a Docker socket and support for the x64 SQL Server 2022 image. The first run pulls the image. Testcontainers starts one temporary instance per test collection. Each host gets a new database on its mapped loopback port. The fixture disposes the container at the end. An unavailable engine or failed startup stops the suite. Check Docker, image access and architecture support. Never point tests at an installed database.

On Apple Silicon, SQLite lets the same HTTP cases run without x64 emulation. It keeps one open in-memory connection per host, closed on disposal, and orders UTC request dates as ticks. SQL Server in CI checks provider-specific behavior. Neither mode accepts an external connection string or falls back to application configuration.

`ApiHost` uses ASP.NET Core TestServer with the real `Startup.Configure` middleware, controllers, mapping profiles and repository. It skips the production entry point and service registration. The test build generates a temporary header value. The host registers no worker, intercepts notifications and rejects unexpected dependencies. `EnsureCreated` uses the entity model with the seed-only model override replaced by synthetic fixtures. This checks relational behavior without applying historical migrations or loading personal seed records.

[LocalApiTests](../../tests/BeachBuddy.IntegrationTests/LocalApiTests.cs) also exercise Kestrel over real loopback HTTP with an automatically assigned port. They verify the local route restrictions, synthetic callers, score and event state, port release and restart. This host always uses in-memory SQLite, even when the TestServer cases run against disposable SQL Server.

## Postman sign-in regression

For [#92 · overlapping synthetic sign-ins](https://github.com/akm0012/BeachBuddy_API/issues/92), run these commands from the repository root. The first uses Node’s built-in test runner with no package installation. GitHub Actions runs it in the unit job and exercises the HTTP checks in the SQL Server job.

```sh
node --test tests/postman-sign-ins.test.cjs
BEACHBUDDY_TEST_DATABASE=sqlite dotnet test tests/BeachBuddy.IntegrationTests -c Test \
  --filter 'FullyQualifiedName~Postman_'
```

- The [script test](../../tests/postman-sign-ins.test.cjs) executes the collection’s sign-in scripts with a fixed clock and repeatable GUIDs. The previous **Members** and **Shared tablet** scripts subtracted 25 and 55 seconds respectively, so starting the second folder 30 seconds later reused a verification. The test covers that timing, **Authentication** and immediate reruns of all 17 sign-ins with independent runner variables.
- [Session tests](../../tests/BeachBuddy.IntegrationTests/V2/SessionTests.cs) verify distinct sign-ins, renewal, revocation and rejected replays against the HTTP pipeline. They also check the first use of Scalar after a delay and how the verifier handles a full window.
- [Run the three folders](local-api.md#repeat-sign-ins-across-folders) twice on one host. Expect 24, 24 and 23 assertions per pass in the order above, including the deliberate 401 responses. The host keeps each verification time in memory until shutdown.

## Fresh database initialization

Run [FreshDatabaseTests](../../tests/BeachBuddy.IntegrationTests/FreshDatabaseTests.cs) with the pinned SDK and Docker. The SQL Server integration job runs them on every PR to `master`.

```sh
BEACHBUDDY_TEST_DATABASE=sqlserver dotnet test tests/BeachBuddy.IntegrationTests -c Test \
  --filter 'FullyQualifiedName~FreshDatabaseTests'
```

Expect three passing tests. In SQLite mode the offline model check runs and the two SQL Server migration tests explicitly skip.

| Check | What a pass establishes |
|---|---|
| Model and snapshot | EF compares the SQL Server model with its migration snapshot without a connection. The model includes six members and four items. The comparison covers the original member IDs, profile fields including skin types, and all inventory fields. Changing a seed on each build would trip `HasPendingModelChanges()`. |
| Empty databases and repeat startup | Run the application migrations through `MigrateAsync` on two new databases in a disposable SQL Server container. Verify migration history, columns, keys, indexes and each synthetic seed field. Compare inventory by name, description, count and image reference across databases. On each database, edit a member and an item, open a new context and migrate again. The same keys and edits must survive without duplicates. Scores and requests start empty. |
| Detectable failure | Create a conflicting table in a third disposable database. Expect SQL Server error 2714, no applied migrations and pending work. A failure reaching the caller is the expected outcome. |

**Data boundary.** The [test SQL generator](../../tests/BeachBuddy.IntegrationTests/SyntheticSeedSqlGenerator.cs) replaces historical seed values in memory before EF generates SQL. It maps repeated IDs consistently across inserts, foreign keys, updates and deletes. The check compares the resulting rows with synthetic equivalents of the model fields. Keep sensitive data logging off. Never print seed dictionaries, generate historical SQL for review or point these tests at an existing database.

**Scope.** These tests bypass the application entry point, timer and providers. The [local Postman host](local-api.md#try-the-roster-and-photos) has separate sample activity and uses `EnsureCreated`. A working HTTP response cannot establish migration success. See the [rollout checks](dotnet-10-plan.md#4-separate-verification-before-rollout) before using another environment.

## V2 route boundary

Use the same isolated host and database selection to run [RouteBoundaryTests](../../tests/BeachBuddy.IntegrationTests/V2/RouteBoundaryTests.cs).

```sh
BEACHBUDDY_TEST_DATABASE=sqlite dotnet test tests/BeachBuddy.IntegrationTests -c Test \
  --filter 'FullyQualifiedName~RouteBoundaryTests'
```

Set the mode to `sqlserver` for the disposable SQL Server run. The existing integration job runs these cases on each PR. MVC discovers controllers from the API assembly by default. The local host and `OpenAsync(withV2Probe: true)` opt into the test controller and authorization handler. The suite checks the default route table separately, verifies local headers grant no access there, tests [V2 success and denial](api-v2-foundation.md) and checks that a V2 caller gets no special access outside the prefix. The webhook check uses GET to exercise routing without invoking the SMS action.

[ResponseTests](../../tests/BeachBuddy.IntegrationTests/V2/ResponseTests.cs) cover [V2 JSON and errors](api-v2-foundation.md#v2-response-contract), including framework errors, field names, correlation IDs, sensitive input, empty bodies and legacy isolation. To run the full V2 suite, use the integration command above with `--filter 'FullyQualifiedName~IntegrationTests.V2'`. Check the same [Postman examples](local-api.md#review-v2-responses) before merge.

[ContractTests](../../tests/BeachBuddy.IntegrationTests/V2/ContractTests.cs) verify deterministic OpenAPI generation and reject invalid metadata and examples. The HTTP suite compares the export to mapped routes, local JSON and access errors. [Export and download the document](openapi.md#export-without-running-the-server) to inspect the same file as CI.

[PhoneSignInTests](../../tests/BeachBuddy.UnitTests/V2/PhoneSignInTests.cs) check signed claim requirements, expiry, disabled accounts and the revocation cutoff without contacting Firebase. [SessionTests](../../tests/BeachBuddy.IntegrationTests/V2/SessionTests.cs) use a controllable clock and synthetic verifier for all six members, independent phones and tablets, renewal, sign-out, owner commands, replacement and rejected credentials. They check each named policy, denied private access for a shared owner and attempts to change mode. [SessionSchemaTests](../../tests/BeachBuddy.IntegrationTests/V2/SessionSchemaTests.cs) apply the two session migrations to a disposable synthetic prior schema on each provider. They check uniqueness, preservation of existing phone access and shared mode storage. SQL Server also checks that rollback revokes only shared sessions. Run coverage suites sequentially when sharing a build directory.

## Beach List persistence

Use the [integration test setup](#http-integration-suite) above. Run the focused cases with Docker available.

```sh
BEACHBUDDY_TEST_DATABASE=sqlserver dotnet test tests/BeachBuddy.IntegrationTests -c Test \
  --filter 'FullyQualifiedName~BeachListStoreTests|FullyQualifiedName~BeachListSchemaTests'
```

[Store tests](../../tests/BeachBuddy.IntegrationTests/V2/BeachListStoreTests.cs) use independent SQL Server connections and a manual clock. They race duplicate and distinct creates, check-offs and an edit against completion. A transaction interceptor fails immediately before commit. A retry must save one item and one pending event at revision 1. The [schema test](../../tests/BeachBuddy.IntegrationTests/V2/BeachListSchemaTests.cs) checks an older synthetic row, migration and SQL Server rollback. See the [storage decision](decisions/0012-beach-list-storage.md) for deployment limits.

Use `BEACHBUDDY_TEST_DATABASE=sqlite` to check the same outcomes locally with sequential operations on one in-memory connection. SQL Server supplies the concurrency evidence. Compare **Legacy → List open Beach List requests** with the [V2 board](local-api.md#read-the-beach-list-board) on the same isolated host.

[Board HTTP tests](../../tests/BeachBuddy.IntegrationTests/V2/BeachListBoardTests.cs) use a controlled clock and the internal store to simulate missed changes. Both providers run the same checks for ordering, stale completion timestamps, missing attribution, 23-hour and 25-hour days, conditional responses, roster changes and denied sessions. Use the integration command above with `--filter 'FullyQualifiedName~BeachListBoardTests'`. [Loopback tests](../../tests/BeachBuddy.IntegrationTests/LocalApiTests.cs) check the local allowlist and validate board and error bodies against OpenAPI.

[Create HTTP tests](../../tests/BeachBuddy.IntegrationTests/V2/BeachListCreateTests.cs) compare phone and tablet results with the mobile fixtures, inspect the stored item, receipt and pending event, and verify that rejected input leaves all three unchanged. Run with `--filter 'FullyQualifiedName~BeachListCreateTests'`. SQL Server races two sessions for the same member. The controlled clock checks the original response after an edit and expiry exactly 24 hours after creation. The [Postman walkthrough](local-api.md#create-a-beach-list-request) shows how to refresh after a retry.

[Completion HTTP tests](../../tests/BeachBuddy.IntegrationTests/V2/BeachListCompletionTests.cs) use `--filter 'FullyQualifiedName~BeachListCompletionTests'`. On SQL Server, a test interceptor waits for both HTTP transactions to start before either takes the revision lock. The tests count commits, check the stored actor and pending event, and simulate a failure after saving but before commit. SQLite runs sequential retries. Both providers exercise version conflicts, rejected inputs, revoked sessions, day rollover and a second request with the same name. [Try the sequence in Postman](local-api.md#complete-a-beach-list-request).

[Correction HTTP tests](../../tests/BeachBuddy.IntegrationTests/V2/BeachListCorrectionTests.cs) use `--filter 'FullyQualifiedName~BeachListCorrectionTests'`. They verify requester, other member and shared tablet access, partial edits, permanent completion, retries and refresh by ID when names match. Two SQL Server cases race completion against an edit or removal using the [same transaction barrier](../../tests/BeachBuddy.IntegrationTests/V2/BeachListTransactions.cs). Each expects exactly one commit, one new version and one pending event. SQLite exercises the same operations sequentially. [Try edits and removal in Postman](local-api.md#edit-and-remove-a-beach-list-request).

## Beach List workflows

[BeachListWorkflowTests](../../tests/BeachBuddy.IntegrationTests/V2/BeachListWorkflowTests.cs) gives each case a fresh isolated host, controlled clock and three independently authenticated HTTP clients. All list changes go through the V2 routes. Database reads verify persisted results and the exact sequence of pending events, including the actor, session mode, item ID and version. The fake notification provider must stay silent.

Run from the repository root with the [integration prerequisites](#http-integration-suite). Repeat either command to start with fresh data.

```sh
BEACHBUDDY_TEST_DATABASE=sqlite dotnet test tests/BeachBuddy.IntegrationTests -c Test \
  --filter 'FullyQualifiedName~BeachListWorkflowTests'
BEACHBUDDY_TEST_DATABASE=sqlserver dotnet test tests/BeachBuddy.IntegrationTests -c Test \
  --filter 'FullyQualifiedName~BeachListWorkflowTests'
```

| Scenario | Evidence |
|---|---|
| Lost responses | The phone repeats its keyed request for two towels and the tablet repeats the check-off. The original phone and an offline second member recover the same completion by refreshing. |
| Reverse direction | A tablet creates ice, a second phone edits it and the first phone gets 412 until it refreshes and confirms the new version. Completion locks the row and preserves both attributions. |
| Same name | Two phones request towels. The tablet removes one ID. Repeated removal and a stale check-off get 404 and leave the other request untouched. |
| Rollback and race | An injected failure before commit leaves no item, receipt or event. The same key succeeds on retry. Two devices check off the new item and agree on one winner with a single additional commit. |
| Expired access at midnight | A stale phone receives 401 on a write, renews its ID token and uses the original session proof. The board tag changes at New York midnight even though the revision stays fixed. Open ice carries over and yesterday’s towels stay in history. |

SQLite shares one connection, so competing writes run sequentially. Disposable SQL Server starts both transactions before releasing the [test barrier](../../tests/BeachBuddy.IntegrationTests/V2/BeachListTransactions.cs). The existing **SQL Server integration tests** job runs these cases with the other regressions and publishes TRX and Cobertura in `integration-test-results`. See [CI and coverage](#reproduce-ci-and-collect-coverage).

[Postman](local-api.md#beach-list-end-to-end) demonstrates both directions on localhost. The simulated clients exercise the API with delivery disabled. Mobile UI, physical devices, live identity verification and push delivery still need separate validation.

## Beach List examples

Run the [offline example tests](../../tests/BeachBuddy.IntegrationTests/V2/BeachListExampleTests.cs) from the repository root with the pinned SDK. The filter needs no database, Docker or running host.

```sh
dotnet test tests/BeachBuddy.IntegrationTests -c Test --filter 'FullyQualifiedName~BeachListExampleTests'
```

The integration project copies the [V2 JSON bodies](examples/v2/beach-list) to its test output. These tests check the two-device sequence, member fields against the published roster example and errors against the existing `V2Problem` schema. They run in the normal integration job. [Isolated HTTP checks](beach-list-v2.md#migration-and-verification) follow with each implementation PR.

## Android HTTP contracts

[AndroidContractTests](../../tests/BeachBuddy.IntegrationTests/AndroidContractTests.cs) follow the V2 and V3 Retrofit interfaces and request models. They exercise dashboard read and refresh, the open list and completion, game creation and score update, device registration and reminder scheduling. The request helper preserves the exact `Name`, `Count`, `isRequestCompleted`, `WinCount`, `name` and `deviceToken` spellings. Response checks use case-sensitive JSON properties.

The suite rejects missing and incorrect headers on all eight routes and checks stored state, notifications and reminders. The existing middleware returns a text 401. A second client confirms completed items disappear from the open list, which the server orders oldest first. These are in-process HTTP checks with synthetic provider values. They do not run the Android UI or confirm actual delivery.

## Users, devices and inventory

[DataRouteTests](../../tests/BeachBuddy.IntegrationTests/DataRouteTests.cs) check first-name ordering, nested scores, isolated profile updates and inventory writes. A single-user read currently returns an empty scores collection even when the list includes a score. The existing Android registration test also checks duplicate submission, invalid input and device listing. Inventory tests use a same-named Beach List request to ensure the two resources stay separate.

## Unit test isolation

The `Test` configuration compiles the API as an optimized, non-publishable library. It excludes the local configuration class and JSON content. A [test-only replacement](../../tests/Build/DisabledApiKeys.cs) throws on provider credential access. Keep local settings and production records out of tests and artifacts.

Instantiate controllers directly. Starting the application can migrate a database, initialize Firebase and run a timer. Use the repository interface, a recording notification service and a fresh in-memory reminder queue without a worker. Do not start the host, call a provider, or copy application seed data. The legacy SMS handler uses signed score changes while the HTTP action takes an absolute count. Keep their tests separate.

## Add a case

- For HTTP cases, join `[Collection<ApiCollection>]` and open a fresh host with `await using var api = await database.OpenAsync();`. Pick synthetic users from `api.Members` and insert extra rows with `api.SeedAsync`. Verify responses, read persisted state through `api.WithDatabase` and check recorded events. See [DataRouteTests](../../tests/BeachBuddy.IntegrationTests/DataRouteTests.cs).
- Put unit tests under [BeachBuddy.UnitTests](../../tests/BeachBuddy.UnitTests), grouped by the class under test. Use `Method_Scenario_ExpectedResult` names and separate arrange, act and assert blocks. Use a theory when only the inputs vary.
- Call `TestRoster.Create()` for six fresh synthetic users. Build a score with `ScoreBuilder.Build(member, wins: 3)` or a request with `RequestedItemBuilder.Build(member.Id)`. Use a nonempty unknown ID for missing records. Empty IDs take different paths.
- Use the application's mapping profiles via `TestMapper.Create()`. Give each case a fresh NSubstitute repository. Check the state at save time, the result type and any side effects. `RecordingNotificationService` rejects calls by default. Opt into the expected event and assert its count and delivery intent. Keep tests independent of time, order and network access.
- **Intended behavior** should reference an agreed rule or contract. **Legacy observations** should name the current behavior and link the issue that will decide its future. **Suspected defects** belong in separate issues. Search open and closed issues first, then use `$create-issue` with synthetic evidence and a regression check. Keep sensitive findings private and link unresolved bugs with `Refs`. Avoid encoding questionable message text as a requirement.

## Reproduce CI and collect coverage

The [workflow](../../.github/workflows/api-tests.yml) runs when a PR to `master` opens, reopens or receives a push. Its two jobs run independently so a failure in one suite leaves the other running. Both use the same Test configuration and [Coverlet settings](../../tests/coverage.runsettings). Each check fails if an assertion fails or no tests run. The job summary reports test counts, lines and branches. Download `unit-test-results` and `integration-test-results` for the TRX and Cobertura reports, including those available after assertion failures.

Run these commands from the repository root with Python 3 and the prerequisites above. To use in-memory SQLite locally, change `sqlserver` to `sqlite`. Use a fresh output directory for each run to keep old coverage files out of the report.

```sh
dotnet restore BeachBuddy.sln
dotnet build BeachBuddy.sln -c Test --no-restore
results="$(mktemp -d)"
dotnet test tests/BeachBuddy.UnitTests -c Test --no-build \
  --settings tests/coverage.runsettings --logger "trx;LogFileName=unit.trx" \
  --results-directory "$results/unit"
BEACHBUDDY_TEST_DATABASE=sqlserver dotnet test tests/BeachBuddy.IntegrationTests -c Test --no-build \
  --settings tests/coverage.runsettings --logger "trx;LogFileName=integration.trx" \
  --results-directory "$results/integration"
python3 tests/coverage_summary.py "$results/unit" "$results/integration"
```

The [summary script](../../tests/coverage_summary.py) also accepts the two unpacked artifact directories from a single CI run. Each must contain one TRX file and a subdirectory with a Cobertura report. For combined line coverage, it counts a source file and line number once if either suite reached it. Branch coverage stays separate because the reports can overlap.

## API coverage baseline

The [13 December 2026 CI run for #37](https://github.com/akm0012/BeachBuddy_API/actions/runs/49163940025) measured commit `16b98cc` on .NET 8 with a disposable SQL Server. Together, the suites reached **917 of 1,513 API lines (60.61%)**.

| Suite | Tests passed | API lines | API branches |
|---|---:|---:|---:|
| Unit | 86 | 686 / 1,513 (45.34%) | 187 / 341 (54.84%) |
| HTTP and SQL Server | 17 | 540 / 1,513 (35.69%) | 73 / 341 (21.41%) |

Coverlet includes the API assembly. The generated migrations and model snapshot describe historical schemas, and the credential stub exists only in the test build. All three are excluded. Startup, provider adapters and other untested application code remain in the denominator. There is no coverage gate. The long-term goal of about 80% applies to meaningful business logic.

HTTP tests exercise the real repository for the covered routes. SQL matching for legacy SMS commands, provider response parsing, status aggregation, webhook binding and timer dispatch remain gaps. The host deliberately skips production startup, historical migrations, external calls and actual delivery. These numbers cannot verify live behavior or client UI.

## Dashboard, weather and UV

[DashboardWeatherTests](../../tests/BeachBuddy.UnitTests/Controllers/DashboardWeatherTests.cs) use a fixed forecast, six synthetic profiles and substitute provider results. The dashboard flattens UV fields while the UV action returns a wrapper. The weather model keeps Unix seconds. The beach conditions and UV actions return different value types from their declared generic results.

The calculation cases record the current API outputs. [The input decision in #32](https://github.com/akm0012/BeachBuddy_API/issues/32#issuecomment-7684737828) calls for HTTP 400 on invalid calculation inputs, including zero or negative UV. Update the legacy cases with [coordinate validation #48](https://github.com/akm0012/BeachBuddy_API/issues/48) and [exposure validation #50](https://github.com/akm0012/BeachBuddy_API/issues/50). Android’s cloud adjustment and fixed inputs remain unchanged.

The legacy controller tolerates a beach report timeout while UV and weather timeouts propagate. Explicit null provider results can yield a 200 with null sections. [The dashboard decision in #33](https://github.com/akm0012/BeachBuddy_API/issues/33#issuecomment-7684005299) covers unavailable provider data on a valid request. Keep those observations separate from the [new HTTP regression cases](https://github.com/akm0012/BeachBuddy_API/issues/40).

## Notification requests

[NotificationServiceTests](../../tests/BeachBuddy.UnitTests/Services/NotificationServiceTests.cs) build the actual multicast message, then replace the SDK send with an in-memory transport. These cases check every registered synthetic destination, an empty registry and mixed outcomes. Only unregistered entries are removed. A partial result returns normally. A thrown notification failure after a score save reaches the controller caller.

The [event map](messaging.md) spans three suites. The controller and SMS tests check which actions request a notification. HTTP adds and deletes are silent, SMS adds are visible and SMS removals request a refresh. Both score update paths signal changes, while only HTTP game creation does. The transport tests check payloads and recipients independently. An item passed to the service for a completion is absent from the data-only payload. No provider app, credentials or real delivery is involved.

## Legacy commands

[SmsCommandTests](../../tests/BeachBuddy.UnitTests/Twilio/SmsCommandTests.cs) call the handler directly. The in-memory lookup models known and unknown senders and exact synthetic names. It does not test SQL matching or webhook binding.

| Commands | What the suite checks |
|---|---|
| Free text, quantity, list, remove, NukeFromOrbit | Sender attribution, open rows, removal by name including completed matches, clearing only open rows, replies and push intent |
| Add game, signed adjustments, leaderboard | Six initial rows, self and named targets, malformed input, sorting and score events |
| Done, refresh | Sender reminder with an acknowledgment and a silent dashboard refresh without a reply |
| Help, status, errors | Reply content using synthetic status data |
| Balance | Deferred because it only formats a provider-specific account resource and has no application state transition |

Tests marked `Behavior=Legacy` capture the blank-message exception and negative score after a decrement. [Decision 0006](decisions/0006-api-review.md#legacy-sms) leaves blank SMS handling alone. Replace the negative-total observation with zero-floor regression cases when [#47](https://github.com/akm0012/BeachBuddy_API/issues/47) is implemented.

## Sunscreen reminders

The controller and [queue tests](../../tests/BeachBuddy.UnitTests/Objects/SunscreenReminderQueueTests.cs) pass a fresh manual clock to both queues. The original constructors use the system clock. The tests advance through 20 and 120 minutes from enqueue, including the adjacent seconds, replacement and cleanup. Sent flags mean a poll claimed a stage. They do not prove SMS delivery. No hosted timer runs.

## Score writes

The [score cases](../../tests/BeachBuddy.UnitTests/Controllers/ScoresControllerTests.cs) cover G3–G6 at the controller boundary. A new game adds a zero-win row for each synthetic member. Submitting five twice leaves five wins and requests two silent refreshes. A failed notification propagates to the caller after the repository save. The tests record this ordering without defining a retry policy. The response text for negative counts is tracked in [#18](https://github.com/akm0012/BeachBuddy_API/issues/18).

## Beach List writes

Run the [requested item controller tests](../../tests/BeachBuddy.UnitTests/Controllers/RequestedItemControllerTests.cs) for the write paths behind [L1–L4 and P3](parity.md).

```sh
dotnet test tests/BeachBuddy.UnitTests -c Test --filter 'FullyQualifiedName~RequestedItemControllerTests'
```

The tests use the real request mappings and synthetic items. They check new UTC timestamps against the interval around the call and use a fixed earlier time to detect changes on repeat completion. A missing requester or item uses an unknown nonempty ID. [Decision 0006](decisions/0006-api-review.md#identifier-handling) separates repository cleanup from HTTP validation of empty IDs.

The legacy controller permits reopening, retains the old completion time and requests a silent refresh on every successful update. [Decision 0006](decisions/0006-api-review.md#beach-list) makes completion permanent. When implementing [#45](https://github.com/akm0012/BeachBuddy_API/issues/45), verify that retries and attempted reopens preserve the original timestamp without a write or event. A new request for the same item must have its own ID and completion time. See [Android HTTP contracts](#android-http-contracts) for database ordering and serialized responses.
