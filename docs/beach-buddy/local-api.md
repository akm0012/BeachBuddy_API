# Run Beach Buddy locally with Postman

[Handbook](index.md) · [Automated tests](testing.md) · [API review policy](decisions/0009-upgrade-and-local-review.md#reviewing-future-endpoints)

## Start the server

Install the [pinned .NET 10 SDK](testing.md#run-the-unit-suite). The first build needs NuGet access. From the repository root on macOS or Linux, run

```sh
./run-local.sh
```

The script selects the SDK under `$HOME/.dotnet/beachbuddy-10` if installed there. With the pinned SDK on your path, the equivalent command on any platform is `dotnet run --project tests/BeachBuddy.Local -c Test --no-launch-profile`.

Leave the terminal open. Visit [http://localhost:30092/](http://localhost:30092/) and check for `"mode":"local"` and six members. This separate host needs no Docker, database setup, credentials or application settings. **Do not run the main BeachBuddy project for this workflow.** Its startup can migrate a database and start a timer.

## Inspect the OpenAPI document

Open [Scalar](http://localhost:30092/docs) or send **OpenAPI · V2 contract** in **Beach Buddy API v2**. In the repository collection the request is under **Documentation**. Expect 200, [OpenAPI JSON](http://localhost:30092/openapi/v2.json) and three passing tests. Look for three operations each under Sessions and Members, plus five operations under BeachList. See [offline export and CI downloads](openapi.md#export-without-running-the-server).

## Repeat sign-ins across folders

Run **Members**, **Shared tablet** and **Authentication** in any order on the same isolated host. Keep requests within each folder in order. You can repeat these folders immediately, including with the same member. Use **No environment** in **Beach Buddy API v2** or **Beach Buddy • Local only** with the repository collection.

Each fresh Postman sign-in generates a verification ID with `{{$guid}}`. The [local verifier](../../tests/BeachBuddy.Local/SyntheticPhoneVerifier.cs) assigns it an unused recent second for that member. Renewal and replay use the original ID. **Authentication 06** and **Shared tablet 07** still return 401, even after another login. [Check the original 30-second collision](testing.md#postman-sign-in-regression).

Use the updated collection and local host together. If a fresh sign-in returns 401, restart `./run-local.sh` from the same revision and check for old scripts using `Date.now()`. Very large bursts can exhaust the available seconds in the five-minute window. Wait for the next second before a fresh sign-in. Normal [Firebase verification rules](personal-sessions.md#sign-in-and-return) are unchanged.

## Try two phones

In **Beach Buddy API v2 → Authentication**, choose **Run folder**, keep requests 01–11 in order and run one iteration with **No environment**. The [repository collection](#send-the-first-request) has the same folder and uses **Beach Buddy • Local only**. Its `bbLocalMember` defaults to 1 and accepts 1–6. Use only the isolated server.

| Steps | What to check |
|---|---|
| 01–03 | Sign in phone A, silently renew its token and sign in phone B. Three 200 responses show one member and two session IDs. Only sign-in returns a proof. |
| 04–08 | Signing out A returns 204. Its old proof and original sign-in each give 401. B still returns 200, then signs out with 204. |
| 09–11 | An unknown member gets 403, an expired token gets 401 and an unavailable verifier gets 503 with a retry delay. |

Expect **11 requests and 23 passing assertions**. Scripts manage the two synthetic sessions. Restart the server only when you want to clear local data.

In Scalar, enter `local-1` as the bearer value and send `POST /api/v2/sessions` with `mode` set to `personal` and no session proof. Copy the returned `sessionProof` into the session proof authorization field. Use both credentials to check and end the session at `/api/v2/sessions/current`. The fixed alias represents one verification per server start. Restart to repeat. These synthetic tokens work only with the isolated [phone verifier](../../tests/BeachBuddy.Local/SyntheticPhoneVerifier.cs). See [personal and shared sessions](personal-sessions.md) for client behavior and recovery.

## Try a shared tablet

In **Beach Buddy API v2 → Shared tablet**, choose **Run folder** with **No environment** and run 01–12 in order for one iteration. The repository collection uses **Beach Buddy • Local only**. Expect **12 requests and 24 passing assertions**, including the deliberate denials. The scripts simulate separate verifications for the same member.

| Steps | What to check |
|---|---|
| 01–03 | The phone signs in as `personal`. The tablet signs in as `shared` and renews. All three return 200. Compare the same member ID, different session IDs and five tablet capabilities. |
| 04–06 | Reading and completing pass the permission check with 204. Private settings return 403 `forbidden`. These checks use the local smoke probe and leave the list untouched. |
| 07–10 | Reusing the tablet verification for personal access returns 401. Signing out the tablet returns 204. It now gets 401 while the phone still gets 200. |
| 11–12 | An unknown mode gives 400 `invalidRequest`. Signing out the phone returns 204. |

In [Scalar](http://localhost:30092/docs), use `local-2` as a fresh bearer value with `mode` set to `shared` and no proof at sign-in. Check the returned permissions, then supply that proof and bearer together to check or end the session. Each fixed alias is single-use for sign-in per server start.

## Try the roster and photos

In **Beach Buddy API v2 → Members**, run the folder once in order with **No environment**. The repository collection uses **Beach Buddy • Local only**. Expect **12 requests and 24 passing assertions**. Use the default synthetic member 1 for the saved examples.

| Steps | Expected result |
|---|---|
| 01–03 | Personal sign-in, `/me` and `/members` return 200. Member 1 signs in as “Member 6” and sorts last. Each roster entry has only `id`, `displayName` and `photoUrl`. |
| 04–05 | View the synthetic sun and waves as a 200 JPEG. The next request deliberately asks for a missing photo. A 404 `notFound` tells the app to show an initial. |
| 06–08 | Sign in on a tablet. The caller has five shared capabilities. The same six members appear in the same order. |
| 09–12 | An unknown member gets 403. Sign out the tablet with 204, confirm its photo request gets 401 and end the phone session with 204. |

To see the image manually, send 01, then 04 before signing out. For a clean rerun, restart the isolated host. In [Scalar](http://localhost:30092/docs/#tag/members), use the [two credentials from sign-in](#try-two-phones) to test the three reads. See [member fields and startup guidance](decisions/0010-v2-roster.md).

## Read the Beach List board

Start a fresh isolated host. In **Beach Buddy API v2 → Beach List**, choose **Run folder**, **No environment**, requests **01–09** in order and one iteration. The repository collection uses **Beach Buddy • Local only**. Expect **9 requests and 21 passing assertions**. You can also send the requests individually in order to inspect the responses.

| Requests | Expected behavior |
|---|---|
| 01 and 02 | The phone signs in and reads `GET /api/v2/requests?view=board`. Expect 200. Ice and Towels are open, newest first. Beach chair is in Completed Today. The old data has no completing member and no V2 events, so `completedBy` is null and `revision` is 0. |
| 03 and 04 | Reuse the saved ETag for a bodyless 304, then send a stale tag for a fresh 200. Both responses carry `Cache-Control: private, no-cache`. |
| 05 and 06 | A shared tablet signs in separately and sees the same board and tag. |
| 07–09 | An unsupported view returns 400, a missing proof returns 401 even with a matching tag, and a nonmember gets 403. |

The two-towel saved example shows a later V2 sequence. The local host seeds the chair’s completion at startup. Restart after Eastern midnight or before repeating a full run. No board read writes a request or sends a notification. [Mobile cache replacement and day rollover](beach-list-v2.md#refresh-and-local-storage) use the server’s day bounds.

## Create a Beach List request

Start a fresh `./run-local.sh` session. In **Beach Buddy API v2 → Beach List Create**, select **No environment** and **Run folder** once in order. Expect **14 requests and 32 passing assertions**. For the repository collection, use **Beach Buddy • Local only**. To inspect the bodies by hand, send 01–14 in order on a fresh host.

| Requests | What to look for |
|---|---|
| 01–04 | Sign in on the phone and save the board tag at revision 0. A missing key gives 400 `invalidRequest`. Blank name and quantity 100 give 400 `validationFailed` with both fields. |
| 05–08 | Create **Towels × 2** as Member 6 and simulate a lost response. Both sends return 201 with the same ID, time, `Location` and `ETag: "1"`. Changing the quantity with that key gives 409. The old board tag now yields 200 and revision 1. |
| 09–11 | Sign in on the shared tablet. Supplying a requester gives 403. Omitting the session proof gives 401. |
| 12–14 | Create **Ice** as Member 5. Retry with trimmed text and an explicit 1. Both 201 responses match. The phone sees revision 2 and one copy of each new ID. |

The local board already has Ice and Towels. Expect **four open rows** after step 14. Compare IDs when checking for duplicates. The saved mobile examples omit the legacy rows. Each sign-in prepares one new key for the walkthrough. A real client [saves the key with its submission](beach-list-v2.md#retries-and-conflicts). The local notification count stays unchanged because the two pending events are stored without delivery. Restart the host before repeating or running the read-only board folder.

## Complete a Beach List request

Start a fresh `./run-local.sh` session. In **Beach Buddy API v2 → Beach List Complete**, select **No environment** and **Run folder** once with requests **01–17** in order. Expect **17 requests and 34 passing assertions**. Use **Beach Buddy • Local only** for the repository collection. The folder creates its own requests and saves their IDs and observed versions.

| Requests | What to check |
|---|---|
| 01–04 | The phone requests two towels, reads the open board and saves its tag. The tablet signs in separately. |
| 05–09 | A missing version gives 400, a mismatched version gives 412, missing proof gives 401, choosing a completer gives 403 and an unknown ID gives 404. The board stays unchanged. |
| 10–11 | The tablet checks off the towels. Expect 200 with Member 6 as requester, Member 5 as completer, UTC time and version 2. The phone sees one new board revision and the item in Completed Today. |
| 12–14 | Both devices repeat the check-off with version 1. Compare both 200 bodies to step 10. The same completion time and member remain. A conditional board read returns 304 with no body. |
| 15–17 | The tablet requests two more towels with a new ID. The phone checks them off. The tablet sees two separate completed requests with opposite credits. |

Compare IDs because the host also seeds a legacy Towels row. No notification is sent. The [SQL Server tests](testing.md#beach-list-persistence) exercise simultaneous submissions. Restart the host to reset all changes before repeating the walkthrough.

## Edit and remove a Beach List request

Start a fresh `./run-local.sh` session. Open **Beach Buddy API v2 → Beach List Edit & Delete** in Postman Desktop, select **No environment** and **Run folder** once in order. Expect **18 requests and 36 passing assertions**. For the repository collection select **Beach Buddy • Local only**. To walk through the conflict yourself, send requests 01–14 in order and inspect the refreshed item before sending 15–18.

| Requests | What to check |
|---|---|
| 01–05 | Sign in on a phone and shared tablet. Both request ice. Each receives a distinct ID at version 1. The legacy ice row stays separate. |
| 06–09 | A missing tag and invalid fields give 400, an identity override gives 403 and changing the completed chair gives 409. |
| 10–12 | The phone edits the tablet’s request. Expect 200 with Ice × 2, Member 5 as requester and `ETag: "2"`. Repeating the old edit gives 412. An unchanged edit at version 2 returns 200 without another revision. |
| 13–14 | The tablet’s stale removal gets 412. Refresh to see the revised quantity and one new board revision. |
| 15–18 | Missing session proof gives 401. Confirm removal of the reviewed item for an empty 204. A repeat gives 404. The phone sees one more revision and its separate request is unchanged. |

Only the synthetic request created at step 03 is targeted for removal. The folder checks that the simulated notification count stays unchanged. Restart the host to reset the board. See the [HTTP examples](beach-list-v2.md#edit-and-remove-an-open-request) and [concurrent SQL Server tests](testing.md#beach-list-persistence).

## Beach List end-to-end

Start a fresh `./run-local.sh` session. In **Beach Buddy API v2 → Beach List End-to-End**, select **No environment** and choose **Run folder** once in order. For the repository collection select **Beach Buddy • Local only**. Expect **23 requests and 46 passing assertions**. To step through manually, start with 01 and keep the order so each simulated client has its own credentials and board tag.

| Steps | What to look for |
|---|---|
| 01–04 | Phone A signs in as Member 4, the shared tablet as Member 3 and phone B as Member 2. Phone B saves the board and skips the next two changes. |
| 05–07 | Phone A requests **Towels × 2** and resends the same key and body after a simulated lost response. Compare the two 201 responses. The tablet sees one new request with that ID. |
| 08–11 | The tablet checks it off twice. Both 200 responses keep the first timestamp and credit Member 3. Both phones see that completion after refreshing. Phone B’s saved tag lets it recover both missed changes in one read. |
| 12–15 | The tablet requests **Ice**. Both phones see quantity 1. Phone B changes it to 2. The tablet’s signed-in member stays the requester. |
| 16–19 | Phone A’s stale check-off returns **412**. Review the revised quantity in 17, then confirm it in 18. The tablet’s check-off in 19 returns the same 200 result and keeps Member 4’s credit. |
| 20–23 | All three clients see both completions, the same board tag and exactly five new revisions. The final conditional read returns **304** with an empty body. |

The host includes older rows. Compare IDs and the change from the starting revision. Saved examples show just this workflow. Each step checks that the simulated notification count stays unchanged. Restart the host for a clean run or if you cross Eastern midnight during the walkthrough.

The [automated workflows](testing.md#beach-list-workflows) control time, expire a token, interrupt a commit and race check-offs. These cases run independently of the sequential Postman folder.

## Review V2 responses

In Andrew’s **Beach Buddy API v2** collection, open **Responses and errors** and choose **Send**. The desktop requests use localhost and synthetic callers directly. No environment selection is needed. For a fresh checkout, import the files below, select **Beach Buddy • Local only** and use the **V2** folder. Both sets of examples work in any order without changing data or sending notifications.

| Try | What to check |
|---|---|
| **200 · JSON fields and UTC time** | `createdAt` ends in `Z`, `completedAt` is null and `state` is `inProgress`. |
| **204 · Valid input, no content** and **304 · Not modified** | Empty response, with no JSON to decode. |
| **400 · Invalid fields** and **400 · Malformed JSON** | Compare `validationFailed` and its two field errors with `invalidJson`. |
| **401 · No session** and **403 · Access denied** | Only 401 includes the Bearer challenge. Both have a code and correlation ID. |
| **404**, **409**, **412** and **415** | Compare the [error codes and client actions](api-v2-foundation.md#errors-and-client-actions). |
| **429**, **500** and **503** | 429 and 503 give a retry delay. The simulated 500 hides internal details. Send twice to see different correlation IDs. |

Inspect **Test Results** as well as **Body** and **Headers**. A deliberate error status should still have passing tests. For subsequent API changes, follow the [pre-merge review steps](decisions/0009-upgrade-and-local-review.md#reviewing-future-endpoints).

## Send the first request

1. In Postman Desktop, choose **Import** and select both the [collection](../../postman/BeachBuddy.Local.postman_collection.json) and [environment](../../postman/BeachBuddy.Local.postman_environment.json) from the repository's `postman/` folder. Keep them local. You can leave any previous collection untouched.
2. Select **Beach Buddy • Local only** as the environment. The defaults are ready to use. Keep `baseUrl` at `http://localhost:30092`. The collection skips requests to other destinations and disables redirects.
3. Open **Beach Buddy • Local API → Legacy → Read the six starting scores** and click **Send**. Expect 200 and six Volley scores. The target's score starts at 6. Inspect **Body**, **Headers** and **Test Results**.
4. Send **Set the first score to zero**. Expect 204 with an empty body. Look for `ScoreUpdated` in the terminal or the `X-Local-Event` response header. **Read back zero and one event** verifies the new score and an `X-Local-Event-Count` of 1.

To check the same read without Postman, run this in a second terminal.

```sh
curl --noproxy '*' -i -H 'AppToken: local' http://localhost:30092/api/scores
```

## Reset and run the collection

Press **Ctrl+C** in the server terminal, then rerun `./run-local.sh`. Each start creates a fresh in-memory SQLite database and clears simulated events. All clients on this machine share the session. There is no reset endpoint.

On a fresh start, choose **Run collection** with all folders in the saved order for one iteration. Expect **139 requests and 312 passing assertions** in the repository collection. The error cases are deliberate. Restart before another full run to restore scores, requests and event counts. The [three sign-in folders](#repeat-sign-ins-across-folders) need no reset.

| Folder | What to look for |
|---|---|
| Legacy | The write changes the target identified by `scoreId` and `targetUserId`. A negative count returns 400 and `unknownScoreId` returns 404. Neither changes the score or adds another event. The open Beach List returns Towels, then Ice. |
| V2 | `GET /api/v2/smoke` without a caller or with legacy access alone returns 401, a Bearer challenge and Problem Details. `X-Local-Caller` set to `denied` gives 403. The default `caller` value `member` gives 200 and `{"version":2}`. |
| Documentation | The OpenAPI contract describes only mobile V2 operations, their credentials and the shared error format. |
| Authentication | Two independent phone sessions and three expected error cases. |
| Shared tablet | Independent phone and tablet sessions, permission checks and revocation. |
| Members | Caller, roster, JPEG, missing photo and denied reads on both devices. |
| Beach List | Phone and tablet board reads, matching and stale tags, invalid view and denied sessions. |
| Beach List Create | Create from both devices, replay the original results, reject conflicting input and verify two revisions on the board. |
| Beach List Complete | Check off an item, repeat from both devices, verify an unchanged board and complete a separate request for the same item. |
| Beach List Edit & Delete | Edit one ice request, handle a stale removal and verify the other request survives. |
| Beach List End-to-End | [Follow two phones and a shared tablet](#beach-list-end-to-end) through retries, a missed update and completion in both directions. |

Legacy requests send `AppToken` using `legacyAccess` set to `local`. These selectors work only on this host. Keep the caller separate from the target when experimenting. Use only synthetic values and keep any changes local. The V2 probe is excluded from the mobile API.

## What is available

The [local host](../../tests/BeachBuddy.Local/LocalApi.cs) runs the real middleware, controllers, mappings and repository with [isolated services](../../tests/BeachBuddy.Local/IsolatedApi.cs). It records notifications in memory and supplies fixed provider results. There are no migrations, workers or live deliveries.

| Method | Allowed API paths |
|---|---|
| GET | `/api/users`, `/api/scores`, `/api/requestedItems`, `/api/requestedItems/notCompleted`, `/api/dashboard?lat=10&lon=-20`, `/api/v2/smoke`, `/api/v2/smoke/response`, `/api/v2/sessions/current`, `/api/v2/me`, `/api/v2/members`, `/api/v2/members/{id}/photo`, `/api/v2/requests?view=board` |
| POST | `/api/updateScore/{scoreId}`, `/api/requestedItems`, `/api/requestedItems/{requestedItemId}`, `/api/v2/smoke/validate`, `/api/v2/sessions`, `/api/v2/requests` |
| PUT | `/api/v2/requests/{id}/completion` |
| PATCH | `/api/v2/requests/{id}` |
| DELETE | `/api/v2/sessions/current`, `/api/v2/requests/{id}` |

The local host also serves the startup banner, Scalar at `/docs` with its bundled assets and `/openapi/v2.json` via GET after checking the host. Other requests return 404, including webhooks and management routes. For a legacy comparison, reset, send the corresponding request, then compare the status, content type, headers, body and resulting state with its saved synthetic example and [Android contracts](testing.md#android-http-contracts). Record intentional differences in the endpoint PR.

## Troubleshooting

- **No connection** — Check the startup message, use HTTP on the same machine and bypass proxies for localhost. If port 30092 is busy, stop your earlier session before starting another. Verify the local banner before writing.
- **Launcher refuses settings** — Start in a clean shell without arguments, URL or port overrides, Kestrel endpoints, connection strings, `DATABASE_URL`, `BEACHBUDDY_TEST_DATABASE` or `BEACHBUDDY_SESSION_DATABASE`. The local host always uses SQLite.
- **Skipped requests or a legacy 401** — Reselect the local environment and check its defaults. Use the desktop app with local requests enabled.
- **Score or event count differs** — Restore the environment defaults and restart the host. Reimporting the collection alone leaves the current database running.
