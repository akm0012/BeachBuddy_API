# Beach Buddy API V2 reference

[Handbook](index.md) · [Local API and Postman](local-api.md) · [JSON and errors](api-v2-foundation.md#v2-response-contract)

## Inspect the current contract

Run `./run-local.sh` and open [Scalar](http://localhost:30092/docs) in a browser. The page, scripts and [OpenAPI 3.1 JSON](http://localhost:30092/openapi/v2.json) come from the loopback server. No login or token is needed to read them. Restart after changing code.

Look for three [session operations](personal-sessions.md). Sign-in takes a bearer token and an optional `mode` query parameter. The default is `personal`. The examples show `shared` and five Beach List capabilities. An invalid mode returns 400. Checking or ending a session requires both the bearer token and `X-Beach-Session`. Inspect the typed success examples and shared `V2Problem` responses for 401, 403 and 503. Try [two phones](local-api.md#try-two-phones) or [a phone and tablet](local-api.md#try-a-shared-tablet) locally. The local probes, legacy controllers, management operations and documentation routes stay out of the mobile contract.

Under **Members**, switch the **Show the signed-in member** example between **Personal phone** and **Shared tablet**. Check the roster array, nullable photo path and binary JPEG response with a 404 example. All three reads require both credentials. [Run the same cases in Postman](local-api.md#try-the-roster-and-photos).

Under **BeachList → Read the Beach List board**, check the required `view=board`, optional `If-None-Match`, two credentials and 200, 304, 400, 401, 403 and 503 responses. Switch from **After two missed changes** to **Next morning, same revision**. Ice stays open, yesterday’s towels disappear and the day bounds advance. All four board examples come from the [mobile fixtures](examples/v2/beach-list). [Run the board in Postman](local-api.md#read-the-beach-list-board) to see the actual ETag and an empty 304.

Under **BeachList → Create a Beach List request**, compare **Phone requests two towels** with **Tablet omits quantity**. Both need a single `Idempotency-Key` and both credentials. Expand **201 → Headers** for the item location and strong version tag. Compare a 400 with field errors to a 409 for a changed submission. [Run both examples and their retries in Postman](local-api.md#create-a-beach-list-request). Use a fresh key for each new submission when experimenting in Scalar.

Under **BeachList → Complete a Beach List request**, inspect the bodyless PUT with both credentials and `X-Beach-Item-Version: 1`. The 200 example credits Member 5 and keeps Member 6 as requester. Compare 412 for a stale open item with 404 for a missing item. To try it locally, use an ID and version from the current board. [The Postman walkthrough](local-api.md#complete-a-beach-list-request) supplies both automatically.

Under **BeachList → Edit an open Beach List request**, inspect `If-Match: "1"` and the quantity-only body. The 200 example keeps the requester and returns version 2. **Remove an open Beach List request** uses `If-Match: "2"` and returns an empty 204. The example ID is illustrative. [Run the Postman folder](local-api.md#edit-and-remove-a-beach-list-request) to create two temporary IDs, see a stale removal return 412, confirm the new quantity and remove just one.

In Andrew’s **Beach Buddy API v2** Postman collection, send **OpenAPI · V2 contract**. For the [repository collection](local-api.md#send-the-first-request), select **Beach Buddy • Local only** and open **Documentation**. Expect 200, the JSON above and three passing tests. The request is read-only and needs no reset.

To work from a snapshot in Postman, choose **Import** and select the exported JSON file. Keep any generated collection separate from the hand-written examples and assertions. Use **Authentication** in the hand-written collection for the two-device workflow. The server URL is relative. For local requests use `http://localhost:30092` and only the routes enabled in the [local host](local-api.md#what-is-available).

## Export without running the server

From the repository root with the [pinned SDK](testing.md#run-the-unit-suite), run

```sh
./run-local.sh --export-openapi
```

The command writes `artifacts/beach-buddy-v2.json` after validation. The output is ignored by Git. The first build needs NuGet access. After restoring and building the solution in the Test configuration, use the same offline command as CI on any platform.

```sh
dotnet run --project tests/BeachBuddy.Local -c Test --no-build --no-launch-profile -- --export-openapi
```

The [generator](../../tests/BeachBuddy.Local/OpenApi/V2Contract.cs) loads MVC metadata from the API assembly in an isolated application. It never starts the application, opens a listener or database, or runs migrations, timers or providers. No Docker, account or application configuration is needed for export.

For Android V3 and SwiftUI, choose the **API tests** run for the desired pull request revision in GitHub Actions. Under **Artifacts**, download **beach-buddy-v2-openapi** and extract `beach-buddy-v2.json`. The integration job exports twice, compares the bytes and uploads the validated file. Match the run to the commit under review. Regenerate locally if the artifact has expired.

## Adding a mobile operation

- Derive the controller from `ApiV2Controller` in the API assembly. Give each method a unique, stable operation ID. The [checks](../../tests/BeachBuddy.Local/OpenApi/ContractChecks.cs) compare method and path pairs with mapped routes independently of API Explorer. Hiding a mobile action from the explorer fails the check.
- Declare the supported statuses, typed request and response schemas and nullable fields. Supply a synthetic `example` or named `examples` for each JSON body and a sample for each relevant response header. Add metadata in the local generator when MVC cannot infer it. Include a 2xx response. Leave 204 and 304 bodyless.
- The document declares bearer access. Require the installation proof alongside it on protected operations and supply shared 401, 403 and 503 responses. Use `application/problem+json`, the shared `V2Problem` reference and a matching status for failures. Check `Location`, `ETag`, `WWW-Authenticate`, `Allow` and `Retry-After` for the corresponding statuses.
- Run the [V2 suite](testing.md#v2-route-boundary). The [negative tests](../../tests/BeachBuddy.IntegrationTests/V2/ContractTests.cs) change the route inventory, schema, example, status, challenge, security or nullability in memory. Add HTTP tests for the actual responses, update [Postman](decisions/0009-upgrade-and-local-review.md#reviewing-future-endpoints) and review Scalar before merge.
