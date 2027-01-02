# Free data sources for the Siesta Key Beach dashboard

[Source review #111](https://github.com/akm0012/BeachBuddy_API/issues/111) · [Original audit](dashboard-research.md) · [Planning PR](https://github.com/akm0012/BeachBuddy_API/pull/124)

**Reviewed 2 January 2027.** Use one configured beach, the public reference point near 27.2678° N, 82.5537° W and `America/New_York`. The shared tablet and phones can read the same snapshot. No provider needs a member identity or device position. Provider setup, paid accounts, production traffic and deployment remain outside this review.

## What to use

| Need | Choice and geographic limits | What to do when unavailable |
|---|---|---|
| Weather, sun and UV | [Open-Meteo forecast](https://open-meteo.com/en/docs) for the beach point. Model data. Credit Open-Meteo, link [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) and label the selection and conversions. | Keep any usable fields, distinguish zero from null and label cached forecasts offline. Avoid switching to a billable API. |
| High and low tides | [NOAA CO-OPS predictions](https://api.tidesandcurrents.noaa.gov/api/prod/) at [8726034, Siesta Key, Big Sarasota Pass](https://tidesandcurrents.noaa.gov/noaatidepredictions.html?id=8726034). This is a nearby pass, about 1.3 miles from the point. Heights are feet relative to MLLW. | Show the [official station](https://tidesandcurrents.noaa.gov/stationhome.html?id=8726034). Leave missing events and dependent comparisons unavailable. |
| Surf, rip risk, water temperature | [NWS marine beach forecast](https://mapservices.weather.noaa.gov/vector/rest/services/outlooks/marine_beachforecast/MapServer) for Coastal Sarasota Beaches. Regional text may describe a range. Retain the label and wording. | Keep the [Tampa Bay surf bulletin](https://marine.weather.gov/product.php?format=ci&glossary=0&issuedby=TBW&product=SRF&site=NWS&version=1). Never infer a posted flag or substitute an offshore value for beach water. |
| Alerts | [NWS active alerts](https://www.weather.gov/documentation/services-web-alerts) for the same forecast zone, with event, source, headline and validity. Limit this label to the specified area. | A verified empty list differs from a failed lookup. Link to [NWS Tampa Bay](https://www.weather.gov/tbw/). No SMS or push. |
| Red tide | [NOAA NCCOS forecast layer](https://www.arcgis.com/home/item.html?id=7389a4c8c6e142869e960ee65a1ab6bf) for Siesta Beach. The matched site was about 0.2 miles away. Return the underlying dated sample separately from the modeled irritation forecast. | Keep links to the [FWC sample map](https://gis.myfwc.com/redtidecurrentstatus/) and [NOAA forecast](https://coastalscience.noaa.gov/science-areas/habs/hab-forecasts/gulf-coast/). No sample means unknown. |
| Posted flag, observed irritation, jellyfish, local surf | Prefer the existing [Mote Beach Conditions Reporting System](https://mote.org/research/program/beach-conditions-reporting-system/) once reuse is verified. Keep automated access disabled pending [#125 · Access decision](https://github.com/akm0012/BeachBuddy_API/issues/125). | Show a neutral unknown icon and [local report](https://visitbeaches.org/). The rest of the dashboard remains usable. |
| Bacterial advisories and beach camera | Link to [Florida Healthy Beaches](https://www.floridahealth.gov/community-environmental-public-health/environmental-public-health/water-quality/beach-water-quality/) and [Visit Sarasota County](https://www.visitsarasota.com/article/current-beach-conditions). | No camera fetch, stream, thumbnail or recording. A sample result, site directory entry or red tide forecast cannot establish an active bacterial advisory. |

The checks below used public documentation and bounded read-only queries during research, separate from application tests. They checked identifiers, fields, time formats and coverage. They establish neither forecast accuracy nor continued service. No live response, account information or credentials are part of this record.

## Weather and the Android UV calculation

A single Open-Meteo query for yesterday plus eight local dates returned nine daily rows and 216 hourly slots in the reviewed window. Ask for Unix times in the named beach zone. Select hours by UTC instant and days by local calendar date. Counts can change across daylight saving time. Do not rely on one fixed offset. A device outside Florida still sees beach dates.

- **Current (10)** — temperature, apparent temperature, humidity, WMO code, wind, bearing, gusts, clouds, UV and clear-sky UV.
- **Hourly (9)** — temperature, apparent temperature, humidity, WMO code, wind, gusts, clouds, precipitation probability and clear-sky UV. Retain 24 upcoming hours. Use local noon for a labeled daily feels-like value. A day’s peak from hourly samples is a forecast estimate.
- **Daily (7)** — WMO code, high and low in °F, maximum hourly precipitation probability in percent, rain sum in inches, sunrise and sunset. The maximum is not the probability of any rain during the entire day. Keep real events from adjacent dates for the sun countdown. No golden-hour estimate until a method is chosen.

[OpenUV](https://www.openuv.io/) lists 50 requests per day on its personal plan. A separate shared half-hourly schedule from 6 am through 9:30 pm uses 32 each day or 992 in 31 days. The account’s remaining quota and reuse terms are unverified. [OpenWeather](https://openweathermap.org/faq) lists a 1,000 free-call allowance with a higher default daily cap. Neither service belongs in an automatic fallback chain. Existing legacy traffic and limits still need separate review.

Use the explicit **clear-sky** input with the [fixed Android profiles and cloud bands](current.md#legacy-uv-calculations-to-characterize) once. The all-sky forecast already includes clouds. Keep its value separate. Demonstrate formula parity with identical synthetic inputs at every boundary, including 70%. Before migrating a live headline, compare matched timestamps, source intervals and clear-sky values with the prior provider under separately approved access. No private OpenUV comparison was made. Withhold personalized estimates without suitable inputs. Keep the six profiles off the provider request.

## Local observations and official forecasts

**VisitBeaches.** The [legacy path](../../BeachBuddy/Services/Weather/OpenWeatherMapService.cs) posts GraphQL. The HTML method is obsolete. A minimal read using the existing beach ID 2 returned reports within about 0.3 miles of the reference point. One category position used for respiratory irritation now corresponds to a different observation ([#126 · Legacy mapping](https://github.com/akm0012/BeachBuddy_API/issues/126)). Select the latest matching site and verify category identity, timestamps and values. Reject ambiguous fields. [Sarasota County](https://www.scgov.net/government/emergency-services/lifeguard-operations) describes twice-daily reporting and flag changes. Preserve double red as an explicit water closure and purple as a distinct hazard.

[Mote’s DataFetch service](https://datafetch.visitbeaches.org/) led to a login. [The project presentation](https://secoora.org/wp-content/uploads/2024/06/2-Social-2024-SECOORA-Annual-Meeting-Lightning-Talks-Template_HTB_SC_BCRS-Porter.pdf#page=3) identifies a dedicated data retrieval API. Verify the permitted interface, credit, caching and frequency privately. The ability to read a field does not establish a reuse agreement. Prefer a supported free feed when available. Do not automate a login, evade restrictions or fall back to scraping a rendered page.

**NOAA and NWS.** The [station metadata](https://api.tidesandcurrents.noaa.gov/mdapi/prod/webapi/stations/8726034.json) confirms the pass. Query `predictions` with `interval=hilo`, `datum=MLLW`, English units and GMT. Keep the preceding event and variable daily counts. The [NWS point](https://api.weather.gov/points/27.2678,-82.5537) resolved to FLZ160. Both TBW layers [118](https://mapservices.weather.noaa.gov/vector/rest/services/outlooks/marine_beachforecast/MapServer/118) and [119](https://mapservices.weather.noaa.gov/vector/rest/services/outlooks/marine_beachforecast/MapServer/119) matched `id = 'flz160'`. Validate the zone, area, issuance and local forecast period, since layer IDs can change. Some periods omit water temperature. Preserve the period wording and never carry an expired forecast into a new day.

Follow [CO-OPS reuse guidance](https://www.tidesandcurrents.noaa.gov/disclaimers.html) and [NWS terms](https://www.weather.gov/disclaimer). Cache public data with source and timestamp, note any changes, avoid agency endorsements and never present converted data as an official product. Include an identifying user agent under the [NWS API guidance](https://www.weather.gov/documentation/services-web-api). Limits can change. NWS recommends at least 30 seconds between alert requests.

**Red tide.** [NCCOS describes three-hour forecasts](https://coastalscience.noaa.gov/science-areas/habs/hab-forecasts/gulf-coast/faqs/) and [reuse by other apps](https://coastalscience.noaa.gov/news/nccos-hab-forecasts-provided-to-the-public-via-the-beaches-app/). The [dataset catalog](https://www.arcgis.com/sharing/rest/content/items/7389a4c8c6e142869e960ee65a1ab6bf?f=json) identifies CC0. Credit NOAA NCCOS. The [feature service](https://services2.arcgis.com/C8EMgrsFcRFL6LrL/arcgis/rest/services/nccos_habs_stations/FeatureServer/0) exposed a sample timestamp, cell count, run timestamp and ten three-hour slots. Use each slot’s own time. Runs can begin at a different time from the first slot. Require a named Siesta match within one mile. Limit samples to eight days, matching the [FWC map window](https://myfwc.com/research/redtide/statewide/). Expire model runs after six hours, skip expired slots and never merge different runs. The sample may be older than the forecast, and an observed irritation report is independent.

## Budget and operation

These are application ceilings for one shared service, not guarantees from providers. Count every attempt, including failures, before it leaves the server. Reuse a valid response until its refresh boundary. A request for weather alone shares the dashboard’s weather fetch. Never charge another call for each device or automatically bypass the cache on pull to refresh.

| Source | Refresh when requested | Nominal calls/day | Maximum attempts per UTC day | Maximum attempts over 31 UTC days |
|---|---|---:|---:|---:|
| Open-Meteo | 15 minutes | 96 | 120 | 3,720 |
| NOAA tides | 24 hours | 1 | 4 | 124 |
| NWS regional forecast, two layers | 1 hour each | 48 | 64 total | 1,984 |
| NWS alerts | 5 minutes | 288 | 320 | 9,920 |
| NOAA respiratory forecast | 1 hour | 24 | 32 | 992 |
| VisitBeaches, OpenUV, OpenWeather, links | Disabled | 0 | 0 | 0 |

[Open-Meteo counts variables](https://open-meteo.com/en/pricing). With 26 variables over nine days, estimate 2.6 units per call, about 250 daily or 7,738 per 31 days. Reserving **three units per attempt** allows 360 per day and 11,160 per 31 days, below 600/minute, 5,000/hour, 10,000/day and 300,000/month even with a cold start. Recheck the [noncommercial terms](https://open-meteo.com/en/terms), [credit requirements](https://open-meteo.com/en/licence) and other use on the same IP before activation. No paid key, automatic upgrade or alternate paid endpoint. The free service lacks an uptime guarantee.

Retain rate limits across restarts. Fail closed on budget uncertainty, honor throttling, bound timeouts and coalesce concurrent requests. Stop at a lower provider limit if one applies. An expired or disabled source contributes null. Keep report expiry separate from retrieval time. When disconnected, show the most recent available forecast with its original timestamp and an offline warning. Never turn missing readings into current observations. Recheck the review if the location, audience, hosting, attribution, model or query changes.
