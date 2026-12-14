# API V2 foundation

[Handbook](index.md) · [V2 direction](decisions/0007-api-v2.md) · [Proposed resources](api-next.md) · [Run the smoke tests](testing.md#v2-route-boundary)

## Route boundary

The existing .NET application reserves the path segment `/api/v2`. It ships **no V2 actions** yet. There is no mobile rollout, schema change or provider setup. MVC and policy authorization come from the ASP.NET Core shared framework, now on [.NET 10](dotnet-10-plan.md).

[Startup](../../BeachBuddy/Startup.cs) applies the [V2 policy](../../BeachBuddy/V2/ApiV2.cs) before dispatch. It requires an authenticated caller and an explicit grant of V2 access. There is no production grant handler yet. The legacy header cannot satisfy the policy. The check covers the whole segment, including unknown V2 paths, so access is checked before a route can return 404. Other paths retain the existing header, static file and webhook behavior.

The following examples use the **isolated hosts only**. Tests inject a synthetic principal directly into TestServer. The [local Postman host](local-api.md) accepts a synthetic caller selector. The normal API has neither the probe nor the selector.

| Request | Caller | Expected result |
|---|---|---|
| `GET /api/v2/smoke` | Synthetic caller with the test grant | 200, `application/json`, `{"version":2}` |
| Same | Anonymous or legacy header alone | 401, `WWW-Authenticate: Bearer`, `authenticationRequired` Problem Details |
| Same | Authenticated without the grant | 403, `forbidden` Problem Details |

Before a real V2 action can serve a client, [#59](https://github.com/akm0012/BeachBuddy_API/issues/59) must establish the caller **before** the policy runs and check the [verified roster session](decisions/0008-v2-beach-list.md#sign-in-and-recovery). Keep feature permissions and the tablet’s limited access explicit. The smoke test does not verify Firebase.

## Where the first feature goes

Keep one application. Add folders as the feature needs them.

| Responsibility | Location and boundary |
|---|---|
| HTTP | Under `BeachBuddy/V2/<Feature>/`, derive controllers from [ApiV2Controller](../../BeachBuddy/V2/ApiV2Controller.cs). Use relative action templates so the prefix is inherited. Keep V2 request and response types alongside the controller. |
| Application logic | Put use cases in the feature folder. Accept the verified caller separately from the target. Reuse a rule only when its meaning matches V2. Keep legacy DTOs, controllers and SMS parsing out of the call chain. |
| Persistence | Reuse existing EF mappings and repository operations where semantics match. Keep queries, transactions and notification side effects out of controllers. Trace any shared change through both HTTP and SMS tests. |
| Verification | Put rule tests in `tests/BeachBuddy.UnitTests/V2/<Feature>/` and synthetic HTTP examples in `tests/BeachBuddy.IntegrationTests/V2/<Feature>/`. Test success, refusal and resulting state. Preserve historical fixtures and explain differences for Android V3 and SwiftUI. |

## Upgrade order

[Decision 0009](decisions/0009-upgrade-and-local-review.md) puts the [.NET 10 upgrade](dotnet-10-plan.md) immediately after the route boundary. Use the [local API and Postman collection](local-api.md) to review response conventions and OpenAPI. Deployment is a separate step.

The upgrade can break the unversioned API if necessary. Preserve the historical examples, document differences and test affected shared behavior as described in [the V2 decision](decisions/0007-api-v2.md).

## V2 response contract

[Issue #57 · JSON and errors](https://github.com/akm0012/BeachBuddy_API/issues/57) applies to `/api/v2` and its subpaths. Android V3 and SwiftUI should read the HTTP status first. For errors, use `code` for decisions and treat `title` and `detail` as display text. The unversioned API keeps its historical formats.

### Successful responses

Use typed DTOs with `Ok`, `CreatedAtAction` or other MVC object results. Send `application/json` with camelCase properties. Keep identifiers opaque on clients. GUIDs are lowercase, hyphenated strings. Represent instants with `DateTimeOffset` and serialize as ISO 8601 UTC with a trailing `Z`. Allow fractional seconds. Include nullable properties as explicit nulls. Use stable camelCase string enums. Clients should tolerate added fields.

The isolated response example starts at 08:00 with a four-hour negative offset and produces this JSON.

```json
{
  "id": "40000000-0000-0000-0000-000000000001",
  "createdAt": "2026-06-01T12:00:00Z",
  "completedAt": null,
  "state": "inProgress"
}
```

Use **204** for successful operations with no representation and **304** only for conditional reads with an unchanged representation. Both have no body or JSON content type. Skip decoding and reuse the cached representation for 304.

### Errors and client actions

V2 errors use [RFC 9457 Problem Details](https://www.rfc-editor.org/rfc/rfc9457.html) with `application/problem+json`. Each response carries a new server-generated `correlationId` of 32 lowercase hexadecimal characters. It identifies one error and grants no access. A 5xx log records the status and this reference without the exception, payload or caller. Keep provider messages, submitted values and stack traces out of responses.

```json
{
  "type": "about:blank",
  "title": "Bad Request",
  "status": 400,
  "code": "validationFailed",
  "correlationId": "0123456789abcdef0123456789abcdef",
  "errors": {
    "itemName": ["Invalid value."],
    "quantity": ["Invalid value."]
  }
}
```

Use only the statuses supported by a given operation. The synthetic scenarios exercise the format without implementing sessions, writes, concurrency controls or rate limits.

| Status | Stable code | Client action |
|---|---|---|
| 400 | `invalidJson` | Correct malformed JSON or incompatible value types. |
| 400 | `validationFailed` | Show `errors` by declared field name. Each value is an array of safe messages. Use `body` for errors that cannot safely identify a field. |
| 400 | `invalidRequest` | Correct another invalid request before resubmitting. |
| 401 | `authenticationRequired` | Establish or renew a session. The response includes `WWW-Authenticate: Bearer` and preserves `no seagulls allowed in v2` in `detail`. |
| 403 | `forbidden` | The caller lacks permission. Stop and explain the restriction. |
| 404 | `notFound` | The route or resource is missing or hidden. Refresh local state if appropriate. |
| 405 | `methodNotAllowed` | Correct the method using `Allow`. |
| 409 | `conflict` | Resolve conflicting state or reuse of a key with a different payload before resubmitting. |
| 412 | `preconditionFailed` | Fetch the current version and confirm the edit again before sending a new precondition. |
| 415 | `unsupportedMediaType` | Send the documented content type. Use `application/json` for JSON bodies. |
| 429 / 503 | `rateLimited` / `serviceUnavailable` | Honor `Retry-After` when supplied. Otherwise use bounded exponential backoff with jitter. |
| 500 | `internalError` | Show a generic failure and keep the correlation ID for support. Verify state before another write. |

For other failures, handle `httpError` or an unfamiliar code by status. Retry only safe or explicitly idempotent operations. If an operation supports idempotency keys, preserve the key and body on retry. A timeout alone cannot establish whether a write committed.

### Implementation and verification

[ApiV2](../../BeachBuddy/V2/ApiV2.cs) handles access, routing and exceptions before a response starts. The [V2 result filter](../../BeachBuddy/V2/V2ResponseAttribute.cs) runs on the V2 base controller, including MVC validation failures. Both paths share [one error writer](../../BeachBuddy/V2/V2Problems.cs). This keeps serializer and model validation settings local to V2. A raw controller error payload is discarded. Extend the safe mapping and [HTTP tests](../../tests/BeachBuddy.IntegrationTests/V2/ResponseTests.cs) together for new failures.

Try [the Postman examples](local-api.md#review-v2-responses) with the isolated host. Its route restrictions run before the API pipeline. An unlisted local path is blocked there. Use the saved missing-resource request to see a V2 404.

## Recommendations for later issues

### [#58](https://github.com/akm0012/BeachBuddy_API/issues/58) · Offline OpenAPI

- Evaluate [ASP.NET Core 10’s OpenAPI generator](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi?view=aspnetcore-10.0) in the isolated host. Its normal build-time export launches the app entry point, which can run migrations and start a timer here.
- Use the default test host without the probe. Include only V2 actions from the API assembly and compare exported method/path pairs against the actual V2 routes. Expect an empty path set until a real resource lands. Use a separate synthetic document to exercise validation in the meantime.
- Pin OpenAPI 3.1 and check nullable fields with both mobile clients. Verify operation IDs, security, headers, response codes, references and [examples against schemas](https://openapi-schema-validator.readthedocs.io/en/latest/validation.html). Include a deliberately mismatched example as a negative test. Generate twice for a byte comparison, then publish the validated JSON from CI with the same command developers run locally. No public docs route is needed.
