# Product requirements and workflows

[Handbook](index.md) · [Evidence by feature](parity.md) · [SMS command map](messaging.md)

## V1 scope confirmed on 13 December 2026

[Decision 0001](decisions/0001-v1-scope.md) covers the six-person roster, device priorities and permissions. The Android tablet opens Dashboard first and Beach List second. All six will submit requests on iPhone. Both the tablet and iPhone need an add-item action. Every member can change another member’s score and set another member’s reminder. Preserve current personalized calculations and fixed skin types. Defer iPad and TV-specific work.

**Shared Beach List** — [Decision 0008](decisions/0008-v2-beach-list.md) credits creation and completion to the member signed in on the phone or tablet. Any member can edit the name or quantity of any open item, delete it or check it off. Completed items are locked. At Eastern midnight, yesterday’s completions leave the board, open items remain and the server keeps the records.

**Existing source** — One shared roster, one Beach List, game scores and a Siesta Key dashboard. The code has a separate inventory table, but the native list uses requested items. No account selection, sign-in, trip, group boundary, location picker or self-service member creation was found. The current apps can act on displayed members. Text commands identify people by phone.

## What people do today

### Check the beach before heading out

Android opens the dashboard and keeps the screen awake. A fixed location supplies weather. The app shows the locality, conditions, feels-like temperature, hazard flag color, report time, cloud cover, wind, respiratory irritation, surf and jellyfish. Double red changes the background and displays “BEACH CLOSED!” Forecast rows show hourly humidity and daily rainfall. The timer switches between sunset and sunrise. The V2 display refreshes itself and can be refreshed remotely. The TV launcher opens the dashboard without the phone’s bottom navigation.

### Check a personal sun estimate and set a reminder

On V2, select a leaderboard row. The profile dialog and a five-second readout use that member’s skin type. Selecting the reminder action queues two SMS messages. Sending `done` by text also starts or replaces that member’s schedule. The two offsets are 20 and 120 minutes from the same application time. V3 has a grid of personal estimates but lacks the completed action.

The durations and display names describe legacy behavior only. The app uses a local estimate with cloud adjustments, the API exposes a separate SPF calculation, and the upstream UV response includes its own six values. No source validates them as interchangeable. Preserve the existing Android estimate. Verify numeric parity and label it clearly as an estimate. Avoid claims of guaranteed protection, including at zero or missing UV.

### Request supplies and pick them up

A recognized texter sends a name with an optional leading quantity. The server records requester and creation time, broadcasts a new-item alert and replies by SMS. A V2 dashboard can show a timed dialog that groups further arrivals. People on the phone see open requests, pull to refresh, check off an item and see locally completed items under “Completed Today.” The V2 badge counts open rows. People can list open requests by text or remove them by matching name. Neither Android app has a native composer or delete action in the inspected code.

### Keep score

Use the settings icon on the phone dashboard to add a game. The API creates a zero-win score for every current user. Adjust a person’s game with plus and minus. Both Android clients apply local changes optimistically and attempt rollback on request failure. The dashboard shows each person’s total and best game. SMS also supports named game creation, signed adjustments for self or another person and a text leaderboard.

### Operate the shared display

V2 can receive list, score and remote refresh events. Pulling down on its dashboard refreshes locally and requests a refresh on other devices. A text command does the latter. SMS help, balance, status and error commands also exist. Those operator functions need a disposition before retirement. Some are inappropriate for ordinary member screens.

## Proposed product rules for review

| Area | Proposed rule | Example acceptance check |
|---|---|---|
| Membership | Use the fixed six records. Give the shared tablet a limited session through the same sign-in flow as a phone. | A signed-in tablet can submit items and change scores without becoming a private reminder destination. |
| Beach | Start with Siesta Key. Use a named beach time zone for day and sun calculations. Show observation time and a stale or unavailable state per source. | A provider failure leaves valid forecasts visible and never appears as a fresh green flag. |
| Beach List | Keep each request distinct, default quantity one and require a positive integer. Complete once by ID. Confirm destructive actions. | Two identical requests survive independently. Completing one on Android leaves one open on iOS and one in today’s history. |
| Games | Allow each member to adjust any member’s score. Prefer total wins descending, then a deterministic name and ID tie-break. Display the best game separately. Keep counts nonnegative. | Two games at four wins each outrank one at six. Two simultaneous increments produce two additional wins. |
| Reminders | Any member can set a reminder for any member. Reapplication replaces the selected person’s prior cycle. Offer cancellation and show due times and permission state. | A second application invalidates old pending alerts. Only that person’s opted-in installations can be targeted. |
| Notifications | Distinguish shared alerts from private reminders. Respect permission and sound choices. Fetch current state on open, resume and pull. | With notifications disabled the same list, scores and reminder status are available on demand. |
| Presentation | Prioritize the Android tablet dashboard and iPhone list. Retain large text, assistive technology and non-color hazard cues. | The tablet supports shared actions and iPhone controls stay reachable at compact widths. TV and iPad are deferred. |

Public registration, multiple groups and a general inventory editor are outside the current plan.
