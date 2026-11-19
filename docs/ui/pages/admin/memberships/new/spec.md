# Create membership (`/admin/memberships/new`) — page spec

> **D21 (DEC-252, owner 2026-10-13):** the type is «Кількість занять / Безліміт»; 1–100 classes, 1–365 days, price > 0, applied on creation and on editing the field.

| field | value |
|---|---|
| **Route** | `/admin/memberships/new` |
| **Page file** | none since #10946 — `Admin/Memberships/MembershipNewRedirectPage.razor` redirects to the sheet «Новий абонемент» (`MembershipIssueSheet`, board `MembershipIssue`); the edit form is `EditMembershipPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin |
| **Board** | `canvas/Memberships.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Issue a new membership (plan, visit count, validity window) to a client. Reachable from the toolbar on `/admin/memberships` and from a client's card on `/admin/crm`/`/admin/crm/{ClientId}` — the latter hands the client off via `?clientId=`, which this page reads and pre-selects (#2067).

## Component inventory

`FlowCreatePanel` (title + back-link to `/admin/memberships`) · `FlowForm` as ONE flat §4a line-field form with **no inner section headings** (#6847 — the panel title is the only title, as on `/admin/bookings/new`, the shop order and the client form): `FlowClientPicker` (create only — the shared list picker, search-on-type, the same one every other client-selecting surface uses) · plan name · `FlowSegmented` Тип (За кількістю / Безліміт — a segmented short choice is §4a canon for this form) · visit count (count-based only) · valid-from / valid-until as two `FlowDateTimeField DateOnlyMode` joined by a chevron icon · `FlowButton` (create) in the dock.

## Behaviour

- Client selection: the shared `FlowClientPicker` (#6847; was a hand-rolled search field + «Пошук» key + `FlowDataGrid<ClientDto>` with a per-row «Вибрати»). `?clientId=` still pre-selects.
- Plan fields: plan name, visit count (numeric text input), valid-from/valid-until (`DateOnlyMode` — a membership validity is a calendar span and `Membership.Create` normalises both ends to midnight, so a time of day means nothing here; the «Час студії (UTC)» hint went with it; defaulted to today → +30 days on load).
- Create is disabled (`CanCreate`) until a client is selected, plan name is non-blank, visit count parses as a positive integer, and both dates parse into a valid window.
- **A validity window is a range of DAYS, so it is invalid only when it ends on an earlier DAY than it starts (#3077).** A one-day drop-in pass — `validFrom` and `validUntil` on the same date — is valid and sellable. The comparison is on the DATE, not the instant, because `Membership.Create` normalises both ends to midnight before checking; an instant comparison would also reject `10:00 → 08:00` on a single day, which the aggregate accepts.
  - This paragraph previously read `validUntil > validFrom`, matching the instant comparison #3066 had already removed from the aggregate. The domain accepted the one-day pass and the form refused to submit it, so the fix was real and unreachable from the only surface that sells one. Stated here rather than only in code because the spec is what the next author reads first — and it was the spec that agreed with the stale guard.
- On success, navigates to `/admin/memberships` (no client re-selected, no confirmation).

## Live card from 1024 px (D52-M2, #9665 layer 4)

Column 760 plus a live card at its right (`FlowCreatePanel`'s `Summary` slot, content `FlowLiveCard`, the card of `DeskWizard`); below 1024 px there is no card. The card's title is the name being typed («Новий абонемент» in grey until then); the rows are **Учень · Вид · Занять · Діє до**, «ще не обрано» in grey until chosen, updated on every field («Занять» reads «Безліміт» for an unlimited kind; no «Учень» row in edit mode, the client is fixed). The decision lists a «Ціна» row too, but this form has no price field — a membership is issued by name, kind and dates — so the card has none; the price belongs to the plan form's card. The Forbidden state has no card.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| unauthorized / forbidden | `Common.AccessUnavailable` panel replacing the whole form. |
| empty data | Client search grid shows a localized "no clients found" empty text when a search returns zero rows. |
| validation failure | Create stays disabled until all four conditions in `CanCreate` hold; a submit past that point without a client selected or with an invalid visit-count/date range surfaces an inline message instead of relying on form-level validation (no `DataAnnotationsValidator` here, all checks are hand-rolled in `CreateAsync`). Note the asymmetry: a window rejected by `CanCreate` only disables the key — nothing renders to say *why*, since the handler that writes the message never runs. |
| mutation pending | Create button label swaps to "Creating…" and disables; search button similarly swaps to "Searching…". |
| mutation failure | Inline error message (localized domain error or generic fallback) above the client-search section. |
| mutation success | No inline success — the redirect to `/admin/memberships` is the only signal, same pattern as `/admin/crm/new`. |

## Discrepancies / backlog

- ~~**Confirmed broken client hand-off**: `CrmClientDetail`'s "Membership" action (used by both `/admin/crm` and `/admin/crm/{ClientId}`) navigates here with `?clientId={ClientId}`, but this page declares **no `[SupplyParameterFromQuery(Name = "clientId")]` parameter at all** — the id is silently dropped.~~ **RESOLVED (#2067)** — the parameter is declared and `OnParametersSetAsync` fetches and pre-selects that client, so the CRM hand-off skips the search step, verified `src/Web/FlowOS.Web/Components/Pages/Admin/Memberships/CreateMembershipPage.razor:201` and `:215-220` (canon-rot sweep #2449). Note the `/admin/memberships` toolbar link still does **not** pass `?clientId=` — see that page's Discrepancies.
- ~~**Two different client-picking UIs one page apart**~~ **RESOLVED (#6847)** — this page uses `FlowClientPicker`; no `TItem="ClientDto"` grid remains in `src/Web`.
- ~~Date-range fields are raw `datetime-local` inputs~~ **RESOLVED (#6847)** — `DateOnlyMode`, no time of day, no UTC hint. The two fields still sit in a chevron-joined pair rather than a range-picker control.
- Visit count is a plain numeric text field with client-side `int.TryParse`/`> 0` validation only surfaced on submit-failure — no inline per-keystroke feedback.
