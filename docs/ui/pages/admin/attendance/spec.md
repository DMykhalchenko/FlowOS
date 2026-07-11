# Attendance (`/admin/attendance`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/attendance` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Attendance/AttendancePage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) + **explicit `Host`-role check in code** (see Discrepancies) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

> ⚠ **This surface is slated to FOLD into the Стрічка ring (#2473, smith 2026-07-11).** The `/admin/*` exception that licensed a dedicated management screen is retired: a management **list** is a **feed cell** (drum + `FlowCard` + item-open, next-move on the dock), and this route survives as a **redirect** — the same resolution `/practitioner/{spaces,payments,trust,calendar}` already took. Bulk operations move to a **selection-mode toggle** on the drum; volume is handled by **narrowing the window** (a date range), not by scaling a client-side filter. See page-canon §6 → *route → flow collapse*.
>
> **What that means for this spec:** it documents the surface **as it ships today** and stays accurate until the fold lands. Do not invest in it as a long-lived design (no new states, no new chrome) — and when the fold PR lands, rewrite this spec to describe the redirect + the cell, rather than annotating it.

## Purpose

Mark a specific booking's attendance (Present / No-show). Two-step flow: find the booking (by client, then by picking from their recent bookings), then mark it — driven entirely by an optional `?bookingId=` query param so the marking screen is directly linkable.

## Component inventory

`FlowAppView` (`Toolbar`/`Master`, no `Inspector` — this is a single-column flow, not master-detail) · `FlowClientPicker` (booking lookup) · `FlowDataGrid<BookingDto>` (the client's recent bookings, row-click to select) · `FlowButton` (back, mark Present/No-show) · status badge.

## Behaviour

- No `bookingId` in the URL → `SelectBooking` state: pick a client, then pick one of their bookings from a grid; selecting a row sets `?bookingId=` (shareable link to that specific marking screen) and re-triggers the load.
- With a `bookingId`: loads (or creates, implicitly, on first mark) the attendance record and shows its current status plus two mutually-exclusive actions, each disabled once that status is already set (can't re-mark what's already marked the same way).
- "Back" (visible only once a booking is selected) returns to the bare `/admin/attendance` (clears the query param), re-entering `SelectBooking`.
- This is the richest state machine in the Admin schedule/bookings/attendance group — 7 distinct states (see table below) vs. 2–3 on its siblings.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | `Loading` — plain `flow-muted` text, no skeleton (facet-wide gap, see `../schedule/spec.md` Discrepancies). |
| forbidden | `Forbidden` — dedicated panel **with a recovery action** (a settings link), unlike its sibling pages which offer no escape route from the forbidden panel. |
| not-found | `NotFound` — distinct from `Forbidden`; a real record lookup miss, not an access problem. |
| already-marked | `AlreadyMarked` — a *warning*-styled inline message (not error, not plain success) when a mark attempt targets an already-marked record — genuinely distinct 4th outcome class beyond loading/success/error. |
| error | `Error` — a dedicated empty-state panel (`flow-page-empty`, different pattern from the `flow-state-panel` used elsewhere in this facet) for an unexpected fetch/mark failure. |
| mutation pending | Both action buttons disable while `_pendingMark` is set; the pending action's own label swaps to "Saving…", the *other* action stays showing its normal label (so only the button actually being pressed changes text). |
| mutation success | Inline success message reporting the new status. |

## Discrepancies / backlog

- **Explicit role check duplicates the layout gate**: `CanManageAttendance` hard-codes a check against `FlowOSRoles.Host` in the page's own code, on top of whatever `AdminDisciplineGateLayout` already enforces. Either this route has a narrower access requirement than the rest of Admin (Host-only, not just any staff/gated user) — in which case the other five pages in this group should be checked for whether they need the same narrowing — or it's defensive duplication left over from an earlier auth model. Needs a decision from whoever owns the Admin auth policy, not a silent assumption either way.
- Uses a different empty/error panel class (`flow-page-empty`) than its siblings (`flow-state-panel`) for the `Error` state specifically — worth confirming this is an intentional distinct pattern (vs. `NotFound`/`Forbidden`, which do use `flow-state-panel`) rather than accidental inconsistency.
- Same no-skeleton gap as the rest of this facet group.
