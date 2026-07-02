# Bookings list (`/admin/bookings`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/bookings` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Bookings/BookingListPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Client-scoped booking browser: pick a client, see their bookings, drill into one to cancel it. Entry point for `/admin/bookings/new`.

## Component inventory

`FlowAppView` (master-detail) · `FlowClientPicker` (the master-list filter — **see Discrepancies, this contradicts the stale sitemap.md note**) · `FlowDataGrid<BookingDto>` (the booking list itself, row-click to select) · `FlowButton` (toolbar "new booking", pagination, cancel flow) · `FlowField`/`FlowInput` (cancel form: class-start, cancellation-window-hours, reason-code).

## Behaviour

- No client selected → empty master list, no query. Selecting a client via `FlowClientPicker` loads page 1 of their bookings.
- Grid columns: status badge, requested-at, confirmed-at (em-dash if unset). Row click opens the inspector via `?id=`.
- Inspector: status, requested/confirmed/cancelled timestamps, cancellation reason if present; a "Confirmed" booking can be cancelled, which requires three fields (class start, cancellation-window hours, reason) before the confirm button enables.
- Toolbar "new booking" navigates to `/admin/bookings/new`.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| empty data | `Ready` state (no client picked) shows nothing extra; once a client is picked and has zero bookings, a dedicated empty-body message appears. |
| partial failure / mutation failure | Inline `role=status` messages, separately for list load vs. cancel action, styled success/error. |
| validation failure | Cancel confirm stays disabled until class-start parses as a date, window-hours parses as a non-negative number, and reason is non-empty (`CanConfirmCancel`). |
| mutation pending | Cancel confirm button swaps label to "Cancelling…" and disables; pagination disables during list load. |
| initial loading | No dedicated loading indicator on client switch — the grid just re-renders once `LoadPageAsync` resolves (see Discrepancies). |

## Discrepancies / backlog

- **`docs/ui/sitemap.md` (line ~112) is stale**: it warns "client filter is a raw GUID input (should be `FlowClientPicker`)", but the current code already uses `FlowClientPicker` (line 44 of the page). This is doc drift, not a live code gap — worth a one-line fix to `sitemap.md` once this spec is ratified, separate from any UI work.
- No loading indicator while a client's bookings are being fetched (`_isLoading` only gates pagination/cancel buttons, not a visible spinner/skeleton on the grid area itself) — same category as the schedule-list "no skeleton" gap.
- Cancellation asks the admin to *re-enter* class-start and cancellation-window — both are already known server-side facts about the booking/slot; making the admin retype them is a real UX gap (not just a missing skeleton), worth flagging separately from the facet-wide loading-state issue.
