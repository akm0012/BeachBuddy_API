# Beach Buddy Lookout

[Handbook](index.md) · [Local API and Postman](local-api.md) · [Mobile contract](mobile-api-v2.md)

Lookout starts an isolated Beach Buddy API on your Mac. Make a request from a phone, check it off from a tablet, then see what each client did in the same window. Everything lives in a disposable SQLite database with six synthetic members. **Local** is the only active environment. **Prod** shows a coming-soon message and leaves Local selected. There is no production address or credential field.

## Build and open

Use macOS 14 or later with Swift 6, the macOS SDK, and the [pinned .NET 10 SDK](testing.md#run-the-unit-suite). Install .NET in a standard location or under `$HOME/.dotnet/beachbuddy-10`. The first build needs NuGet access. Docker, Firebase setup and application credentials are unnecessary.

From the API checkout, run

```sh
./run-lookout.sh
```

The script builds and locally signs `artifacts/Beach Buddy Lookout.app`. Double-click that app for subsequent launches. Keep the ASP.NET Core 10 runtime installed. After changing branches or updating the API, quit Lookout and run the script again to package the new code.

Wait for **Local API online**. If another process owns port 30092, Lookout stays offline. Stop your other local launcher and click **Try again**. Lookout never attaches to an existing listener.

## Try the first two clients

1. Choose **Reset sandbox → Beach day**. Expect two open requests, one legacy completion and revision 0.
2. In **Beach List**, select **Member 1 → Phone**. Choose **New request** (⌘N), enter `Beach ball` and set quantity to 2. Inspect the item JSON. The requester is Member 1 and the version is 1.
3. In **Toolbox**, replay that create. The second 201 keeps the same request, one receipt and revision 1.
4. Back in **Beach List**, choose **Member 2 → Tablet** and complete the request. Check that the row moves to **Completed today**, keeps Member 1 as requester and credits Member 2 with completion. **Board JSON** shows the current V2 projection.
5. In **Activity**, compare the HTTP calls with the two list events. Select a request to see the method, path, status, duration and caller when available. The HTTP and event views each show the latest 100 entries. Headers, query strings and bodies stay out of the trace.
6. In **Sessions**, revoke just the tablet session. Its next authenticated client call returns 401. Lookout signs in again on its next action. A separate client must obtain a fresh synthetic sign-in.

Use ⌘1 through ⌘5 to switch screens, ⌘R to refresh and ⌘K for connection details. Board changes from other clients appear automatically. The JSON inspector takes a snapshot when opened. Reopen it to see a later change.

## Connect another client

Keep Lookout open. Use synthetic data only and restrict any cleartext HTTP exceptions to debug builds.

| Client | Setup |
|---|---|
| Postman | Follow the [local walkthrough](local-api.md). Use the collection from the same revision as the bundled host and disable redirects. Reset to **Beach day** before a full run. |
| Scalar | Choose **Scalar docs** for the [local reference](http://localhost:30092/docs). Only mobile operations appear in the contract. |
| iOS Simulator | Use `http://localhost:30092` as the base URL and the existing `/api/v2` paths. |
| Android emulator or USB-connected debug device | With one authorized device selected, run `adb reverse tcp:30092 tcp:30092`, then use the same localhost URL. Remove the forwarding with `adb reverse --remove tcp:30092` when done. |

For a manual session, copy the alias shown beside a synthetic member in **Crew & scores**. Alias numbers and display names differ. Send it as a bearer value to `POST /api/v2/sessions?mode=personal` or use `mode=shared` for a tablet. Send no body or session proof on this call. For subsequent calls supply the bearer and the returned proof in `X-Beach-Session`. Keep proofs private. Fixed aliases are single-use per sandbox and must be exchanged within the five-minute sign-in window. Reset if an alias has expired. See [personal and shared sessions](personal-sessions.md).

## Reproduce an edge case

- **Toolbox → V2 network** adds 1.2 seconds per allowed V2 request or returns 503 with a 30-second retry hint. Select **Normal** to recover. Local inspection, reset and documentation remain available.
- **Beach clock** advances the list to 12:01 AM Eastern on the next day. Open requests remain. Earlier completions leave the current board. Only the list clock changes, so authentication keeps real time. Returning to real time preserves writes made in the simulated future.
- **Replay a create** reuses the last Lookout submission's original caller, key and body. A previously failed create can succeed. A saved create replays the original result for 24 hours of list time.
- **Crew & scores** updates Volley wins through the legacy score endpoint. Lookout counts the simulated notifications. V2 list events are separate and stay pending.
- **Reset sandbox** requires confirmation. **High tide** provides seven open requests, three completions, duplicate names and a quantity of 99. **Clean slate** starts with an empty board. All presets recreate the roster and scores, discard sessions and activity, clear simulations and restore real time. Sign in again from external clients.
- **Quit** or close the window to stop the owned server and discard its data. The Mac app has no LAN mode.

## Verify a build

Quit Lookout and free port 30092 before running the packaged test.

```sh
./run-lookout.sh --build-only
LOOKOUT_TEST_APP=1 swift test --package-path tools/Lookout
BEACHBUDDY_TEST_DATABASE=sqlite dotnet test tests/BeachBuddy.IntegrationTests -c Test --filter 'FullyQualifiedName~LookoutTests'
```

The [Mac workflow](../../.github/workflows/lookout.yml) signs and verifies the bundle, then exercises the Swift models and the bundled server together. The [API suites](testing.md) cover isolation, redaction, real HTTP changes, session revocation, reset and port conflicts. For a visual check, run the walkthrough above and select **Prod**. Lookout should stay on Local without creating any traffic.

The [Swift app](../../tools/Lookout) talks to the [isolated host](../../tests/BeachBuddy.Local/Lookout) through inherited input and output pipes. Reads and private controls share the host’s SQLite lock. Phone, tablet and score writes use the real loopback HTTP routes with redirects and proxies disabled. The app build excludes the normal startup program, migrations, personal seed data and app settings. No HTTP management endpoints, startup migrations, reminder worker or real delivery services are enabled.
