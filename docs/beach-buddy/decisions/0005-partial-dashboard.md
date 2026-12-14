# 0005 · Partial dashboard responses

**Accepted product direction · 13 December 2026 · Andrew, project owner**

[Owner comment on #33](https://github.com/akm0012/BeachBuddy_API/issues/33#issuecomment-7684005299) · [Decision register](../decisions.md) · [Dashboard parity](../parity.md)

## Decision

When a dashboard read succeeds, return HTTP `200` and keep every available value. For beach conditions, UV and weather, a missing reading and a provider timeout have the same meaning to the client. Include the affected key with an explicit JSON `null`. If an entire section is unavailable, set that section to `null` and keep the others, including users and scores.

For example, a UV timeout leaves the beach report and forecast visible. A missing wind speed leaves the rest of the forecast usable. A measured wind speed of `0` stays `0`. Inventing a zero or an empty string would hide the difference between a real observation and missing data. Failing the entire read would discard useful results.

This decision covers optional provider data. Invalid requests, access failures and failures to serve the dashboard itself retain their error handling. A client cancelling a request is distinct from a provider timeout.

## Client behavior and rollout

Show an unavailable or loading state only where data is missing. Never present an unknown flag as green or use preview values as observations. Preserve the [Android calculation and fixed inputs](0001-v1-scope.md) when the required readings are available.

Andrew suggested bounded exponential backoff for dashboard reads. Clients can stop retrying when the data returns or the limit is reached. A retry should read the dashboard without broadcasting a refresh to other devices. Retry timing, limits and stale-data presentation remain design details.

Both Android V2 and V3 declare `beachConditions`, `dashboardUvDto` and `weatherInfo` as non-null in `DashboardDto.kt`. The [current API](../api-current.md) can already return null sections, and a UV or weather timeout can escape the action. Existing clients cannot be assumed to handle additional nulls.

[Decision 0007](0007-api-v2.md) supersedes the earlier plan to keep the legacy dashboard available during migration. Publish the nullable schema and fixtures for the [API V2 dashboard](../api-next.md). Verify nullable decoding, storage and rendering in Android V3. Keep Android V2 read-only. SwiftUI consumers should model unavailable data explicitly.

## Verification

[Implementation #39](https://github.com/akm0012/BeachBuddy_API/issues/39) and [HTTP regression tests #40](https://github.com/akm0012/BeachBuddy_API/issues/40) track delivery. Use synthetic provider responses to verify missing fields, timeouts, valid zeroes, simultaneous outages, recovery and request-level errors. Keep the [legacy checks](../testing.md#dashboard-weather-and-uv) intact. This record changes no runtime behavior.
