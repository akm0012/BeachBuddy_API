# Current system architecture

[Handbook](index.md) · [HTTP inventory](api-current.md) · [Messaging](messaging.md) · [Review backlog](risks.md)

## Runtime paths found in source

~~~text
V2 views or V3 Compose  →  ViewModel  →  repositories  →  Retrofit / OkHttp
          ↑                                   ↕                  ↓
          └──────── observable state ────── Room           ASP.NET Core
                                                                ├─ EF Core → SQL Server
Text → Twilio webhook → command handler ────────────────────────┤
                                                                ├─ weather, UV and beach providers
Android handler ← FCM ← Firebase Admin ← selected mutations ───┤
Phone ← SMS ← Twilio service ← in-memory timer ← reminder start ┘
~~~

Read the arrows as source relationships. V3’s custom FCM handler is incomplete. Only the server calls Twilio. Neither app calls the weather providers for dashboard data directly, although weather icons and geocoding have separate client paths.

## Android V2 reference

- Groovy Gradle, Kotlin, SDK 23 minimum and 30 target, AppCompat activities, fragments, XML view binding, Navigation, RecyclerView/FlexibleAdapter, Material dialogs, Glide, Joda-Time, Hilt, coroutines, Room, LiveData and one-shot events. `BeachBuddyApplication` sets up Timber in debug, a notification channel and Hilt worker factory.
- `MainActivity` wires Dashboard and Beach List with a badge. `MainActivityViewModel` starts phone registration and periodic pruning. `TvActivity` hides the action bar and shares the navigation graph without the bottom bar. `BaseActivity` applies dark-mode changes. `DashboardFragment` binds the cards, settings, member actions and item dialog.
- V2 has a pull-request test workflow. The meaningful unit coverage found centers on `SunsetTimerViewModelTest`. The remaining sample unit and instrumentation tests do not establish end-to-end behavior.

## Android V3 development target

| Layer | Confirmed implementation |
|---|---|
| Build | Single `app` module, Kotlin DSL and `gradle/libs.versions.toml`. AGP 8.9.2, Kotlin 2.1.0, KSP 2.1.0-1.0.29, Java and Kotlin target 11, SDK 26 minimum and 35 compile/target. Room compiler is listed for annotationProcessor and KSP. |
| UI | Single edge-to-edge `ComponentActivity`, Compose BOM 2024.09.00, Material 3, Navigation Compose 2.7.7, ConstraintLayout Compose, reusable cards, Coil 2.6.0, phone/tablet previews. `BeachBuddyTheme` follows system and dynamic colors. |
| State | Hilt 2.56.1 and navigation view models. Composable screen boundaries collect StateFlow with lifecycle awareness. Data and callbacks flow into presentation functions. `DashboardViewModel` combines five streams. `RequestedItemViewModel` exposes loading/error state. `ScoreManagementViewModel` transforms and sorts Room data. |
| Storage | Room 2.7.1 database v1, schema export disabled, nine entities, three DAOs. `UserDao` owns users, scores and requests. `WeatherDao` owns weather, UV, forecasts and sun times. `BeachConditionsDao` owns the report. Replacement upserts and observable queries feed the UI. No migration strategy found. |
| HTTP | Retrofit 2.11, OkHttp 4.12, Gson, debug body logging, network error and shared header interceptors. `ApiService` wraps an eight-method interface. `NetworkModule` fixes a tunnel base URL. `ProfilePhoto` adds the credential separately. `ErrorInterceptor` translates DNS, timeout and non-success responses to IO errors. |
| Supporting libraries | `java.time`, Timber 5, Firebase BOM 33.13.0, Messaging, Crashlytics, Analytics and Remote Config dependencies. A dependency does not demonstrate active product use. Firebase configuration and local properties are ignored. |
| Tests | Nine sunset state cases in `SunsetCountdownUiStateTest` plus sample tests. No substantive repository, integration, push or Compose interaction suite and no tracked V3 CI workflow found. |

**Data path** — Dashboard startup fetches the aggregate. `DashboardRepository` starts eight asynchronous transformations and writes sections separately. Users and scores join through `UserWithScores`. The weather model zips current weather, report and UV, requiring all three, then combines with reverse geocoding. Successive writes can temporarily mix refreshes. A failed section or geocoder can stall otherwise valid data. Hourly/daily slots are keyed by index. Fewer rows can leave old slots. A partial roster refresh can leave removed scores, although V3 clears all scores for an empty mapped set.

**List path** — Both repositories launch an unscoped refresh when creating the list stream. They fetch open requests, upsert them, then remove open local rows missing from that response. A successful local completion saves the returned completed object. The cache supplies today’s history through a local date range. The server has a full collection read, but neither client uses it. A completed-by-another-device row simply disappears from the open set.

**Score path** — The view model computes a replacement count. `ScoreRepository` reads the current row, writes locally, then posts the count and rolls back on exceptions. Adding a game triggers a dashboard fetch. In V3 the resulting leaderboard sorts on `maxScore()` while the row sums all scores.

**Upgrade concern** — Application IDs differ, `com.andrewkingmarshall.beachbuddy2` and `com.andrew.beachbuddy`. Plan V3 as a separate installation unless a distribution decision changes that. Verify package ownership, signing, Firebase registration, duplicate installs and how users transition. Server-backed recovery matters for local-only completion history.

### Legacy UV calculations to characterize

The following describes existing code for regression tests only. It has no established medical validity in this review. V2 `CurrentUvViewModel` and V3 `CurrentUVUiState` multiply provider UV by a cloud factor and round to two decimals. Effective factors for 0–20%, 21–70%, 71–90% and 91–100% are 1.00, 0.89, 0.73 and 0.31. The source ranges overlap at 70%, where the first matching branch wins. Both clients calculate a minute estimate using `round(200 × skinFactor / (3 × adjustedUV))`. Factors for the six types are 2.5, 3, 4, 5, 8 and 15. V2 shows infinity at zero. V3 displays a capped 10h+ label for zero and long durations. Its headline UV is separately hard-coded.

The API’s `Enums/Extensions.cs` uses an additional SPF multiplier and the supplied UV, with no equivalent cloud adjustment in that method. Neither Retrofit interface calls that route. Both clients also store upstream exposure values. Test differences explicitly and use the Android calculation as the [accepted V1 baseline](decisions/0001-v1-scope.md). Preserve numeric results while checking labels, absent inputs and rounding.

## .NET backend

- [BeachBuddy.csproj](../../BeachBuddy/BeachBuddy.csproj) targets `net10.0` with EF Core SQL Server and Tools 10.0.16, AutoMapper DI 6.1.1, FirebaseAdmin 3.2.0, Newtonsoft.Json 13.0.4, Twilio 5.43.0 and Twilio.AspNet.Core 5.33.1. The [upgrade record](dotnet-10-plan.md) covers the isolated build and outstanding release checks.
- `Program.cs` sets a local Google credential path, creates the host, runs EF migrations and logs and continues on failure. `Startup.cs` registers controllers, mapping, scoped repositories, HTTP clients, Firebase, the singleton queue, hosted timer, memory cache and SQL Server. Production exception handling returns plain text. The shared-token middleware runs before static files and controllers. See [access concerns](risks.md).
- `BeachBuddyContext` defines five tables and seeds six user profiles and four inventory items. Fifteen EF migrations plus designers and a snapshot are tracked. The schema has no persisted reminders, household, member sessions or notification outbox. The repository uses async EF queries and explicit saves. Avoid treating seed counts as production counts.
- `Users` have GUIDs, names, skin type, phone and photo path. `Scores` belong to a user. A game is a repeated name in user score rows. `RequestedItems` have optional requester, count, completion state and creation/completion instants. `Items` is a distinct inventory with description and image. `Devices` uses the token as its sole key and field. Photos are served from `MyStaticFiles/images` behind the header check.

### External reads

| Source | Usage | Cache and failure behavior |
|---|---|---|
| OpenWeather One Call 3.0 | Coordinates, imperial units, current/hourly/daily weather and sun times | One minute by request URI. Non-success may return null. Clients fetch icons by code. |
| OpenUV | Current and maximum UV, times and six nullable exposure values | 30 minutes by request URI. A per-coordinate memory cache does not enforce an account-wide quota. |
| VisitBeaches GraphQL | Fixed beach ID 2. Selects first of last three reports and hard-coded category/parameter indexes | 15 minutes under one key. Shape changes can yield null or mislabeled data. `GetBeachConditionsOld` retains older HTML parsing, with no current caller found. |
| Firebase Admin and Twilio | Device multicast, inbound commands, outbound replies, timed reminders and account balance | See [messaging inventory](messaging.md). |
| Android OS | Geocoder and device time zone | V3 uses a callback path on Android 13+. A lower SDK explicitly closes the flow with an error. |

`DashboardController` awaits beach, UV, weather and users in sequence. It catches exceptions around the beach call only. Weather/UV exceptions can fail the aggregate. Coordinates affect weather and UV while beach reports stay fixed. `StatusRepository` invokes database, providers, users and balance checks sequentially. Do not use this expensive operation for routine liveness checks.

**Operations** — The Dockerfile still references .NET Core 3.1 images and flags missing static files. Compose describes a SQL Server 2019 container without a declared persistent volume. The application uses a configured SQL connection, with a separate compose-oriented path commented out. No evidence confirms this is how the production Mac runs the service.
