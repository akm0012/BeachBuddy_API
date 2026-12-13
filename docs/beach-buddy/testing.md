# Testing the existing API

[Handbook](index.md) · [Current HTTP contract](api-current.md) · [Messaging](messaging.md) · [Testing milestone](https://github.com/akm0012/BeachBuddy_API/milestone/1)

## Run the unit suite

From the repository root, use the .NET 8 SDK with the ASP.NET Core 8 runtime. CI uses SDK 8.0.428 to match the current API target. Package restore requires NuGet access. Tests need no application configuration, credentials, running host, Docker or database.

```sh
dotnet test tests/BeachBuddy.UnitTests -c Test
```

Run a single case with a name filter.

```sh
dotnet test tests/BeachBuddy.UnitTests -c Test --filter 'FullyQualifiedName~UpdateScore_UnknownScore'
```

Use `dotnet --list-sdks` and `dotnet --list-runtimes` if a framework is missing. With a separate SDK installation, xUnit discovery can fail if the child process finds a different runtime. On macOS or Linux, select your SDK directory for the current shell before running the commands above. Adjust the example directory to match your installation.

```sh
export DOTNET_ROOT="$HOME/.dotnet/beachbuddy-8"
export PATH="$DOTNET_ROOT:$PATH"
dotnet --version
```

If you see a missing application configuration class, check that you selected `-c Test`. Debug and Release still use the application setup described in the README. If discovery fails, restore the solution and retry without `--no-build` or a filter. See [runtime risk R6](risks.md) for the separate upgrade.

## HTTP integration suite

The [integration project](../../tests/BeachBuddy.IntegrationTests) requires an explicit database mode. From the repository root, choose one of these commands. No application settings are required.

```sh
# Same engine as the SQL Server check in GitHub Actions
BEACHBUDDY_TEST_DATABASE=sqlserver dotnet test tests/BeachBuddy.IntegrationTests -c Test

# In-memory option for local work without a container engine
BEACHBUDDY_TEST_DATABASE=sqlite dotnet test tests/BeachBuddy.IntegrationTests -c Test
```

SQL Server mode needs a local Linux container engine with a Docker socket and support for the x64 SQL Server 2022 image. The first run pulls the image. Testcontainers starts one temporary instance per test collection. Each host gets a new database on its mapped loopback port. The fixture disposes the container at the end. An unavailable engine or failed startup stops the suite. Check Docker, image access and architecture support. Never point tests at an installed database.

On Apple Silicon, SQLite lets the same HTTP cases run without x64 emulation. It keeps one open in-memory connection per host, closed on disposal, and orders UTC request dates as ticks. SQL Server in CI checks provider-specific behavior. Neither mode accepts an external connection string or falls back to application configuration.

`ApiHost` uses ASP.NET Core TestServer with the real `Startup.Configure` middleware, controllers, mapping profiles and repository. It skips the production entry point and service registration. The test build generates a temporary header value. The host registers no worker, intercepts notifications and rejects unexpected dependencies. `EnsureCreated` uses the entity model with the seed-only model override replaced by synthetic fixtures. This checks relational behavior without applying historical migrations or loading personal seed records.

## Android HTTP contracts

[AndroidContractTests](../../tests/BeachBuddy.IntegrationTests/AndroidContractTests.cs) follow the V2 and V3 Retrofit interfaces and request models. They exercise dashboard read and refresh, the open list and completion, game creation and score update, device registration and reminder scheduling. The request helper preserves the exact `Name`, `Count`, `isRequestCompleted`, `WinCount`, `name` and `deviceToken` spellings. Response checks use case-sensitive JSON properties.

The suite rejects missing and incorrect headers on all eight routes and checks stored state, notifications and reminders. The existing middleware returns a text 401. A second client confirms completed items disappear from the open list, which the server orders oldest first. These are in-process HTTP checks with synthetic provider values. They do not run the Android UI or confirm actual delivery.

## Users, devices and inventory

[DataRouteTests](../../tests/BeachBuddy.IntegrationTests/DataRouteTests.cs) check first-name ordering, nested scores, isolated profile updates and inventory writes. A single-user read currently returns an empty scores collection even when the list includes a score. The existing Android registration test also checks duplicate submission, invalid input and device listing. Inventory tests use a same-named Beach List request to ensure the two resources stay separate.

## Unit test isolation

The `Test` configuration compiles the API as an optimized, non-publishable library. It excludes the local configuration class and JSON content. A [test-only replacement](../../tests/Build/DisabledApiKeys.cs) throws on provider credential access. Keep local settings and production records out of tests and artifacts.

Instantiate controllers directly. Starting the application can migrate a database, initialize Firebase and run a timer. Use the repository interface, a recording notification service and a fresh in-memory reminder queue without a worker. Do not start the host, call a provider, or copy application seed data. The legacy SMS handler uses signed score changes while the HTTP action takes an absolute count. Keep their tests separate.

## Add a case

- Put tests under [BeachBuddy.UnitTests](../../tests/BeachBuddy.UnitTests), grouped by the class under test. Use `Method_Scenario_ExpectedResult` names and separate arrange, act and assert blocks. Use a theory when only the inputs vary.
- Call `TestRoster.Create()` for six fresh synthetic users. Build a score with `ScoreBuilder.Build(member, wins: 3)` or a request with `RequestedItemBuilder.Build(member.Id)`. Use a nonempty unknown ID for missing records. Empty IDs take different paths.
- Use the application's mapping profiles via `TestMapper.Create()`. Give each case a fresh NSubstitute repository. Check the state at save time, the result type and any side effects. `RecordingNotificationService` rejects calls by default. Opt into the expected event and assert its count and delivery intent. Keep tests independent of time, order and network access.
- **Intended behavior** should reference an agreed rule or contract. **Legacy observations** should name the current behavior and link the issue that will decide its future. **Suspected defects** belong in separate issues. Search open and closed issues first, then use `$create-issue` with synthetic evidence and a regression check. Keep sensitive findings private and link unresolved bugs with `Refs`. Avoid encoding questionable message text as a requirement.

## Reproduce CI and collect coverage

```sh
dotnet restore BeachBuddy.sln
dotnet build BeachBuddy.sln -c Test --no-restore
dotnet test tests/BeachBuddy.UnitTests -c Test --no-build \
  --settings tests/unit.runsettings --logger "trx;LogFileName=unit.trx" \
  --results-directory TestResults/unit
```

The [workflow](../../.github/workflows/api-tests.yml) runs on PRs to `master` and subsequent pushes. Review failures in the unit test step and see line and branch counts in the job summary. The `unit-test-results` artifact contains `unit.trx` and `coverage.cobertura.xml` when generated, including after assertion failures. Local results stay under the ignored `TestResults/unit/` directory. Each coverage run creates a new subdirectory.

[Coverlet settings](../../tests/unit.runsettings) measure the API assembly, excluding generated migrations, the model snapshot and the test credential stub. The baseline includes untested application code. There is no minimum coverage gate.

Unit tests verify controller results, repository calls and notification intent. The SQL Server job exercises HTTP and persistence separately. Its `integration-test-results` artifact contains the integration TRX and Cobertura reports.

## Dashboard, weather and UV

[DashboardWeatherTests](../../tests/BeachBuddy.UnitTests/Controllers/DashboardWeatherTests.cs) use a fixed forecast, six synthetic profiles and substitute provider results. The dashboard flattens UV fields while the UV action returns a wrapper. The weather model keeps Unix seconds. The beach conditions and UV actions return different value types from their declared generic results.

The API calculation cases characterize the existing numbers only. Android's separate cloud adjustment and fixed inputs remain unchanged. [Input edge cases](https://github.com/akm0012/BeachBuddy_API/issues/32) and [partial dashboard failures](https://github.com/akm0012/BeachBuddy_API/issues/33) await decisions. No provider requests or real-world readings are needed.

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

Tests marked `Behavior=Legacy` record the current [blank-message exception](https://github.com/akm0012/BeachBuddy_API/issues/28) and [negative score after a decrement](https://github.com/akm0012/BeachBuddy_API/issues/29) pending review. Update these observations when the decisions are implemented.

## Sunscreen reminders

The controller and [queue tests](../../tests/BeachBuddy.UnitTests/Objects/SunscreenReminderQueueTests.cs) pass a fresh manual clock to both queues. The original constructors use the system clock. The tests advance through 20 and 120 minutes from enqueue, including the adjacent seconds, replacement and cleanup. Sent flags mean a poll claimed a stage. They do not prove SMS delivery. No hosted timer runs.

## Score writes

The [score cases](../../tests/BeachBuddy.UnitTests/Controllers/ScoresControllerTests.cs) cover G3–G6 at the controller boundary. A new game adds a zero-win row for each synthetic member. Submitting five twice leaves five wins and requests two silent refreshes. A failed notification propagates to the caller after the repository save. The tests record this ordering without defining a retry policy. The response text for negative counts is tracked in [#18](https://github.com/akm0012/BeachBuddy_API/issues/18).

## Beach List writes

Run the [requested item controller tests](../../tests/BeachBuddy.UnitTests/Controllers/RequestedItemControllerTests.cs) for the write paths behind [L1–L4 and P3](parity.md).

```sh
dotnet test tests/BeachBuddy.UnitTests -c Test --filter 'FullyQualifiedName~RequestedItemControllerTests'
```

The tests use the real request mappings and synthetic items. They check new UTC timestamps against the interval around the call and use a fixed earlier time to detect changes on repeat completion. A missing requester or item uses an unknown nonempty ID. Empty IDs have [separate behavior under review](https://github.com/akm0012/BeachBuddy_API/issues/21).

Two observations describe the current controller while product decisions remain open. Reopening keeps the [previous completion time](https://github.com/akm0012/BeachBuddy_API/issues/23). Every successful update requests a [data-only completion event](https://github.com/akm0012/BeachBuddy_API/issues/24), including edits, retries and reopening. Creation and deletion through this controller request no notification. The [SMS paths](messaging.md) differ. See [Android HTTP contracts](#android-http-contracts) for database ordering and serialized responses.
