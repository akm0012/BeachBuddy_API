# API V2 foundation

[Handbook](index.md) · [V2 direction](decisions/0007-api-v2.md) · [Proposed resources](api-next.md) · [Run the smoke tests](testing.md#v2-route-boundary)

## What exists in #56

The existing .NET application reserves the path segment `/api/v2`. It ships **no V2 actions** yet. There is no mobile rollout, schema change or provider setup. The existing .NET 8 SDK and ASP.NET Core shared framework supply MVC and policy authorization. No package change is needed.

[Startup](../../BeachBuddy/Startup.cs) applies the [V2 policy](../../BeachBuddy/V2/ApiV2.cs) before dispatch. It requires an authenticated caller and an explicit grant of V2 access. There is no production grant handler yet. The legacy header cannot satisfy the policy. The check covers the whole segment, including unknown V2 paths, so access is checked before a route can return 404. Other paths retain the existing header, static file and webhook behavior.

The following examples use the **test host only**. The test injects a synthetic principal directly into TestServer. There is no HTTP header for granting test access.

| Request | Caller | Expected result |
|---|---|---|
| `GET /api/v2/smoke` | Synthetic caller with the test grant | 200, `application/json`, `{"version":2}` |
| Same | Anonymous or legacy header alone | 401 with a Bearer challenge |
| Same | Authenticated without the grant | 403 |

Before a real V2 action can serve a client, [#59](https://github.com/akm0012/BeachBuddy_API/issues/59) must establish the caller **before** the policy runs and check the [verified roster session](decisions/0008-v2-beach-list.md#sign-in-and-recovery). Keep feature permissions and the tablet’s limited access explicit. The smoke test does not verify Firebase.

## Where the first feature goes

Keep one application. Add folders as the feature needs them.

| Responsibility | Location and boundary |
|---|---|
| HTTP | Under `BeachBuddy/V2/<Feature>/`, derive controllers from [ApiV2Controller](../../BeachBuddy/V2/ApiV2Controller.cs). Use relative action templates so the prefix is inherited. Keep V2 request and response types alongside the controller. |
| Application logic | Put use cases in the feature folder. Accept the verified caller separately from the target. Reuse a rule only when its meaning matches V2. Keep legacy DTOs, controllers and SMS parsing out of the call chain. |
| Persistence | Reuse existing EF mappings and repository operations where semantics match. Keep queries, transactions and notification side effects out of controllers. Trace any shared change through both HTTP and SMS tests. |
| Verification | Put rule tests in `tests/BeachBuddy.UnitTests/V2/<Feature>/` and synthetic HTTP examples in `tests/BeachBuddy.IntegrationTests/V2/<Feature>/`. Test success, refusal and resulting state. Preserve historical fixtures and explain differences for Android V3 and SwiftUI. |

## Recommendations for later issues

These are proposals. No error formatter, OpenAPI generator or export job ships in #56.

### [#57](https://github.com/akm0012/BeachBuddy_API/issues/57) · Responses and errors

- Use typed JSON responses with camelCase fields, UTC timestamps, explicit nullability and string enums. Test exact field names and preserve bodyless 204 and 304 responses. Keep serializer changes local to V2.
- Use [RFC 9457 Problem Details](https://www.rfc-editor.org/rfc/rfc9457.html) with `application/problem+json`, stable codes, a non-personal correlation ID and field errors for validation. Clients should branch on status and code. Omit raw input, provider messages and stack traces.
- Wrap the V2 access check and routing with [error handling](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api?view=aspnetcore-8.0) using `IProblemDetailsService`. Handle empty 401, 403 and 404 responses and unexpected exceptions. Preserve the challenge on 401. A controller filter alone misses early rejections.
- Share the same mapping with [automatic MVC validation](https://learn.microsoft.com/en-us/aspnet/core/web-api/?view=aspnetcore-8.0#automatic-http-400-responses) through `InvalidModelStateResponseFactory`. Delegate non-V2 requests to the original factory. Check that legacy text errors and JSON responses stay unchanged.
- Test malformed input (400), missing sessions (401), denied actions (403), missing resources (404), state conflicts (409) and stale preconditions (412) where applicable. Document when to refresh versus retry. Verify both accepted and unsupported media types.

### [#58](https://github.com/akm0012/BeachBuddy_API/issues/58) · Offline OpenAPI

- Prefer a separate move to .NET 10 before choosing the generator, pending [#71](https://github.com/akm0012/BeachBuddy_API/issues/71). [Microsoft’s support schedule](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) puts .NET 8 past end of support. On .NET 10, evaluate [Microsoft’s generator](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi?view=aspnetcore-10.0) in the isolated host. Its normal build-time export launches the app entry point, which can run migrations and start a timer here.
- If still on .NET 8, use test-only [SwaggerGen 10.3.1](https://www.nuget.org/packages/Swashbuckle.AspNetCore.SwaggerGen/10.3.1) and resolve `ISwaggerProvider` directly. [11.0.1](https://www.nuget.org/packages/Swashbuckle.AspNetCore.SwaggerGen/11.0.1) targets .NET 10.
- Use the default host without the probe. Require explicit V2 inclusion from the API assembly. Both generators can include ungrouped actions by default, so [filter the descriptions](https://github.com/domaindrivendev/Swashbuckle.AspNetCore/blob/master/docs/configure-and-customize-swaggergen.md) and compare exported method/path pairs against the actual V2 routes. Expect an empty path set until a real resource lands. Use a separate synthetic document to exercise validation in the meantime.
- Pin OpenAPI 3.1 for both generators and check nullable fields with both mobile clients. Verify operation IDs, security, headers, response codes, references and [examples against schemas](https://openapi-schema-validator.readthedocs.io/en/latest/validation.html). Include a deliberately mismatched example as a negative test. Generate twice for a byte comparison, then publish the validated JSON from CI with the same command developers run locally. No public docs route is needed.
