# .NET 10 upgrade plan

**Proposed · 14 December 2026** · [Upgrade order and Postman review](decisions/0009-upgrade-and-local-review.md) · [Current test commands](testing.md) · [Risk register](risks.md)

The first implementation PR would cover [#73 · API, tests and CI](https://github.com/akm0012/BeachBuddy_API/issues/73). Its goal is a reproducible, credential-free `Test` build on .NET 10 LTS with the same observable behavior. Keep the review independent of new endpoints, dependency rewrites, schema changes, provider retirement and deployment.

## 1. Establish the comparison

Start from the latest default branch. The [last .NET 8 run for the V2 boundary](https://github.com/akm0012/BeachBuddy_API/actions/runs/49307992481) passed **86 unit tests and 22 HTTP tests** with disposable SQL Server. The same 22 HTTP cases passed locally with SQLite. Combined unit and SQL Server coverage was 939 of 1,534 API lines (61.21%). Use this as a comparison, with no coverage threshold.

- Reproduce the [isolated build and test commands](testing.md#reproduce-ci-and-collect-coverage) on the starting revision. Record SDK and runtime versions, direct and transitive packages, existing diagnostics, discovered test names and results. Distinguish a new warning from an existing one.
- Review the [.NET 9](https://learn.microsoft.com/en-us/dotnet/core/compatibility/9.0) and [.NET 10](https://learn.microsoft.com/en-us/dotnet/core/compatibility/10.0) changes for the direct upgrade from 8 to 10. Check routing, serialization, hosting, validation and SQL translation.

## 2. Change the build as one unit

| Surface | Current | Proposed change |
|---|---|---|
| SDK and [workflow](../../.github/workflows/api-tests.yml) | CI selects 8.0.428 and writes a temporary SDK pin. | Choose the current [stable .NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) at implementation time. Commit one [global.json](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json) pin and have CI install from it. Remove the generated pin. Confirm the selected SDK on macOS and Linux. |
| [API](../../BeachBuddy/BeachBuddy.csproj), [unit](../../tests/BeachBuddy.UnitTests/BeachBuddy.UnitTests.csproj) and [HTTP](../../tests/BeachBuddy.IntegrationTests/BeachBuddy.IntegrationTests.csproj) projects | API declares `netcoreapp8.0`. Both suites use `net8.0`. | Target `net10.0` throughout. Keep the solution’s `Test` configuration, credential stub, JSON exclusion and non-publishable API library. Keep both test references on that configuration. |
| Database | EF Core, SQL Server, Tools and SQLite 8.0.4 | Choose one compatible serviced [EF Core 10](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-10.0/whatsnew) patch across the four packages. Review [provider changes](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-10.0/breaking-changes). Keep SQL Server 2022 as the disposable comparison engine. |
| HTTP tests and coverage | ASP.NET Core TestHost 8.0.34 with xUnit, VSTest and Coverlet | Align TestHost with ASP.NET Core 10. Check the [WebHostBuilder diagnostic](https://learn.microsoft.com/en-us/dotnet/core/compatibility/aspnet-core/10/webhostbuilder-deprecated) in `ApiHost`. Keep [VSTest](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test), the test adapter, runsettings and artifact formats unless verification shows an incompatibility. |

Review the resolved graph for AutoMapper registration, Newtonsoft.Json, Firebase Admin, Twilio, SQL client, test packages and Testcontainers. Expect [transitive NuGet auditing](https://learn.microsoft.com/en-us/dotnet/core/compatibility/sdk/10.0/nugetaudit-transitive-packages). Record why each additional update is needed. Handle sensitive findings privately. Avoid blanket warning suppression or unrelated library changes.

## 3. Prove the upgrade

1. **Clean build.** Restore the solution, build with `-c Test --no-restore` and run both suites with the selected SDK. Use a clean checkout without private settings. Run HTTP tests once with in-memory SQLite and once with disposable SQL Server. Never start the normal entry point.
2. **Compare behavior.** Check discovery and results against the baseline, including Android response shapes, score and Beach List persistence, reminder behavior, SMS logic and simulated delivery. Verify V2 JSON, the exact 401 message and challenge, 403, legacy separation and absence of probe routes in the default host. Investigate lost tests, new warnings or changed SQL results.
3. **Check the PR workflow.** Require green unit and SQL Server jobs. Inspect both TRX files, Cobertura reports and job summaries. Confirm a failing assertion fails the check using a temporary negative control, then restore the passing state. Explain coverage movement.
4. **Hand off.** Update [testing instructions](testing.md), supported package versions and remaining limitations. Preserve old examples and document any necessary legacy differences and client implications under [decision 0007](decisions/0007-api-v2.md). A runtime change alone requires no mobile rollout.

If isolation fails, a dependency cannot be resolved or a regression is unexplained, stop the upgrade at review. Before deployment, a code rollback is a revert of the coordinated SDK, project, CI and documentation changes followed by the baseline checks. No database rollback belongs in this PR.

## 4. Separate verification before rollout

**[#74 · Fresh database and seed data](https://github.com/akm0012/BeachBuddy_API/issues/74)** — [Andrew approved a fresh start](decisions/0009-upgrade-and-local-review.md#starting-data) for this upgrade. Skip migration of existing activity. Verify that an empty database can be initialized reliably with the original starting data.

`BeachBuddyContext.OnModelCreating` defines the seeds through `HasData`. [Startup](../../BeachBuddy/Startup.cs) registers the database context. [Program](../../BeachBuddy/Program.cs) calls `Migrate()` and catches exceptions before running the host. [The test host](../../tests/BeachBuddy.IntegrationTests/ApiHost.cs) uses `EnsureCreated` with a synthetic model. Verify initialization independently of HTTP availability.

1. **Preserve the seeds.** Keep the six member IDs and profiles. Compare the four starter items by content. Any unique inventory IDs are acceptable on a fresh database. If we keep `HasData`, use fixed IDs within the model because `Guid.NewGuid()` on each model build can trigger [EF’s pending model check](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-9.0/breaking-changes). Verify there is no unexplained model drift without suppressing the check.
2. **Prove fresh initialization.** Use two disposable SQL Server databases with synthetic equivalents only. Check the schema, member identities and item contents independently on each database. After a synthetic edit, repeat initialization on the same database and verify that IDs and edits survive without duplicate rows. Confirm initialization failures are visible. Keep personal values and historical seed records out of tests, logs and artifacts.
3. **Keep cutover separate.** No existing database needs to be touched to perform these checks. Exclude automatic deletion on startup. Any operational reset or deployment is a separate action.

**Normal builds and packaging** — [#19 · clean Debug and Release builds](https://github.com/akm0012/BeachBuddy_API/issues/19) remains separate. The [Dockerfile](../../BeachBuddy/Dockerfile) still references .NET Core 3.1 images. Confirm whether that path is used before planning image changes. Verify the release build, runtime, configuration and rollback before deployment. Retain backup and recovery planning for future operational data.

Once the isolated upgrade passes review, proceed to the [local API and Postman workflow](decisions/0009-upgrade-and-local-review.md#proposed-local-session) using disposable data. It does not depend on a live rollout.
