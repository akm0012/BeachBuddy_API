# Siesta Beach dashboard research

[Handbook](index.md) · [Android comparison](parity.md#dashboard-weather-and-sun) · [Roadmap](roadmap.md) · [Open decisions](decisions.md#remaining-decisions-and-proposed-defaults)

**Planning notes from the 31 December 2026 audit.** Andrew’s initial shortlist includes high and low tides, red tide information, a beach day and sunset planner, and a beach cam. Keep dashboard data fees at **$0**, including when a free tier runs out. Release scope, provider choices and the [proposed dashboard endpoint](api-next.md#candidate-resources) remain open.

## Four additions to explore

### High and low tides

Show the next high and the next low in beach-local time, with the date when an event falls tomorrow. Name the prediction site. [NOAA station 8726034](https://tidesandcurrents.noaa.gov/stationhome.html?id=8726034) at Siesta Key, Big Sarasota Pass is about 1.3 miles from the Android location. Its [tide table](https://tidesandcurrents.noaa.gov/noaatidepredictions.html?id=8726034) predicts events at the pass. Actual water levels at the beach can differ.

The [NOAA CO-OPS API](https://api.tidesandcurrents.noaa.gov/api/prod/) returned 27 events for July 1–7, 2027 UTC using `product=predictions`, `station=8726034`, `interval=hilo`, `datum=MLLW`, `units=english` and `time_zone=gmt`. Sort by time, keep the preceding event and allow the daily count to vary. Label optional heights in feet relative to mean lower low water. A daily refresh of a rolling week should cover the timeline.

### Red tide information

Show the family **what was sampled, what is forecast and what someone actually observed**. Label each source and time.

| Question | Candidate source and interpretation |
|---|---|
| Was red tide sampled nearby? | The [Florida Fish and Wildlife Conservation Commission map](https://gis.myfwc.com/redtidecurrentstatus/) covers [eight days of sampling](https://myfwc.com/research/redtide/statewide/). Show the location and sample date. No nearby sample means unknown. |
| Could red tide irritate people on the beach? | The [NOAA respiratory forecast](https://coastalscience.noaa.gov/science-areas/habs/hab-forecasts/gulf-coast/) combines samples with forecast wind. Show the applicable hours and underlying sample date. Link to the [beach map](https://experience.arcgis.com/experience/1ef2c961393948f3861d5ec9831250ee/). |
| What did beach observers report? | [Mote](https://visitbeaches.org/) carries local irritation reports, flags, surf and jellyfish. Keep the report time visible. A forecast cannot establish the posted flag. |
| Is there a bacterial swimming advisory? | Check [Florida Healthy Beaches](https://www.floridahealth.gov/community-environmental-public-health/environmental-public-health/water-quality/beach-water-quality/) and local issue and lift notices separately. The [site directory](https://services1.arcgis.com/CY1LXxl9zlJeBuRZ/ArcGIS/rest/services/FloridaBeachSamplingPoints/FeatureServer/0) identifies Siesta Key Beach as `FL256042`. A site record alone cannot establish advisory status. |

NOAA’s [public forecast layer](https://www.arcgis.com/home/item.html?id=7389a4c8c6e142869e960ee65a1ab6bf) matched a Siesta location about 0.2 miles from the app pin. It returned 10 three-hour slots. NOAA’s CSV download returned 11 from a run one hour later. Both used a sample at least three days old. Use one run at a time and read its [sample, model and validity timestamps](https://services2.arcgis.com/C8EMgrsFcRFL6LrL/arcgis/rest/services/nccos_habs_stations/FeatureServer/0). A fresh download can still rely on an old sample.

### Beach day and sunset planner

- **Before leaving**, line up hourly rain chance, wind gusts, humidity and feels-like temperature. Keep [official alerts](https://www.weather.gov/documentation/services-web-alerts) and [radar](https://radar.weather.gov/) easy to reach. Show regional rip risk and forecast surf separately from posted flags. Avoid a single “safe to swim” score.
- **For an evening walk**, compare the next predicted low with sunset and show cloud cover near sunset. In a synthetic example, a 6:35 pm low and 8:10 pm sunset leave 95 minutes of daylight. If sunset comes first, say so. Omit the comparison when either time is missing.
- **Use beach time** in `America/New_York`. Use sunrise and sunset times for adjacent dates so the countdown before dawn targets today’s sunrise. Convert each UTC timestamp to beach time. Check daylight saving transitions, midnight and devices in other zones.

For Siesta, the [National Weather Service](https://www.weather.gov/documentation/services-web-api) point lookup identified the Tampa Bay office and zone `FLZ160`. An exact map intersection missed the beach. Filtering the [beach forecast service](https://mapservices.weather.noaa.gov/vector/rest/services/outlooks/marine_beachforecast/MapServer) by `id = 'flz160'` found Coastal Sarasota Beaches in layers 118 and 119. Both periods had rip risk and surf height. Only one had water temperature. Verify layer names and validity periods against the [surf bulletin](https://marine.weather.gov/product.php?format=ci&glossary=0&issuedby=TBW&product=SRF&site=NWS&version=1) before relying on them.

### Beach cam

Offer a “View Siesta Beach” link to [Visit Sarasota County’s live camera page](https://www.visitsarasota.com/article/current-beach-conditions). This lets someone look at the beach without routing video through Beach Buddy. If the feed is unavailable, the rest of the dashboard still works. Embedding, recording or analyzing footage would require separate review.

## What the apps show today

Both Android repositories use the same public pin, approximately 27.2678° N, 82.5537° W. That makes Siesta Beach on Siesta Key a practical first location. The [legacy dashboard](current.md#external-reads) accepts coordinates for weather and UV but always requests beach report ID 2. Verify that mapping before reuse. Give each future beach its own weather point, zone, station and report sites.

| Existing experience | What to preserve or revisit |
|---|---|
| Conditions, feels-like headline, flag color, cloud cover, wind, local reports and update time | Android V3 can show green when the flag is missing. Use a neutral unavailable state. The legacy adapter relies on report array positions, so reordered fields can silently change their meaning. |
| 24 hourly cells with humidity, eight daily cells with daytime feels-like and rain in inches | Keep amounts separate from probabilities. Consider a clearly labeled noon value if a new provider lacks the daytime figure. Map condition codes to local artwork before dropping OpenWeather icons. |
| Sun countdown, UV and personal estimates | The Android V3 headline and arc use sample values while the profile grid uses provider inputs. Preserve the [Android calculation and six fixed profiles](current.md#legacy-uv-calculations-to-characterize). Apply the cloud adjustment once. |
| Scores, reminders and refresh | Keep scores available through outages. The [Android comparison](parity.md) covers ranking, reminder and refresh differences. Ordinary dashboard reads should never broadcast a refresh. |

## Staying within free tiers

For the current source choices, field checks and hard limits, use the [Siesta Key Beach provider review](dashboard-sources.md). The estimates below describe the initial audit.

These are estimates for a private, ad-free app sharing one server cache per beach. Hosting, sign-in and other operating costs are separate. Recheck terms, attribution, actual account usage and quotas before enabling any integration. Stop at the budget and mark missing data unavailable.

| Source | Research finding and proposed use |
|---|---|
| [Open-Meteo forecast](https://open-meteo.com/en/docs) | Two keyless 25-field requests covered the existing forecast window. The second returned both current UV fields, wind and gusts across 216 hourly slots, and nine dates including yesterday. Select the next 24 hours and eight days starting today. Compare clear-sky readings with OpenUV at matched times before changing inputs. An all-sky UV estimate already accounts for clouds. |
| [Open-Meteo limits](https://open-meteo.com/en/pricing) | At roughly 2.5 weighted units per request, 96 weather refreshes a day plus four optional marine calls use about **244 units/day**, or **7,564 in 31 days**. Stay below 10,000 daily and 300,000 monthly. Follow [noncommercial terms](https://open-meteo.com/en/terms) and [attribution requirements](https://open-meteo.com/en/licence). |
| [OpenUV](https://www.openuv.io/) | The personal plan lists 50 calls/day. Half-hourly from 6 am through 9:30 pm uses **32** shared calls. Seven separate clients would use 224. Consider a global cap of 40 attempts including retries. Two beaches at that cadence would need 64, or 32 with hourly updates. |
| [OpenWeather One Call](https://openweathermap.org/guide) | The existing provider’s default 2,000-call daily cap exceeds its 1,000 free calls. Confirm a hard cap within the shared free allowance before reuse. |
| [Mote reports](https://www.scgov.net/government/emergency-services/lifeguard-operations) | The county describes twice-daily reports plus flag changes. [DataFetch](https://datafetch.visitbeaches.org/) led to sign-in. Link to reports until free reuse, caching, stable field identifiers and credit are confirmed. |

Other options considered include [MET Norway](https://api.met.no/doc/locationforecast/datamodel) with additional aggregation, [WeatherKit](https://developer.apple.com/weatherkit/) if membership is already funded, and [WeatherAPI](https://www.weatherapi.com/pricing), whose free forecast falls short of eight days.

## API and client implications

The [11 implemented operations](mobile-api-v2.md) do not include a dashboard. The proposed `GET /api/v2/dashboard?beachId=siesta-beach` could combine public data with an authorized score summary. Share only public data between requests. Give each source its own timeout, cache, units, location, observation or issue time, validity and retrieval time. Limit retries and let concurrent requests for the same public data share one upstream call. Keep account and profile data away from external providers.

[Decision 0005](decisions/0005-partial-dashboard.md) already requires HTTP 200 with explicit nulls for unavailable optional values on an otherwise successful read. Preserve real zeroes, available fields and request-level errors. Android V3 currently joins three required sections. Verify independent decoding, storage and display with synthetic outages, expired reports, short forecasts, recovery and all six UV profiles. See [#39 · Partial dashboard data](https://github.com/akm0012/BeachBuddy_API/issues/39) and [#40 · HTTP regression coverage](https://github.com/akm0012/BeachBuddy_API/issues/40).

## Other ideas for later

The audit also considered [moon phase and twilight](https://aa.usno.navy.mil/data/api), [regional air quality](https://open-meteo.com/en/docs/air-quality-api) and [offshore waves and temperature](https://open-meteo.com/en/docs/marine-weather-api). The marine grid point was about 7.2 miles away, so label it offshore. Local extras include the [Sunday drum circle](https://www.visitsarasota.com/article/feel-beat-drum-circles), [free trolley tracker](https://www.scgov.net/government/breeze-transit/specialty-routes/), [park accessibility](https://www.sarasotacountyparks.com/parks-and-facilities/discover-a-park/destination-parks/siesta-beach) and [turtle season](https://mote.org/research/program/sea-turtle-conservation-research/nesting-numbers/).

**Local LLMs** — Reserve a separate brainstorming session with Andrew. Use cases, models and infrastructure are undecided. [#104 · Home-generated Beach List images](https://github.com/akm0012/BeachBuddy_API/issues/104) covers a separate image-generation investigation. The four dashboard ideas can stand on their own.

**Evidence limits** — The audit reviewed API `e9f5d5e`, Android V2 `09239d7`, Android V3 `27ea82b` and local Android edits. One-time public data checks established field availability. They did not verify installed apps, production behavior, provider accounts, forecast accuracy or ongoing service reliability.
