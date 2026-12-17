# Redirect routes — traffic on production, 2026-12-17

Trace ID: D52-N17 · #13081 layer 4/4

What this measures: requests the production web server answered on each route that only redirects, from the server's own `http_server_request_duration_seconds_count`, summed by `http_route` as `increase(...[14d])`, read from production Prometheus on 2026-12-17 (read-only, under an `ssh:prod` grant). The 14-day window is what the instrument can show: Prometheus keeps 15 days, and a counter reset by a deploy is handled by `increase`.

What it does not measure: a click inside an open Blazor circuit is not an HTTP request, so a person who followed an in-app link to a redirect page is not counted; the hits below are addresses opened from outside the app (a bookmark, an old letter, a push, a search result). A route with `0` was not seen at all in the window, which is a different claim from «nobody will ever open it»; six routes are protected until 2027-01-31 by the sunset table (#10641) whatever this table says.

| Route | Requests, 14 days | Note |
|---|---:|---|
| `/admin` | 0 |  |
| `/admin/attendance` | 0 | sunset-protected until 2027-01-31 |
| `/admin/bookings` | 0 |  |
| `/admin/bookings/waitlist` | 0 |  |
| `/admin/crm` | 0 |  |
| `/admin/memberships` | 0 |  |
| `/admin/notifications` | 0 |  |
| `/admin/payments` | 0 |  |
| `/admin/practitioners` | 0 |  |
| `/admin/schedule` | 0 |  |
| `/admin/settings` | 0 |  |
| `/admin/settings/disciplines` | 0 |  |
| `/admin/settings/messenger` | 0 | sunset-protected until 2027-01-31 |
| `/admin/settings/studio` | 0 |  |
| `/admin/settings/telegram` | 0 |  |
| `/admin/shop/orders` | 0 |  |
| `/discover` | 1 |  |
| `/me/bookings` | 0 |  |
| `/me/history` | 0 |  |
| `/me/membership` | 0 | sunset-protected until 2027-01-31 |
| `/me/profile` | 0 |  |
| `/me/settings` | 0 |  |
| `/me/settings/profile` | 0 |  |
| `/practitioner/calendar` | 0 |  |
| `/practitioner/host-leases` | 0 |  |
| `/practitioner/media-library` | 0 | sunset-protected until 2027-01-31 |
| `/practitioner/payments` | 0 |  |
| `/practitioner/settings` | 0 |  |
| `/practitioner/settings/disciplines` | 0 |  |
| `/practitioner/spaces` | 0 |  |
| `/practitioner/trust` | 0 |  |
| `/practitioner/overview` | 0 | not in the redirect list of the guard; an orphan page |
| `/practitioner/spaces/new-hall` | 0 | not in the redirect list of the guard; an orphan page |

Total over the 33 routes: **1** requests, against 2 413 on `/` and 399 on `/me/feed` in the same window.

Reading: after layers 1–3 no in-app link or server-side redirect targets any of these routes, so what remains is outside traffic. Every route with `0` is a candidate to retire once its sunset date (where it has one) has passed; `/discover`, with a single request, is the only one anyone reached. This table is a measurement, not a decision: removing a route is a separate change.
