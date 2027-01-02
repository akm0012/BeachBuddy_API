# Dashboard API plan

[Handbook](index.md) · [03 - Dashboard API](https://github.com/akm0012/BeachBuddy_API/milestone/3) · [Source audit](dashboard-research.md) · [Android reference](parity.md#dashboard-weather-and-sun)

**Proposed for review.** A person checking Saturday's rain chance should see it immediately, even if the tide service is down. Give the tablet and phone the same forecast and let each decide how much fits. The [11 verified V2 operations](mobile-api-v2.md) remain unchanged. Only the [legacy API](api-current.md) has a dashboard route today.

## One read for beach conditions

Propose `GET /api/v2/dashboard` for a configured beach, initially Siesta Beach on Siesta Key. With one beach, both clients can omit a location. If multiple beaches are approved, select a configured ID and specify the default in the contract. Keep the point, time zone, forecast area, prediction station, sample sites and report links together. Reject an unsupported selection before calling providers. Never pair arbitrary coordinates with a fixed beach report.

Both [personal and shared sessions](personal-sessions.md) would use the existing bearer token and session proof. Check a named read policy on every request, including cache hits. Reading, polling or retrying has no write, notification or remote refresh side effects. Keep clients independent of provider payloads and keys.

| Question | Data in the proposed snapshot | How the client can use it |
|---|---|---|
| What is it like now? | Beach name and zone, condition code, temperature and feels-like in °F, humidity, cloud cover, wind, gusts and direction | Render the current scene without reverse geocoding or a provider icon request. |
| When should we go? | Up to 24 chronological hourly entries with conditions, temperature, feels-like, humidity, clouds, rain chance, wind and gusts | Show six hours on the tablet or five on the phone. Compare hours without a second fetch. |
| Which day looks best? | Today and the next seven beach-local dates with conditions, high, low, chance of rain (%) and predicted amount (inches). Label any noon feels-like value precisely. | The preferred tablet strip shows eight days. A phone can show five and expand from the same snapshot. |
| How much daylight is left? | Neighboring sunrise and sunset instants, cloud cover near sunset, optional golden-hour bounds only with a defined method | Before dawn, count down to today's sunrise. After sunset use tomorrow's actual event. Calculate moving countdowns locally. |
| What are the sun inputs? | Timestamped UV reading with its basis, available peak and peak time, and compatible cloud cover | Preserve the [Android calculation](current.md#legacy-uv-calculations-to-characterize) for all six fixed profiles. Apply the cloud adjustment once. Keep personalized estimates outside this shared data. |
| When is the next tide? | Ordered high and low predictions including the preceding event, station, event times and optional height in feet with datum | Show the next of each type, including tomorrow's date when needed. Identify the prediction site. |
| What is happening at the beach? | Posted flag and reported closure, local irritation, jellyfish and surf observations, each with site and time when available | Make a reported closure explicit. Unknown flags remain unknown. Link to the local report and official beach camera page. |
| What does the regional forecast say? | Rip risk, surf or waves, water temperature where available, relevant official alerts and links | Label region, offshore location and validity. A regional forecast cannot determine the posted flag. |
| What is known about red tide? | Separate nearby samples and collection dates, irritation forecast run and valid hours, local observations and official references | Keep sample age visible. Distinguish missing samples, observed zero and no current forecast. Bacterial advisories have their own source. |

The **beach day and sunset planner** uses the same hours, tide predictions and sun events. A predicted low at 6:35 pm followed by an 8:10 pm sunset leaves 95 minutes of daylight. If sunset comes first, say so. If either time is unknown, omit the comparison. No separate planner endpoint, composite safety rating or video hosting is needed.

## What loads separately

The earlier [Room startup recommendation](decisions/0010-v2-roster.md#startup-and-room) considered embedding names and score summaries. The proposed split keeps the weather useful during a scoring outage and lets the score strip refresh without spending weather quota. The tradeoff is another request when the strip is visible.

- Reuse the authenticated roster and its protected photos. Join a **future** [leaderboard read](api-next.md#candidate-resources) by stable member ID. The compact row only needs total wins per member. Score rules, writes and personal profile delivery belong to separate work.
- Take the open request count from the [existing Beach List board](beach-list-v2.md#refresh-and-local-storage). Let the phone defer Crew data until needed. On the tablet, start needed reads in parallel, reuse authorized local state and measure cold-start call count and time to first useful forecast before rollout.
- Keep [Ray](https://github.com/akm0012/BeachBuddy_API/issues/106) and generated backgrounds optional. Later work can consume permitted public inputs asynchronously. Neither generation nor a model's interpretation can delay, replace or alter reported conditions.

## Freshness, partial data and cost

[Decision 0005](decisions/0005-partial-dashboard.md) governs provider failure. Its goal of keeping available users and scores visible still applies when they arrive through independent reads. A dashboard refresh must never clear another resource's state.

| Situation | Proposed API and client behavior |
|---|---|
| Weather works, tide service times out | Return HTTP 200 with the tides key explicitly null. Preserve weather. If only a single field is missing, only that value becomes null. |
| All optional providers fail | Return the available beach identity and explicit nulls on an otherwise successful read. Keep source status and references separate from the missing values. No sample or expired substitution. |
| Zero rain or UV | Keep measured zero. [Decision 0006](decisions/0006-api-review.md#coordinates-and-uv) maps negative UV readings to zero. Missing UV is null. Never divide by zero or invent a personal estimate. |
| A forecast gets shorter or a report expires | Replace that section by timestamp or local date and remove old slots. End alerts and reports at their validity boundary, even if the next refresh fails. |
| Invalid selection, access failure or API failure | Use [V2 Problem Details](api-v2-foundation.md#errors-and-client-actions). Caller cancellation stays distinct from a provider timeout. Verify authorization before serving data again. |
| Device offline with no new response | Follow [the offline decision](https://github.com/akm0012/BeachBuddy_API/issues/109) once settled. Never fill a null in a successful response with older data. Use bounded backoff and stop on recovery or at the retry limit. |

Give each source its own location, credit, observation or issue time, validity, retrieval time and refresh policy. Keep a sample's collection time even when a newer model run uses it. Express instants as UTC with `Z` and calendar dates in the beach's named zone (`America/New_York` for Siesta). Count actual hours across daylight saving changes and use calendar dates for daily rows.

**Hard limit of $0 for dashboard data.** The [audit](dashboard-research.md#staying-within-free-tiers) identified Open-Meteo, OpenUV, NOAA, NWS, FWC and local reports as candidates. Recheck coverage, reuse and attribution, caching rights, refresh intervals, weighted calls and account-wide limits before enabling any source. Where eligibility or cost is uncertain, leave the integration disabled and offer a reviewed public link where useful.

Share normalized public data per beach and source. Combine simultaneous requests for the same data into one fetch. Give each source a timeout within an overall deadline. Count retries against the budget, respect throttling and stop before overage, including across restarts. A client refresh cannot bypass these limits. Keep identities, private data and Beach Buddy credentials out of upstream requests and shared caches.

## Decisions for Andrew

| GitHub discussion | Recommendation pending review |
|---|---|
| [#108 · Which beaches at launch?](https://github.com/akm0012/BeachBuddy_API/issues/108) | Start with Siesta Beach, with a configuration that can name more beaches later. |
| [#109 · What should stay visible offline?](https://github.com/akm0012/BeachBuddy_API/issues/109) | Keep still-valid weather forecasts with a visible offline label and age until their allowed window ends. |
| [#110 · Can the posted flag be a link?](https://github.com/akm0012/BeachBuddy_API/issues/110) | Allow a clearly marked unavailable state and link if free inline use cannot be verified. |

## Delivery and evidence

After review and separate authorization, confirm [free source coverage](https://github.com/akm0012/BeachBuddy_API/issues/111) and the [contract with synthetic examples](https://github.com/akm0012/BeachBuddy_API/issues/112). Establish shared caching and budgets before enabling individual data sources. Assemble the read under the existing [partial result work](https://github.com/akm0012/BeachBuddy_API/issues/39) and keep its [HTTP regression matrix](https://github.com/akm0012/BeachBuddy_API/issues/40). Apply the [V2 direction](decisions/0007-api-v2.md) to both. Preserve legacy characterization without adding old-route fixes as prerequisites.

Use fixed clocks, synthetic responses, isolated sessions and disposable data. Demonstrate that a tablet and two phones share fetches, retain healthy sections during outages, respect revocation, cross beach midnight and recover without duplicate or billable work. For each API change, verify tests locally and in CI, update [OpenAPI and Scalar](openapi.md), and exercise the [repository and desktop Postman collections](local-api.md) before merge. Keep local controls out of the public contract.

Publish the [tested mobile examples](https://github.com/akm0012/BeachBuddy_API/issues/123) and document what remains unverified. Before client cutover, verify Android V3 decoding, Room replacement, closure and missing-data rendering, and the six-profile calculation. Repeat relevant checks in SwiftUI when that screen is scheduled. Android V2 remains a reference. Changes to live accounts, hosting, client code, messaging and provider retirement require separate work.
