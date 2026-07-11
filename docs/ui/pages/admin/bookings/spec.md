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

> ⚠ **This surface is slated to FOLD into the Стрічка ring (#2473, smith 2026-07-11).** The `/admin/*` exception that licensed a dedicated management screen is retired: a management **list** is a **feed cell** (drum + `FlowCard` + item-open, next-move on the dock), and this route survives as a **redirect** — the same resolution `/practitioner/{spaces,payments,trust,calendar}` already took. Bulk operations move to a **selection-mode toggle** on the drum; volume is handled by **narrowing the window** (a date range), not by scaling a client-side filter. See page-canon §6 → *route → flow collapse*.
>
> **What that means for this spec:** it documents the surface **as it ships today** and stays accurate until the fold lands. Do not invest in it as a long-lived design (no new states, no new chrome) — and when the fold PR lands, rewrite this spec to describe the redirect + the cell, rather than annotating it.

## Purpose

Client-scoped booking browser: pick a client, see their bookings, drill into one to cancel it. Entry point for `/admin/bookings/new`.

## Component inventory

`FlowAppView` (master-detail) · `FlowClientPicker` (the master-list filter) · `FlowDataGrid<BookingDto>` (the booking list itself, row-click to select) · `FlowButton` (toolbar "new booking", pagination, cancel flow) · `FlowField`/`FlowInput` (cancel form: class-start, cancellation-window-hours, reason-code).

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

- ~~**`docs/ui/sitemap.md` is stale**...~~ **RESOLVED (#2432).** The sitemap row's stale "raw GUID input" warning is removed — `FlowClientPicker` is confirmed in use (`BookingListPage.razor:45`).
- No loading indicator while a client's bookings are being fetched (`_isLoading` only gates pagination/cancel buttons, not a visible spinner/skeleton on the grid area itself) — same category as the schedule-list "no skeleton" gap.
- Cancellation asks the admin to *re-enter* class-start and cancellation-window — both are already known server-side facts about the booking/slot; making the admin retype them is a real UX gap (not just a missing skeleton), worth flagging separately from the facet-wide loading-state issue.
