# Existing HTTP contract

[Handbook](index.md) · [Notification map](messaging.md) · [Proposed successor](api-next.md)

**Source inventory** — 28 unversioned actions under `/api` and one form webhook. Static file middleware is separate. The [V2 boundary](api-v2-foundation.md) protects eleven operations under `/api/v2` for [sessions](personal-sessions.md), [members](decisions/0010-v2-roster.md) and the [five Beach List operations](beach-list-v2.md#http-operations). The [isolated contract tests](testing.md#android-http-contracts) exercise the eight Android operations using synthetic requests. The route table also includes actions reviewed only in source. Live service behavior remains unverified.

**Legacy access** — `Startup.Configure` checks the shared `AppToken` header, returning 401 text when missing or unequal. It exempts the exact SMS path. The same check protects images under `/StaticFiles`. Both apps also attach the header to profile images. This header grants no V2 access.

**Android column** — Both means both clients call it through a reachable feature. V2 means V3 declares it too but has missing startup or UI wiring. A dash means neither interface declares that operation. The interfaces list eight methods apiece. HTTP outcomes below describe explicit controller success and common failures. Model validation, exceptions, server configuration or downstream errors can change them. JSON names follow the source’s default web serialization and Android mappings.

## HTTP actions

| Method | Route | Input and result | Android | Source |
|---|---|---|---|---|
| GET | `/api/dashboard` | Required lat and lon. 200 aggregate of users with scores, beach conditions, UV and weather. | Both | Dashboard:58 |
| POST | `/api/dashboard/refresh` | No body. Broadcast refresh signal and return 200. No provider-cache eviction. | V2 | Dashboard:118 |
| GET | `/api/dashboard/SystemStatus` | 200 status, dependency checks, errors and Twilio balance. | — | Dashboard:125 |
| DELETE | `/api/dashboard/DeleteDatabase` | **Destructive.** Drops and migrates the database. 200 on return. | — | Dashboard:102 |
| DELETE | `/api/dashboard/StopServer` | **Privileged.** Requests application shutdown and returns 200. | — | Dashboard:111 |
| GET | `/api/weather` | Required lat and lon. 200 OpenWeather projection. | — | Weather:30 |
| GET | `/api/weather/siestaKeyConditions` | 200 mapped beach report. Declared result type differs from returned projection. | — | Weather:24 |
| GET | `/api/weather/currentUV` | Required lat and lon. 200 OpenUV result wrapper. Declared type says weather. | — | Weather:43 |
| GET | `/api/weather/safeExposure/{skinType}/{uvIndex}/{spf}` | Returns a numeric calculation using skin enum 1–6, UV double and SPF integer. The current action divides by UV without guarding zero. [Decision 0006](decisions/0006-api-review.md#coordinates-and-uv) describes the intended validation. | — | Weather:37 |
| GET | `/api/users` | 200 users sorted by first name with scores included. | — | Users:29 |
| GET | `/api/users/{userId}` | 200 single user or 404. Repository does not eagerly include scores here. | — | Users:36 |
| POST | `/api/users/{userId}` | First and last names, skin type. 204 or 404. | — | Users:48 |
| GET | `/api/scores` | 200 score rows ordered by name. | — | Scores:34 |
| POST | `/api/addScore` | Game name. Create zero-win row per current user, broadcast score event, 200. | Both | Scores:63 |
| POST | `/api/updateScore/{scoreId}` | Absolute win count. 204 and score event, 400 negative, 404 unknown. | Both | Scores:41 |
| GET | `/api/requestedItems` | 200 full list ordered by creation ascending with requester. | — | RequestedItem:34 |
| GET | `/api/requestedItems/notCompleted` | 200 open requests only with requester, oldest first on server. | Both | RequestedItem:40 |
| POST | `/api/requestedItems` | Name, count, requester ID. Sets UTC creation and null completion. 200 mapped request, 404 unknown nonempty ID. No push. | — | RequestedItem:46 |
| POST | `/api/requestedItems/{requestedItemId}` | Name, count, completion flag. Returns 200 with row and emits completion event on every update. 404 missing. | Both | RequestedItem:67 |
| DELETE | `/api/requestedItems/{requestedItemId}` | Remove by ID. 204 or 404. No push. | — | RequestedItem:104 |
| GET | `/api/items` | 200 inventory sorted by name. Separate from requests. | — | Items:29 |
| GET | `/api/items/{itemId}` | 200 inventory item or 404. | — | Items:35 |
| POST | `/api/items` | Inventory fields. 201 with location and created DTO. | — | Items:48 |
| POST | `/api/items/{itemId}` | Map inventory fields. 204 or 404. | — | Items:60 |
| DELETE | `/api/items/{itemId}` | Remove inventory record. 204 or 404. | — | Items:76 |
| GET | `/api/devices` | 200 collection of device tokens. No per-member filtering. | — | Device:24 |
| POST | `/api/devices` | Required device token. Insert if absent, 204 for new or known token. | V2 | Device:30 |
| POST | `/api/sunscreenReminder/sunscreenApplied/{userId}` | Queue a replacement reminder pair for user. 200 queued or 404 unknown. Delivery is SMS. | V2 | SunscreenReminder:33 |
| POST | `/twilio/event/sms` | Twilio form fields, media count and indexed metadata. Task with no explicit response body. Replies use the outbound client. | — | TwilioHttp:21 |

Source names above expand to `Controllers/<name>Controller.cs` and `Twilio/TwilioHttpController.cs`. Numbers identify method attributes at the baseline. User, item, request and score route IDs are GUIDs. The webhook and device tokens use different identifiers.

## Data shape and edge cases

| Model | Fields and behavior |
|---|---|
| Location | `LatLonParameters` takes required strings parsed as numbers with latitude −90…90 and longitude −180…180. `LatLonValidationAttribute` conflates some parse errors. Check invariant culture, finite values and ranges. |
| Dashboard | `users`, `beachConditions`, `dashboardUvDto` and `weatherInfo`. Report has `updatedTime`, `flagColor`, `respiratoryIrritation`, `surfHeight`, `surfCondition` and `jellyFishPresent`. Check null report, UV or weather against non-null Kotlin declarations. |
| UV and weather | Raw UV has `result`. Dashboard flattens `uv`, `uv_time`, `uv_max`, `uv_max_time` and `safe_exposure_time.st1…st6`. Weather includes `lat`, `lon`, `current`, `hourly`, `daily`. Epoch seconds coexist with offset timestamps and local cache milliseconds. Weather uses fields such as `feels_like`, `wind_speed` and weather icon arrays. |
| User | `id`, `firstName`, `lastName`, computed `fullName`, numeric `skinType`, `phoneNumber`, `photoUrl` and `scores`. Update requires both names, maximum 50 each. Nested users can carry private fields. No public create/delete route was found. |
| Score | `id`, `userId`, `name` and `winCount`. Creation name required, max 50. Android writes `WinCount`. No first-class game ID, unique game constraint, version check or atomic delta was found. |
| Request | `id`, `name`, `count`, nullable `requestedByUserId` and `requestedByUser`, `isRequestCompleted`, `createdDateTime` and nullable `completedDateTime`. Android expects a populated requester. A newly mapped REST creation is not reloaded with that navigation. Verify response and empty-GUID handling before using it. |
| Inventory | `id`, required `name` up to 50, optional `description` up to 1,500, `count`, `imageUrl`. No native use found. |
| Device and status | `deviceToken` is the whole device DTO. Status returns the system model, including flags, balance and error list. Its declared DTO omits `IsTwilioOk`. |

**Beach List storage** — The unversioned list and SMS queries operate on [legacy rows](decisions/0012-beach-list-storage.md#coexistence-with-the-old-server). A request created or changed through the V2 store is excluded from these queries. The V2 board reads both legacy and V2 rows without claiming them. Phones and shared tablets can [create requests](beach-list-v2.md#two-towels-over-http) through `POST /api/v2/requests` and [check them off](beach-list-v2.md#complete-a-request) through `PUT /api/v2/requests/{id}/completion`. Both modes can [edit or remove](beach-list-v2.md#edit-and-remove-an-open-request) one open item using `PATCH` or `DELETE` on `/api/v2/requests/{id}` with `If-Match`. Removing the item retains its history.

**Write semantics** — Request creation requires a name and declares count required, but an integer can default to zero. The entity has a 50-character name limit missing from the request DTO. The controller skips user validation for an empty GUID even though the DTO uses a non-nullable GUID and the entity has an optional foreign key. For updates, null name and zero count retain old values. Only false → true sets a UTC completion instant. Reopening can leave the old timestamp. The Android request always defaults `isRequestCompleted` to true. Transactions do not encompass outbound notifications. A returned failure after persistence can prompt a duplicate retry.

**Type drift** — Some actions advertise entities, a collection, or an upstream model while mapping a different DTO into `Ok(...)`. Add synthetic response tests before generating client types. Use [proposed contracts](api-next.md) as a design draft only.
