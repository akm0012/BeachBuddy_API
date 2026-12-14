# Android feature parity

[Handbook](index.md) · [Product rules](product.md) · [Delivery details](messaging.md)

**Static comparison, 12 December 2026.** The 36 comparisons include 12 present, 18 partial and 6 missing behaviors. Four additional rows cover proposed replacements for SMS workflows. Counts describe scope only. **Present** means the main V3 call path exists. **Partial** means a material difference or incomplete wiring. **Missing** means no corresponding V3 behavior was found. **New** identifies a replacement for a non-Android workflow. iOS has no implementation yet. Use these IDs for both clients. The source comparison remains historical.

**V1 interpretation, 13 December** — [Decision 0001](decisions/0001-v1-scope.md) defers N3 and the TV portion of N2. Retain the interactive tablet and its screen-awake behavior. X1 applies to iPhone and Android tablet. L3 already supports completion in source. Preserve D8–D9 personalized estimates, wire D10 and X3 for any selected member and allow G5 edits across the six-person roster. iPhone prioritizes the list. Full iPhone parity, iPad and TV are outside the proposed V1 acceptance criteria. See the [source key](index.md) for package roots. The final column points to symbols in V2 → V3 order when they differ.

## Navigation and display

| ID | V2 behavior | V3 status | V3 evidence or gap | Source anchors |
|---|---|---|---|---|
| N1 | Launch Dashboard, switch to Beach List, open score settings | Present | Compose navigation has both tabs and Configure Games. Check back-stack and tab selection after Back. | `nav_graph.xml`, `bottom_menu.xml` → `MainActivity`, `BeachBuddyDestinations` |
| N2 | Keep screen awake on phone and TV | Partial | Main activity keeps the screen on. No TV entry point. | `MainActivity`, `TvActivity` → `MainActivity:41` |
| N3 | Android TV launcher, optional touch, banner, TV sizes, hidden game settings, dashboard-only shell | Missing | No Leanback launcher, TV resources or equivalent shell. | `AndroidManifest.xml`, `values-television`, `LeaderBoardView` → manifest |
| N4 | Open-request count on Beach List tab, removed at zero | Missing | Navigation icon and label only. | `MainActivity:35–41` → `MainActivity:60–77` |
| N5 | Automatic sunrise/sunset theme checked every five minutes plus Auto, On and Off toggle and feedback | Partial | System/dynamic theme exists. Moon button forces a refresh and shows a toast. | `BaseActivity`, `DarkModeViewModel` → `Theme.kt`, `DashboardScreen:57–59`, `MainActivity:94` |
| N6 | Persistent multi-column layout for a shared tablet | Partial | Similar row with fixed 230 dp and 270 dp side panels. Verify narrow widths and portrait. | `fragment_dashboard.xml` → `DashboardScreen:79–152` |

## Dashboard, weather and sun

| ID | V2 behavior | V3 status | V3 evidence or gap | Source anchors |
|---|---|---|---|---|
| D1 | Fixed beach coordinates, reverse-geocoded locality and Siesta Key fallback | Partial | Same location. Geocoder flow closes with an error below Android 13 despite min SDK 26. | `CurrentWeatherViewModel` → `GeocoderUtil:14–40`, `DashboardRepository:61–73` |
| D2 | Current icon, weather summary, rounded feels-like temperature | Present | Room data feeds the Compose weather card. | `CurrentWeatherView` → `CurrentWeatherComposable`, `CurrentWeatherUiState` |
| D3 | Green, yellow, purple, red and double-red card colors. Double red also displays closure and a red backdrop | Partial | Closure behavior exists. A null flag selects the green background, unlike an unknown flag. | `DashboardFragment:125–146` → `CurrentWeatherUiState`, `DashboardScreen:74–79` |
| D4 | Clouds, wind speed and bearing, respiratory irritation, surf description and height, jellyfish, report day and time | Present | All six rows have mappings and icons. Check missing report behavior separately. | `BeachConditionItemViewModel` → `BeachConditions.kt`, `BeachConditionUiState` |
| D5 | 24 hourly cells with local time, icon, summary, feels-like and humidity | Present | Horizontal carousel with the same target count. | `HourlyWeatherItemViewModel` → `WeatherUiState.kt`, `WeatherForecastCarousel` |
| D6 | Eight daily cells with weekday, icon, summary, feels-like and rain in inches | Present | Same count and conversion. Check short responses and ordering. | `DailyWeatherItemViewModel` → `DailyWeatherUiState`, `DashboardRepository` |
| D7 | Sunrise/sunset countdown, event time, label and progress | Partial | Compose progress updates every 30 seconds. Both state models can target tomorrow’s sunrise before dawn and mislabel the event. | `SunsetTimerViewModel` → `SunsetCountdownUiState`, `SunsetCountdown.kt` |
| D8 | Current UV value with cloud adjustment and a daylight arc in committed V2 | Partial | Runtime UV text is `8.86`. The arc receives fixed times for July 23, 2025. Personal grid uses live inputs. | `CurrentUvView`, `CurrentUvViewModel` → `SunProgressAndUv.kt`, `CurrentUvDashboardTile` |
| D9 | Tap a leaderboard member for Sun Profile and a five-second skin-type estimate | Partial | Adds alphabetical photo grid with colored duration tiles and a 10h+ cap. Profile clicks toast or log. No dialog. | `DashboardFragment:100–119` → `TimeToBurnUserGrid`, `CurrentUVUiState`, `DashboardScreen:116–149` |
| D10 | Set a reminder for the selected member and receive feedback | Partial | REST method remains. No caller from V3 UI. Existing server delivers both stages by SMS. | `DashboardViewModel:86–95` → `DashboardRepository:86–93` |
| D11 | Startup refresh and periodic refresh while the view model lives | Partial | Initial fetch exists. No equivalent dashboard polling. V2 checks every five minutes with 15-minute daytime and 60-minute off-hours cooldowns around 07:00–22:00. | V2 `DashboardViewModel:122–176` → V3 `DashboardViewModel:42–84` |
| D12 | Pull dashboard to refresh locally and signal other devices | Missing | No dashboard pull gesture or caller of `refreshOtherDevices`. The moon shortcut only fetches locally. | `DashboardFragment:213–221` → `DashboardScreen`, `DashboardRepository:78–84` |
| D13 | Dashboard refresh errors and loading feedback | Partial | Error flow available but no dashboard collector. Individual placeholders only. | `DashboardFragment:77–81` → `DashboardViewModel`, `DashboardScreen` |

## Beach List and notifications

| ID | V2 behavior | V3 status | V3 evidence or gap | Source anchors |
|---|---|---|---|---|
| L1 | Load open requests newest first. Display name, quantity above one, requester photo, first name and day/time | Present | Compose rows, Room ordering and authenticated profile images. | `RequestedItemViewModel` under `ui/views` → `RequestedItemUiState`, `UserDao` |
| L2 | Pull list to refresh with loading and error feedback | Present | PullToRefreshBox, loading state and error toast. No separate initial loading state. | `RequestedItemsFragment` → `RequestedItemsScreen`, `RequestedItemViewModel` |
| L3 | Check off an item, disable the checkbox, persist completion and gray/strike the completed row | Partial | The success path is wired. Locally remembered check state can remain disabled after failure. V2 also lacks robust recovery. | `RequestedItemView` → `RequestedItemsScreen:86–102`, `RequestedItemComposable` |
| L4 | Empty list prompt, Completed Today divider, recent completions first | Present | Same local grouping. Both clients miss remote completion history and fix the day boundary at subscription time. | `CompletedItemsHeaderView` → `CompletedTodayDivider`, both `RequestedItemRepository` and `UserDao` |
| L5 | Prune prior days’ completed entries from local storage every four hours | Partial | Deletion helper exists with no worker or scheduler calling it. | `MainActivityViewModel:40–48`, `PruneDatabaseWorker` → `RequestedItemRepository:124` |
| L6 | Dashboard dialog with name, quantity and singular/plural title. Group new arrivals and restart a ten-minute progress timer | Missing | Repository emits new items but no subscriber or dialog was found. | `ItemAddedDialogFragment`, `ItemAddedDialogViewModel` → `RequestedItemRepository:29–30,80–81` |
| P1 | Register FCM token on main activity initialization and on rotation | Partial | Repository and new-token callback exist. No startup registration call or custom service manifest entry. V2’s startup path is phone-specific. | `MainActivityViewModel`, both manifests and `FirebaseRepository` |
| P2 | Requested Items notification channel, default icon/color and foreground seagull audio on visible additions | Partial | Audio and handling code remain. Channel creation, metadata, service wiring and a runtime permission prompt are absent from app code. | `BeachBuddyApplication`, `MyFirebaseMessagingService`, both manifests |
| P3 | Refresh requests on added, removed or completed events and identify the new row by ID | Partial | Handler exists but custom service is unwired. Event stream lacks a UI subscriber. | Both `MyFirebaseMessagingService:51–64`, `RequestedItemRepository` |
| P4 | Refresh dashboard on score or remote-refresh event | Missing | The V3 callback’s dashboard dependency and refresh invocation are commented out. | V2 service vs V3 `MyFirebaseMessagingService:24–26,123–128` |

## Games and local data

| ID | V2 behavior | V3 status | V3 evidence or gap | Source anchors |
|---|---|---|---|---|
| G1 | Leaderboard shows photo, first name, total wins and best game with count or no-wins message | Present | Equivalent row rendering. | `LeaderBoardItemViewModel` → `LeaderBoardRowUiState` |
| G2 | Sort by total wins descending | Partial | Sorts by single highest game then first name. The row displays the sum. V2’s stored total may lag optimistic edits. | V2 `DashboardViewModel:36–39` → V3 `DashboardViewModel:53–56`, `UserWithScores.maxScore` |
| G3 | Three-column editor with member photos and alphabetically ordered games | Present | Same grid and ordering. Test smaller displays. | `ScoreManagementFragment`, `ManageUserScoresView` → `ManageAllUserScoresGrid`, `ScoreManagementViewModel` |
| G4 | Name a game, confirm or cancel and refresh all members’ scores | Partial | Trims input and rejects blanks. V2 uses a 15-character field and a conflicting less-than-15 check. SMS allows 15 and REST allows 50. | `ScoreManagementFragment:45–65` → `AddGameDialog`, both `ScoreRepository` |
| G5 | Increment and decrement by one with a zero floor, optimistic write and rollback | Present | Same flow. Concurrent absolute writes can lose updates in both. | Both `ScoreManagementViewModel` and `ScoreRepository` |
| G6 | Show score and game errors to the person editing | Missing | V3 produces an error flow but the settings screen does not observe it. | `ScoreManagementFragment:41` → `ScoreManagementViewModel`, `ConfigureGamesScreen` |
| C1 | Room-backed last-known data and offline, timeout and HTTP error mapping | Present | Same basic cache and HTTP mapping. No durable offline mutation queue in either app. | Both `AppDatabase`, `ErrorInterceptor` and repositories |

## SMS replacement work beyond V2

| ID | V2 behavior | V3 status | V3 evidence or gap | Source anchors |
|---|---|---|---|---|
| X1 | Text creates a named request with a quantity | New | Add a native composer with authenticated attribution in both clients. | `TwilioWebhookRepository`, `RequestedItemController` |
| X2 | Text removes matching requests or clears open requests | New | [Any member can edit or remove an open item](decisions/0008-v2-beach-list.md#communal-edits). Target one ID, confirm removal and protect completed items. No bulk clear. | `TwilioWebhookRepository.RemoveItems` |
| X3 | Text starts or replaces a personal reminder and receives two messages | New | Allow any member to set a reminder for any of the six. Propose recipient-only push, status and cancellation. The current API has only the start action. | `TimedHostedService`, `SunscreenReminderQueue` |
| X4 | Text provides help, diagnostics, balance and multi-point scoring | New | Provide relevant help in app. Decide on larger deltas, restrict diagnostics and retire billing commands. | [Command dispositions](messaging.md) |

**Snapshot caveat** — At V2 HEAD the UV arc and timer arc are updated. Local view edits comment these assignments out while retaining the numeric text. The table preserves the committed intent without assuming those graphics work locally. No release binaries or devices were examined.
