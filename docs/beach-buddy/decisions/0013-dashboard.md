# 0013 · Siesta Key Beach, offline forecasts and posted flags

**Accepted product decisions · Andrew, 2 January 2027** · [Dashboard API plan](../dashboard-api-plan.md) · [Decision register](../decisions.md)

Andrew answered the three linked questions together during planning. The choices below guide Android V3, SwiftUI and API V2. The endpoint and provider integration still need implementation and verification.

## One beach

[#108 · Location](https://github.com/akm0012/BeachBuddy_API/issues/108) · Support **Siesta Key Beach only**. A dashboard request without a location always means this beach. The proposed `GET /api/v2/dashboard` needs no location picker, coordinates, device permission or list of beaches. Keep the point, `America/New_York` time zone, station, zone and report sites together on the server.

The proposed contract rejects a location override with a validation error before any provider call. Never silently return Siesta Key Beach conditions for another place. Verify that every source covers the intended site and clearly label regional forecasts and nearby prediction stations.

## Show the last forecast offline

[#109 · Offline display](https://github.com/akm0012/BeachBuddy_API/issues/109) · When the device loses connectivity, keep the most recent forecast visible with a prominent **Offline** indicator, the last successful update time in beach time and a warning that the data may be stale. If there is no saved forecast, show that it is unavailable. Do not replace a failed refresh with blank cards or preview readings.

| Example in beach time | Expected behavior |
|---|---|
| The last successful refresh was at 11:45 am. Wi-Fi drops at noon. | At 12:30 pm the afternoon forecast is still visible with “Offline · Last updated 11:45 am · May be stale.” A retry does not advance the timestamp. |
| The outage continues past a forecast hour or midnight. | Keep the original dates and times. Remove elapsed periods from the upcoming outlook. Never shift yesterday’s high into today. Respect the source’s allowed storage window. |
| The device reconnects and receives a partial HTTP 200. | Replace the old forecast with the new response, including shorter lists. A zero rain chance stays zero. A null reading shows as unavailable. Remove the offline indicator on reconnect and keep the previous update time until a refresh succeeds. |

Distinguish the forecast issue time, period bounds and last successful retrieval. A successful partial response follows [decision 0005](0005-partial-dashboard.md). It cannot borrow cached readings to fill explicit nulls. Expired observations, alerts, flag states and UV estimates must never appear current. Sign-out or revocation follows [session recovery](../personal-sessions.md#handle-failures) and clears session-bound state.

## Prefer an inline posted flag

[#110 · Flag fallback](https://github.com/akm0012/BeachBuddy_API/issues/110) · Show the latest valid posted flag inline with its report time. Make a reported water closure explicit in text. When the flag is unavailable, show a neutral **unknown icon** with an accessible “Flag unknown” label. A local report link can supplement the icon. The rest of the dashboard can ship without an inline feed.

The legacy [dashboard controller](../../../BeachBuddy/Controllers/DashboardController.cs) calls [GetBeachConditions](../../../BeachBuddy/Services/Weather/OpenWeatherMapService.cs), which posts a GraphQL query to VisitBeaches. The older HTML parser lives in `GetBeachConditionsOld`. Evaluate the GraphQL source first under [#111 · Free source review](https://github.com/akm0012/BeachBuddy_API/issues/111). Verify access, free reuse, caching, attribution, site identity and report freshness. The old code alone cannot establish current availability or permission.

For [#117 · Local observations](https://github.com/akm0012/BeachBuddy_API/issues/117), identify the latest applicable report by site and timestamp and the flag by verified field identity. The legacy mapping assumes fixed array positions. Test reordered fields, a current closure, a missing flag, an expired or mismatched report, an unknown value, a source timeout and recovery using synthetic data. If no valid flag is available, return an explicit null for the missing value or section and preserve healthy data. Never infer green, closure or reopening from a regional forecast or missing report.
