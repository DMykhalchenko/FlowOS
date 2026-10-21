# Create booking (`/admin/bookings/new`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/bookings/new` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Bookings/CreateBookingPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin |
| **Board** | `canvas/SpaceBook.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Manually book a client into a slot on their behalf (host-initiated booking, mirrors the student-initiated booking flow at `/s/{slug}/book/{slotId}` but from the Admin side).

## Component inventory

`FlowCreatePanel` (breadcrumb back to `Nav.Bookings` / `/admin/bookings`) · `FlowForm` · `FlowClientPicker` **(or a locked client display when opened with `?clientId=`, see below)** · `FlowSlotPicker` · `FlowField` (read-only availability readout once a slot is picked) · `FlowButton` (submit).

**#6272 (epic #6263) — `FlowCreatePanel.Subtitle` = «Вручну».** Component-canon §4b rung 3: the feed's
«Записати клієнта» row used to carry a Detail line, «Записати клієнта на заняття вручну» — a
tautology on the title save for the one new fact, «вручну» (this booking is entered by an operator,
not made by the client themselves). That one word moves to this form's own head as its Subtitle; the
row's title is unchanged.

## Behaviour

- Client and slot are picked independently; picking a slot triggers an async availability check (`booked/capacity` + an Open/Full status badge).
- A full slot shows a warning message but does **not** block submission client-side — `CanCreate` only requires a client and a slot to be selected, not `IsOpen`. Whether the server enforces capacity is not visible from this page alone.
- On success, navigates to `/admin/bookings` (list is the confirmation, same pattern as slot creation).
- **`?clientId={guid}` query param (#4805).** When present and it resolves to a real CRM client for the tenant, the client field renders as a locked display (name only, no picker) instead of `FlowClientPicker` — the same locked-vs-picker swap `RecordPaymentSheet`'s `PresetClient` already uses (#4797), so the two "resolve to a known client" entry points (`ClientDetail`'s «Записати» and «Оплата») share one visual convention rather than inventing a second. `CanCreate` is unaffected — a locked client still counts as "selected." When the id does not resolve (deleted between navigation and load, or malformed), the page falls back silently to the ordinary `FlowClientPicker` rather than erroring — the standalone flow keeps working exactly as it does today when reached without the param.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| forbidden | Full swap to `flow-state-panel[role=alert]`. |
| validation failure | Submit disabled until both client and slot are selected (`CanCreate`); no other client-side field validation (there are no free-text fields). |
| mutation pending | Availability check shows "checking…" text while awaiting; submit swaps to "Creating…" and disables. |
| mutation failure | Domain errors localized; unexpected errors get a generic fallback message. |
| resolved-client fallback | An unresolvable `?clientId=` degrades to the ordinary `FlowClientPicker` state, not an error page — the form stays usable via the standalone path regardless of how it was reached. |

## Discrepancies / backlog

- **At-capacity slots are not blocked client-side**: the "full" warning is advisory only — `CanCreate` doesn't factor in `_slotAvailability.IsOpen`. If the server enforces capacity, the admin gets a late rejection after already filling the form; if it doesn't, this page can silently create an overbooked slot. Needs a decision (client-side block vs. confirmed server-side invariant) rather than silent pass-through — flag for whoever owns the Booking module invariants.
- No loading indicator on initial page paint beyond the pickers themselves (no dedicated `Loading` state in the enum — only `Ready`/`Forbidden`) — consistent with this being a synchronous-ready form, not a gap.
