# My history (`/me/history`) — page spec

| field | value |
|---|---|
| **Route** | `/me/history` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/MyHistoryPage.razor` |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | N/A |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

**Ratified IA note (2026-07-02):** standalone list page, same family as `/me/bookings` — code-verified, no `FeedGroupPolicy`/`FlowFeed` involvement. Lists the caller's past bookings (attended or cancelled).

## Component inventory

Identical structure to `/me/bookings` — the same `.me-tabs` link-nav (History tab active) and `.me-card` list, with a status pill that differs by outcome instead of always "Confirmed". See that page's Discrepancies for the shared-markup-triplication note.

## Behaviour

- Same tenant/client resolution as `/me/bookings`.
- Fetches the caller's full booking history via `GetBookingHistoryAsync(clientId, ct)` — the client method takes no page parameter (`Booking/StudentBookingClient.cs:31`); the list is unpaged by design, like `/me/bookings`.
- Each card shows a status pill: `Cancelled` (rose-tone) when `Status == "Cancelled"`, otherwise `Attended` (past-tone) — i.e. every non-cancelled history row is presented as attended, with no distinct "no-show" status even if the domain tracks one (not verified against the Attendance module in this pass — scope was the Web page only).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain "Loading…" text, `aria-busy`, no skeleton — identical to `/me/bookings`. |
| identity/tenant missing | Plain `MyBookings.NoContext` text (shared localization key with the sibling pages). |
| empty data | Dedicated empty message + hint line (`MyHistory.EmptyPast` / `MyHistory.EmptyPastHint`). |
| partial failure | **Not handled** — same gap as `/me/bookings`; no try/catch, falls through to the shell `ErrorBoundary`. |

## Discrepancies / backlog

- Same missing-error-state gap and same `.me-card`-vs-`FlowFeedItem` question as `/me/bookings` — see that page's spec for the shared detail; not re-derived here to avoid duplicating the same finding three times (once per sibling page is enough). *(The "pagination gap" this bullet used to also inherit is **stale** — `/me/bookings`' own spec already retracted it, and `Booking/StudentBookingClient.cs:31` `GetBookingHistoryAsync(clientId, ct)` takes no page parameter, so there is no pager to be missing here either; canon-rot sweep #2449.)*
- **Binary status collapse**: any booking that isn't explicitly `"Cancelled"` renders as `Attended`, even if a booking was simply missed (no-show) without being cancelled — worth confirming against the Attendance domain whether a genuine "missed" outcome exists and, if so, whether it should render distinctly here.
