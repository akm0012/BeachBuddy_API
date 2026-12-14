# .NET 10 upgrade record

**14 December 2026** · [Upgrade order and Postman review](decisions/0009-upgrade-and-local-review.md) · [Test commands](testing.md) · [Risk register](risks.md)

[#73 · API, tests and CI](https://github.com/akm0012/BeachBuddy_API/issues/73) moves the isolated `Test` build to .NET 10 LTS. The application’s controllers, startup code, schema and messaging behavior are unchanged. No Android V3 or SwiftUI changes are required.

## 1. Reproduce the comparison

Use [the .NET 8 baseline](https://github.com/akm0012/BeachBuddy_API/commit/bdb59ddaa15a3c620fc4fe78fd4b20e2168258dc) and the upgrade revision in separate clean directories. Run the [isolated build and coverage commands](testing.md#reproduce-ci-and-collect-coverage) on each, then repeat the HTTP suite with in-memory SQLite. Use the matching SDK for each revision. The [last baseline PR check](https://github.com/akm0012/BeachBuddy_API/actions/runs/49330800629) also used disposable SQL Server.

## 2. SDK and package inventory

| Surface | Before | After |
|---|---|---|
| SDK and shared runtimes | SDK 8.0.428, .NET and ASP.NET Core 8.0.34 | SDK 10.0.405, .NET and ASP.NET Core 10.0.16 |
| [API](../../BeachBuddy/BeachBuddy.csproj), [unit](../../tests/BeachBuddy.UnitTests/BeachBuddy.UnitTests.csproj) and [HTTP](../../tests/BeachBuddy.IntegrationTests/BeachBuddy.IntegrationTests.csproj) projects | API declared `netcoreapp8.0`, tests `net8.0` | All target `net10.0`. Both suites reference the ASP.NET Core shared framework explicitly. |
| EF Core, SQL Server, Tools and test SQLite | 8.0.4 | 10.0.16 throughout. Tools stay private to the API project. |
| Transitive SQL dependencies | SqlClient 5.1.5, Microsoft.Data.Sqlite.Core 8.0.4 | SqlClient 6.1.8, Microsoft.Data.Sqlite.Core 10.0.16 |
| Newtonsoft.Json | 13.0.3 | 13.0.4 to satisfy EF Core Design through Tools |
| ASP.NET Core TestHost | 8.0.34 | 10.0.16 with the generic host and in-process TestServer |
| xUnit v3 | `xunit.v3` 4.0.4 | [`xunit.v3.mtp-off` 4.0.4](https://www.nuget.org/packages/xunit.v3.mtp-off/4.0.4) |

[The workflow](../../.github/workflows/api-tests.yml) installs the exact SDK selected by [global.json](../../global.json). Update that pin and the [local prerequisites](testing.md#run-the-unit-suite) together when servicing the SDK. The Test configuration still builds a non-publishable API library with the credential stub and no application JSON.

On .NET 10 the default xUnit package pulled in a Microsoft.Testing.Platform target that rejected the VSTest invocation. The VSTest-only variant retains the existing filters, TRX logger and Coverlet runsettings. Test SDK 18.13.0, Visual Studio adapter 4.0.2, Coverlet 8.0.1, Testcontainers 4.17.0, Shouldly 4.3.0 and NSubstitute 6.2.0 are unchanged.

Compare complete inventories after restore with `dotnet list BeachBuddy.sln package --include-transitive` on .NET 8 and `dotnet package list --project BeachBuddy.sln --include-transitive --no-restore` on .NET 10. The API, unit and HTTP projects kept 8, 6 and 8 direct packages respectively. Transitive counts changed from 172, 201 and 216 to 54, 58 and 75. The SDK prunes packages provided by the shared frameworks. The mapping, Firebase and Twilio integrations retain their [existing versions](current.md#net-backend).

## 3. Verification and rollback

The [test host](../../tests/BeachBuddy.IntegrationTests/ApiHost.cs) follows the [ASP.NET Core 10 hosting change](https://learn.microsoft.com/en-us/dotnet/core/compatibility/aspnet-core/10/webhostbuilder-deprecated). Register the web environment before MVC so it discovers the API controllers. The probe remains opt-in. The host skips normal configuration and startup, uses fake providers and listens on no network port.

| Local comparison | .NET 8 | .NET 10 |
|---|---|---|
| Unit | 86 passed | 86 passed |
| HTTP on SQLite | 22 passed | Same 22 passed |
| HTTP on disposable SQL Server 2022 | 22 passed | Same 22 passed |
| Combined unit and SQL Server line coverage | 939 / 1,534 (61.21%) | 939 / 1,534 (61.21%) |

The test names and covered lines matched across SDKs. The V2 cases cover 200, the 401 message and challenge, 403 and isolation from legacy routes. The suites also cover Android contracts, persistence, SMS logic and simulated notifications. In a separate copy an incorrect V2 assertion produced one failed result, a nonzero test exit and a failed summary. There is no coverage threshold.

The clean build retained nine existing compiler and analyzer warnings. [NuGet now audits transitive dependencies](https://learn.microsoft.com/en-us/dotnet/core/compatibility/sdk/10.0/nugetaudit-transitive-packages) and reported three advisories across the three projects. Keep auditing enabled and review remediation privately before rollout.

**Rollback before deployment** — Revert the upgrade PR as a unit, including the SDK pin, project references, test host and CI. Select SDK 8.0.428 in an isolated shell and reproduce the baseline checks. This change applies no migrations and requires no database rollback.

## 4. Separate verification before rollout

**[#74 · Fresh database and seed data](https://github.com/akm0012/BeachBuddy_API/issues/74)** — [Andrew approved a fresh start](decisions/0009-upgrade-and-local-review.md#starting-data) for this upgrade. Skip migration of existing activity. Verify that an empty database can be initialized reliably with the original starting data.

`BeachBuddyContext.OnModelCreating` defines the seeds through `HasData`. [Startup](../../BeachBuddy/Startup.cs) registers the database context. [Program](../../BeachBuddy/Program.cs) calls `Migrate()` and catches exceptions before running the host. [The test host](../../tests/BeachBuddy.IntegrationTests/ApiHost.cs) uses `EnsureCreated` with a synthetic model. Verify initialization independently of HTTP availability.

1. **Preserve the seeds.** Keep the six member IDs and profiles. Compare the four starter items by content. Any unique inventory IDs are acceptable on a fresh database. If we keep `HasData`, use fixed IDs within the model because `Guid.NewGuid()` on each model build can trigger [EF’s pending model check](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-9.0/breaking-changes). Verify there is no unexplained model drift without suppressing the check.
2. **Prove fresh initialization.** Use two disposable SQL Server databases with synthetic equivalents only. Check the schema, member identities and item contents independently on each database. After a synthetic edit, repeat initialization on the same database and verify that IDs and edits survive without duplicate rows. Confirm initialization failures are visible. Keep personal values and historical seed records out of tests, logs and artifacts.
3. **Keep cutover separate.** No existing database needs to be touched to perform these checks. Exclude automatic deletion on startup. Any operational reset or deployment is a separate action.

**Normal builds and packaging** — [#19 · clean Debug and Release builds](https://github.com/akm0012/BeachBuddy_API/issues/19) remains separate. The [Dockerfile](../../BeachBuddy/Dockerfile) still references .NET Core 3.1 images. Confirm whether that path is used before planning image changes. Verify the release build, runtime, configuration and rollback before deployment. Retain backup and recovery planning for future operational data.

Once the isolated upgrade passes review, proceed to the [local API and Postman workflow](decisions/0009-upgrade-and-local-review.md#proposed-local-session) using disposable data. It does not depend on a live rollout.
